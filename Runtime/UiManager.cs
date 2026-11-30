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

    /// <inheritdoc />
    public bool IsPlaying { get; set; }
    readonly List<UiDocumentComponent> found = [];
    readonly Dictionary<Guid, CachedRenderer> renderers = [];
    readonly Dictionary<Guid, WorldPanel> worldPanels = [];
    UiRuntime? overlayRuntime;
    bool disposed;

    sealed record WorldPanel(UiRuntime Runtime, WorldPanelInputHandler Input);

    /// <summary>Creates the manager on the shared Vulkan context.</summary>
    /// <param name="vulkan">The context UI textures are created on.</param>
    /// <param name="inputSource">Input source, or <c>null</c> for neutral input.</param>
    public UiManager(Vulkan vulkan, IInputSource? inputSource = null)
    {
        ArgumentNullException.ThrowIfNull(vulkan);
        this.vulkan = vulkan;
        this.inputSource = inputSource;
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

        Log.Logger.LogDebug("UI panels: {p} found, {lenght} eligible", found.Count, panels.Length);
        if (panels.Length == 0)
        {
            ClearHits();
            return null;
        }

        var builders = panels
            .Select(panel =>
            {
                var build = ResolveBuild(panel, deltaTime, out var renderer, screenSpace: true);
                return (panel.Id, Build: build, Renderer: renderer);
            })
            .Where(layer => layer.Build is not null)
            .Select(layer => (layer.Id, Build: layer.Build!, layer.Renderer))
            .ToList();

        if (builders.Count == 0)
        {
            ClearHits();
            return null;
        }

        var first = panels[0];
        var scale = UiScale.Resolve(
            framebufferWidth, framebufferHeight,
            first.ScaleMode, first.ReferenceResolution.X, first.ReferenceResolution.Y);

        DiagnoseChange("size", $"fb {framebufferWidth}x{framebufferHeight}, mode {first.ScaleMode}, " +
                               $"ref {first.ReferenceResolution.X}x{first.ReferenceResolution.Y} -> " +
                               $"raster {scale.PixelWidth}x{scale.PixelHeight} canvasScale {scale.CanvasScale:0.###}");

        overlayRuntime ??= new UiRuntime(vulkan, scale.PixelWidth, scale.PixelHeight, inputSource: inputSource);
        overlayRuntime.Navigation.Load(ResolveNavigationActions(panels[^1]));
        PrepareOutlines();

        var texture = overlayRuntime.Render(
            gui =>
            {
                var size = new Vector2(scale.PixelWidth, scale.PixelHeight) / scale.CanvasScale;
                var owner = builders.Count > 1 && gui.Pass == Pass.Pass2Render && !gui.IsPointerOverBlocker
                    ? PointerOwner(builders, gui)
                    : -1;
                var captured = gui.PointerCapture is not null;
                try
                {
                    for (var i = 0; i < builders.Count; i++)
                    {
                        overlayRuntime.Navigation.PointerOccluded = owner >= 0 && (i < owner || captured && i != owner);
                        DrawLayer(gui, builders[i].Id, builders[i].Build, size, i);
                    }
                }
                finally
                {
                    overlayRuntime.Navigation.PointerOccluded = false;
                }

                DrawOutlines(gui, scale, builders.Count);
            },
            scale.PixelWidth, scale.PixelHeight, deltaTime, scale.CanvasScale);
        PublishHits(scale);

        Log.Logger.LogDebug("UI rendered -> texture {Width}x{Height}", texture.Width, texture.Height);
        return texture;
    }

    static int PointerOwner(List<(Guid Id, Action<Gui> Build, UiRenderer? Renderer)> layers, Gui gui)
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

    static bool Contains(LayoutNode node, Vector2 pointer)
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
    /// Draws one screen-space panel as a full-viewport layer over the ones before it. The layer is out of the flow
    /// (so layers overlap instead of stacking), keyed by the panel id (so identical root names cannot collide),
    /// raised by its position in sort order, and transparent to the pointer itself: only the interactive elements
    /// inside it take input, so clicks pass through unpainted areas to the layers below.
    /// </summary>
    static void DrawLayer(Gui gui, Guid panelId, Action<Gui> build, Vector2 size, int order)
    {
        using (gui.Node(size.X, size.Y, $"ui/layer/{panelId:N}").Absolute(0, 0).HitTestVisible(false).Enter())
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

        var viewProjection = frame.Camera.GetViewMatrix() * frame.Camera.GetProjectionMatrix();
        var pointer = inputSource?.MousePosition ?? Vector2.Zero;
        var viewport = new Vector2(frame.Width, frame.Height);

        var quads = new List<WorldUiQuad>();
        foreach (var panel in found.Where(panel => panel.Mode == UiRenderMode.WorldSpace && IsDrawable(panel)))
        {
            var pw = Math.Max(1, panel.PanelSize.X);
            var ph = Math.Max(1, panel.PanelSize.Y);
            var wp = GetOrCreateWorldPanel(panel.Id, pw, ph);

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

        DiagnoseChange("world", $"{quads.Count} world panel(s)");
        return quads;
    }

    bool IsDrawable(UiDocumentComponent panel) =>
        (!panel.PlayModeOnly || IsPlaying) && HasContent(panel) && IsActive(panel);

    static bool HasContent(UiDocumentComponent panel) =>
        panel.OnBuild is not null || panel.Document is { IsEmpty: false };

    static bool IsActive(UiDocumentComponent panel) =>
        panel is { IsActive: true, IsAttached: true, Node.IsActive: true };

    /// <summary>The panel's code-built UI, or its document's renderer after ticking the document's controller.</summary>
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
        resolved.Renderer.PaintedBoundsSink = screenSpace && !IsPlaying ? resolved.Sink : null;
        resolved.Renderer.PrepareText();
        return resolved.Renderer.Render;
    }

    WorldPanel GetOrCreateWorldPanel(Guid panelId, int width, int height)
    {
        if (worldPanels.TryGetValue(panelId, out var existing))
        {
            return existing;
        }

        // Ownership passes to worldPanels, which Dispose releases.
        var handler = new WorldPanelInputHandler(inputSource);
#pragma warning disable CA2000
        var runtime = new UiRuntime(vulkan, width, height, input: handler);
#pragma warning restore CA2000
        try
        {
            return worldPanels[panelId] = new WorldPanel(runtime, handler);
        }
        catch
        {
            runtime.Dispose();
            throw;
        }
    }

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
    /// Resolves a panel's <c>.ui</c> document, stylesheets and code-behind controller into a
    /// cached <see cref="UiRenderer"/>, rebuilt only when the referenced assets change.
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

        var key = SheetKeyFor(panel, document);
        if (renderers.TryGetValue(panel.Id, out var cached)
            && ReferenceEquals(cached.Panel, panel)
            && cached.DocumentId == panel.Document.AssetId
            && cached.SheetKey == key)
        {
            return cached;
        }

        return renderers[panel.Id] = CreateDocumentRenderer(panel, db, document, docAsset, key, cached);
    }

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
        var renderer = NewRenderer(db, document);
        AddStyleSheets(renderer, db, panel, document, docAsset.RelativePath);
        CarryState(previous, panel, renderer);

        var controller = ReuseController(previous, panel, document) ?? CreateController(document.ControllerType);
        if (controller is not null)
        {
            renderer.Bind(controller: controller);
        }

        renderer.BindDataAssets(panel.DataAssets);
        renderer.BindButtons(panel.Node?.Components.OfType<ButtonComponent>() ?? []);
        return new CachedRenderer(panel, panel.Document.AssetId, key, renderer, controller, null, SinkFor(panel));
    }

    /// <summary>Authored text; a key stands in only when the element has no text of its own.</summary>
    internal static string ResolveText(string? key, string? source) =>
        source ?? (key is { Length: > 0 } ? key : string.Empty);

    // Changes whenever the panel's or the document's stylesheets, or its controller, change, or an asset was reloaded.
    static string SheetKeyFor(UiDocumentComponent panel, UiDocument document) =>
        string.Join(',', panel.StyleSheets.Where(static r => !r.IsEmpty).Select(static r => r.AssetId)) + '|'
        + string.Join(',', document.StyleSheets) + '|' + (document.ControllerType ?? string.Empty)
        + '|' + UiHotReload.Revision;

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

    static void AddStyleSheets(
        UiRenderer renderer, AssetDatabase db, UiDocumentComponent panel, UiDocument document, string documentPath)
    {
        // <Style src="…"> entries, resolved relative to the document's own project path.
        var baseDir = Path.GetDirectoryName(documentPath)?.Replace('\\', '/') ?? string.Empty;
        foreach (var sheet in document.StyleSheets.Select(src => ResolveSheetByPath(db, baseDir, src))
                     .OfType<StyleSheet>())
        {
            renderer.StyleSheets.Add(sheet);
        }

        // Explicit component stylesheets take priority (added last).
        foreach (var sheet in panel.StyleSheets.Select(reference => reference.Resolve(db)?.GetContent(db))
                     .OfType<StyleSheet>())
        {
            renderer.StyleSheets.Add(sheet);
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

    static StyleSheet? ResolveSheetByPath(AssetDatabase db, string baseDir, string src)
    {
        if (string.IsNullOrWhiteSpace(src) || src.StartsWith('{'))
        {
            return null;
        }

        // <Style src> is accepted both relative to the .ui file and relative to the project root.
        var candidates = new[]
        {
            (baseDir.Length == 0 ? src : $"{baseDir}/{src}").Replace('\\', '/'),
            src.Replace('\\', '/'),
        };

        var snapshot = db.GetAssetsSnapshot();
        foreach (var relative in candidates)
        {
            var record = snapshot.FirstOrDefault(r =>
                string.Equals(r.SourceRelativePath.Replace('\\', '/'), relative, StringComparison.OrdinalIgnoreCase));
            if (record is null)
            {
                continue;
            }

            var asset = new UiStyleSheetAsset { Id = record.AssetId, RelativePath = record.SourceRelativePath };
            return asset.GetContent(db);
        }

        return null;
    }

    static void Collect(Node node, List<UiDocumentComponent> into) => UiDocumentComponent.Collect(node, into);

    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        overlayRuntime?.Dispose();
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
        UiDocumentComponent Panel, Guid DocumentId, string SheetKey, UiRenderer Renderer, UiController? Controller,
        PreviewKey? Preview = null, Action<UiElement, Rect, Rect?>? Sink = null);
}
