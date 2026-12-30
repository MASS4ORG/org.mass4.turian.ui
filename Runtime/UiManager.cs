namespace Turian.Engine.UI;

/// <summary>
/// Finds the <see cref="UiDocumentComponent"/>s in a scene and composites the screen-space ones
/// into a single texture. A host calls <see cref="RenderOverlay"/> once per rendered frame with
/// the root being drawn, and assigns the result to the renderer's overlay slot. It has the application's lifetime:
/// the rendering host owns it for as long as its device lives, across gameplay sessions and scene loads.
/// </summary>
/// <remarks>
/// World-space panels render to their own quads. The weak component registry avoids walking unrelated scene
/// nodes; active membership and hierarchy order are evaluated for the known panels each frame.
/// </remarks>
public sealed partial class UiManager : IUiPresenter
{
    readonly Vulkan vulkan;
    readonly IInputSource? inputSource;
    readonly IServiceProvider? services;

    /// <inheritdoc />
    public bool IsPlaying
    {
        get => isPlaying;
        set
        {
            isPlaying = value;
            if (value) { return; }
            canvases?.ReleaseTextFocus();
            foreach (var panel in worldPanels.Values) { panel.Runtime.Navigation.ReleaseTextFocus(); }
        }
    }
    bool isPlaying;
    readonly List<UiDocumentComponent> found = [];
    readonly Dictionary<Guid, CachedRenderer> renderers = [];
    readonly Dictionary<Guid, WorldPanel> worldPanels = [];
    UiCanvasSet? canvases;
    bool disposed;

    sealed record WorldPanel(UiRuntime Runtime, WorldPanelInputHandler Input, WeakReference<UiDocumentComponent> Panel);

    /// <summary>Creates the manager on the shared Vulkan context.</summary>
    /// <param name="vulkan">The context UI textures are created on.</param>
    /// <param name="inputSource">Input source, or <c>null</c> for neutral input.</param>
    /// <param name="services">The game's services, or <c>null</c> to show authored text and answer no pointer
    /// test.</param>
    public UiManager(Vulkan vulkan, IInputSource? inputSource = null, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(vulkan);
        this.vulkan = vulkan;
        this.inputSource = inputSource;
        this.services = services;
        hitTest = IsOverUi;
    }

