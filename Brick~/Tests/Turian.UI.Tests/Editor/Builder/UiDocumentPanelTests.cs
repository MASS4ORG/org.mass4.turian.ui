namespace Turian.Tests;

/// <summary>The Hierarchy and Canvas panels of UI documents, drawn headlessly.</summary>
public sealed class UiDocumentPanelTests : IDisposable
{
    const string Document = """
        <UI>
          <Style src="gone.pss" />
          <VisualElement name="root" style="flex-grow: 1">
            <Label name="title" text="Hello" />
            <Button name="go">Go</Button>
          </VisualElement>
        </UI>
        """;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    AssetWorkspace Workspace => project.Workspace;

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    static string Rows(UiWorkspaceDocument document) =>
        string.Join(',', document.Hierarchy.Rows.Select(static r => r.Label));

    /// <summary>Each panel draws its own document, and a selection in one tree selects in that document only.</summary>
    [Fact]
    public void HierarchyPanelsBindToTheirOwnDocument()
    {
        var (first, one, _) = project.Open("a.ui", Document);
        var (_, two, _) = project.Open("b.ui", UiDocumentProject.Source);
        var left = new UiHierarchyPanel(Workspace, one.Id);
        var right = new UiHierarchyPanel(Workspace, two.Id);
        Workspace.Activate(first);

        driver.Draw(left);
        driver.Draw(right);

        Assert.NotEqual(Rows(one), Rows(two));
        var title = one.Session.Tree.Named("title");
        one.Hierarchy.State.Select(UiHierarchyModel.RowId(title), [.. one.Hierarchy.Rows.Select(static r => r.Id)]);
        driver.Draw(left);
        driver.Draw(left);

        Assert.Equal([title], one.Session.Selection);
        Assert.Empty(two.Session.Selection);
        Assert.Same(one, Assert.IsType<UiElementSubject>(project.Selection.SelectedObject).Document);
    }

    /// <summary>Each Canvas draws and changes only its own document's view, whichever document is active.</summary>
    [Fact]
    public void CanvasPanelsBindToTheirOwnDocument()
    {
        var (first, one, _) = project.Open("a.ui", Document);
        var (_, two, _) = project.Open("b.ui", UiDocumentProject.Source);
        var left = new UiCanvasPanel(Workspace, one.Id);
        var right = new UiCanvasPanel(Workspace, two.Id);
        Workspace.Activate(first);
        var untouched = (one.Views.View.Width, one.Views.View.Height);

        driver.Draw(left);
        driver.Click(right, "ui/size");

        Assert.Equal((800, 600), (two.Views.View.Width, two.Views.View.Height));
        Assert.Equal(untouched, (one.Views.View.Width, one.Views.View.Height));
        Assert.False(one.Session.IsDirty);
        Assert.False(two.Session.IsDirty);
    }

    /// <summary>Clicking an element in the preview selects it, control adds to it and empty space clears it.</summary>
    [Fact]
    public void TheCanvasPicksElements()
    {
        const string boxes = """
            <UI>
              <VisualElement name="one" style="width: 300px; height: 80px" />
              <VisualElement name="two" style="width: 300px; height: 80px" />
            </UI>
            """;
        var (_, document, _) = project.Open("a.ui", boxes);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        driver.Draw(panel);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / document.Preview.Width;
        var (one, two) = (document.Session.Tree.Named("one"), document.Session.Tree.Named("two"));
        Vector2 Over(UiNodeId id)
        {
            var rect = document.Preview.RectsOf(id)[0];
            return new Vector2(surface.X + (rect.X + rect.W / 2) * scale, surface.Y + (rect.Y + rect.H / 2) * scale);
        }

        driver.Click(panel, Over(one));
        Assert.Equal([one], document.Session.Selection);

        driver.Input.IsKeyDown(GKey.LeftControl).Returns(true);
        driver.Click(panel, Over(two));
        Assert.Equal([one, two], document.Session.Selection);
        var empty = new Vector2(surface.X + surface.W - 2, surface.Y + surface.H - 2);
        driver.Click(panel, empty);
        Assert.Equal([one, two], document.Session.Selection);
        driver.Input.IsKeyDown(GKey.LeftControl).Returns(false);

        driver.Input.MousePosition.Returns(Over(one));
        driver.Draw(panel);
        driver.Click(panel, empty);

        Assert.Empty(document.Session.Selection);
    }

