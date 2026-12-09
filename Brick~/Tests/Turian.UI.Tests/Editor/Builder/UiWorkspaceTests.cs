using Gaya.Sdk;

namespace Turian.Tests;

/// <summary>Per-document view state in the workspace, stable element paths and the diagnostics strip.</summary>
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

    /// <summary>A fixed zoom centers the image in the area, zero fits it, and an empty image has no size.</summary>
    [Fact]
    public void CanvasGeometry_PlacesAtAFixedZoomOrFits()
    {
        var area = new Rect(10, 20, 400, 300);

        var scaled = UiCanvasGeometry.Place(400, 200, area, 0.5f, Vector2.Zero);
        var fitted = UiCanvasGeometry.Place(800, 600, area, 0f, new Vector2(50, 50));

        Assert.Equal((110f, 120f, 200f, 100f), (scaled.X, scaled.Y, scaled.W, scaled.H));
        Assert.Equal((400f, 300f), (fitted.W, fitted.H));
        Assert.Equal(0f, UiCanvasGeometry.Place(0, 0, area, 2f, Vector2.Zero).W, 0.001f);
    }

    /// <summary>The view lives only in the workspace state: the document bytes and the project files never change.</summary>
    [Fact]
    public void View_NeverTouchesTheDocument()
    {
        var (settings, stored, _) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, () => store);
        views.Sync();

        views.SetSize(800, 600);
        views.SetData("{ \"A\": 1 }");
        session.Select(session.Tree.Named("go"));
        views.Sync();

        Assert.True(views.IsRestored);
        Assert.Equal(Source, File.ReadAllText(path));
        Assert.False(session.IsDirty);
        Assert.NotNull(stored());
        Assert.Single(Directory.EnumerateFiles(directory.FilePath(string.Empty)));
    }

    /// <summary>Without a store nothing is restored or written, and the view still changes.</summary>
    [Fact]
    public void View_WithoutAStoreStaysInMemory()
    {
        var session = UiBuilderSession.Open(directory.Write("a.ui", Source));
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, static () => null);

        views.SetZoom(2f);
        views.SetCollapsed(["/UI[0]"]);
        views.Sync();
        views.Remember();

        Assert.False(views.IsRestored);
        Assert.Equal(2f, views.View.Zoom, 0.001f);
        Assert.Equal(["/UI[0]"], views.View.Collapsed);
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
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, () => store);

        views.Sync();

        Assert.Equal((16, 8192), (preview.Width, preview.Height));
        Assert.Equal(8f, views.View.Zoom, 0.001f);
        Assert.Equal(session.Tree.Named("root"), Assert.Single(session.Selection));
        Assert.Equal(string.Empty, preview.DataJson);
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

    /// <summary>Source problems come first; the preview's duplicate parse error is dropped, warnings are kept.</summary>
    [Fact]
    public void DiagnosticsList_MergesSourceAndPreviewProblems()
    {
        var path = directory.Write("a.ui", "<UI><Style src=\"gone.pss\" /><VisualElement /></UI>");
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        preview.Update();

        var clean = UiDiagnosticsList.Collect(session, preview);
        Assert.Equal(UiPreviewSeverity.Warning, Assert.Single(clean).Severity);

        session.SetSource("<UI>\n<VisualElement>\n</UI>");
        preview.Update();
        var broken = UiDiagnosticsList.Collect(session, preview);

        Assert.NotEmpty(broken);
        Assert.All(broken, static line => Assert.Equal(UiPreviewSeverity.Error, line.Severity));
        Assert.Equal(session.Diagnostics.Count, broken.Count);
        Assert.Equal(session.Diagnostics[0].ToString(), broken[0].Text);
        Assert.Empty(UiDiagnosticsList.Collect(UiBuilderSession.CreateInMemory("<UI><VisualElement/></UI>"), null));
    }
}
