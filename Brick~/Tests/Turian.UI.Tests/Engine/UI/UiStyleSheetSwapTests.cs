namespace Turian.Tests;

/// <summary>
/// A panel whose component or controller lists other style sheets restyles its renderer in place: no new renderer, no
/// controller rebind, and control state, focus and scroll stay. Skipped when no usable Vulkan device.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiStyleSheetSwapTests : IClassFixture<VulkanFixture>, IDisposable
{
    const string Xmlns = "https://turian.mass4.org/ui";

    const string BaseSheet = """
        .list { width = 160; height = 90; }
        .box { width = 30; height = 20; background = #ff0000; }
        .filler { width = 30; height = 60; }
        Button { width = 60; height = 20; }
        TextField { width = 100; height = 20; }
        """;

    const string Alternative = ".box { width = 70; background = #00ff00; padding = 3; }";

    readonly VulkanFixture fixture;
    readonly string directory = Directory.CreateTempSubdirectory("turian-ui-swap-").FullName;
    readonly AssetDatabase database = new();
    UiRenderer? lastRenderer;

    /// <summary>Receives the shared headless Vulkan device fixture.</summary>
    public UiStyleSheetSwapTests(VulkanFixture fixture)
    {
        this.fixture = fixture;
        ClearCaches();
        UiViewportPreview.Clear();
        Directory.CreateDirectory(Path.Combine(directory, "Assets"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        UiViewportPreview.Clear();
        ClearCaches();
        Directory.Delete(directory, recursive: true);
    }

    /// <summary>A controller that swaps its sheet from a click and counts its bindings.</summary>
    public sealed class SwapController : UiController
    {
        /// <summary>Times the controller was bound.</summary>
        public int Bound { get; private set; }

        /// <summary>Times the controller was detached.</summary>
        public int Unbound { get; private set; }

        /// <summary>The sheet <see cref="Theme"/> switches on and off.</summary>
        public Guid Sheet { get; set; }

        /// <summary>A sheet the next update switches to, or empty.</summary>
        public Guid Pending { get; set; }

        /// <inheritdoc />
        protected override void OnBind() => Bound++;

        /// <inheritdoc />
        protected override void OnUnbind() => Unbound++;

        /// <inheritdoc />
        public override void OnUpdate(float deltaTime)
        {
            if (Pending != Guid.Empty)
            {
                StyleSheets = [new(Pending)];
                Pending = Guid.Empty;
            }
        }

        /// <summary>The click handler.</summary>
        public void Theme()
        {
            if (StyleSheets.Count == 0)
            {
                StyleSheets.Add(new(Sheet));
            }
            else
            {
                StyleSheets.Clear();
            }
        }
    }

    static void ClearCaches()
    {
        UiDocumentAsset.ClearCache();
        UiStyleSheetAsset.ClearCache();
    }

    static string Document(string? controller) =>
        $"""
         <UI xmlns="{Xmlns}"{(controller is null ? "" : $" controller=\"{controller}\"")}>
           <ScrollView class="list">
             <Button name="theme" click="Theme" text="Theme" />
             <Toggle name="toggle" label="Toggle" />
             <TextField name="field" />
             <VisualElement name="box" class="box" />
             <VisualElement class="filler" />
             <VisualElement class="filler" />
           </ScrollView>
         </UI>
         """;

    Guid Register<T>(string name, string content) where T : Asset, new()
    {
        var id = Guid.NewGuid();
        var path = Path.Combine(directory, "Assets", name);
        File.WriteAllText(path, content);
        Assert.True(database.RegisterAsset(new T { Id = id, RelativePath = path }, path));
        return id;
    }

    Guid Sheet(string name, string content) => Register<UiStyleSheetAsset>(name, content);

    (UiDocumentComponent Panel, Guid Document) Panel(string? controller, params Guid[] sheets)
    {
        var id = Register<UiDocumentAsset>($"{Guid.NewGuid():N}.ui", Document(controller));
        var panel = new UiDocumentComponent
        {
            Document = new(id),
            StyleSheets = [.. sheets.Select(static sheet => new AssetReference<UiStyleSheetAsset>(sheet))],
            Assets = database,
        };
        return (panel, id);
    }

    static object Resolve(UiManager manager, UiDocumentComponent panel) =>
        typeof(UiManager).GetMethod("ResolveDocumentBuilder", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(manager, [panel])!;

    static T Member<T>(object cached, string name) => (T)cached.GetType().GetProperty(name)!.GetValue(cached)!;

    // The manager's own per-frame path: resolve, tick the controller, then hand out the renderer's build.
    UiFrameHarness Harness(UiManager manager, UiDocumentComponent panel, Dictionary<string, Rect> rects) =>
        new("<UI><VisualElement /></UI>", width: 200, height: 120)
        {
            Build = () =>
            {
                var method = typeof(UiManager).GetMethod("ResolveBuild", BindingFlags.Instance | BindingFlags.NonPublic)!;
                object?[] arguments = [panel, 0.016f, null, false];
                var build = (Action<Gui>)method.Invoke(manager, arguments)!;
                lastRenderer = (UiRenderer)arguments[2]!;
                lastRenderer.ElementBoundsSink = (element, rect, _) =>
                {
                    if (element.Name is { Length: > 0 } name)
                    {
                        rects[name] = rect;
                    }
                };
                return build;
            },
        };

    static IInputHandler At(Rect rect, bool pressed = false) =>
        UiFrameHarness.Pointer(rect.X + 5, rect.Y + (rect.H / 2), pressed);

    /// <summary>
    /// A click handler that sets and clears its sheet restyles the next frame and restores the original pixels, with
    /// the renderer, controller binding and control state untouched.
    /// </summary>
    [Fact]
    public void ControllerSheetsRestyleInPlaceAndRemovalRestoresTheLook()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var theme = Sheet("theme.pss", Alternative);
        var (panel, _) = Panel(typeof(SwapController).FullName, Sheet("base.pss", BaseSheet));
        using var manager = new UiManager(fixture.Vulkan);
        var rects = new Dictionary<string, Rect>();
        var harness = Harness(manager, panel, rects);
        harness.Frame();
        var controller = (SwapController)Member<UiController>(Resolve(manager, panel), "Controller");
        controller.Sheet = theme;
        harness.Frames(At(rects["toggle"], pressed: true), UiFrameHarness.Pointer(-1, -1));
        var original = harness.Frame();
        var renderer = lastRenderer;
        var state = renderer!.CaptureState();
        Assert.Contains(true, state.Values);
        Assert.Equal(30f, rects["box"].W, 0.5f);

        controller.Theme();
        harness.Frame();

        Assert.Equal(70f, rects["box"].W, 0.5f);
        var box = rects["box"];
        var styled = harness.Frame();
        Assert.True(harness.IsColor(styled, (int)box.X + 50, (int)box.Y + 10, 0, 255, 0));
        Assert.Same(renderer, lastRenderer);
        Assert.Same(controller, Member<UiController>(Resolve(manager, panel), "Controller"));
        Assert.Equal((1, 0), (controller.Bound, controller.Unbound));
        Assert.Equal(state, renderer.CaptureState());

        controller.Theme();

        Assert.Equal(original, harness.Frame());
        Assert.Equal(30f, rects["box"].W, 0.5f);
        Assert.Single(renderer.StyleSheets);
    }

    /// <summary>Focus and the scroll position stay while a button click swaps the sheets.</summary>
    [Fact]
    public void SwappingSheetsKeepsFocusAndScroll()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (panel, _) = Panel(typeof(SwapController).FullName, Sheet("base.pss", BaseSheet));
        using var manager = new UiManager(fixture.Vulkan);
        var rects = new Dictionary<string, Rect>();
        var harness = Harness(manager, panel, rects);
        harness.Frame();
        var controller = (SwapController)Member<UiController>(Resolve(manager, panel), "Controller");
        controller.Sheet = Sheet("theme.pss", Alternative);
        var top = rects["box"].Y;
        harness.Frames(UiFrameHarness.Wheel(10, 40, -1), UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));
        Assert.True(rects["box"].Y < top);
        harness.Frames(At(rects["field"], pressed: true), UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));
        var focused = harness.FocusedId;
        var scrolled = rects["box"].Y;
        Assert.NotNull(focused);

        controller.Theme();
        harness.Frames(UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));

        Assert.Equal(70f, rects["box"].W, 0.5f);
        Assert.Equal(focused, harness.FocusedId);
        Assert.Equal(scrolled, rects["box"].Y, 0.5f);
    }

    /// <summary>A change made by the controller's update styles that same frame.</summary>
    [Fact]
    public void SheetsSetDuringUpdateApplyToTheSameFrame()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (panel, _) = Panel(typeof(SwapController).FullName, Sheet("base.pss", BaseSheet));
        using var manager = new UiManager(fixture.Vulkan);
        var rects = new Dictionary<string, Rect>();
        var harness = Harness(manager, panel, rects);
        harness.Frame();
        var controller = (SwapController)Member<UiController>(Resolve(manager, panel), "Controller");

        controller.Pending = Sheet("theme.pss", Alternative);
        harness.Frame();

        Assert.Equal(70f, rects["box"].W, 0.5f);

        controller.StyleSheets = null!;
        harness.Frame();

        Assert.Empty(controller.StyleSheets);
        Assert.Equal(30f, rects["box"].W, 0.5f);
    }

    /// <summary>
    /// The controller's sheets win over the component's, which win over the document's; empty references are skipped
    /// and a rebuild after a reimport keeps all of them.
    /// </summary>
    [Fact]
    public void ControllerSheetsWinAndSurviveARebuild()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var component = Sheet("base.pss", BaseSheet);
        var (panel, _) = Panel(typeof(SwapController).FullName, component);
        using var manager = new UiManager(fixture.Vulkan);
        var rects = new Dictionary<string, Rect>();
        var harness = Harness(manager, panel, rects);
        harness.Frame();
        var controller = (SwapController)Member<UiController>(Resolve(manager, panel), "Controller");
        var renderer = lastRenderer!;

        controller.StyleSheets = [new(), new(Sheet("theme.pss", Alternative))];
        panel.StyleSheets = [new(component), new(Sheet("wide.pss", ".box { width = 40; height = 25; }"))];
        harness.Frame();

        Assert.Same(renderer, lastRenderer);
        Assert.Equal(3, renderer.StyleSheets.Count);
        Assert.Equal((70f, 25f), (MathF.Round(rects["box"].W), MathF.Round(rects["box"].H)));

        File.AppendAllText(Path.Combine(directory, "Assets", "theme.pss"), " .filler { width = 10; }");
        database.NotifyAssetReimported(controller.StyleSheets[1].AssetId);
        harness.Frame();

        Assert.NotSame(renderer, lastRenderer);
        Assert.Equal(3, lastRenderer!.StyleSheets.Count);
        Assert.Equal(70f, rects["box"].W, 0.5f);
    }

    /// <summary>The unsaved-source preview also restyles its renderer in place when the component's sheets change.</summary>
    [Fact]
    public void PreviewRenderersRestyleInPlace()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var component = Sheet("base.pss", BaseSheet);
        var (panel, document) = Panel(null, component);
        UiViewportPreview.Set(new UiViewportPreviewState(new Dictionary<Guid, UiPreviewDocument>
        {
            [document] = new(UiXmlParser.Parse(Document(null)), 1, null),
        }, null));
        using var manager = new UiManager(fixture.Vulkan);
        var rects = new Dictionary<string, Rect>();
        var harness = Harness(manager, panel, rects);
        harness.Frame();
        var renderer = lastRenderer;
        Assert.Equal(30f, rects["box"].W, 0.5f);

        panel.StyleSheets = [new(component), new(Sheet("theme.pss", Alternative))];
        harness.Frame();

        Assert.Same(renderer, lastRenderer);
        Assert.Equal(70f, rects["box"].W, 0.5f);

        panel.StyleSheets = [new(component)];
        harness.Frame();

        Assert.Equal(30f, rects["box"].W, 0.5f);
    }
}
