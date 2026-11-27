using Gaya.Sdk;

namespace Turian.Tests;

/// <summary>Per-document view state in the workspace, stable element paths, and the Save/Don't Save/Cancel switch.</summary>
public sealed class UiWorkspaceTests : IDisposable
{
    const string Source = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <VisualElement name="group">
              <Label name="a" text="A" />
              <Label name="b" text="B" />
            </VisualElement>
            <Button name="go">Go</Button>
          </VisualElement>
        </UI>
        """;

    readonly BuilderTempDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    static UiDocumentController Controller(UiWorkspaceStore? store = null)
        => new(static _ => false) { ExternalCheckInterval = TimeSpan.Zero, Workspace = store };

    /// <summary>Settings that keep the one hidden page's value in memory, as the personal scope does.</summary>
    static (IEditorSettings Settings, Func<string?> Stored, Action<string> Seed) MemorySettings()
    {
        string? stored = null;
        var settings = Substitute.For<IEditorSettings>();
        settings.TryRead(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, out Arg.Any<object?>())
            .Returns(call =>
            {
                call[3] = stored;
                return stored is not null;
            });
        settings.Write(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, Arg.Any<object?>())
            .Returns(call =>
            {
                stored = (string?)call[3];
                return new SettingsChange(true, SettingsScope.Personal);
            });
        return (settings, () => stored, value => stored = value);
    }

    /// <summary>A path names an element by tag and same-tag position, and finds it again in a reparsed tree.</summary>
    [Fact]
    public void NodePath_RoundTripsEveryElementAndRejectsStaleOnes()
    {
        var tree = UiSourceTree.Parse(Source);

        foreach (var element in tree.Elements)
        {
            Assert.Equal(element.Id, UiNodePath.Find(UiSourceTree.Parse(Source), UiNodePath.Of(element))?.Id
                ?? new UiNodeId(-1));
        }

        var second = tree.Elements.Single(static e => e.Attribute("name")?.Value == "b");
        Assert.Equal("/UI[0]/VisualElement[0]/VisualElement[0]/Label[1]", UiNodePath.Of(second));

        foreach (var stale in new[] { "", "UI[0]", "/UI[1]", "/UI[0]/Gone[0]", "/UI[0]/VisualElement[5]", "/UI[x]", "/UI[-1]",
                     "/[0]", "/UI[0]//Label[0]" })
        {
            Assert.Null(UiNodePath.Find(tree, stale));
        }
    }

    /// <summary>Stored text that is damaged, empty or of the wrong shape gives an empty state instead of failing.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"a\": 5}")]
    [InlineData("{\"a\": null}")]
    public void WorkspaceState_ToleratesBadStoredText(string? text)
        => Assert.Null(UiWorkspaceState.Parse(text).Get("a"));

    /// <summary>Views round-trip through text, and only the newest documents are kept.</summary>
    [Fact]
    public void WorkspaceState_RoundTripsAndKeepsTheNewestViews()
    {
        var state = new UiWorkspaceState();
        state.Set("a.ui", new UiDocumentView { Width = 390, Height = 844, Zoom = 0.5f, Data = "{}", Selected = ["/UI[0]"] });
        for (var i = 0; i < 70; i++)
        {
            state.Set($"d{i}.ui", new UiDocumentView());
        }

        var loaded = UiWorkspaceState.Parse(state.ToJson());

        Assert.Null(loaded.Get("a.ui"));
        Assert.NotNull(loaded.Get("d69.ui"));
        Assert.Null(loaded.Get("d5.ui"));
        Assert.NotNull(loaded.Get("d6.ui"));

        state.Set("a.ui", new UiDocumentView { Width = 390, Height = 844, Zoom = 0.5f, Data = "{}", Selected = ["/UI[0]"] });
        var view = UiWorkspaceState.Parse(state.ToJson()).Get("a.ui")!;
        Assert.Equal((390, 844), (view.Width, view.Height));
        Assert.Equal(0.5f, view.Zoom, 0.001f);
        Assert.Equal("{}", view.Data);
        Assert.Equal(["/UI[0]"], view.Selected);
    }

    /// <summary>Presets and zoom steps cycle, and an unknown size or scale starts the cycle.</summary>
    [Fact]
    public void ViewSizes_CyclePresetsAndZoomSteps()
    {
        Assert.Equal((800, 600), UiViewSizes.NextPreset(1280, 720));
        Assert.Equal((1920, 1080), UiViewSizes.NextPreset(844, 390));
        Assert.Equal((1920, 1080), UiViewSizes.NextPreset(7, 7));
        Assert.Equal(0.5f, UiViewSizes.NextZoom(0f), 0.001f);
        Assert.Equal(0f, UiViewSizes.NextZoom(2f), 0.001f);
        Assert.Equal(0f, UiViewSizes.NextZoom(0.33f), 0.001f);
        Assert.Equal("Fit", UiViewSizes.ZoomLabel(0f));
        Assert.Equal("200%", UiViewSizes.ZoomLabel(2f));
    }

    /// <summary>Without a document the view setters do nothing, and a new file that cannot be written is reported.</summary>
    [Fact]
    public void Controller_ViewSettersNeedADocumentAndCreateReportsWriteFailures()
    {
        using var controller = Controller();

        controller.SetSize(800, 600);
        controller.SetData("{}");
        controller.SetCollapsed(["/UI[0]"]);

        Assert.Null(controller.Preview);
        Assert.Equal(UiViewSizes.Presets[UiViewSizes.DefaultPreset].Width, controller.View.Width);
        Assert.Equal(["/UI[0]"], controller.View.Collapsed);

        var blocker = directory.Write("blocker", "x");
        Assert.False(controller.Create(Path.Combine(blocker, "new.ui")));
        Assert.Null(controller.Session);
        Assert.NotNull(controller.Notice);
        controller.ShowNotice("hello", isError: false);
        Assert.Equal(UiBannerKind.Info, Assert.Single(controller.Banners()).Kind);
    }

    /// <summary>A fixed zoom scales the image from the area's corner; zero fits it, and an empty image has no size.</summary>
    [Fact]
    public void CanvasGeometry_PlacesAtAFixedZoomOrFits()
    {
        var area = new Rect(10, 20, 400, 300);

        var scaled = UiCanvasGeometry.Place(400, 200, area, 0.5f);
        var fitted = UiCanvasGeometry.Place(800, 600, area, 0f);

        Assert.Equal((10f, 20f, 200f, 100f), (scaled.X, scaled.Y, scaled.W, scaled.H));
        Assert.Equal((400f, 300f), (fitted.W, fitted.H));
        Assert.Equal(0f, UiCanvasGeometry.Place(0, 0, area, 2f).W, 0.001f);
    }

    /// <summary>Size, zoom, collapsed rows, selection and data of a document come back after reopening it.</summary>
    [Fact]
    public void View_IsRememberedAcrossReopening()
    {
        var (settings, stored, _) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        using (var controller = Controller(store))
        {
            controller.Open(path);
            controller.Update();
            var tree = controller.Session!.Tree;
            controller.SetSize(390, 844);
            controller.SetZoom(2f);
            controller.SetData("{ \"Score\": 3 }");
            controller.SetCollapsed([UiNodePath.Of(tree.Elements.Single(static e => e.Attribute("name")?.Value == "group"))]);
            controller.Session.Select([tree.Named("b"), tree.Named("go")]);
            controller.Update();
            controller.Discard();
        }

        Assert.Contains("a.ui", stored(), StringComparison.Ordinal);
        using var reopened = Controller(store);
        reopened.Open(path);
        reopened.Update();

        Assert.Equal((390, 844), (reopened.Preview!.Width, reopened.Preview.Height));
        Assert.Equal(2f, reopened.View.Zoom, 0.001f);
        Assert.Equal("{ \"Score\": 3 }", reopened.Preview.DataJson);
        var tree2 = reopened.Session!.Tree;
        Assert.Equal([tree2.Named("b"), tree2.Named("go")], reopened.Session.Selection);
        Assert.Single(reopened.View.Collapsed);
    }

    /// <summary>The view lives only in the workspace state: the document bytes and the project files never change.</summary>
    [Fact]
    public void View_NeverTouchesTheDocument()
    {
        var (settings, stored, _) = MemorySettings();
        var path = directory.Write("a.ui", Source);
        using var controller = Controller(new UiWorkspaceStore(settings, directory.FilePath(string.Empty)));
        controller.Open(path);
        controller.Update();

        controller.SetSize(800, 600);
        controller.SetData("{ \"A\": 1 }");
        controller.Session!.Select(controller.Session.Tree.Named("go"));
        controller.Update();

        Assert.Equal(Source, File.ReadAllText(path));
        Assert.False(controller.Session.IsDirty);
        Assert.NotNull(stored());
        Assert.Single(Directory.EnumerateFiles(directory.FilePath(string.Empty)));
    }

    /// <summary>Stale and hostile stored entries are cleaned or ignored while the document opens normally.</summary>
    [Fact]
    public void View_ToleratesStaleEntries()
    {
        var (settings, _, seed) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        seed("""
            {"a.ui":{"Width":-4,"Height":99999999,"Zoom":1e9,"Collapsed":["/Gone[0]",null,"junk"],
              "Selected":["/UI[0]/Nope[3]","/UI[0]/VisualElement[0]"],"Data":null}}
            """);

        using var controller = Controller(store);
        controller.Open(path);
        controller.Update();

        Assert.Equal((16, 8192), (controller.Preview!.Width, controller.Preview.Height));
        Assert.Equal(8f, controller.View.Zoom, 0.001f);
        Assert.Equal(controller.Session!.Tree.Named("root"), Assert.Single(controller.Session.Selection));
        Assert.Equal(string.Empty, controller.Preview.DataJson);
    }

    /// <summary>Hierarchy collapse state maps to paths and back, and unknown paths do nothing.</summary>
    [Fact]
    public void Hierarchy_CollapsedRowsRoundTripThroughPaths()
    {
        var tree = UiSourceTree.Parse(Source);
        var group = tree.Named("group");
        var model = new UiHierarchyModel();

        Assert.Empty(model.CollapsedPaths(tree));
        model.Restore(tree, ["/Gone[1]", UiNodePath.Of(tree.Find(group)!), UiNodePath.Of(tree.Find(tree.Named("a"))!)]);

        Assert.Equal([UiNodePath.Of(tree.Find(group)!)], model.CollapsedPaths(tree));
    }

    /// <summary>Without a project identity the store writes nothing harmful, and a different project or settings is a different store.</summary>
    [Fact]
    public void Store_KeysByProjectRelativePathAndMatchesItsInputs()
    {
        var (settings, _, _) = MemorySettings();
        var root = directory.FilePath("proj");
        var store = new UiWorkspaceStore(settings, root);

        Assert.Equal("Assets/UI/a.ui", store.KeyOf(Path.Combine(root, "Assets", "UI", "a.ui")));
        var outside = Path.Combine(directory.FilePath("elsewhere"), "b.ui");
        Assert.Equal(outside.Replace('\\', '/'), store.KeyOf(outside));
        Assert.True(store.Matches(settings, root));
        Assert.False(store.Matches(settings, directory.FilePath("other")));
        Assert.False(store.Matches(Substitute.For<IEditorSettings>(), root));

        var unbound = Substitute.For<IEditorSettings>();
        unbound.Write(default!, default!, default, default).ReturnsForAnyArgs(new SettingsChange(false, null, "no project"));
        var lonely = new UiWorkspaceStore(unbound, null);
        lonely.Save("/x/a.ui", new UiDocumentView());
        Assert.Null(lonely.Load("/x/a.ui"));
    }

    /// <summary>Save, Don't Save and Cancel decide what happens to a dirty document when another one is opened.</summary>
    [Fact]
    public void Open_WhileDirtyAsksTheHost()
    {
        var first = directory.Write("a.ui", Source);
        var second = directory.Write("b.ui", Source);
        using var controller = Controller();
        Action<bool>? answer = null;
        var asked = 0;
        controller.ConfirmReplace = (_, decide) =>
        {
            asked++;
            answer = decide;
        };
        controller.Open(first);
        var session = controller.Session!;
        session.SetAttribute(session.Tree.Named("go"), "class", "x");

        Assert.False(controller.Open(second));
        Assert.Equal(1, asked);
        Assert.Same(session, controller.Session);
        Assert.Null(controller.Notice);

        answer!(false);
        Assert.Same(session, controller.Session);
        Assert.True(session.IsDirty);

        controller.Open(second);
        Assert.Equal(2, asked);
        answer!(true);
        Assert.EndsWith("b.ui", controller.Session!.Path, StringComparison.Ordinal);
        Assert.Equal(Source, File.ReadAllText(first));
    }

    /// <summary>A save the host does first decides: written edits survive on disk, and a failed save keeps the document.</summary>
    [Fact]
    public void Open_WhileDirtySavesOrKeepsTheDocument()
    {
        var first = directory.Write("a.ui", Source);
        var second = directory.Write("b.ui", Source);
        using var controller = Controller();
        controller.ConfirmReplace = (session, decide) => decide(controller.TrySave(out _));
        controller.Open(first);
        var session = controller.Session!;
        session.SetAttribute(session.Tree.Named("go"), "class", "saved");

        controller.Open(second);

        Assert.EndsWith("b.ui", controller.Session!.Path, StringComparison.Ordinal);
        Assert.Contains("class=\"saved\"", File.ReadAllText(first), StringComparison.Ordinal);

        var other = controller.Session;
        other.SetAttribute(other.Tree.Named("go"), "class", "unsaved");
        File.WriteAllText(second, Source.Replace("Go", "Gone", StringComparison.Ordinal));
        controller.Update(checkNow: true);

        controller.Open(first);

        Assert.Same(other, controller.Session);
        Assert.True(other.IsDirty);
    }

    /// <summary>Creating a document while dirty asks too, and a second request replaces the first while the question is open.</summary>
    [Fact]
    public void Create_WhileDirtyAsksAndTheLastRequestWins()
    {
        var first = directory.Write("a.ui", Source);
        using var controller = Controller();
        Action<bool>? answer = null;
        var asked = 0;
        controller.ConfirmReplace = (_, decide) =>
        {
            asked++;
            answer = decide;
        };
        controller.Open(first);
        controller.Session!.SetAttribute(controller.Session.Tree.Named("go"), "class", "x");

        Assert.False(controller.Create(directory.FilePath("n1.ui")));
        Assert.False(controller.Open(directory.Write("b.ui", Source)));
        Assert.False(controller.Create(directory.FilePath("n2.ui")));
        Assert.Equal(1, asked);
        answer!(true);

        Assert.EndsWith("n2.ui", controller.Session!.Path, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.FilePath("n1.ui")));
    }

    /// <summary>An answer that arrives after the document was dropped or replaced does not open anything stale.</summary>
    [Fact]
    public void Open_IgnoresAnAnswerForAnotherDocument()
    {
        var first = directory.Write("a.ui", Source);
        using var controller = Controller();
        Action<bool>? answer = null;
        controller.ConfirmReplace = (_, decide) => answer = decide;
        controller.Open(first);
        controller.Session!.SetAttribute(controller.Session.Tree.Named("go"), "class", "x");
        controller.Open(directory.Write("b.ui", Source));

        controller.Discard();
        controller.Open(directory.Write("c.ui", Source));
        answer!(true);

        Assert.EndsWith("c.ui", controller.Session!.Path, StringComparison.Ordinal);
    }
}
