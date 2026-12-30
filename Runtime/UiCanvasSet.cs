namespace Turian.Engine.UI;

/// <summary>One screen-space panel ready to draw.</summary>
readonly record struct UiLayer(Guid Id, Action<Gui> Build, UiRenderer? Renderer, UiDocumentComponent Panel);

/// <summary>The panel settings that decide a scale. Unlike the resolved scale they hold across a resize.</summary>
readonly record struct UiScaleKey(
    bool Scales, int Width, int Height, UiScreenMatchMode Match, float Weight)
{
    public static UiScaleKey Of(UiDocumentComponent panel)
    {
        var reference = panel.ReferenceResolution;
        if (panel.ScaleMode != UiScaleMode.ScaleWithScreenSize || reference.X <= 0 || reference.Y <= 0)
        {
            return default;
        }

        var match = panel.ScreenMatchMode;
        return new UiScaleKey(true, reference.X, reference.Y, match,
            match == UiScreenMatchMode.MatchWidthOrHeight ? panel.MatchWidthOrHeight : 0f);
    }
}

/// <summary>Consecutive screen-space panels that share a scale, with the context that draws them.</summary>
sealed class UiCanvasGroup(IInputSource? inputSource)
{
    public UiCanvas Canvas { get; } = new(null, inputSource);
    public List<UiLayer> Layers { get; } = [];
    public HashSet<Guid> Panels { get; } = [];
    public UiScaleKey Key { get; set; }
    public UiScale Scale { get; set; }

    /// <summary>The control focused after the last frame.</summary>
    public string? Focus { get; set; }
}

/// <summary>
/// The screen-space canvases, drawn in sort order into one surface. It keeps each canvas with its panels from frame to
/// frame, and decides which one takes the pointer and which one takes keys, gamepad and text.
/// </summary>
sealed class UiCanvasSet(Vulkan vulkan, IInputSource? inputSource) : IDisposable
{
    readonly List<UiCanvasGroup> groups = [];
    IUiRenderBackend? backend;
    UiCanvas? outlines;
    UiCanvasGroup? active;
    UiCanvasGroup? pressed;
    UiCanvasGroup? gained;
    bool wasDown;
    bool justPressed;

    public IReadOnlyList<UiCanvasGroup> Groups => groups;

    /// <summary>
    /// Splits the panels, in sort order, into canvases. A panel stays in the canvas it was in, so its focus, scroll and
    /// animation survive a resize or a change to another panel; canvases that were once apart stay apart.
    /// </summary>
    public IReadOnlyList<UiCanvasGroup> Arrange(IReadOnlyList<UiLayer> layers)
    {
        var runs = new List<(UiScaleKey Key, UiCanvasGroup? Prior, List<UiLayer> Layers)>();
        foreach (var layer in layers)
        {
            var key = UiScaleKey.Of(layer.Panel);
            var prior = groups.Find(group => group.Key == key && group.Panels.Contains(layer.Id));
            if (runs.Count > 0 && runs[^1] is var run && run.Key == key
                && (run.Prior is null || prior is null || run.Prior == prior))
            {
                run.Layers.Add(layer);
                runs[^1] = (key, run.Prior ?? prior, run.Layers);
            }
            else
            {
                runs.Add((key, prior, [layer]));
            }
        }

        var free = new List<UiCanvasGroup>(groups);
        var claimed = runs.Select(run => run.Prior is { } prior && free.Remove(prior) ? prior : null).ToArray();
        groups.Clear();
        for (var i = 0; i < runs.Count; i++)
        {
            var (key, _, members) = runs[i];
            var group = claimed[i];
            if (group is null)
            {
                group = free.Find(old => members.Exists(layer => old.Panels.Contains(layer.Id)))
                        ?? new UiCanvasGroup(inputSource);
                free.Remove(group);
            }

            group.Key = key;
            group.Layers.Clear();
            group.Layers.AddRange(members);
            group.Panels.Clear();
            group.Panels.UnionWith(members.Select(layer => layer.Id));
            groups.Add(group);
        }

        foreach (var group in free)
        {
            group.Canvas.Navigation.ReleaseTextFocus();
        }

        return groups;
    }

    /// <summary>
    /// Draws every canvas into the shared surface: <c>build</c> makes one canvas's panels, <c>drawn</c> follows each
    /// canvas, and <c>overlay</c>, when given, draws on top of them all in pixels.
    /// </summary>
    public Texture Render(int width, int height, float deltaTime, bool interactive,
        Action<Gui, UiCanvasGroup> build, Action<UiCanvasGroup> drawn, Action<Gui>? overlay)
    {
        backend ??= UiRenderBackendFactory.Create(vulkan, width, height, null);
        backend.Resize(width, height);
        foreach (var group in groups)
        {
            group.Canvas.Begin(width, height, deltaTime, group.Scale.CanvasScale, interactive);
        }

        Route();
        if (overlay is not null)
        {
            outlines ??= new UiCanvas(null, null);
            outlines.Begin(width, height, deltaTime, 1f, false);
        }

        backend.Render(target =>
        {
            foreach (var group in groups)
            {
                group.Canvas.Draw(target, gui => build(gui, group));
                drawn(group);
            }

            if (overlay is not null)
            {
                outlines!.Draw(target, overlay);
            }
        });

        gained = null;
        foreach (var group in groups)
        {
            group.Canvas.End();
            var focus = group.Canvas.Gui.Focus.CurrentFocusedId;
            if (focus is not null && group.Focus is null)
            {
                gained = group;
            }

            group.Focus = focus;
        }

        return backend.Texture!;
    }

