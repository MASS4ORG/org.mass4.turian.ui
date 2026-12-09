using System.Numerics;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    // The resize gesture in progress, or null while none is.
    ResizeDrag? resizing;
    int resizeGestures;

    // A resize from the press: the element, the handle, its rectangle and pointer then, and the undo key of the drag.
    sealed record ResizeDrag(UiNodeId Id, bool Width, bool Height, Rect Start, Vector2 Pointer, string Key);

    // A press on an enabled handle starts a resize that writes the size while the button is held, one undo step per drag.
    // A press on any handle is taken by it, so the canvas does not pick through it.
    void Resize(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        var input = gui.Input;
        var placed = ScreenPlaced(open, image);
        if (placed.W <= 0)
        {
            return;
        }

        var pointer = input.MousePosition;
        if (resizing is { } drag)
        {
            consumed = true;
            gui.RequestCursor(CursorOf(drag.Width, drag.Height));
            if (input.IsMouseButtonDown(MouseButton.Left) && TargetOfHandles(open) is { } target
                && target.Id == drag.Id)
            {
                Drag(open, image, placed, drag, pointer, input);
            }
            else
            {
                resizing = null;
            }

            return;
        }

        if (TargetOfHandles(open) is not { } selected)
        {
            return;
        }

        var rect = UiCanvasGeometry.ToScreen(placed, image.Width, selected.Rect);
        if (UiResizeHandles.HitTest(rect, pointer) is not { } handle)
        {
            return;
        }

        var (width, height) = UiResizeHandles.Axes(handle, selected.Layout);
        gui.RequestCursor(CursorOf(width, height));
        if (!input.IsMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        consumed = true;
        if (!width && !height)
        {
            return;
        }

        resizing = new ResizeDrag(selected.Id, width, height, selected.Rect, pointer, "resize:" + ++resizeGestures);
    }

    // The pointer shape for the axes a handle changes: a disabled handle shows that it cannot be used.
    static PointerCursor CursorOf(bool width, bool height) => width && height
        ? PointerCursor.ResizeDiagonalNorthWestSouthEast
        : width ? PointerCursor.ResizeHorizontal : height ? PointerCursor.ResizeVertical : PointerCursor.NotAllowed;

    // The size the pointer asks for, in whole preview pixels, with the dragged edge snapped unless Alt is held.
    void Drag(UiWorkspaceDocument open, SKImage image, Rect placed, ResizeDrag drag, Vector2 pointer, IInputHandler input)
    {
        var scale = image.Width / placed.W;
        var delta = (pointer - drag.Pointer) * scale;
        var snap = !(input.IsKeyDown(KeyboardKey.LeftAlt) || input.IsKeyDown(KeyboardKey.RightAlt));
        var threshold = SnapDistance * scale;
        var start = drag.Start;
        float? width = null;
        float? height = null;
        if (drag.Width)
        {
            var edge = start.X + start.W + delta.X;
            edge = snap ? UiGuideSnap.Snap(edge, SnapEdges(open, drag.Id, UiGuideAxis.Vertical), threshold) : edge;
            width = UiResizeHandles.Round(edge - start.X);
        }

        if (drag.Height)
        {
            var edge = start.Y + start.H + delta.Y;
            edge = snap ? UiGuideSnap.Snap(edge, SnapEdges(open, drag.Id, UiGuideAxis.Horizontal), threshold) : edge;
            height = UiResizeHandles.Round(edge - start.Y);
        }

        var id = drag.Id;
        var key = drag.Key;
        open.Defer(() =>
        {
            if (width is { } w)
            {
                open.Session.SetStyleDeclaration(id, "width", $"{w:0}px", key);
            }

            if (height is { } h)
            {
                open.Session.SetStyleDeclaration(id, "height", $"{h:0}px", key);
            }
        });
    }

    // The edges an element's right or bottom edge may snap to: the guides of the axis and the other elements' edges.
    static List<float> SnapEdges(UiWorkspaceDocument open, UiNodeId self, UiGuideAxis axis)
    {
        var edges = new List<float>();
        foreach (var guide in open.Views.View.Guides)
        {
            if (guide.Axis == axis)
            {
                edges.Add(guide.Position);
            }
        }

        foreach (var element in open.Session.Tree.Elements)
        {
            if (element.Id == self)
            {
                continue;
            }

            foreach (var rect in open.Preview.RectsOf(element.Id))
            {
                edges.Add(axis == UiGuideAxis.Vertical ? rect.X + rect.W : rect.Y + rect.H);
            }
        }

        return edges;
    }
}
