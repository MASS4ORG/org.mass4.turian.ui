using System.Numerics;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    const float PaddingAlpha = 0.28f;
    const float MarginAlpha = 0.22f;
    const float GapAlpha = 0.45f;

    // The element a resize handle may change: the single selected element, drawn once.
    readonly record struct HandleTarget(UiNodeId Id, Rect Rect, UiElementLayout Layout);

    // The padding, margin and gap bands of the selected and hovered elements, from the runtime's resolved values.
    void DrawLayoutOverlays(Gui gui, UiWorkspaceDocument open, Rect placed, float imageWidth)
    {
        var ids = new List<UiNodeId>(open.Session.Selection);
        if (hovered is { } hover && !ids.Contains(hover))
        {
            ids.Add(hover);
        }

        foreach (var id in ids)
        {
            var rects = open.Preview.RectsOf(id);
            var layouts = open.Preview.LayoutsOf(id);
            for (var i = 0; i < rects.Count && i < layouts.Count; i++)
            {
                var layout = layouts[i];
                Fill(gui, placed, imageWidth, UiLayoutOverlay.Padding(rects[i], layout.Padding),
                    new Guinevere.Color(Theme.Info, PaddingAlpha));
                Fill(gui, placed, imageWidth, UiLayoutOverlay.Margin(rects[i], layout.Margin),
                    new Guinevere.Color(Theme.Warning, MarginAlpha));
                if (layout.GapIsFixed)
                {
                    GapBands(gui, open, placed, imageWidth, id, rects[i], layout);
                }
            }
        }
    }

    // The gap between the source children of one drawn container, which lie inside its rectangle.
    void GapBands(Gui gui, UiWorkspaceDocument open, Rect placed, float imageWidth, UiNodeId id, Rect parent,
        UiElementLayout layout)
    {
        var element = open.Outline.Find(open.Styled(id));
        if (element is null)
        {
            return;
        }

        var boxes = new List<UiLayoutBox>();
        foreach (var child in element.Children)
        {
            var rects = open.Preview.RectsOf(child.Id);
            var layouts = open.Preview.LayoutsOf(child.Id);
            for (var i = 0; i < rects.Count && i < layouts.Count; i++)
            {
                var center = new Vector2(rects[i].X + (rects[i].W / 2f), rects[i].Y + (rects[i].H / 2f));
                if (Within(parent, center))
                {
                    boxes.Add(new UiLayoutBox(rects[i], layouts[i].Margin));
                }
            }
        }

        Fill(gui, placed, imageWidth, UiLayoutOverlay.Gaps(boxes, layout.Direction, layout.Gap),
            new Guinevere.Color(Theme.Warning, GapAlpha));
    }

    // The handles of the single selected element, drawn in its overlay node so that a press on one is found by name.
    // Their nodes are made in both passes, which keeps the tree the same; only the drawing waits for the second.
    // The surface rectangle is the overlay's own space, where the handles' absolute positions are measured.
    void ResizeHandles(Gui gui, UiWorkspaceDocument open, Rect surface, float imageWidth)
    {
        if (TargetOfHandles(open) is not { } target)
        {
            return;
        }

        var rect = UiCanvasGeometry.ToScreen(surface, imageWidth, target.Rect);
        foreach (var handle in Enum.GetValues<UiResizeHandle>())
        {
            var center = UiResizeHandles.Center(rect, handle);
            var reason = UiResizeHandles.Reason(handle, target.Layout);
            var half = UiResizeHandles.DrawSize / 2f;
            using (gui.Node(UiResizeHandles.DrawSize, UiResizeHandles.DrawSize,
                       "ui/canvas/handle/" + handle.ToString().ToLowerInvariant())
                       .Absolute(center.X - half, center.Y - half).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    gui.DrawBackgroundRect(reason is null ? Theme.Info : Theme.InkFaint);
                }

                if (reason is not null)
                {
                    gui.Tooltip(gui.CurrentNode, reason, maxWidth: 320);
                }
            }
        }
    }

    // Only a single selected element with one drawn rectangle has handles, since a repeated element has no one size.
    HandleTarget? TargetOfHandles(UiWorkspaceDocument open)
    {
        if (open.Session.Selection.Count != 1 || open.Session.PrimarySelection is not { } id)
        {
            return null;
        }

        var rects = open.Preview.RectsOf(id);
        var layouts = open.Preview.LayoutsOf(id);
        return rects.Count == 1 && layouts.Count == 1 ? new HandleTarget(id, rects[0], layouts[0]) : null;
    }

    static void Fill(Gui gui, Rect placed, float imageWidth, List<Rect> bands, Guinevere.Color color)
    {
        foreach (var band in bands)
        {
            gui.DrawRectFilled(UiCanvasGeometry.ToScreen(placed, imageWidth, band), color);
        }
    }
}
