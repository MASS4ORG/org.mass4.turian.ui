namespace Turian.Tests;

/// <summary>
/// A saved and reimported <c>.ui</c>, <c>.pss</c> or font reaches the panels that draw it, in every manager, without
/// recreating the panel. Skipped when no usable Vulkan device.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiHotReloadTests : IClassFixture<VulkanFixture>, IDisposable
{
    const string Xmlns = "https://turian.mass4.org/ui";

    readonly VulkanFixture fixture;
    readonly string directory = Directory.CreateTempSubdirectory("turian-ui-reload-").FullName;
    readonly AssetDatabase database = new();

    /// <summary>Receives the shared headless Vulkan device fixture.</summary>
    public UiHotReloadTests(VulkanFixture fixture)
    {
        this.fixture = fixture;
        ClearCaches();
        Directory.CreateDirectory(Path.Combine(directory, "Assets"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        ClearCaches();
        Directory.Delete(directory, recursive: true);
    }

    /// <summary>A controller that counts the frames it was ticked, standing for runtime panel state.</summary>
    public sealed class StatefulController : UiController
    {
        /// <summary>Frames ticked on this instance.</summary>
        public int Frames { get; private set; }

        /// <inheritdoc />
        public override void OnUpdate(float deltaTime) => Frames++;
    }

    static void ClearCaches()
    {
        UiDocumentAsset.ClearCache();
        UiStyleSheetAsset.ClearCache();
        UiFontAsset.ClearCache();
    }

    static string Document(string text, string extra = "", string? controller = null) =>
        $"""<UI xmlns="{Xmlns}"{(controller is null ? "" : $" controller=\"{controller}\"")}>{extra}<Label>{text}</Label></UI>""";

    (Guid Id, string Path) Register<T>(string name, string content) where T : Asset, new()
    {
        var id = Guid.NewGuid();
        var path = Path.Combine(directory, "Assets", name);
        File.WriteAllText(path, content);
        Assert.True(database.RegisterAsset(new T { Id = id, RelativePath = path }, path));
        return (id, path);
    }

    /// <summary>What the importer does after a save: the source changes on disk, then the database is told.</summary>
    void Reimport(Guid id, string path, string content)
    {
        File.WriteAllText(path, content);
        database.NotifyAssetReimported(id);
    }

    UiDocumentComponent Panel(Guid documentId, params Guid[] sheets) => new()
    {
        Document = new AssetReference<UiDocumentAsset>(documentId),
        StyleSheets = [.. sheets.Select(static id => new AssetReference<UiStyleSheetAsset>(id))],
        Assets = database,
    };

    static (Node Root, UiDocumentComponent Panel) Scene(UiDocumentComponent panel)
    {
        var root = new Node { Name = "Root" };
        var child = new Node { Name = "Panel" };
        child.AddComponent(panel);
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

    static string TextOf(UiRenderer renderer) =>
        string.Join('|', ((UiDocument)typeof(UiRenderer)
            .GetField("document", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(renderer)!)
            .Elements().Select(static e => e.Text).OfType<string>());

    /// <summary>A reimported document replaces the one an edit-mode panel draws, on the same panel instance.</summary>
    [Fact]
    public void ReimportedDocumentRefreshesTheDrawingPanel()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (id, path) = Register<UiDocumentAsset>("panel.ui", Document("Old"));
        using var manager = new UiManager(fixture.Vulkan);
        var panel = Panel(id);
        Assert.Equal("Old", TextOf(RendererOf(Resolve(manager, panel))));

        Reimport(id, path, Document("New"));

        Assert.Equal("New", TextOf(RendererOf(Resolve(manager, panel))));
    }

    /// <summary>A reimported sheet refreshes a panel that lists it directly and one whose document references it.</summary>
    [Fact]
    public void ReimportedSheetRefreshesPanelsUsingItDirectlyOrThroughTheDocument()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (sheetId, sheetPath) = Register<UiStyleSheetAsset>("theme.pss", ".a { color = #ff0000; }");
        var (plainId, _) = Register<UiDocumentAsset>("plain.ui", Document("A"));
        var (linkedId, _) = Register<UiDocumentAsset>("linked.ui", Document("B", "<Style src=\"theme.pss\" />"));
        using var manager = new UiManager(fixture.Vulkan);
        var direct = Panel(plainId, sheetId);
        var linked = Panel(linkedId);
        var oldDirect = RendererOf(Resolve(manager, direct)).StyleSheets.Single();
        var oldLinked = RendererOf(Resolve(manager, linked)).StyleSheets.Single();

        Reimport(sheetId, sheetPath, ".a { color = #00ff00; }");

        Assert.NotSame(oldDirect, RendererOf(Resolve(manager, direct)).StyleSheets.Single());
        Assert.NotSame(oldLinked, RendererOf(Resolve(manager, linked)).StyleSheets.Single());
    }

    /// <summary>A reimported font is read again the next time a panel asks for it.</summary>
    [Fact]
    public void ReimportedFontIsLoadedAgain()
    {
        var (id, path) = Register<UiFontAsset>("face.ttf", "");
        using (var typeface = SKTypeface.FromFamilyName(null))
        using (var stream = typeface.OpenStream())
        {
            var bytes = new byte[stream.Length];
            stream.Read(bytes, bytes.Length);
            File.WriteAllBytes(path, bytes);
        }

        var asset = new UiFontAsset { Id = id, RelativePath = path };
        var old = asset.GetContent(database);
        Assert.NotNull(old);

        database.NotifyAssetReimported(id);

        Assert.NotSame(old, asset.GetContent(database));
    }

    /// <summary>A manager serving a Play Mode copy of the panel refreshes too; each manager has its own renderers.</summary>
    [Fact]
    public void EveryManagerRefreshesItsPanels()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (id, path) = Register<UiDocumentAsset>("panel.ui", Document("Old"));
        using var editor = new UiManager(fixture.Vulkan);
        using var play = new UiManager(fixture.Vulkan) { IsPlaying = true };
        var editPanel = Panel(id);
        var playPanel = Panel(id);
        _ = Resolve(editor, editPanel);
        _ = Resolve(play, playPanel);

        Reimport(id, path, Document("New"));

        Assert.Equal("New", TextOf(RendererOf(Resolve(editor, editPanel))));
        Assert.Equal("New", TextOf(RendererOf(Resolve(play, playPanel))));
    }

    /// <summary>The panel keeps its controller instance, and the state on it, across a reload.</summary>
    [Fact]
    public void ReloadKeepsTheControllerInstance()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var controller = typeof(StatefulController).FullName;
        var (id, path) = Register<UiDocumentAsset>("panel.ui", Document("Old", controller: controller));
        using var manager = new UiManager(fixture.Vulkan);
        var (root, panel) = Scene(Panel(id));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        var before = Member<UiController>(Resolve(manager, panel), "Controller");

        Reimport(id, path, Document("New", controller: controller));

        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        var after = Resolve(manager, panel);
        Assert.Same(before, Member<UiController>(after, "Controller"));
        Assert.Equal("New", TextOf(RendererOf(after)));
        Assert.Equal(2, ((StatefulController)before).Frames);
    }

    static string Switch(string label) =>
        $"""<UI xmlns="{Xmlns}"><Toggle name="t" label="{label}" value="false" /></UI>""";

    /// <summary>A saved reload hands the old renderer's control state to the new one, in edit mode and in Play.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReloadKeepsControlState(bool playing)
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (id, path) = Register<UiDocumentAsset>("panel.ui", Switch("Old"));
        using var manager = new UiManager(fixture.Vulkan) { IsPlaying = playing };
        var (root, panel) = Scene(Panel(id));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        var before = RendererOf(Resolve(manager, panel));
        var key = before.CaptureState().Keys.Single();
        before.RestoreState(new Dictionary<string, object> { [key] = true });

        Reimport(id, path, Switch("New"));

        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        var after = RendererOf(Resolve(manager, panel));
        Assert.NotSame(before, after);
        Assert.Equal(true, after.CaptureState()[key]);
    }

    /// <summary>A panel that switches to another document starts with fresh state.</summary>
    [Fact]
    public void OtherDocumentDoesNotInheritState()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (first, _) = Register<UiDocumentAsset>("a.ui", Switch("A"));
        var (second, _) = Register<UiDocumentAsset>("b.ui", Switch("B"));
        using var manager = new UiManager(fixture.Vulkan);
        var (root, panel) = Scene(Panel(first));
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));
        var before = RendererOf(Resolve(manager, panel));
        before.RestoreState(new Dictionary<string, object> { [before.CaptureState().Keys.Single()] = true });

        panel.Document = new AssetReference<UiDocumentAsset>(second);
        Assert.NotNull(manager.RenderOverlay(root, 128, 64, 0.016f));

        Assert.Equal(false, RendererOf(Resolve(manager, panel)).CaptureState().Values.Single());
    }

    /// <summary>A save that does not parse keeps the last good panel, then the next good save replaces it.</summary>
    [Fact]
    public void BrokenSaveKeepsTheLastGoodDocument()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (id, path) = Register<UiDocumentAsset>("panel.ui", Document("Old"));
        using var manager = new UiManager(fixture.Vulkan);
        var panel = Panel(id);
        Assert.Equal("Old", TextOf(RendererOf(Resolve(manager, panel))));

        Reimport(id, path, "<UI><Label");
        Assert.Equal("Old", TextOf(RendererOf(Resolve(manager, panel))));

        Reimport(id, path, Document("Fixed"));
        Assert.Equal("Fixed", TextOf(RendererOf(Resolve(manager, panel))));
    }

    /// <summary>Assets of other types, and unknown ids, leave every renderer alone.</summary>
    [Fact]
    public void UnrelatedReimportsDoNotRebuildRenderers()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var (id, _) = Register<UiDocumentAsset>("panel.ui", Document("Old"));
        var (other, _) = Register<Asset>("notes.txt", "text");
        using var manager = new UiManager(fixture.Vulkan);
        var panel = Panel(id);
        var before = RendererOf(Resolve(manager, panel));

        database.NotifyAssetReimported(other);
        database.NotifyAssetReimported(Guid.NewGuid());

        Assert.Same(before, RendererOf(Resolve(manager, panel)));
    }
}
