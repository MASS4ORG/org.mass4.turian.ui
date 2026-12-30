using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>What the brick contributes to a running studio through its live plugin, and takes back.</summary>
public sealed class UiLivePluginTests : IDisposable
{
    readonly BuilderTempDirectory directory = new();
    readonly SettingsService settings = new();
    readonly List<string> trace = [];
    readonly Dictionary<string, PanelDescriptor> panels = [];

    /// <summary>Opens a project the contributed services work in.</summary>
    public UiLivePluginTests()
    {
        Directory.CreateDirectory(directory.FilePath("Assets"));
        settings.Set(new AppSettings { ProjectAbsoluteDir = directory.FilePath(string.Empty) });
    }

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    LivePluginContext Context(IServiceProvider services)
    {
        var registry = Substitute.For<IPanelRegistry>();
        registry.When(r => r.Register(Arg.Any<PanelDescriptor>())).Do(call =>
        {
            var panel = call.Arg<PanelDescriptor>();
            panels[panel.Id] = panel;
            trace.Add("panel " + panel.Id);
        });
        registry.When(r => r.Remove(Arg.Any<string>())).Do(call => trace.Add("no panel " + call.Arg<string>()));
        var kinds = Substitute.For<IDocumentKindRegistry>();
        kinds.When(k => k.Register(Arg.Any<DocumentKind>()))
            .Do(call => trace.Add("dock " + call.Arg<DocumentKind>().Id));
        kinds.When(k => k.Remove(Arg.Any<string>())).Do(call => trace.Add("no dock " + call.Arg<string>()));
        return new LivePluginContext(services, registry, Substitute.For<ICommandRegistry>(),
            Substitute.For<IMenuRegistry>())
        {
            DocumentKinds = kinds,
        };
    }

