using System.Numerics;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    const float GuideGrab = 4f;
    const float SnapDistance = 6f;

    // The index of the guide a pointer is moving, or -1 while none is.
    int guideDrag = -1;

    // A dragged guide follows the pointer along its axis, snapped to element edges. Releasing it over a ruler or
    // off the preview removes it.
    void GuideDrag(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        var guides = open.Views.View.Guides;
        if (guideDrag < 0)
        {
            return;
        }

        if (guideDrag >= guides.Count)
        {
            guideDrag = -1;
            return;
        }

        consumed = true;
        var pointer = gui.Input.MousePosition;
        var placed = ScreenPlaced(open, image);
        if (placed.W <= 0)
        {
            return;
        }

        var guide = guides[guideDrag];
        if (gui.Input.IsMouseButtonDown(MouseButton.Left))
        {
            List<UiGuide> moved = [.. guides];
            moved[guideDrag] = guide with { Position = Snapped(open, image, guide.Axis, pointer, placed) };
            open.Views.SetGuides(moved);
            return;
        }

        if (OverRuler(open, pointer) || !Within(placed, pointer))
        {
            List<UiGuide> kept = [.. guides];
            kept.RemoveAt(guideDrag);
            open.Views.SetGuides(kept);
        }

        guideDrag = -1;
    }

    // Takes hold of the guide under the pointer, if one is within reach of it.
    bool GrabGuide(UiWorkspaceDocument open, SKImage image, Vector2 pointer)
    {
        var placed = ScreenPlaced(open, image);
        var guides = open.Views.View.Guides;
        var best = -1;
        var bestDistance = GuideGrab;
        for (var i = 0; i < guides.Count; i++)
        {
            var distance = Math.Abs(Along(guides[i].Axis, pointer) - ScreenOf(guides[i], placed, open.Preview.LayoutWidth));
            if (distance <= bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        if (best < 0)
        {
            return false;
        }

        guideDrag = best;
        return true;
    }

    // A press on a ruler starts a guide of the matching direction at the pointer: the top ruler makes a horizontal one.
    void CreateGuide(UiWorkspaceDocument open, SKImage image, UiGuideAxis axis, Vector2 pointer)
    {
        var placed = ScreenPlaced(open, image);
        if (placed.W <= 0)
        {
            return;
        }

        List<UiGuide> guides = [.. open.Views.View.Guides, new UiGuide(axis, Snapped(open, image, axis, pointer, placed))];
        open.Views.SetGuides(guides);
        guideDrag = guides.Count - 1;
    }

    void DrawGuides(Gui gui, UiWorkspaceDocument open, Rect placed, float imageWidth)
    {
        foreach (var guide in open.Views.View.Guides)
        {
            var at = ScreenOf(guide, placed, imageWidth);
            var line = guide.Axis == UiGuideAxis.Horizontal
                ? new Rect(placed.X, at, placed.W, 1)
                : new Rect(at, placed.Y, 1, placed.H);
            gui.DrawRectFilled(line, Theme.Warning);
        }
    }

    // Shift+H and Shift+V guide the top and left edges of the primary selection; Ctrl+Shift+G clears every guide.
    void KeyGuides(IInputHandler input, UiWorkspaceDocument open)
    {
        if (Press(input, [KeyboardKey.H], shift: true))
        {
            AddGuideAtEdge(open, UiGuideAxis.Horizontal);
        }
        else if (Press(input, [KeyboardKey.V], shift: true))
        {
            AddGuideAtEdge(open, UiGuideAxis.Vertical);
        }
        else if (Press(input, [KeyboardKey.G], ctrl: true, shift: true))
        {
            open.Views.SetGuides([]);
        }
    }

    void AddGuideAtEdge(UiWorkspaceDocument open, UiGuideAxis axis)
    {
        if (open.Session.PrimarySelection is not { } primary)
        {
            return;
        }

        var rects = open.Preview.RectsOf(primary);
        if (rects.Count == 0)
        {
            return;
        }

        var edge = axis == UiGuideAxis.Horizontal ? rects[0].Y : rects[0].X;
        open.Views.SetGuides([.. open.Views.View.Guides, new UiGuide(axis, edge)]);
    }

    // The snapped position, in preview pixels, of a pointer along a guide's axis.
    float Snapped(UiWorkspaceDocument open, SKImage image, UiGuideAxis axis, Vector2 pointer, Rect placed)
    {
        var preview = UiCanvasGeometry.ToPreviewUnclamped(placed, open.Preview.LayoutWidth, pointer);
        var threshold = SnapDistance / (placed.W / open.Preview.LayoutWidth);
        return UiGuideSnap.Snap(Along(axis, preview), Edges(open, axis), threshold);
    }

    // The start and end of every element's rectangle along an axis, in preview pixels.
    static List<float> Edges(UiWorkspaceDocument open, UiGuideAxis axis)
    {
        var edges = new List<float>();
        foreach (var element in open.Outline.Nodes)
        {
            foreach (var rect in open.Preview.RectsOf(element.Id))
            {
                var start = axis == UiGuideAxis.Horizontal ? rect.Y : rect.X;
                var length = axis == UiGuideAxis.Horizontal ? rect.H : rect.W;
                edges.Add(start);
                edges.Add(start + length);
            }
        }

        return edges;
    }

    // Where a guide is on screen along its axis, for a preview drawn at placed.
    static float ScreenOf(UiGuide guide, Rect placed, float imageWidth)
    {
        var scale = placed.W / imageWidth;
        return guide.Axis == UiGuideAxis.Horizontal ? placed.Y + (guide.Position * scale) : placed.X + (guide.Position * scale);
    }

    static float Along(UiGuideAxis axis, Vector2 point) => axis == UiGuideAxis.Horizontal ? point.Y : point.X;

    static bool Within(Rect rect, Vector2 point) =>
        point.X >= rect.X && point.X < rect.X + rect.W && point.Y >= rect.Y && point.Y < rect.Y + rect.H;

    // Both ruler strips, which a guide dropped on removes it.
    bool OverRuler(UiWorkspaceDocument open, Vector2 pointer)
    {
        var inset = Inset(open);
        return inset > 0 && (Within(new Rect(viewport.X, canvasArea.Y, viewport.W, inset), pointer)
            || Within(new Rect(canvasArea.X, viewport.Y, inset, viewport.H), pointer));
    }
}
