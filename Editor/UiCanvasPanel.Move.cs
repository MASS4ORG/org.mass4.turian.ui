using System.Linq;
using System.Numerics;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    // Screen pixels a press may travel and still be a click.
    const float DragThreshold = 4f;
    const float LargeNudge = 10f;

    MoveDrag? moving;
    int moveGestures;

    // One element moved by its offsets, as it was when the drag began.
    readonly record struct PinnedElement(UiNodeId Id, string Style, Rect Start, Rect Content);

    // A press on an element that becomes a move once the pointer travels. Elements out of the flow follow the pointer;
    // the others show where they would be inserted and move when the button is released.
    sealed class MoveDrag(IReadOnlyList<UiNodeId> ids, Vector2 pointer, string key, UiNodeId? pick)
    {
        public IReadOnlyList<UiNodeId> Ids { get; } = ids;
        public Vector2 Pointer { get; } = pointer;
        public string Key { get; } = key;

        // What a release without movement selects: the pressed one of several selected elements.
        public UiNodeId? Pick { get; } = pick;
        public bool Started { get; set; }
        public List<PinnedElement>? Pinned { get; set; }
        public UiDropSlot? Slot { get; set; }
        public float? SnapX { get; set; }
        public float? SnapY { get; set; }
    }

    // A press selects what is under the pointer, unless a drag would rather move the selection: one of several selected
    // elements, or something inside selected ones that their offsets place. A click then selects the pressed one alone.
    void PressElement(UiWorkspaceDocument open, UiNodeId? id, bool additive, Vector2 pointer)
    {
        if (id is not { } pressed || additive || open.Session.IsReadOnly)
        {
            Pick(open, id, additive);
            return;
        }

        var selection = open.Session.Selection;
        var inside = !selection.Contains(pressed) && open.Outline.Find(pressed)?.IsInside(selection) == true
            && PinnedElements(open, selection) is not null;
        var held = inside || selection.Contains(pressed);
        if (!held)
        {
            Pick(open, pressed, additive: false);
        }

        BeginMove(held ? [.. selection] : [pressed], pointer, inside || (held && selection.Count > 1) ? pressed : null);
    }

    void BeginMove(IReadOnlyList<UiNodeId> ids, Vector2 pointer, UiNodeId? pick = null) =>
        moving = new MoveDrag(ids, pointer, "move:" + ++moveGestures, pick);

    // Follows the pointer while the button is held, and finishes the move when it is released. Escape drops a move that
    // has not written anything.
    void Move(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        if (moving is not { } drag)
        {
            return;
        }

        consumed = true;
        var pointer = gui.Input.MousePosition;
        if (!gui.Input.IsMouseButtonDown(MouseButton.Left))
        {
            moving = null;
            FinishMove(open, drag);
            return;
        }

        if (!drag.Started)
        {
            if ((pointer - drag.Pointer).Length() < DragThreshold)
            {
                return;
            }

            drag.Started = true;
            drag.Pinned = PinnedElements(open, drag.Ids);
        }

        if (drag.Pinned is null && gui.Input.IsKeyPressed(KeyboardKey.Escape))
        {
            moving = null;
            return;
        }

        gui.RequestCursor(PointerCursor.Move);
        var placed = ScreenPlaced(open, image);
        if (placed.W <= 0)
        {
            return;
        }

        if (drag.Pinned is { } pinned)
        {
            MovePinned(open, placed, drag, pinned, pointer, AltHeld(gui.Input));
        }
        else
        {
            drag.Slot = SlotAt(open, placed, pointer, drag.Ids);
        }
    }

    static void FinishMove(UiWorkspaceDocument open, MoveDrag drag)
    {
        if (!drag.Started)
        {
            if (drag.Pick is { } pressed)
            {
                Pick(open, pressed, additive: false);
            }
        }
        else if (drag.Slot is { } slot)
        {
            open.Defer(() => UiStructure.Move(open, drag.Ids, slot.Slot));
        }
    }

    // The slot under a screen point, or null when it would take the elements out of the layout.
    static UiDropSlot? SlotAt(UiWorkspaceDocument open, Rect placed, Vector2 pointer, IReadOnlyList<UiNodeId> ids)
    {
        var point = UiCanvasGeometry.ToPreviewUnclamped(placed, open.Preview.LayoutWidth, pointer);
        return UiCanvasDrop.Find(open.Preview, point, ids);
    }

    // The elements of a move when offsets place every one of them; null when one is in its parent's flow.
    static List<PinnedElement>? PinnedElements(UiWorkspaceDocument open, IReadOnlyList<UiNodeId> ids)
    {
        var pinned = new List<PinnedElement>();
        foreach (var id in ids)
        {
            if (!UiCanvasDrop.IsAbsolute(open.Preview, id) || open.Outline.Find(id) is not { } element
                || open.Preview.RectOf(id) is not { } rect || ContentOf(open, element) is not { } content)
            {
                return null;
            }

            pinned.Add(new PinnedElement(id, open.StyleOf(id), rect, content));
        }

        return pinned.Count > 0 ? pinned : null;
    }

    // The area the offsets of an element are measured in: its parent's rectangle without the padding.
    static Rect? ContentOf(UiWorkspaceDocument open, UiOutlineNode element)
    {
        // The content of an instance is laid out in the instance's parent, and a base's root in the whole screen.
        var parent = element.Parent;
        while (element.IsTemplateRoot && parent is not null)
        {
            (element, parent) = (parent, parent.Parent);
        }

        if (parent is null || open.Preview.RectOf(parent.Id) is not { } rect
            || open.Preview.LayoutsOf(parent.Id) is not [var layout, ..])
        {
            // The document root is not drawn: its children are placed in the whole screen.
            return parent?.Parent is null ? new Rect(0, 0, open.Preview.LayoutWidth, open.Preview.LayoutHeight) : null;
        }

        var padding = layout.Padding;
        return new Rect(rect.X + padding.Left, rect.Y + padding.Top, rect.W - padding.Left - padding.Right,
            rect.H - padding.Top - padding.Bottom);
    }

    // The elements follow the pointer in whole units; the first one snaps to guides and other elements unless Alt is
    // held.
    void MovePinned(UiWorkspaceDocument open, Rect placed, MoveDrag drag, List<PinnedElement> pinned, Vector2 pointer,
        bool free)
    {
        var units = open.Preview.LayoutWidth / placed.W;
        var delta = (pointer - drag.Pointer) * units;
        (drag.SnapX, drag.SnapY) = (null, null);
        if (!free)
        {
            var start = pinned[0].Start;
            var reach = SnapDistance * units;
            (delta.X, drag.SnapX) = UiGuideSnap.SnapSpan(start.X, start.W, delta.X,
                SnapLines(open, UiGuideAxis.Vertical, drag.Ids), reach);
            (delta.Y, drag.SnapY) = UiGuideSnap.SnapSpan(start.Y, start.H, delta.Y,
                SnapLines(open, UiGuideAxis.Horizontal, drag.Ids), reach);
        }

        open.Defer(() => WriteMove(open, pinned, delta, drag.Key));
    }

    static void WriteMove(UiWorkspaceDocument open, List<PinnedElement> pinned, Vector2 delta, string key)
    {
        foreach (var item in pinned)
        {
            open.SetStyles(item.Id,
                UiPlacementEdit.Move(item.Style, item.Start, item.Content, delta), key);
        }
    }

    // The arrow keys move the selected elements that offsets place, one unit at a time or ten with Shift.
    void KeyNudge(IInputHandler input, UiWorkspaceDocument open)
    {
        if (open.Session.IsReadOnly || CtrlHeld(input) || AltHeld(input))
        {
            return;
        }

        var delta = Vector2.Zero;
        delta.X += input.IsKeyPressed(KeyboardKey.Right) ? 1f : 0f;
        delta.X -= input.IsKeyPressed(KeyboardKey.Left) ? 1f : 0f;
        delta.Y += input.IsKeyPressed(KeyboardKey.Down) ? 1f : 0f;
        delta.Y -= input.IsKeyPressed(KeyboardKey.Up) ? 1f : 0f;
        if (delta != Vector2.Zero && PinnedElements(open, open.Session.Selection) is { } pinned)
        {
            var step = delta * (ShiftHeld(input) ? LargeNudge : 1f);
            open.Defer(() => WriteMove(open, pinned, step, "nudge"));
        }
    }

    // The lines a moved element's edges and center may snap to: the guides of the axis and the other elements' edges.
    static List<float> SnapLines(UiWorkspaceDocument open, UiGuideAxis axis, IReadOnlyList<UiNodeId> without)
    {
        var lines = open.Views.View.Guides.Where(guide => guide.Axis == axis).Select(static guide => guide.Position)
            .ToList();
        foreach (var element in open.Outline.Nodes.Where(element => !element.IsInside(without)))
        {
            foreach (var rect in open.Preview.RectsOf(element.Id))
            {
                var (start, length) = axis == UiGuideAxis.Vertical ? (rect.X, rect.W) : (rect.Y, rect.H);
                lines.AddRange([start, start + (length / 2f), start + length]);
            }
        }

        return lines;
    }

    // Where the move would insert, and the lines it is snapped to.
    void DrawMove(Gui gui, UiWorkspaceDocument open, Rect placed)
    {
        if (paletteSlot is { } inserted)
        {
            DrawSlot(gui, open, placed, inserted);
        }

        if (moving is not { Started: true } drag)
        {
            return;
        }

        if (drag.Slot is { } slot)
        {
            DrawSlot(gui, open, placed, slot);
        }

        var scale = placed.W / open.Preview.LayoutWidth;
        if (drag.SnapX is { } x)
        {
            gui.DrawRectFilled(new Rect(placed.X + (x * scale), placed.Y, 1, placed.H), Theme.Info);
        }

        if (drag.SnapY is { } y)
        {
            gui.DrawRectFilled(new Rect(placed.X, placed.Y + (y * scale), placed.W, 1), Theme.Info);
        }
    }

    static void DrawSlot(Gui gui, UiWorkspaceDocument open, Rect placed, UiDropSlot slot)
    {
        var shown = UiCanvasGeometry.ToScreen(placed, open.Preview.LayoutWidth, slot.Indicator);
        if (slot.IsLine)
        {
            // A thin line stays visible however far the canvas is zoomed out.
            gui.DrawRectFilled(new Rect(shown.X, shown.Y, Math.Max(shown.W, 3f), Math.Max(shown.H, 3f)), Theme.Info);
        }
        else
        {
            gui.DrawRectFilled(shown, new Guinevere.Color(Theme.Info, 0.2f));
            gui.DrawRectBorder(shown, Theme.Info, Theme.FocusRingWidth);
        }
    }

    static bool AltHeld(IInputHandler input) =>
        input.IsKeyDown(KeyboardKey.LeftAlt) || input.IsKeyDown(KeyboardKey.RightAlt);
}