    /// <summary>The toolbar changes the view, undoes, redoes and saves the panel's document.</summary>
    [Fact]
    public void TheToolbarActsOnItsDocument()
    {
        var (tab, document, path) = project.Open("a.ui", Document);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", "x");

        driver.Click(panel, "ui/undo");
        Assert.False(tab.IsDirty);
        driver.Click(panel, "ui/redo");
        Assert.True(tab.IsDirty);
        driver.Click(panel, "ui/size");
        driver.Click(panel, "ui/zoom");
        Assert.Equal((800, 600), (document.Views.View.Width, document.Views.View.Height));
        Assert.Equal(0.5f, document.Views.View.Zoom, 0.001f);
        driver.Click(panel, "ui/save");

        Assert.False(tab.IsDirty);
        Assert.Contains("class=\"x\"", File.ReadAllText(path), StringComparison.Ordinal);
    }

    /// <summary>The data editor opens under the preview and seeds and clears the sample data.</summary>
    [Fact]
    public void TheDataEditorSeedsAndClears()
    {
        var (_, document, _) = project.Open("a.ui", Document.Replace("Hello", "{Title}", StringComparison.Ordinal));
        var panel = new UiCanvasPanel(Workspace, document.Id);

        driver.Click(panel, "ui/data");
        Assert.True(panel.DataOpen);
        driver.Click(panel, "ui/data/seed");
        Assert.Contains("Title", document.Preview.DataJson, StringComparison.Ordinal);
        driver.Click(panel, "ui/data/clear");
        Assert.Empty(document.Preview.DataJson);
        driver.Click(panel, "ui/data/body");
        driver.Input.GetTypedCharacters().Returns("{");
        driver.Draw(panel);
        driver.Input.GetTypedCharacters().Returns(string.Empty);
        driver.Draw(panel);
        Assert.Equal("{", document.Preview.DataJson);
        panel.ToggleData();
        Assert.False(panel.DataOpen);
    }

    /// <summary>A conflict banner overwrites or reloads, and a deleted source can only be overwritten.</summary>
    [Fact]
    public void ConflictBannersResolveTheConflict()
    {
        var (tab, document, path) = project.Open("a.ui", Document);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        var outside = Document.Replace("Hello", "Outside", StringComparison.Ordinal);
        document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", "x");
        File.WriteAllText(path, outside);
        driver.Draw(panel);

        driver.Click(panel, "ui/banner0/action0");
        Assert.False(tab.IsDirty);
        Assert.Contains("Outside", document.Session.Source, StringComparison.Ordinal);

        document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", "y");
        File.WriteAllText(path, Document);
        driver.Draw(panel);
        driver.Click(panel, "ui/banner0/action1");
        Assert.False(tab.IsDirty);
        Assert.Contains("class=\"y\"", File.ReadAllText(path), StringComparison.Ordinal);

        File.Delete(path);
        driver.Draw(panel);
        driver.Draw(panel);
        Assert.False(driver.Shows("ui/banner0/action1"));
        driver.Click(panel, "ui/banner0/action0");
        Assert.True(File.Exists(path));
    }

    /// <summary>A reload notice is dismissed, and the diagnostics strip opens to list every problem.</summary>
    [Fact]
    public void NoticesAndDiagnosticsCanBeOpenedAndDismissed()
    {
        var (_, document, path) = project.Open("a.ui", Document);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        File.WriteAllText(path, Document.Replace("Hello", "Outside", StringComparison.Ordinal));
        driver.Draw(panel);

        driver.Click(panel, "ui/banner0/action0");
        Assert.Empty(document.Banners);

        Assert.NotEmpty(document.Diagnostics);
        Assert.False(driver.Shows("ui/diagnostics/line0"));
        driver.Click(panel, "ui/diagnostics/toggle");
        Assert.True(driver.Shows("ui/diagnostics/line0"));
    }

