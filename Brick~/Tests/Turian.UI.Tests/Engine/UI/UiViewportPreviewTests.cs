namespace Turian.Tests;

/// <summary>
/// What the edited document's published state does to a managers' panels: unsaved source in place of the saved asset,
/// without gameplay side effects, and where elements are drawn. Skipped when no usable Vulkan device.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiViewportPreviewTests : IClassFixture<VulkanFixture>, IDisposable
{
    const string Xmlns = "https://turian.mass4.org/ui";

    readonly VulkanFixture fixture;
    readonly string directory = Directory.CreateTempSubdirectory("turian-ui-preview-").FullName;
    readonly AssetDatabase database = new();

    /// <summary>Receives the shared headless Vulkan device fixture.</summary>
    public UiViewportPreviewTests(VulkanFixture fixture)
    {
        this.fixture = fixture;
        UiViewportPreview.Clear();
        UiDocumentAsset.ClearCache();
        CountingController.Reset();
        Directory.CreateDirectory(Path.Combine(directory, "Assets"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        UiViewportPreview.Clear();
        UiDocumentAsset.ClearCache();
        Directory.Delete(directory, recursive: true);
    }

    /// <summary>A controller that counts how many were made and ticked, standing for gameplay side effects.</summary>
    public sealed class CountingController : UiController
    {
        static int created;
        static int frames;

        /// <summary>Creates the controller and counts it.</summary>
        public CountingController() => Interlocked.Increment(ref created);

        /// <summary>Controllers constructed since <see cref="Reset"/>.</summary>
        public static int Created => Volatile.Read(ref created);

        /// <summary>Frames ticked since <see cref="Reset"/>.</summary>
        public static int Frames => Volatile.Read(ref frames);

        /// <summary>Forgets the counts.</summary>
        public static void Reset()
        {
            Volatile.Write(ref created, 0);
            Volatile.Write(ref frames, 0);
        }

        /// <inheritdoc />
        public override void OnUpdate(float deltaTime) => Interlocked.Increment(ref frames);

        /// <summary>A click handler the controller offers.</summary>
        public void OnGo()
        {
        }
    }

    static string ButtonDocument(string text) =>
        $"""<UI xmlns="{Xmlns}" controller="{typeof(CountingController).FullName}"><Button name="go" click="OnGo">{text}</Button></UI>""";

    static string Blocks(string extra = "") =>
        $"""
        <UI xmlns="{Xmlns}">
          {extra}
          <VisualElement name="root">
            <VisualElement name="a" style="width: 50; height: 50; background-color: #ff0000" />
            <VisualElement name="b" style="width: 50; height: 50; background-color: #ff0000" />
          </VisualElement>
        </UI>
        """;

    Guid Register(string name, string content)
    {
        var id = Guid.NewGuid();
        var path = Path.Combine(directory, "Assets", name);
        File.WriteAllText(path, content);
        Assert.True(database.RegisterAsset(new UiDocumentAsset { Id = id, RelativePath = path }, path));
        return id;
    }

    UiDocumentComponent Panel(Guid documentId) => new()
    {
        Document = new AssetReference<UiDocumentAsset>(documentId),
        Assets = database,
    };

    static (Node Root, UiDocumentComponent Panel) Scene(UiDocumentComponent panel, params Component[] more)
    {
        var root = new Node { Name = "Root" };
        var child = new Node { Name = "Panel" };
        child.AddComponent(panel);
        foreach (var component in more)
        {
            child.AddComponent(component);
        }

        child.Parent = root;
        root.Children.Add(child);
        root.Awake(null);
        return (root, panel);
    }

    static object? Resolve(UiManager manager, UiDocumentComponent panel) =>
        typeof(UiManager).GetMethod("ResolveDocumentBuilder", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(manager, [panel]);

    static T Member<T>(object? cached, string name) =>
        (T)cached!.GetType().GetProperty(name)!.GetValue(cached)!;

    static UiRenderer RendererOf(object? cached) => Member<UiRenderer>(cached, "Renderer");

    static UiController? ControllerOf(object? cached) =>
        (UiController?)cached!.GetType().GetProperty("Controller")!.GetValue(cached);

    static string TextOf(UiRenderer renderer) =>
        string.Join('|', renderer.Composition.Document
            .Elements().Select(static e => e.Text).OfType<string>());

    static int Count(UiRenderer renderer, string field) =>
        ((System.Collections.ICollection)typeof(UiRenderer).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(renderer)!).Count;

    static void Publish(Guid id, UiDocument? document, int version = 1, object? data = null,
        params (int Line, int Column)[] selected)
    {
        var documents = new Dictionary<Guid, UiPreviewDocument>();
        if (document is not null)
        {
            documents[id] = new UiPreviewDocument(document, version, data);
        }

        UiViewportPreview.Set(new UiViewportPreviewState(documents,
            selected.Length == 0 ? null : new UiSelectionOwner(id, new HashSet<(int, int)>(selected))));
    }

    /// <summary>
    /// A non-playing manager draws the unsaved document with no controller, handler, button or data asset wiring,
    /// and the saved asset with all of it again once the state is withdrawn.
    /// </summary>
    [Fact]
    public void TheUnsavedDocumentReplacesTheSavedOneWithoutGameplayWiring()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var id = Register("panel.ui", ButtonDocument("Saved"));
        using var session = new DataAssetSession();
        var variable = new DataAssetVariableInt();
        session.Attach(variable);
        var panel = Panel(id);
        panel.DataAssets = [variable];
        var (root, _) = Scene(panel, new ButtonComponent { Element = "go" });
        using var manager = new UiManager(fixture.Vulkan);

        Publish(id, UiXmlParser.Parse(ButtonDocument("Unsaved")));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));

        var preview = Resolve(manager, panel);
        Assert.Equal("Unsaved", TextOf(RendererOf(preview)));
        Assert.Null(ControllerOf(preview));
        Assert.Empty(RendererOf(preview).Handlers);
        Assert.Equal((0, 0), (Count(RendererOf(preview), "buttons"), Count(RendererOf(preview), "dataAssets")));
        Assert.Equal((0, 0), (CountingController.Created, CountingController.Frames));

        UiViewportPreview.Clear();
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));

        var saved = Resolve(manager, panel);
        Assert.Equal("Saved", TextOf(RendererOf(saved)));
        Assert.NotNull(ControllerOf(saved));
        Assert.Contains("OnGo", RendererOf(saved).Handlers.Keys);
        Assert.Equal((1, 1), (Count(RendererOf(saved), "buttons"), Count(RendererOf(saved), "dataAssets")));
        Assert.Equal((1, 1), (CountingController.Created, CountingController.Frames));
    }

    /// <summary>Each version of the unsaved source builds a new renderer; the same version keeps its renderer.</summary>
    [Fact]
    public void EachVersionOfTheUnsavedSourceBuildsItsOwnRenderer()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var id = Register("panel.ui", ButtonDocument("Saved"));
        var panel = Panel(id);
        using var manager = new UiManager(fixture.Vulkan);
        var first = UiXmlParser.Parse(ButtonDocument("One"));

        Publish(id, first);
        var one = RendererOf(Resolve(manager, panel));
        Publish(id, first);
        Assert.Same(one, RendererOf(Resolve(manager, panel)));

        Publish(id, UiXmlParser.Parse(ButtonDocument("Two")), version: 2);
        Assert.Equal("Two", TextOf(RendererOf(Resolve(manager, panel))));

        Publish(id, first, data: new Dictionary<string, object?>());
        Assert.NotSame(one, RendererOf(Resolve(manager, panel)));
    }

    /// <summary>A manager that plays keeps the saved asset and its controller, whatever is published.</summary>
    [Fact]
    public void APlayingManagerIgnoresThePublishedState()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var id = Register("panel.ui", ButtonDocument("Saved"));
        var panel = Panel(id);
        using var manager = new UiManager(fixture.Vulkan) { IsPlaying = true };

        Publish(id, UiXmlParser.Parse(ButtonDocument("Unsaved")));
        var resolved = Resolve(manager, panel);

        Assert.Equal("Saved", TextOf(RendererOf(resolved)));
        Assert.NotNull(ControllerOf(resolved));
        Assert.Null(RendererOf(resolved).PaintedBoundsSink);
    }

    /// <summary>
    /// A state without a document, another document's state and a withdrawn state all draw the saved asset, and the
    /// saved renderer keeps its controller instance across an override.
    /// </summary>
    [Fact]
    public void WithoutAMatchingDocumentTheSavedRendererAndItsControllerAreKept()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var id = Register("panel.ui", ButtonDocument("Saved"));
        var panel = Panel(id);
        using var manager = new UiManager(fixture.Vulkan);
        var saved = Resolve(manager, panel);
        var controller = ControllerOf(saved);
        Assert.NotNull(controller);

        Publish(id, UiXmlParser.Parse(ButtonDocument("Unsaved")));
        Assert.Equal("Unsaved", TextOf(RendererOf(Resolve(manager, panel))));

        Publish(id, null);
        Assert.Same(RendererOf(saved), RendererOf(Resolve(manager, panel)));
        Assert.Same(controller, ControllerOf(Resolve(manager, panel)));

        Publish(Guid.NewGuid(), UiXmlParser.Parse(ButtonDocument("Other")));
        Assert.Equal("Saved", TextOf(RendererOf(Resolve(manager, panel))));

        Publish(id, UiXmlParser.Parse(ButtonDocument("Unsaved again")));
        Assert.Equal("Unsaved again", TextOf(RendererOf(Resolve(manager, panel))));
        UiViewportPreview.Clear();
        Assert.Same(RendererOf(saved), RendererOf(Resolve(manager, panel)));
        Assert.Same(controller, ControllerOf(Resolve(manager, panel)));
        Assert.Equal(1, CountingController.Created);
    }

    /// <summary>A point in the viewport finds the element under it, through the canvas scale, for saved and unsaved.</summary>
    [Fact]
    public void AViewportPointFindsTheElementDrawnThereThroughTheCanvasScale()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var source = Blocks();
        var id = Register("panel.ui", source);
        var panel = Panel(id);
        panel.ScaleMode = UiScaleMode.ScaleWithScreenSize;
        panel.ReferenceResolution = new Int2(200, 100);
        var (root, _) = Scene(panel);
        using var manager = new UiManager(fixture.Vulkan);
        var parsed = UiXmlParser.Parse(source);
        var a = parsed.Find("a")!;
        var b = parsed.Find("b")!;

        // The framebuffer is twice the reference, so one canvas unit is two pixels.
        foreach (var unsaved in new[] { false, true })
        {
            Publish(id, unsaved ? parsed : null);
            Assert.NotNull(manager.RenderOverlay(root, 400, 200, 0.016f));
            Assert.True(manager.TryHitTest(new Vector2(50, 50), new Vector2(400, 200), out var document, out var key, out _));
            Assert.Equal((id, (a.Line, a.Column)), (document, key));
            Assert.True(manager.TryHitTest(new Vector2(50, 150), new Vector2(400, 200), out _, out key, out _));
            Assert.Equal((b.Line, b.Column), key);
            Assert.True(manager.TryHitTest(new Vector2(25, 75), new Vector2(200, 100), out _, out key, out _));
            Assert.Equal((b.Line, b.Column), key);
            Assert.False(manager.TryHitTest(new Vector2(50, 50), Vector2.Zero, out _, out _, out _));

            // The root only lays out its children, so a click on its bare area falls through.
            Assert.False(manager.TryHitTest(new Vector2(200, 50), new Vector2(400, 200), out _, out _, out _));
        }
    }

    static string Layer(string child, int size) =>
        $"""
        <UI xmlns="{Xmlns}">
          <VisualElement name="root" style="width: 100%; height: 100%">
            <VisualElement name="{child}" style="width: {size}; height: {size}; background-color: #ff0000" />
          </VisualElement>
        </UI>
        """;

    (Node Root, Guid First, Guid Second) TwoLayers(int firstOrder, int secondOrder)
    {
        var first = Register("first.ui", Layer("first", 100));
        var second = Register("second.ui", Layer("second", 30));
        var root = new Node { Name = "Root" };
        foreach (var (id, order) in new[] { (first, firstOrder), (second, secondOrder) })
        {
            var child = new Node { Name = $"Panel{order}" };
            var panel = Panel(id);
            panel.SortOrder = order;
            child.AddComponent(panel);
            child.Parent = root;
            root.Children.Add(child);
        }

        root.Awake(null);
        return (root, first, second);
    }

    /// <summary>Documents sharing a root name both render, and full-size documents overlap at the origin.</summary>
    [Fact]
    public void ScreenSpaceDocumentsWithTheSameRootNameOverlapAtTheOrigin()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (root, first, second) = TwoLayers(0, 1);
        using var manager = new UiManager(fixture.Vulkan);

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        // The second document is not pushed below the full-height first one: it starts at y = 0 and is on top.
        Assert.True(manager.TryHitTest(new Vector2(5, 5), new Vector2(200, 200), out var document, out _, out _));
        Assert.Equal(second, document);
        Assert.True(manager.TryHitTest(new Vector2(60, 60), new Vector2(200, 200), out document, out _, out _));
        Assert.Equal(first, document);
    }

    /// <summary>Picking reads each panel's painted bounds at that panel's own scale.</summary>
    [Fact]
    public void PickingFollowsEachPanelsScale()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (root, first, second) = TwoLayers(0, 1);
        var scaled = root.Children[1].Components.OfType<UiDocumentComponent>().Single();
        scaled.ScaleMode = UiScaleMode.ScaleWithScreenSize;
        scaled.ReferenceResolution = new Int2(100, 100);
        using var manager = new UiManager(fixture.Vulkan);

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.True(manager.TryHitTest(new Vector2(50, 50), new Vector2(200, 200), out var document, out _, out _));
        Assert.Equal(second, document);
        Assert.True(manager.TryHitTest(new Vector2(70, 70), new Vector2(200, 200), out document, out _, out _));
        Assert.Equal(first, document);
    }

    /// <summary>Only the top authored button receives a press on the first frame; bare areas pass it through.</summary>
    [Theory]
    [InlineData(10, 0, 1)]
    [InlineData(60, 1, 0)]
    public void AuthoredOverlayPressTargetsTheTopPaintedLayer(float x, int expectedLower, int expectedUpper)
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        static string Button(int size) => $"""
            <UI xmlns="{Xmlns}"><VisualElement name="root" style="width: 100%; height: 100%">
                <Button name="go" click="OnGo" width="{size}" height="{size}">Go</Button>
            </VisualElement></UI>
            """;

        var lower = Panel(Register("lower.ui", Button(100)));
        var upper = Panel(Register("upper.ui", Button(30)));
        upper.SortOrder = 1;
        var root = new Node { Name = "Root" };
        foreach (var panel in new[] { lower, upper })
        {
            var child = new Node { Name = "Panel", Parent = root };
            child.AddComponent(panel);
            root.Children.Add(child);
        }
        root.Awake(null);
        var input = Substitute.For<IInputSource>();
        input.MousePosition.Returns(new Vector2(x, 10));
        input.WasMouseButtonPressed(Arg.Any<SilkMouseButton>()).Returns(true);
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };
        var lowerClicks = 0;
        var upperClicks = 0;
        RendererOf(Resolve(manager, lower)).Handlers["OnGo"] = () => lowerClicks++;
        RendererOf(Resolve(manager, upper)).Handlers["OnGo"] = () => upperClicks++;

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));
        Assert.Equal((expectedLower, expectedUpper), (lowerClicks, upperClicks));
    }

    /// <summary>The sort order, not the discovery order, decides which document is drawn on top.</summary>
    [Fact]
    public void SortOrderDecidesWhichDocumentIsOnTop()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (root, first, _) = TwoLayers(5, 1);
        using var manager = new UiManager(fixture.Vulkan);

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));
        Assert.True(manager.TryHitTest(new Vector2(5, 5), new Vector2(200, 200), out var document, out _, out _));
        Assert.Equal(first, document);
    }

    /// <summary>
    /// Only elements that draw something are hit: text, images, backgrounds, borders and controls, not containers
    /// that only lay out their children.
    /// </summary>
    [Fact]
    public void OnlyPaintedElementsAreHit()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var source = $"""
            <UI xmlns="{Xmlns}">
              <VisualElement name="outer" style="width: 100; height: 100">
                <VisualElement name="bare" style="width: 100; height: 20" />
                <VisualElement name="frame" style="width: 100; height: 20; border-color: #00ff00; border-width: 2" />
                <VisualElement name="clear" style="width: 100; height: 20; background-color: #00000000" />
                <Label name="text" text="Hi" />
                <Button name="go">Go</Button>
              </VisualElement>
            </UI>
            """;
        var id = Register("panel.ui", source);
        var (root, _) = Scene(Panel(id));
        using var manager = new UiManager(fixture.Vulkan);
        var parsed = UiXmlParser.Parse(source);
        Publish(id, null);
        Assert.NotNull(manager.RenderOverlay(root, 128, 256, 0.016f));

        var hits = Enumerable.Range(0, 256)
            .Select(y => manager.TryHitTest(new Vector2(2, y), new Vector2(128, 256), out _, out var key, out _)
                ? parsed.Elements().First(e => (e.Line, e.Column) == key).Name
                : null)
            .Where(static name => name is not null).Distinct().ToList();

        Assert.Contains("frame", hits);
        Assert.Contains("text", hits);
        Assert.Contains("go", hits);
        Assert.DoesNotContain("outer", hits);
        Assert.DoesNotContain("bare", hits);
        Assert.DoesNotContain("clear", hits);
    }

    /// <summary>A property edit replaces the previous draft's control value in the viewport.</summary>
    [Fact]
    public void DraftUsesTheNewAuthoredControlValue()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        static string Field(string value) =>
            $"""<UI xmlns="{Xmlns}"><TextField name="field" value="{value}" /></UI>""";

        var id = Register("panel.ui", Field("Saved"));
        var (root, panel) = Scene(Panel(id));
        using var manager = new UiManager(fixture.Vulkan);
        Publish(id, UiXmlParser.Parse(Field("First")));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        Assert.Contains("First", RendererOf(Resolve(manager, panel)).CaptureState().Values);

        Publish(id, UiXmlParser.Parse(Field("Second")), 2);
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        Assert.Contains("Second", RendererOf(Resolve(manager, panel)).CaptureState().Values);
    }

    /// <summary>Every dirty document is drawn from its own unsaved source at once, and a clean one from its asset.</summary>
    [Fact]
    public void EveryDirtyDocumentIsPreviewedAtOnce()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var first = Register("first.ui", ButtonDocument("Saved one"));
        var second = Register("second.ui", ButtonDocument("Saved two"));
        var third = Register("third.ui", ButtonDocument("Saved three"));
        var (root, a) = Scene(Panel(first));
        var other = Panel(second);
        var cleanPanel = Panel(third);
        using var manager = new UiManager(fixture.Vulkan);
        UiViewportPreview.Set(new UiViewportPreviewState(new Dictionary<Guid, UiPreviewDocument>
        {
            [first] = new(UiXmlParser.Parse(ButtonDocument("Unsaved one")), 1),
            [second] = new(UiXmlParser.Parse(ButtonDocument("Unsaved two")), 1),
        }));

        Assert.Equal("Unsaved one", TextOf(RendererOf(Resolve(manager, a))));
        Assert.Equal("Unsaved two", TextOf(RendererOf(Resolve(manager, other))));
        Assert.Equal("Saved three", TextOf(RendererOf(Resolve(manager, cleanPanel))));

        UiViewportPreview.Set(new UiViewportPreviewState(new Dictionary<Guid, UiPreviewDocument>
        {
            [second] = new(UiXmlParser.Parse(ButtonDocument("Unsaved two")), 1),
        }));

        Assert.Equal("Saved one", TextOf(RendererOf(Resolve(manager, a))));
        Assert.Equal("Unsaved two", TextOf(RendererOf(Resolve(manager, other))));
        Assert.NotNull(root);
    }

    /// <summary>Clones of an instance's template and of a repeated row map to the element they were written as.</summary>
    [Fact]
    public void ClonesMapToTheirSourceElement()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var source = $$"""
            <UI xmlns="{{Xmlns}}">
              <Template name="Row"><Label name="inner" text="row" style="width: 80; height: 20" /></Template>
              <VisualElement name="root">
                <Instance template="Row" name="first" />
                <Repeat items="{Rows}" as="row"><Label name="line" text="{row}" style="width: 80; height: 20" /></Repeat>
              </VisualElement>
            </UI>
            """;
        var id = Register("panel.ui", source);
        var (root, _) = Scene(Panel(id));
        using var manager = new UiManager(fixture.Vulkan);
        var parsed = UiXmlParser.Parse(source);
        var line = parsed.Find("line")!;
        var rows = new Dictionary<string, object?> { ["Rows"] = new List<object?> { "a", "b", "c" } };

        Publish(id, parsed, data: rows);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));

        var lineKey = (line.Line, line.Column);
        var rowsHeight = Enumerable.Range(0, 128).Count(y =>
            manager.TryHitTest(new Vector2(3, y), new Vector2(128, 128), out _, out var key, out _) && key == lineKey);
        Assert.InRange(rowsHeight, 59, 61);

        // The instance's host is drawn after the template element it expands, so it is the one under the pointer.
        var instance = parsed.Find("first")!;
        Assert.True(manager.TryHitTest(new Vector2(3, 7), new Vector2(128, 128), out _, out var first, out _));
        Assert.Equal((instance.Line, instance.Column), first);
    }

    /// <summary>
    /// A manager that plays records nothing; a non-playing one records every screen panel with or without a published
    /// state and reports the panel's node; an empty frame leaves nothing to hit.
    /// </summary>
    [Fact]
    public void OnlyANonPlayingManagerRecordsHitsOfEveryScreenPanel()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var source = Blocks();
        var id = Register("panel.ui", source);
        var (root, panel) = Scene(Panel(id));
        using var playing = new UiManager(fixture.Vulkan) { IsPlaying = true };
        using var manager = new UiManager(fixture.Vulkan);

        Assert.NotNull(playing.RenderOverlay(root, 128, 128, 0.016f));
        Assert.False(playing.TryHitTest(new Vector2(10, 10), new Vector2(128, 128), out _, out _, out _));

        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.True(manager.TryHitTest(new Vector2(10, 10), new Vector2(128, 128), out var document, out _,
            out var node));
        Assert.Equal((id, panel.Node), (document, node));
        Publish(id, null);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.True(manager.TryHitTest(new Vector2(10, 10), new Vector2(128, 128), out _, out _, out _));

        panel.Node!.IsActive = false;
        Assert.Null(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.False(manager.TryHitTest(new Vector2(10, 10), new Vector2(128, 128), out _, out _, out _));
    }

    /// <summary>A selected element is outlined in the frame; nothing changes while it is not selected.</summary>
    [Fact]
    public void SelectedElementsAreOutlinedInTheFrame()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var source = Blocks();
        var id = Register("panel.ui", source);
        var (root, _) = Scene(Panel(id));
        using var manager = new UiManager(fixture.Vulkan);
        var parsed = UiXmlParser.Parse(source);
        var b = parsed.Find("b")!;

        Publish(id, parsed);
        manager.RenderOverlay(root, 128, 128, 0.016f);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.Equal(0, Outlines(manager));

        Publish(id, parsed, 1, null, (b.Line, b.Column));
        manager.RenderOverlay(root, 128, 128, 0.016f);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.Equal(1, Outlines(manager));

        Publish(id, parsed, 1, null, (b.Line + 50, b.Column));
        manager.RenderOverlay(root, 128, 128, 0.016f);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.Equal(0, Outlines(manager));

        // Keys outline only in the document that owns the selection.
        Publish(Guid.NewGuid(), null, 1, null, (b.Line, b.Column));
        manager.RenderOverlay(root, 128, 128, 0.016f);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.Equal(0, Outlines(manager));

        // The owner outlines even where its tab is clean.
        Publish(id, null, 1, null, (b.Line, b.Column));
        manager.RenderOverlay(root, 128, 128, 0.016f);
        Assert.NotNull(manager.RenderOverlay(root, 128, 128, 0.016f));
        Assert.Equal(1, Outlines(manager));
    }

    static int Outlines(UiManager manager) =>
        (int)typeof(UiManager).GetField("outlineCount", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(manager)!;

    /// <summary>A texture imported again rebuilds the renderers, whose images are decoded once per renderer.</summary>
    [Fact]
    public void AReimportedTextureRefreshesTheDrawingPanel()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var id = Register("panel.ui", Blocks());
        var texture = Guid.NewGuid();
        var picture = Path.Combine(directory, "Assets", "picture.png");
        File.WriteAllBytes(picture, []);
        Assert.True(database.RegisterAsset(new TextureAsset { Id = texture, RelativePath = picture }, picture));
        using var manager = new UiManager(fixture.Vulkan);
        var panel = Panel(id);
        var before = RendererOf(Resolve(manager, panel));

        database.NotifyAssetReimported(texture);

        Assert.NotSame(before, RendererOf(Resolve(manager, panel)));
    }
}
