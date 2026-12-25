using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Turian.Tests;

/// <summary>
/// What <see cref="UiManager"/> takes from and gives to the game's services: translated text, the pointer test and
/// log lines that stay quiet. Skipped when no usable Vulkan device.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiGameBridgeTests : IClassFixture<VulkanFixture>, IDisposable
{
    readonly VulkanFixture fixture;
    readonly string directory = Directory.CreateTempSubdirectory("turian-ui-bridge-").FullName;
    readonly AssetDatabase database;

    /// <summary>Receives the shared headless Vulkan device fixture.</summary>
    public UiGameBridgeTests(VulkanFixture fixture)
    {
        this.fixture = fixture;
        UiDocumentAsset.ClearCache();
        database = new AssetDatabase();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        UiDocumentAsset.ClearCache();
        Directory.Delete(directory, recursive: true);
    }

    sealed class Localizer : ITextLocalizer
    {
        public string Locale { get; set; } = "en";
        public List<string> Shown { get; } = [];

        public string Localize(string? key, string? source)
        {
            var text = $"{Locale}:{key ?? source}";
            Shown.Add(text);
            return text;
        }
    }

    (Node Root, UiDocumentComponent Panel) Scene(UiDocumentComponent panel)
    {
        var root = new Node { Name = "Root" };
        var child = new Node { Name = "Panel", Parent = root };
        child.AddComponent(panel);
        root.Children.Add(child);
        root.Awake(null);
        return (root, panel);
    }

    UiDocumentComponent Document(string body)
    {
        var id = Guid.NewGuid();
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "Assets")).FullName, $"{id:N}.ui");
        File.WriteAllText(path, $"<UI>{body}</UI>");
        Assert.True(database.RegisterAsset(new UiDocumentAsset { Id = id, RelativePath = path }, path));
        return new UiDocumentComponent { Document = new(id), Assets = database };
    }

    /// <summary>The factory's presenter asks the game's localizer, and a locale change shows on the next frame.</summary>
    [Fact]
    public void TextIsTranslatedAgainEveryFrame()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var localizer = new Localizer();
        using var services = new ServiceCollection().AddSingleton<ITextLocalizer>(localizer).BuildServiceProvider();
        var (root, _) = Scene(Document(
            """
            <VisualElement>
              <Label text="Hello" />
              <Label text="ignored" text-key="title" />
              <Button tooltip="Hint">Go</Button>
            </VisualElement>
            """));
        using var presenter = new UiManagerFactory().Create(fixture.Vulkan, null, services);

        Assert.NotNull(presenter.TryRenderOverlay(root, 200, 200, 0.016f));
        Assert.Contains("en:Hello", localizer.Shown);
        Assert.Contains("en:title", localizer.Shown);

        localizer.Locale = "fr";
        localizer.Shown.Clear();
        Assert.NotNull(presenter.TryRenderOverlay(root, 200, 200, 0.016f));
        Assert.Contains("fr:Hello", localizer.Shown);
        Assert.DoesNotContain("en:Hello", localizer.Shown);
    }

    static IInputSource Pointer(float x, float y, bool down = false)
    {
        var input = Substitute.For<IInputSource>();
        input.MousePosition.Returns(new Vector2(x, y));
        // The press edge stays false: the tick has already cleared it when the interface draws.
        input.IsMouseButtonDown(Arg.Any<Silk.NET.Input.MouseButton>()).Returns(down);
        return input;
    }

    static ServiceProvider PointerServices(out UiPointerService pointer)
    {
        var service = new UiPointerService();
        pointer = service;
        return new ServiceCollection().AddSingleton(service).BuildServiceProvider();
    }

    /// <summary>
    /// Physical pixels are over the UI on painted elements only, whatever the canvas scale, and nowhere once the
    /// manager is gone.
    /// </summary>
    [Fact]
    public void ThePointerTestCoversPaintedElementsOfTheLastFrame()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        using var services = PointerServices(out var pointer);
        var panel = Document(
            """<VisualElement style="width: 100%; height: 100%"><Button width="40" height="40">Go</Button></VisualElement>""");
        panel.ScaleMode = UiScaleMode.ScaleWithScreenSize;
        panel.ReferenceResolution = new Int2(100, 100);
        var (root, _) = Scene(panel);
        var manager = new UiManager(fixture.Vulkan, services: services) { IsPlaying = true };

        Assert.False(pointer.IsOverUi(new Vector2(60, 60)));
        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));
        Assert.True(pointer.IsOverUi(new Vector2(60, 60)));
        Assert.False(pointer.IsOverUi(new Vector2(150, 150)));

        manager.Dispose();
        Assert.Null(pointer.HitTest);
    }

    /// <summary>A style sheet does not turn an unpainted full-screen container into something the pointer hits.</summary>
    [Fact]
    public void AStyledContainerIsNotOverTheUi()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        using var services = PointerServices(out var pointer);
        var assets = Directory.CreateDirectory(Path.Combine(directory, "Assets")).FullName;
        File.WriteAllText(Path.Combine(assets, "menu.pss"), ".screen { width = expand; height = expand; }");
        var (root, _) = Scene(Document(
            "<Style src=\"menu.pss\" /><VisualElement class=\"screen\"><Button width=\"40\" height=\"40\">Go</Button></VisualElement>"));
        using var manager = new UiManager(fixture.Vulkan, services: services) { IsPlaying = true };

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.True(pointer.IsOverUi(new Vector2(20, 20)));
        Assert.False(pointer.IsOverUi(new Vector2(150, 150)));
    }

    /// <summary>A modal covers the screen, a code-built control and blocker count, and another owner's test stays.</summary>
    [Fact]
    public void ThePointerTestCoversModalsAndCodeBuiltPanels()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        using var services = PointerServices(out var pointer);
        var (modal, _) = Scene(Document("""<Popup open="true" modal="true"><Label text="Sure?" /></Popup>"""));
        var (code, _) = Scene(new UiDocumentComponent
        {
            OnBuild = static gui =>
            {
                using (gui.Node(30, 30).Absolute(100, 100).BlockInput().Enter()) { }
            },
        });
        using var manager = new UiManager(fixture.Vulkan, services: services) { IsPlaying = true };

        Assert.NotNull(manager.RenderOverlay(modal, 200, 200, 0.016f));
        Assert.True(pointer.IsOverUi(new Vector2(190, 190)));

        Assert.NotNull(manager.RenderOverlay(code, 200, 200, 0.016f));
        Assert.True(pointer.IsOverUi(new Vector2(110, 110)));
        Assert.False(pointer.IsOverUi(new Vector2(190, 190)));

        Func<Vector2, bool> other = static _ => false;
        pointer.HitTest = other;
        manager.Dispose();
        Assert.Same(other, pointer.HitTest);
    }

    /// <summary>A drag that leaves its slider still belongs to the UI.</summary>
    [Fact]
    public void ACapturedPointerIsOverTheUiAnywhere()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        using var services = PointerServices(out var pointer);
        var (root, _) = Scene(Document("""<Slider width="100" height="20" />"""));
        var input = Pointer(50, 10, down: true);
        using var manager = new UiManager(fixture.Vulkan, input, services) { IsPlaying = true };

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));
        input.MousePosition.Returns(new Vector2(150, 150));
        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.True(pointer.IsOverUi(new Vector2(150, 150)));
    }

    sealed class Recorder : ILoggerFactory, ILogger
    {
        public List<string> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }

    /// <summary>A still screen logs its UI once, not every frame.</summary>
    [Fact]
    public void RepeatedFramesDoNotRepeatLogLines()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (root, _) = Scene(Document("""<Label text="Hello" />"""));
        using var manager = new UiManager(fixture.Vulkan);
        using var recorder = new Recorder();
        Log.Configure(recorder);
        try
        {
            Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
            var first = recorder.Lines.Count(static line => line.StartsWith("UI", StringComparison.Ordinal));
            Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
            Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));

            Assert.Equal(first, recorder.Lines.Count(static line => line.StartsWith("UI", StringComparison.Ordinal)));
        }
        finally
        {
            Log.Configure(Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        }
    }
}