    // Runs before any canvas rebuilds its tree, so it tests what the previous frame showed.
    void Route()
    {
        var down = inputSource is not null
                   && (inputSource.IsMouseButtonDown(SilkMouseButton.Left)
                       || inputSource.IsMouseButtonDown(SilkMouseButton.Right)
                       || inputSource.IsMouseButtonDown(SilkMouseButton.Middle));
        var press = down && !wasDown;
        var release = !down && wasDown;
        wasDown = down;
        if (groups.Count < 2)
        {
            if (groups.Count == 1)
            {
                groups[0].Canvas.Navigation.CanvasOccluded = false;
                groups[0].Canvas.Navigation.Muted = false;
            }

            active = null;
            pressed = null;
            justPressed = false;
            return;
        }

        var modal = Math.Max(0, groups.FindLastIndex(HasModal));
        var captured = groups.FindLast(group => group.Canvas.Gui.PointerCapture is not null);
        if (pressed is not null && (!groups.Contains(pressed) || !(down || release)))
        {
            pressed = null;
        }

        var holder = captured ?? pressed;
        var over = holder ?? groups.FindLast(IsUnderPointer);
        if (press)
        {
            pressed = over;
        }

        var overIndex = over is null ? 0 : groups.IndexOf(over);
        for (var i = 0; i < groups.Count; i++)
        {
            groups[i].Canvas.Navigation.CanvasOccluded =
                i < modal || (holder is not null ? groups[i] != holder : i < overIndex);
        }

        Focus(press ? over : null, modal);
    }

    // Keys go to the pressed canvas, else the one that just took the focus or holds it, else the topmost with controls.
    void Focus(UiCanvasGroup? press, int modal)
    {
        if (press is not null)
        {
            active = press;
        }
        else if (gained is not null && groups.Contains(gained))
        {
            active = gained;
        }
        else if (!justPressed && (active is null || !groups.Contains(active)
                     || active.Canvas.Gui.Focus.CurrentFocusedId is null))
        {
            active = groups.FindLast(static group => group.Canvas.Gui.Focus.CurrentFocusedId is not null)
                     ?? groups.FindLast(HasControls);
        }

        justPressed = press is not null;
        if (active is null || groups.IndexOf(active) < modal)
        {
            active = groups.FindLast(HasControls) is { } top && groups.IndexOf(top) >= modal ? top : groups[^1];
        }

        foreach (var group in groups)
        {
            group.Canvas.Navigation.Muted = group != active;
            if (group != active && group.Canvas.Gui.Focus.CurrentFocusedId is not null)
            {
                group.Canvas.Navigation.ReleaseTextFocus();
                group.Canvas.Gui.ClearFocus();
                group.Focus = null;
            }
        }
    }

    static bool IsUnderPointer(UiCanvasGroup group)
    {
        var pointer = group.Canvas.Navigation.PointerPosition;
        if (group.Layers.Exists(layer => layer.Renderer is { } renderer
                                         && renderer.PaintedNodes.Any(node => UiManager.Contains(node, pointer))))
        {
            return true;
        }

        // Code-built panels report no painted nodes, so their controls count; a document only adds its blockers.
        return group.Canvas.Gui.RootNode?.ChildNodes.Any(root => Hits(root, pointer, !group.Layers.Exists(
            layer => layer.Renderer is not null && root.Id.EndsWith($"{layer.Id:N}", StringComparison.Ordinal)))) == true;
    }

    static bool Hits(LayoutNode node, Vector2 pointer, bool codeBuilt) =>
        (((codeBuilt && node.IsPointerInteractive) || node.Style.BlocksInput) && UiManager.Contains(node, pointer))
        || node.ChildNodes.Any(child => Hits(child, pointer, codeBuilt));

    // A blocker as large as the screen is a modal's overlay.
    static bool HasModal(UiCanvasGroup group)
    {
        var screen = group.Canvas.Gui.ScreenRect;
        return group.Canvas.Gui.RootNode is { } root && Covers(root, screen);
    }

    static bool Covers(LayoutNode node, Rect screen) =>
        (node.Style.BlocksInput && node.Rect.W >= screen.W - 0.5f && node.Rect.H >= screen.H - 0.5f)
        || node.ChildNodes.Any(child => Covers(child, screen));

    static bool HasControls(UiCanvasGroup group) =>
        group.Canvas.Gui.RootNode is { } root && HasControls(root, group.Canvas.Gui.Focus);

    // A registered focusable control has a parent in the focus manager.
    static bool HasControls(LayoutNode node, FocusManager focus) =>
        focus.GetParentChain(node.Id).Count > 0 || node.ChildNodes.Any(child => HasControls(child, focus));

    public void ReleaseTextFocus()
    {
        foreach (var group in groups)
        {
            group.Canvas.Navigation.ReleaseTextFocus();
        }
    }

    public void Dispose()
    {
        ReleaseTextFocus();
        groups.Clear();
        backend?.Dispose();
        backend = null;
    }
}