    /// <summary>Read-only, malformed and zoomed documents draw without errors.</summary>
    [Fact]
    public void ReadOnlyMalformedAndZoomedDocumentsDraw()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (_, readOnly, _) = locked.Open("a.ui", Document);
        driver.Draw(new UiCanvasPanel(locked.Workspace, readOnly.Id));
        driver.Draw(new UiHierarchyPanel(locked.Workspace, readOnly.Id));
        Assert.True(driver.Shows("ui/hierarchy"));

        var (_, broken, _) = project.Open("b.ui", "<UI>\n<VisualElement>\n</UI>");
        var panel = new UiCanvasPanel(Workspace, broken.Id);
        broken.Views.SetZoom(2f);
        driver.Draw(panel);
        driver.Draw(panel);

        Assert.NotEmpty(broken.Session.Diagnostics);
    }

    /// <summary>A panel of a closed document draws nothing.</summary>
    [Fact]
    public void AClosedDocumentDrawsNothing()
    {
        var (tab, document, _) = project.Open("a.ui", Document);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        Workspace.Close(tab);

        driver.Draw(panel);

        Assert.False(driver.Shows("ui/hierarchy"));
    }

    /// <summary>
    /// A dirty tab left from an earlier build of the brick says so, and the Canvas saves it and opens it anew.
    /// </summary>
    [Fact]
    public void AnOutdatedDocumentCanBeSavedAndReopened()
    {
        project.Registration.Dispose();
        var earlier = project.Registry.Add(new OutdatedKind());
        var path = project.Write("a.ui").Path;
        var tab = Workspace.Open(path)!;
        var outdated = (OutdatedDocument)tab.Document!;
        earlier.Dispose();
        project.Registry.Add(new UiDocumentKind(project.Host));
        var hierarchy = new UiHierarchyPanel(Workspace, tab.Id);
        var canvas = new UiCanvasPanel(Workspace, tab.Id);

        driver.Draw(hierarchy);
        Assert.True(driver.Shows("ui/outdated"));
        Assert.False(driver.Shows("ui/outdated/reopen"));
        outdated.Fails = true;
        driver.Click(canvas, "ui/outdated/reopen");
        Assert.Same(tab, Assert.Single(Workspace.Documents));

        outdated.Fails = false;
        driver.Click(canvas, "ui/outdated/reopen");

        Assert.True(outdated.Disposed);
        Assert.IsType<UiWorkspaceDocument>(Assert.Single(Workspace.Documents).Document);
    }

    sealed class OutdatedKind : IWorkspaceDocumentKind
    {
        public string Id => UiDocumentKind.KindId;

        public string Title => "Earlier UI";

        public bool CanOpen(string sourcePath) => true;

        public IWorkspaceDocument Open(DocumentOpenContext context) => new OutdatedDocument(context);
    }

    // Stays dirty until saved, as a document with edits does when its brick is rebuilt.
    sealed class OutdatedDocument(DocumentOpenContext context) : IWorkspaceDocument
    {
        public bool Fails { get; set; }

        public bool Disposed { get; private set; }

        public string Id => context.AssetId.ToString();

        public string Kind => UiDocumentKind.KindId;

        public string Title => "a";

        public string? SourcePath => context.SourcePath;

        public bool IsDirty { get; private set; } = true;

        public bool IsReadOnly => false;

        public string? Conflict => null;

        public event Action? Changed;

        public DocumentSaveResult Save(bool overwrite = false)
        {
            if (Fails)
            {
                return DocumentSaveResult.Failed("locked");
            }

            IsDirty = false;
            Changed?.Invoke();
            return DocumentSaveResult.Saved;
        }

        public void Reload() => IsDirty = false;

        public void Dispose() => Disposed = true;
    }
}