    /// <summary>
    /// The dock kind and per-document panels come before the workspace kind, the Inspector source and Create entries
    /// come with them, and disposing the lifetime takes everything back.
    /// </summary>
    [Fact]
    public void ActivationContributesAndDisposalWithdraws()
    {
        var assets = new AssetManager();
        using var build = new BuildManager(new BuildAppSettings(), NullLogger.Instance);
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), settings, build);
        importer.StopMonitoring();
        var registry = new WorkspaceDocumentKindRegistry();
        registry.Added += kind => trace.Add("workspace " + kind.Id);
        registry.Removed += kind => trace.Add("no workspace " + kind.Id);
        var inspectors = new InspectorSourceCatalog();
        using var creation = new AssetCreationCatalog(new AssetFileSystem(settings, importer), settings, build,
            NullLogger.Instance);
        using var services = new ServiceCollection().AddSingleton(assets).AddSingleton(settings)
            .AddSingleton(importer).AddSingleton(registry).AddSingleton(inspectors).AddSingleton(creation)
            .AddSingleton(Substitute.For<IEditorSettings>())
            .AddSingleton(provider => new AssetWorkspace(assets, settings, null, provider))
            .BuildServiceProvider();
        var highlighter = SyntaxHighlighting.ForLanguage("pss");

        var lifetime = new UiLivePlugin().Activate(Context(services));

        Assert.IsType<UiPssSyntax>(SyntaxHighlighting.ForLanguage("pss"));
        Assert.Equal(["dock turian.ui", "panel turian.ui.hierarchy", "panel turian.ui.palette", "panel turian.ui.canvas",
            "workspace turian.ui"], trace);
        Assert.All(panels.Values, static panel => Assert.Equal(["turian.ui"], panel.DocumentKinds));
        Assert.Equal(PanelPlacement.Left, panels[UiHierarchyPanel.PanelId].DefaultPlacement);
        Assert.Equal(PanelPlacement.Center, panels[UiCanvasPanel.PanelId].DefaultPlacement);
        var document = new DocumentInfo("id", "turian.ui", "a");
        Assert.IsType<UiHierarchyPanel>(panels[UiHierarchyPanel.PanelId].DocumentFactory!(services, document));
        Assert.IsType<UiCanvasPanel>(panels[UiCanvasPanel.PanelId].DocumentFactory!(services, document));
        Assert.Contains(creation.Kinds, static kind => kind.MenuPath == "UI Document");
        Assert.Contains(creation.Kinds, static kind => kind.MenuPath == "UI Style Sheet");

        trace.Clear();
        lifetime.Dispose();
        lifetime.Dispose();

        Assert.Same(highlighter, SyntaxHighlighting.ForLanguage("pss"));
        Assert.Equal(["no workspace turian.ui", "no panel turian.ui.canvas", "no panel turian.ui.palette",
            "no panel turian.ui.hierarchy", "no dock turian.ui"], trace);
        Assert.Empty(registry.Kinds);
        Assert.DoesNotContain(creation.Kinds, static kind => kind.MenuPath == "UI Document");
    }

    /// <summary>When the plugin's lifetime ends, clean UI tabs close and a dirty one stays to be saved.</summary>
    [Fact]
    public void TheEndOfTheLifetimeKeepsOnlyDirtyTabs()
    {
        var assets = new AssetManager();
        using var build = new BuildManager(new BuildAppSettings(), NullLogger.Instance);
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), settings, build);
        importer.StopMonitoring();
        using var creation = new AssetCreationCatalog(new AssetFileSystem(settings, importer), settings, build,
            NullLogger.Instance);
        using var services = new ServiceCollection().AddSingleton(assets).AddSingleton(settings)
            .AddSingleton(importer).AddSingleton(new WorkspaceDocumentKindRegistry())
            .AddSingleton(new InspectorSourceCatalog()).AddSingleton(creation)
            .AddSingleton(provider => new AssetWorkspace(assets, settings, null, provider))
            .BuildServiceProvider();
        var workspace = services.GetRequiredService<AssetWorkspace>();
        var lifetime = new UiLivePlugin().Activate(Context(services));
        AssetWrapper Open(string name)
        {
            var path = directory.Write("Assets/" + name, "<UI><VisualElement name=\"root\" /></UI>");
            var asset = new Asset { Id = Guid.NewGuid(), RelativePath = "Assets/" + name };
            File.WriteAllText(path + ".meta", Serializer.Serialize(asset));
            return workspace.Open(path)!;
        }

        var clean = (UiWorkspaceDocument)Open("a.ui").Document!;
        var dirty = Open("b.ui");
        var document = (UiWorkspaceDocument)dirty.Document!;
        Assert.True(document.Session.SetAttribute(document.Session.Tree.Named("root"), "class", "x"));

        lifetime.Dispose();

        Assert.True(clean.IsDisposed);
        Assert.False(document.IsDisposed);
        Assert.Same(dirty, Assert.Single(workspace.Documents));
        Assert.True(workspace.Close(dirty, UnsavedChanges.Save));
        Assert.Contains("class=\"x\"", File.ReadAllText(directory.FilePath("Assets/b.ui")), StringComparison.Ordinal);
    }

    /// <summary>
    /// A document made through the Create entry opens in its UI tab, and the kind claims no style sheet or text file.
    /// </summary>
    [Fact]
    public void ACreatedDocumentOpensInItsUiTabAndNothingElseIsClaimed()
    {
        var assets = new AssetManager();
        using var build = new BuildManager(new BuildAppSettings(), NullLogger.Instance);
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), settings, build);
        importer.StopMonitoring();
        var registry = new WorkspaceDocumentKindRegistry();
        var types = new AssetTypeCatalog([], registry);
        using var creation = new AssetCreationCatalog(new AssetFileSystem(settings, importer), settings, build,
            NullLogger.Instance);
        using var services = new ServiceCollection().AddSingleton(assets).AddSingleton(settings)
            .AddSingleton(importer).AddSingleton(registry).AddSingleton(types)
            .AddSingleton(new InspectorSourceCatalog()).AddSingleton(creation)
            .AddSingleton(provider => new AssetWorkspace(assets, settings, null, provider))
            .BuildServiceProvider();
        var workspace = services.GetRequiredService<AssetWorkspace>();
        var notifications = new EditorNotifications();
        var launcher = new ExternalEditorLauncher(Substitute.For<IExternalEditorRegistry>(), notifications,
            NullLogger.Instance);
        var code = new CodeOpener(settings, launcher, notifications, NullLogger.Instance);
        var opener = new AssetOpenService(types, workspace, null!, new NodeInspectorController(assets), code,
            NullLogger.Instance, importer);
        using var lifetime = new UiLivePlugin().Activate(Context(services));
        var entry = creation.Kinds.Single(static kind => kind.MenuPath == "UI Document");

        var path = creation.CreateAt(entry, directory.FilePath("Assets"))!;
        var activation = opener.OpenCreated(path);

        Assert.Equal(AssetActivation.Edit, activation);
        var document = Assert.IsType<UiWorkspaceDocument>(workspace.Active!.Document);
        Assert.Equal((UiDocumentKind.KindId, path), (document.Kind, document.SourcePath));
        Assert.All(new[] { "theme.pss", "README.md", "notes.txt", "table.csv" }, name =>
        {
            var source = directory.FilePath("Assets/" + name);
            Assert.Null(registry.KindFor(source));
            Assert.Equal(AssetActivation.ExternalProgram, types.ActivationFor(source));
        });
    }

    /// <summary>A studio missing a service leaves nothing behind.</summary>
    [Fact]
    public void AFailedActivationWithdrawsWhatItAdded()
    {
        var assets = new AssetManager();
        using var services = new ServiceCollection()
            .AddSingleton(new AssetWorkspace(assets, settings)).BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() => new UiLivePlugin().Activate(Context(services)));

        Assert.Equal(["dock turian.ui", "panel turian.ui.hierarchy", "panel turian.ui.palette", "panel turian.ui.canvas",
            "no panel turian.ui.canvas", "no panel turian.ui.palette", "no panel turian.ui.hierarchy", "no dock turian.ui"],
            trace);
    }

    /// <summary>The host uses the studio's services and keeps one view store per project.</summary>
    [Fact]
    public void TheHostKeepsOneStorePerProject()
    {
        using var build = new BuildManager(new BuildAppSettings(), NullLogger.Instance);
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), settings, build);
        importer.StopMonitoring();
        using var services = new ServiceCollection().AddSingleton(settings).AddSingleton(importer)
            .AddSingleton(Substitute.For<IEditorSettings>()).BuildServiceProvider();

        var host = UiEditorHost.From(services);
        var first = host.Store();
        var again = host.Store();
        settings.Set(new AppSettings { ProjectAbsoluteDir = directory.FilePath("other") });
        var next = host.Store();

        Assert.Same(first, again);
        Assert.NotSame(first, next);
        Assert.False(host.IsReadOnlyPath(directory.FilePath("Assets/a.ui")));
        using var none = new ServiceCollection().BuildServiceProvider();
        var bare = UiEditorHost.From(none);
        Assert.Null(bare.Store());
        Assert.True(bare.IsReadOnlyPath(directory.FilePath("Assets/a.ui")));
        Assert.True(new UiEditorHost().IsReadOnlyPath("a.ui"));
        Assert.Null(new UiEditorHost().Store());
    }

    /// <summary>Templates are written under the first free name, and both parse with their strict parsers.</summary>
    [Fact]
    public void CreateEntriesWriteValidSources()
    {
        var assets = directory.FilePath("Assets/UI");
        var kinds = new UiAssetCreation().Kinds;

        var created = kinds.Select(kind => kind.Creator!(assets)!).ToList();
        var second = UiNewDocuments.Write(assets, "NewUI.ui", UiNewDocuments.DocumentSource);

        Assert.Equal([Path.Combine(assets, "NewUI.ui"), Path.Combine(assets, "NewStyle.pss")], created);
        Assert.Equal(Path.Combine(assets, "NewUI 1.ui"), second);
        Assert.NotNull(UiXmlParser.Parse(File.ReadAllText(created[0])).Root);
        Assert.NotEmpty(UiStyleSheetAsset.LoadContent(created[1]).Rules);
    }

    /// <summary>A new document gets one stable .meta GUID from the normal importer, kept on a second pass.</summary>
    [Fact]
    public void ACreatedDocumentGetsAStableMetaGuid()
    {
        var project = directory.FilePath("project");
        var assets = Path.Combine(project, "Assets");
        Directory.CreateDirectory(assets);
        new ProjectManifest { Dependencies = { [TestBrick.Id] = $"file:{TestBrick.Folder}" } }.Save(project);
        var projectSettings = new SettingsService();
        projectSettings.Set(new AppSettings { Title = "Game", ProjectAbsoluteDir = project });
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), projectSettings);

        var path = new UiAssetCreation().Kinds[0].Creator!(assets)!;
        importer.GenerateMetaFiles(assets, cancellationToken: TestContext.Current.CancellationToken);
        var guid = Asset.Load(path + ".meta")!.Id;
        importer.GenerateMetaFiles(assets, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEqual(Guid.Empty, guid);
        Assert.Equal(guid, Asset.Load(path + ".meta")!.Id);
    }
}
