namespace Turian.Engine.UI;

// Answers gameplay's "did the interface take this touch?" from the last frame drawn while playing. The rects are copied
// out because Guinevere reuses its layout nodes in the next frame.
public sealed partial class UiManager
{
    readonly Func<Vector2, bool> hitTest;
    readonly List<Rect> pointerAreas = [];
    bool pointerCaptured;
    bool pressedOnUi;
    bool pointerWasDown;
    UiPointerService? pointerService;

    void PublishPointerAreas(IReadOnlyList<UiCanvasGroup> groups)
    {
        if (!IsPlaying || services?.GetService(typeof(UiPointerService)) is not UiPointerService service)
        {
            ClearPointerAreas();
            return;
        }

        pointerService = service;
        service.HitTest = hitTest;
        lock (hitLock)
        {
            pointerAreas.Clear();
            foreach (var group in groups)
            {
                AddAreas(group);
            }

            // A slider or scroll drag keeps its own state, so a press that began on the UI counts as captured too.
            pointerCaptured = false;
            TrackPress();
            pointerCaptured = pressedOnUi || groups.Any(static group => group.Canvas.Gui.PointerCapture is not null);
        }
    }

    void AddAreas(UiCanvasGroup group)
    {
        var first = pointerAreas.Count;
        foreach (var layer in group.Layers)
        {
            if (layer.Renderer is not { } renderer)
            {
                continue;
            }

            foreach (var node in renderer.PaintedNodes)
            {
                AddPointerArea(node);
            }
        }

        // Code-built panels report nothing, and neither do option lists, so controls and blockers are found in
        // the frame's tree. Styling marks every styled node as interactive to test its hover, so in a document
        // only its painted elements and blockers count. A code-built panel drawn with a style sheet counts its
        // styled containers too, because nothing tells them from its controls.
        foreach (var root in group.Canvas.Gui.RootNode?.ChildNodes ?? [])
        {
            AddControlAreas(root, !group.Layers.Exists(
                layer => layer.Renderer is not null && root.Id.EndsWith($"{layer.Id:N}", StringComparison.Ordinal)));
        }

        // Areas are kept in framebuffer pixels, since every canvas has its own scale.
        var scale = group.Scale.CanvasScale;
        for (var i = first; i < pointerAreas.Count; i++)
        {
            var area = pointerAreas[i];
            pointerAreas[i] = new Rect(area.X * scale, area.Y * scale, area.W * scale, area.H * scale);
        }
    }

    // Compares held states: a host that ends the input frame before drawing has already cleared the press edge.
    void TrackPress()
    {
        var down = inputSource?.IsMouseButtonDown(SilkMouseButton.Left) == true;
        if (!down)
        {
            pressedOnUi = false;
        }
        else if (!pointerWasDown)
        {
            pressedOnUi = IsOverUi(inputSource!.MousePosition);
        }

        pointerWasDown = down;
    }

    void AddControlAreas(LayoutNode node, bool codeBuilt)
    {
        if ((codeBuilt && node.IsPointerInteractive) || node.Style.BlocksInput)
        {
            AddPointerArea(node);
        }

        foreach (var child in node.ChildNodes)
        {
            AddControlAreas(child, codeBuilt);
        }
    }

    void AddPointerArea(LayoutNode node)
    {
        var area = node.LocalToScreen(node.Rect);
        for (var child = node; child.Parent is { } parent; child = parent)
        {
            if (child.Scope.HasLocal<LayoutNodeScopeEscapesAncestorClips>()
                && child.Scope.Get<LayoutNodeScopeEscapesAncestorClips>().Value)
            {
                break;
            }

            if (parent.Scope.HasLocal<LayoutNodeScopeIsClipped>() && parent.Scope.Get<LayoutNodeScopeIsClipped>().Value)
            {
                area = Intersect(area, parent.LocalToScreen(parent.Rect));
            }
        }

        if (area.W > 0f && area.H > 0f)
        {
            pointerAreas.Add(area);
        }
    }

    static Rect Intersect(Rect a, Rect b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        return new Rect(x, y, Math.Min(a.X + a.W, b.X + b.W) - x, Math.Min(a.Y + a.H, b.Y + b.H) - y);
    }

    bool IsOverUi(Vector2 screenPixels)
    {
        lock (hitLock)
        {
            if (pointerCaptured)
            {
                return true;
            }

            foreach (var area in pointerAreas)
            {
                if (area.Contains(screenPixels))
                {
                    return true;
                }
            }

            return false;
        }
    }

    void ClearPointerAreas()
    {
        lock (hitLock)
        {
            pointerAreas.Clear();
            pointerCaptured = false;
            pressedOnUi = false;
        }
    }

    // Another presenter may have taken the service over since; its test stays.
    void ReleasePointerService()
    {
        if (pointerService is { } service && ReferenceEquals(service.HitTest, hitTest))
        {
            service.HitTest = null;
        }

        pointerService = null;
    }
}