    /// <summary>
    /// Renders every enabled screen-space <see cref="UiDocumentComponent"/> found under
    /// <paramref name="root"/>, in <see cref="UiDocumentComponent.SortOrder"/> order, into one
    /// shared surface.
    /// </summary>
    /// <param name="root">The scene root being rendered this frame.</param>
    /// <param name="framebufferWidth">Target width in physical pixels, greater than zero.</param>
    /// <param name="framebufferHeight">Target height in physical pixels, greater than zero.</param>
    /// <param name="deltaTime">Seconds since the previous frame.</param>
    /// <returns>The composited texture, or <c>null</c> when there is nothing to draw.</returns>
    public Texture? RenderOverlay(Node root, int framebufferWidth, int framebufferHeight, float deltaTime)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(root);
        return RenderOverlayCore(root, framebufferWidth, framebufferHeight, deltaTime);
    }

    /// <summary>
    /// As <see cref="RenderOverlay"/>, but swallows and logs any exception and returns <c>null</c>,
    /// so a fault in a document, stylesheet or controller cannot blank the whole viewport frame.
    /// Editor viewports and the play loop call this.
    /// </summary>
    /// <param name="root">The scene root being rendered this frame.</param>
    /// <param name="framebufferWidth">Target width in physical pixels, greater than zero.</param>
    /// <param name="framebufferHeight">Target height in physical pixels, greater than zero.</param>
    /// <param name="deltaTime">Seconds since the previous frame.</param>
    public Texture? TryRenderOverlay(Node root, int framebufferWidth, int framebufferHeight, float deltaTime)
    {
        try
        {
            return RenderOverlay(root, framebufferWidth, framebufferHeight, deltaTime);
        }
        catch (Exception ex)
        {
            Log.Logger.LogError(ex, "UI overlay render failed; skipping the overlay this frame");
            return null;
        }
    }

    Texture? RenderOverlayCore(Node root, int framebufferWidth, int framebufferHeight, float deltaTime)
    {
        found.Clear();
        Collect(root, found);
        BeginHitFrame();

        var panels = found
            .Where(c => IsDrawable(c) && c.Mode is UiRenderMode.ScreenSpaceOverlay or UiRenderMode.ScreenSpaceCamera)
            .OrderBy(c => c.SortOrder)
            .ToArray();

        // DiagnoseChange("panels", $"{found.Count} found, {panels.Length} eligible");
        var layers = new List<UiLayer>(panels.Length);
        foreach (var panel in panels)
        {
            if (ResolveBuild(panel, deltaTime, out var renderer, screenSpace: true) is { } build)
            {
                layers.Add(new UiLayer(panel.Id, build, renderer, panel));
            }
        }

        if (layers.Count == 0)
        {
            canvases?.ReleaseTextFocus();
            ClearHits();
            return null;
        }

        canvases ??= new UiCanvasSet(vulkan, inputSource);
        var groups = canvases.Arrange(layers);
        foreach (var group in groups)
        {
            var first = group.Layers[0].Panel;
            group.Scale = UiScale.Resolve(
                framebufferWidth, framebufferHeight,
                first.ScaleMode, first.ReferenceResolution.X, first.ReferenceResolution.Y,
                first.ScreenMatchMode, first.MatchWidthOrHeight);
            group.Canvas.Navigation.Load(ResolveNavigationActions(group.Layers[^1].Panel));
        }

        DiagnoseChange("size", $"fb {framebufferWidth}x{framebufferHeight}, canvas scales " +
                               string.Join(", ", groups.Select(group => $"{group.Scale.CanvasScale:0.###}")));
        PrepareOutlines();

        // Hit bounds stay in the canvas's units with one canvas; several share only the framebuffer's pixels.
        var single = groups.Count == 1;
        var hitScale = single ? groups[0].Scale : new UiScale(framebufferWidth, framebufferHeight, 1f);
        var recorded = 0;
        var texture = canvases.Render(framebufferWidth, framebufferHeight, deltaTime, IsPlaying,
            (gui, group) =>
            {
                DrawLayers(gui, group);
                if (single) { DrawOutlines(gui, hitScale, group.Layers.Count); }
            },
            group =>
            {
                if (!single) { ScaleHits(recorded, group.Scale.CanvasScale); }
                recorded = recording.Count;
            },
            !single && outlineCount > 0 ? gui => DrawOutlines(gui, hitScale, 0) : null);
        PublishHits(hitScale);
        PublishPointerAreas(groups);
        return texture;
    }

    void ScaleHits(int from, float scale)
    {
        for (var i = from; i < recording.Count; i++)
        {
            var r = recording[i].Visible;
            recording[i] = recording[i] with { Visible = new Rect(r.X * scale, r.Y * scale, r.W * scale, r.H * scale) };
        }
    }

    static void DrawLayers(Gui gui, UiCanvasGroup group)
    {
        var layers = group.Layers;
        var navigation = group.Canvas.Navigation;
        var size = new Vector2(group.Scale.PixelWidth, group.Scale.PixelHeight) / group.Scale.CanvasScale;
        var owner = layers.Count > 1 && gui.Pass == Pass.Pass2Render && !gui.IsPointerOverBlocker
            ? PointerOwner(layers, gui)
            : -1;
        var captured = gui.PointerCapture is not null;
        try
        {
            for (var i = 0; i < layers.Count; i++)
            {
                navigation.PointerOccluded = owner >= 0 && (i < owner || captured && i != owner);
                var area = LayerArea(layers[i].Panel, size);
                DrawLayer(gui, layers[i].Id, layers[i].Build, area.Size, i, area.Origin);
            }
        }
        finally
        {
            navigation.PointerOccluded = false;
        }
    }

    static int PointerOwner(List<UiLayer> layers, Gui gui)
    {
        if (gui.PointerCapture is { } captured)
        {
            for (var i = layers.Count - 1; i >= 0; i--)
            {
                if (layers[i].Renderer is { } renderer
                    && renderer.PaintedNodes.Any(node => ContainsId(node, captured)))
                {
                    return i;
                }
            }
        }

        var pointer = gui.Input.MousePosition;
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            if (layers[i].Renderer is { } renderer && renderer.PaintedNodes.Any(node => Contains(node, pointer)))
            {
                return i;
            }
        }

        return -1;
    }

    static bool ContainsId(LayoutNode node, string id) => node.Id == id
        || node.ChildNodes.Any(child => ContainsId(child, id));

    internal static bool Contains(LayoutNode node, Vector2 pointer)
    {
        if (node.Rect.W <= 0f || node.Rect.H <= 0f || !node.Rect.Contains(node.ScreenToLocal(pointer)))
        {
            return false;
        }

        for (var ancestor = node.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ancestor.Scope.HasLocal<LayoutNodeScopeIsClipped>()
                && ancestor.Scope.Get<LayoutNodeScopeIsClipped>().Value
                && !ancestor.Rect.Contains(ancestor.ScreenToLocal(pointer)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The layer rectangle for a panel: the whole <paramref name="size"/>, or the safe area scaled from the screen's
    /// pixels to that logical size when the panel fits to it and the service knows the screen.
    /// </summary>
    internal static (Vector2 Origin, Vector2 Size) LayerArea(UiDocumentComponent panel, Vector2 size)
    {
        if (!panel.FitToSafeArea || panel.SafeArea is not { ScreenSize: { X: > 0, Y: > 0 } screen } service)
        {
            return (Vector2.Zero, size);
        }

        var rect = service.PixelRect;
        var scale = new Vector2(size.X / screen.X, size.Y / screen.Y);
        return (new Vector2(rect.X, rect.Y) * scale, new Vector2(rect.Width, rect.Height) * scale);
    }

    /// <summary>
    /// Draws one screen-space panel as a full-viewport layer over the ones before it. The layer is out of the flow
    /// (so layers overlap instead of stacking), keyed by the panel id (so identical root names cannot collide),
    /// raised by its position in sort order, and transparent to the pointer itself: only the interactive elements
    /// inside it take input, so clicks pass through unpainted areas to the layers below.
    /// </summary>
    internal static void DrawLayer(Gui gui, Guid panelId, Action<Gui> build, Vector2 size, int order,
        Vector2 origin = default)
    {
        using (gui.Node(size.X, size.Y, $"ui/layer/{panelId:N}").Absolute(origin.X, origin.Y)
                   .HitTestVisible(false).Enter())
        {
            gui.SetZIndex(order);
            build(gui);
        }
    }

    /// <summary>
    /// Renders every enabled <see cref="UiRenderMode.WorldSpace"/> panel under <paramref name="root"/>
    /// to its own texture and returns each as a <see cref="WorldUiQuad"/>: a unit quad (1&#160;m wide,
    /// <c>PanelSize.Y / PanelSize.X</c> m tall) at the node's world transform. A host feeds the result
    /// to <c>SceneViewerService.WorldUiSource</c>.
    /// </summary>
    /// <param name="root">The scene root being rendered this frame.</param>
    /// <param name="frame">The render target (camera, size) the world panels are rasterised against.</param>
    public IReadOnlyList<WorldUiQuad> RenderWorldPanels(Node root, WorldUiFrame frame)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(root);

        found.Clear();
        Collect(root, found);

        var quads = new List<WorldUiQuad>();
        foreach (var panel in worldPanels.Values)
        {
            if (!panel.Panel.TryGetTarget(out var document) || document.Mode != UiRenderMode.WorldSpace
                || !IsDrawable(document))
            {
                panel.Runtime.Navigation.ReleaseTextFocus();
            }
        }
        var hasViewProjection = false;
        var viewProjection = default(Matrix4x4);
        var pointer = inputSource?.MousePosition ?? Vector2.Zero;
        var viewport = new Vector2(frame.Width, frame.Height);
        foreach (var panel in found.Where(panel => panel.Mode == UiRenderMode.WorldSpace && IsDrawable(panel)))
        {
            if (!IsSceneCameraAttached(frame.Camera))
            {
                DiagnoseChange("world-camera", "detached; skipping world panels");
                break;
            }

            if (!hasViewProjection)
            {
                viewProjection = frame.Camera.GetViewMatrix() * frame.Camera.GetProjectionMatrix();
                hasViewProjection = true;
            }

            var pw = Math.Max(1, panel.PanelSize.X);
            var ph = Math.Max(1, panel.PanelSize.Y);
            var wp = GetOrCreateWorldPanel(panel, pw, ph);
            wp.Runtime.Interactive = IsPlaying;

            var aspect = (float)ph / pw;
            var model = Matrix4x4.CreateScale(1f, aspect, 1f) * panel.Node!.GlobalTransform.Matrix4X4();

            // Pointer raycast — only when a UiRaycasterComponent opts the panel in.
            wp.Input.SetPointer(inputSource is not null
                                && panel.Node.GetComponent<UiRaycasterComponent>() is { } raycaster
                                && WorldPanelPointer.TryHit(model, viewProjection, pointer, viewport,
                                    new Vector2(pw, ph), out var hitPixels)
                                && WithinRange(raycaster, frame.Camera, panel.Node)
                ? hitPixels
                : null);

            if (ResolveBuild(panel, frame.DeltaTime, out _) is not { } build)
            {
                continue;
            }

            wp.Runtime.Navigation.Load(ResolveNavigationActions(panel));
            var texture = wp.Runtime.Render(build, pw, ph, frame.DeltaTime);
            quads.Add(new WorldUiQuad(texture, model));
        }

        return quads;
    }

    bool IsDrawable(UiDocumentComponent panel) =>
        (!panel.PlayModeOnly || IsPlaying) && HasContent(panel) && IsActive(panel);

    static bool HasContent(UiDocumentComponent panel) =>
        panel.OnBuild is not null || panel.Document is { IsEmpty: false };

    static bool IsActive(UiDocumentComponent panel) =>
        panel is { IsActive: true, IsAttached: true, Node.IsActive: true };

    /// <summary>
    /// The panel's code-built UI, or its document's renderer after ticking the document's controller.
    /// </summary>
    Action<Gui>? ResolveBuild(UiDocumentComponent panel, float deltaTime, out UiRenderer? renderer,
        bool screenSpace = false)
    {
        renderer = null;
        if (panel.OnBuild is { } onBuild)
        {
            return onBuild;
        }

        if (ResolveDocumentBuilder(panel) is not { } resolved)
        {
            return null;
        }

        renderer = resolved.Renderer;
        renderer.TrackPointerBounds = screenSpace;
        resolved.Controller?.OnUpdate(deltaTime);
        SyncStyleSheets(resolved, panel.Assets!);
        resolved.Renderer.PaintedBoundsSink = screenSpace && !IsPlaying ? resolved.Sink : null;
        resolved.Renderer.PrepareText();
        return resolved.Renderer.Render;
    }

    WorldPanel GetOrCreateWorldPanel(UiDocumentComponent panel, int width, int height)
    {
        if (worldPanels.TryGetValue(panel.Id, out var existing))
        {
            if (!existing.Panel.TryGetTarget(out var previous) || !ReferenceEquals(previous, panel))
            {
                existing.Runtime.Navigation.ReleaseTextFocus();
                existing.Panel.SetTarget(panel);
            }

            return existing;
        }

        // Ownership passes to worldPanels, which Dispose releases.
        var handler = new WorldPanelInputHandler(inputSource);
#pragma warning disable CA2000
        var runtime = new UiRuntime(vulkan, width, height, input: handler);
#pragma warning restore CA2000
        try
        {
            return worldPanels[panel.Id] = new WorldPanel(runtime, handler, new WeakReference<UiDocumentComponent>(panel));
        }
        catch
        {
            runtime.Dispose();
            throw;
        }
    }

    static bool IsSceneCameraAttached(ICamera camera) =>
        camera is not CameraComponent component || component.IsAttached;

    static bool WithinRange(UiRaycasterComponent raycaster, ICamera camera, Node panelNode)
    {
        if (raycaster.MaxDistance <= 0f)
        {
            return true;
        }

        var d = (panelNode.GlobalTransform.Position - camera.Position).Length();
        return d <= raycaster.MaxDistance;
    }

    static InputActionsAsset? ResolveNavigationActions(UiDocumentComponent panel) =>
        panel.AssetLoader is { } loader
            ? panel.NavigationActions.LoadContentAsync(loader).GetAwaiter().GetResult() : null;

    // Logs whenever the value for a key changes — used for per-frame quantities (viewport size,
    // scale) so the log shows the timeline of a resize/zoom without spamming every frame.
    readonly Dictionary<string, string> lastByKey = [];

    void DiagnoseChange(string key, string message)
    {
        if (lastByKey.TryGetValue(key, out var prev) && prev == message)
        {
            return;
        }

        lastByKey[key] = message;
        if (Environment.GetEnvironmentVariable("TURIAN_UI_DIAG") == "0")
        {
            return;
        }

        Log.Logger.LogInformation("UiManager[{Key}]: {Message}", key, message);
    }

    /// <summary>
    /// Resolves a panel's <c>.ui</c> document, stylesheets and code-behind controller into a cached
    /// <see cref="UiRenderer"/>, rebuilt only when the document, its controller type or a reloaded asset changes.
    /// </summary>
    CachedRenderer? ResolveDocumentBuilder(UiDocumentComponent panel)
    {
        if (panel.Assets is not { } db)
        {
            Log.Logger.LogDebug("No UI AssetDatabase: document panels cannot resolve");
            return null;
        }

        if (PreviewFor(panel) is { } state)
        {
            return ResolvePreviewBuilder(panel, db, state);
        }

        previewRenderers.Remove(panel.Id);
        if (LoadDocument(panel, db) is not { } loaded) { return null; }
        var (docAsset, document) = loaded;

        var key = BuildKeyFor(document);
        return renderers.TryGetValue(panel.Id, out var cached) && IsCurrent(cached, panel, key)
            ? cached
            : renderers[panel.Id] = CreateDocumentRenderer(panel, db, document, docAsset, key, cached);
    }

    // A reimport of any document, referenced ones included, changes the key through the hot reload revision.
    // Whether a cached renderer still draws this panel's document as it is.
    static bool IsCurrent(CachedRenderer cached, UiDocumentComponent panel, string key) =>
        ReferenceEquals(cached.Panel, panel) && cached.DocumentId == panel.Document.AssetId && cached.BuildKey == key;

    (UiDocumentAsset Asset, UiDocument Document)? LoadDocument(UiDocumentComponent panel, AssetDatabase db)
    {
        var docAsset = panel.Document.Resolve(db);
        if (docAsset is null)
        {
            Log.Logger.LogDebug("document asset {assetId} did not resolve (not imported, or wrong asset type)", panel.Document.AssetId);
            return null;
        }

        var document = docAsset.GetContent(db);
        if (document is null)
        {
            Log.Logger.LogDebug("document asset {AssetId} ({RelativePath}) has no readable content",
                panel.Document.AssetId, docAsset.RelativePath);
            return null;
        }

        return (docAsset, document);
    }

    CachedRenderer CreateDocumentRenderer(UiDocumentComponent panel, AssetDatabase db,
        UiDocument document, UiDocumentAsset docAsset, string key, CachedRenderer? previous)
    {
        var renderer = NewRenderer(db, document, docAsset.Id);
        CarryState(previous, panel, renderer);

        // A variant takes its controller from its base.
        var composed = renderer.Composition.Document;
        var controller = ReuseController(previous, panel, composed) ?? CreateController(composed.ControllerType);
        if (controller is not null)
        {
            renderer.Bind(controller: controller);
        }

        renderer.BindDataAssets(panel.DataAssets);
        renderer.BindButtons(panel.Node?.Components.OfType<ButtonComponent>() ?? []);
        var built = new CachedRenderer(panel, panel.Document.AssetId, key, renderer,
            DocumentSheetsOf(db, renderer.Composition, docAsset.Id), controller, null, SinkFor(panel));
        SyncStyleSheets(built, db);
        return built;
    }

    // The localizer is looked up per call: a package registers it, and the services may not be ready at construction.
    string Localize(string? key, string? source) =>
        services?.GetService(typeof(ITextLocalizer)) is ITextLocalizer localizer
            ? localizer.Localize(key, source)
            : ResolveText(key, source);

    /// <summary>Authored text; a key stands in only when the element has no text of its own.</summary>
    internal static string ResolveText(string? key, string? source) =>
        source ?? (key is { Length: > 0 } ? key : string.Empty);

    /// <summary>
    /// The controller a rebuilt panel keeps, so its state survives a reload; it is unbound from the old renderer
    /// and bound to the new one. <c>null</c> when the panel, its document or the controller type changed.
    /// </summary>
    static UiController? ReuseController(CachedRenderer? previous, UiDocumentComponent panel, UiDocument document)
    {
        if (previous is not { Controller: { } controller }
            || !ReferenceEquals(previous.Panel, panel)
            || previous.DocumentId != panel.Document.AssetId
            || string.IsNullOrWhiteSpace(document.ControllerType)
            || controller.GetType() != ResolveType(document.ControllerType))
        {
            return null;
        }

        controller.Detach();
        return controller;
    }

    /// <summary>
    /// Hands the control state of the renderer a reload replaces (toggles, tab pages, field text) to its successor,
    /// when it drew the same document for the same panel.
    /// </summary>
    static void CarryState(CachedRenderer? previous, UiDocumentComponent panel, UiRenderer renderer)
    {
        if (previous is not null && ReferenceEquals(previous.Panel, panel)
            && previous.DocumentId == panel.Document.AssetId)
        {
            renderer.RestoreState(previous.Renderer.CaptureState());
        }
    }

    /// <summary>Instantiates the named <see cref="UiController"/> from any loaded assembly, or <c>null</c>.</summary>
    internal static UiController? CreateController(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }

        // The user and brick assemblies are loaded by name at startup from the type manifest.
        var type = ResolveType(typeName);
        if (type is null || !typeof(UiController).IsAssignableFrom(type))
        {
            Log.Logger.LogWarning("UI controller type '{Type}' was not found or is not a UiController", typeName);
            return null;
        }

        try
        {
            return (UiController?)Activator.CreateInstance(type);
        }
        catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException)
        {
            Log.Logger.LogError(ex, "Failed to construct UI controller '{Type}'", typeName);
            return null;
        }
    }

    static Type? ResolveType(string typeName) =>
        Type.GetType(typeName)
        ?? AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType(typeName))
            .FirstOrDefault(t => t is not null);

    static void Collect(Node node, List<UiDocumentComponent> into) => UiDocumentComponent.Collect(node, into);

    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        ReleasePointerService();
        canvases?.Dispose();
        foreach (var wp in worldPanels.Values)
        {
            wp.Runtime.Dispose();
        }

        worldPanels.Clear();
        renderers.Clear();
        previewRenderers.Clear();
        ClearHits();
        found.Clear();
    }

    sealed record CachedRenderer(
        UiDocumentComponent Panel, Guid DocumentId, string BuildKey, UiRenderer Renderer,
        IReadOnlyList<StyleSheet> DocumentSheets, UiController? Controller = null,
        PreviewKey? Preview = null, Action<UiElement, Rect, Rect?>? Sink = null)
    {
        /// <summary>The listed sheets the renderer holds; null until they are first added.</summary>
        public string? SheetKey { get; set; }
    }
}
