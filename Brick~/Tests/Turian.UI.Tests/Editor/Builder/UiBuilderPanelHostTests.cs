using Gaya.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>What the builder panel asks of the host: the unsaved-changes question, the save dialog and workspace state.</summary>
public sealed class UiBuilderPanelHostTests : IDisposable
{
    const string Document = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Tabs name="tabs">
              <Tab header="One"><Label name="one" text="1" /></Tab>
              <Tab header="Two"><Label name="two" text="2" /></Tab>
            </Tabs>
            <Label name="title" text="{Title}" />
          </VisualElement>
        </UI>
        """;

    readonly BuilderTempDirectory directory = new();
    readonly BuildManager build = new(new BuildAppSettings(), NullLogger.Instance);
    readonly UserPanelCatalog catalog;
    readonly SettingsService settings = new();
    readonly AssetDocumentHost host;
    readonly IEditorSaveDialog dialog = Substitute.For<IEditorSaveDialog>();
    readonly IEditorSettings editorSettings = Substitute.For<IEditorSettings>();
    readonly ServiceProvider services;
    string? stored;

    /// <summary>Builds the host services a panel finds in Studio.</summary>
    public UiBuilderPanelHostTests()
    {
        Directory.CreateDirectory(directory.FilePath("Assets"));
        settings.Set(new AppSettings { ProjectAbsoluteDir = directory.FilePath(string.Empty) });
        catalog = new UserPanelCatalog(build, NullLogger.Instance);
        host = new AssetDocumentHost(catalog, settings, new AssetManager(), NullLogger.Instance);
        editorSettings.TryRead(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, out Arg.Any<object?>())
            .Returns(call =>
            {
                call[3] = stored;
                return stored is not null;
            });
        editorSettings.Write(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, Arg.Any<object?>())
            .Returns(call =>
            {
                stored = (string?)call[3];
                return new SettingsChange(true, SettingsScope.Personal);
            });
        services = new ServiceCollection().AddSingleton(host).AddSingleton(dialog).AddSingleton(settings)
            .AddSingleton(editorSettings).BuildServiceProvider();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        services.Dispose();
        host.Dispose();
        catalog.Dispose();
        build.Dispose();
        directory.Dispose();
    }

    static UiDocumentController Controller()
        => new(static _ => false) { ExternalCheckInterval = TimeSpan.Zero };

    void Draw(UiBuilderPanel panel)
    {
        var context = new PanelHeaderContext("ui", "UI Builder", new Rect(0, 0, 1200, 800), true, services);
        UiImageRenderer.RenderPng(gui =>
        {
            panel.RenderHeader(gui, context);
            panel.Render(gui);
        }, 1200, 800);
    }

    string Write(string name, string content = Document) => directory.Write("Assets/" + name, content);

    /// <summary>Save writes the first document and opens the second; the open waits for the answer.</summary>
    [Fact]
    public void Open_WhileDirty_SaveWritesThenSwitches()
    {
        using var panel = new UiBuilderPanel(Controller());
        Action<UnsavedChanges>? decided = null;
        host.Prompt = (_, answer, _) => decided = answer;
        var first = Write("a.ui");
        var second = Write("b.ui");
        panel.Open(first);
        Draw(panel);
        var session = panel.Session!;
        session.SetAttribute(session.Tree.Named("title"), "class", "x");

        panel.Open(second);
        Assert.Equal(first, panel.DocumentPath);
        decided!(UnsavedChanges.Save);
        Assert.Equal(first, panel.DocumentPath);
        Draw(panel);

        Assert.Equal(second, panel.DocumentPath);
        Assert.Contains("class=\"x\"", File.ReadAllText(first), StringComparison.Ordinal);
    }

    /// <summary>Don't Save drops the edits; Cancel keeps the dirty document; both leave the file as it was.</summary>
    [Fact]
    public void Open_WhileDirty_DontSaveSwitchesAndCancelKeeps()
    {
        using var panel = new UiBuilderPanel(Controller());
        Action<UnsavedChanges>? decided = null;
        Action? cancelled = null;
        host.Prompt = (_, answer, cancel) => (decided, cancelled) = (answer, cancel);
        var first = Write("a.ui");
        var second = Write("b.ui");
        panel.Open(first);
        Draw(panel);
        var session = panel.Session!;
        session.SetAttribute(session.Tree.Named("title"), "class", "x");

        panel.Open(second);
        cancelled!();
        Draw(panel);
        Assert.Equal(first, panel.DocumentPath);
        Assert.True(panel.IsDirty);

        panel.Open(second);
        decided!(UnsavedChanges.Discard);
        Draw(panel);

        Assert.Equal(second, panel.DocumentPath);
        Assert.Equal(Document, File.ReadAllText(first));
    }

    /// <summary>A save that fails keeps the current document and its edits open.</summary>
    [Fact]
    public void Open_WhileDirty_FailedSaveKeepsTheDocument()
    {
        using var panel = new UiBuilderPanel(Controller());
        Action<UnsavedChanges>? decided = null;
        host.Prompt = (_, answer, _) => decided = answer;
        var first = Write("a.ui");
        var second = Write("b.ui");
        panel.Open(first);
        Draw(panel);
        panel.Session!.SetAttribute(panel.Session.Tree.Named("title"), "class", "x");
        File.WriteAllText(first, Document.Replace("Title", "Outside", StringComparison.Ordinal));

        panel.Open(second);
        decided!(UnsavedChanges.Save);
        Draw(panel);

        Assert.Equal(first, panel.DocumentPath);
        Assert.True(panel.IsDirty);
        Assert.Contains("Outside", File.ReadAllText(first), StringComparison.Ordinal);
    }

    /// <summary>Without a host prompt a dirty document is simply refused, as before.</summary>
    [Fact]
    public void Open_WhileDirtyWithoutAPromptRefuses()
    {
        using var controller = Controller();
        using var panel = new UiBuilderPanel(controller);
        var first = Write("a.ui");
        panel.Open(first);
        Draw(panel);
        panel.Session!.SetAttribute(panel.Session.Tree.Named("title"), "class", "x");

        panel.Open(Write("b.ui"));

        Assert.Equal(first, panel.DocumentPath);
        Assert.NotNull(controller.Notice);
    }

    /// <summary>New asks the host's save dialog rooted at Assets and creates the chosen document from the template.</summary>
    [Fact]
    public void New_UsesTheSaveDialogAndCreatesTheDocument()
    {
        using var panel = new UiBuilderPanel(Controller());
        Action<string?>? completed = null;
        string? title = null;
        string? root = null;
        dialog.When(d => d.SaveNewFile(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string>(), Arg.Any<Action<string?>>()))
            .Do(call =>
            {
                title = call.ArgAt<string>(0);
                root = call.ArgAt<string?>(1);
                completed = call.ArgAt<Action<string?>>(3);
            });
        Draw(panel);

        panel.NewDocument();
        Assert.Equal(directory.FilePath("Assets"), root);
        Assert.NotNull(title);
        var chosen = Path.Combine(root!, "Menu");
        completed!(chosen);
        Assert.Null(panel.DocumentPath);
        Draw(panel);

        Assert.Equal(chosen + ".ui", panel.DocumentPath);
        Assert.Equal(UiNewDocuments.DocumentSource, File.ReadAllText(chosen + ".ui"));
        Assert.False(panel.IsDirty);
    }

    /// <summary>A cancelled dialog does nothing, and a path outside Assets is refused with a message.</summary>
    [Fact]
    public void New_CancelledOrOutsideAssetsCreatesNothing()
    {
        using var controller = Controller();
        using var panel = new UiBuilderPanel(controller);
        Action<string?>? completed = null;
        dialog.When(d => d.SaveNewFile(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<string>(), Arg.Any<Action<string?>>()))
            .Do(call => completed = call.ArgAt<Action<string?>>(3));
        Draw(panel);

        panel.NewDocument();
        completed!(null);
        Draw(panel);
        Assert.Null(panel.DocumentPath);
        Assert.Null(controller.Notice);

        panel.NewDocument();
        completed!(directory.FilePath("elsewhere.ui"));
        Draw(panel);
        Assert.Null(panel.DocumentPath);
        Assert.Contains("Assets", controller.Notice, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.FilePath("elsewhere.ui")));
    }

    /// <summary>The panel remembers size, zoom and data in the workspace state and shows them again on reopen.</summary>
    [Fact]
    public void Panel_RestoresItsViewFromTheWorkspaceState()
    {
        var path = Write("a.ui");
        using (var panel = new UiBuilderPanel(Controller()))
        {
            panel.Open(path);
            Draw(panel);
            panel.DataOpen = true;
            panel.Controller.SetSize(390, 844);
            panel.Controller.SetZoom(0.5f);
            panel.Controller.SetData("{ \"Title\": \"Hi\" }");
            Draw(panel);
            Draw(panel);
            panel.Discard();
        }

        Assert.NotNull(stored);
        Assert.Contains("Assets/a.ui", stored, StringComparison.Ordinal);
        using var again = new UiBuilderPanel(Controller());
        again.Open(path);
        Draw(again);
        Draw(again);

        Assert.Equal((390, 844), (again.Controller.Preview!.Width, again.Controller.Preview.Height));
        Assert.Equal(0.5f, again.Controller.View.Zoom, 0.001f);
        Assert.Equal("{ \"Title\": \"Hi\" }", again.Controller.Preview.DataJson);
        Assert.Equal(Document, File.ReadAllText(path));
    }

    /// <summary>The toolbar actions cycle the size and zoom, toggle the data editor and save the document.</summary>
    [Fact]
    public void Toolbar_ActionsChangeTheViewAndSave()
    {
        using var panel = new UiBuilderPanel(Controller());
        var path = Write("a.ui");
        panel.Open(path);
        Draw(panel);
        panel.Session!.SetAttribute(panel.Session.Tree.Named("title"), "class", "x");

        panel.NextSize();
        panel.NextZoom();
        panel.ToggleData();
        Draw(panel);
        panel.SaveDocument();

        Assert.Equal((800, 600), (panel.Controller.View.Width, panel.Controller.View.Height));
        Assert.Equal(0.5f, panel.Controller.View.Zoom, 0.001f);
        Assert.True(panel.DataOpen);
        Assert.False(panel.IsDirty);
        Assert.Contains("class=\"x\"", File.ReadAllText(path), StringComparison.Ordinal);
        panel.ToggleData();
        Assert.False(panel.DataOpen);
    }

    /// <summary>The plugin contributes the hidden state page and both asset creation entries.</summary>
    [Fact]
    public void Plugin_RegistersTheStatePageAndCreationEntries()
    {
        var collection = new ServiceCollection();
        var registry = Substitute.For<ISettingsRegistry>();
        var context = Substitute.For<IPluginContext>();
        context.Services.Returns(collection);
        context.Settings.Returns(registry);

        new UiStudioPlugin().Configure(context);

        registry.Received(1).Register(Arg.Any<UiBuilderStateSettings>());
        using var provider = collection.BuildServiceProvider();
        Assert.Equal(2, provider.GetRequiredService<IAssetCreationProvider>().Kinds.Count);
        Assert.Throws<ArgumentNullException>(static () => new UiStudioPlugin().Configure(null!));
    }

    /// <summary>Selecting an element of an unselected tab reveals the tab in the preview, never in the source.</summary>
    [Fact]
    public void Selecting_HiddenContentRevealsItInThePreviewOnly()
    {
        using var panel = new UiBuilderPanel(Controller());
        var path = Write("a.ui");
        panel.Open(path);
        Draw(panel);
        var preview = panel.Controller.Preview!;
        var two = panel.Session!.Tree.Named("two");
        Assert.Empty(preview.RectsOf(two));

        panel.Session.Select(two);
        Draw(panel);
        Draw(panel);

        Assert.NotEmpty(preview.RectsOf(two));
        Assert.False(panel.IsDirty);
        Assert.Equal(Document, panel.Session.Source);
    }
}
