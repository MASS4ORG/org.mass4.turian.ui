using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>
/// The open UI tabs as the Scene and Game views see them: published unsaved sources and the selection to outline, picks
/// that select elements or scene nodes, and the positions that tie the runtime's elements to the source's.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiViewportPreviewPublisherTests : IDisposable
{
    readonly UiDocumentProject project = new();

    /// <summary>Starts with nothing published.</summary>
    public UiViewportPreviewPublisherTests() => UiViewportPreview.Clear();

    /// <inheritdoc />
    public void Dispose()
    {
        UiViewportPreview.Clear();
        project.Dispose();
    }

    static void Edit(UiWorkspaceDocument document, string value) =>
        Assert.True(document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", value));

    static (int Line, int Column) KeyOf(UiWorkspaceDocument document, string name)
    {
        var element = document.Session.Tree.Named(name);
        return UiSourcePositions.Index(document.Session.Tree).Single(pair => pair.Value.Id == element).Key;
    }

    static string ClassOf(UiDocument? document) => string.Join(" ", document!.Find("title")!.Classes);

    static Guid IdOf(UiWorkspaceDocument document) => Guid.Parse(document.Id);

    static UiPreviewDocument? Previewed(UiWorkspaceDocument document) =>
        UiViewportPreview.Current is { } state && state.Documents.TryGetValue(IdOf(document), out var found)
            ? found
            : null;

    /// <summary>Every dirty tab is previewed, whichever tab is active, and saving or closing one drops its entry.</summary>
    [Fact]
    public void EveryDirtyTabIsPreviewedWhileAnotherTabIsActive()
    {
        var (first, one, _) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");
        var (_, clean, _) = project.Open("c.ui");
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        Edit(one, "first");
        Edit(two, "second");
        var scene = project.Workspace.NewScene();

        Assert.Same(scene, project.Workspace.Active);
        Assert.Equal("first", ClassOf(Previewed(one)!.Document));
        Assert.Equal("second", ClassOf(Previewed(two)!.Document));
        Assert.Null(Previewed(clean));

        Assert.True(project.Workspace.Save(first).Succeeded);
        Assert.Null(Previewed(one));
        Assert.Equal("second", ClassOf(Previewed(two)!.Document));

        Edit(clean, "third");
        Assert.Equal("third", ClassOf(Previewed(clean)!.Document));
        Assert.True(project.Workspace.Close(second));
        Assert.Null(Previewed(two));
        Assert.Equal("third", ClassOf(Previewed(clean)!.Document));
    }

    /// <summary>The outline follows the document last active, and activating another tab moves it.</summary>
    [Fact]
    public void TheOutlineFollowsTheDocumentLastActive()
    {
        var (first, one, _) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        one.Session.Select(one.Session.Tree.Named("go"));
        two.Session.Select(two.Session.Tree.Named("other"));

        var owner = UiViewportPreview.Current!.Owner!;
        Assert.Equal(IdOf(two), owner.DocumentId);
        Assert.Equal(KeyOf(two, "other"), Assert.Single(owner.SelectedKeys));

        project.Workspace.Activate(first);
        owner = UiViewportPreview.Current!.Owner!;
        Assert.Equal(IdOf(one), owner.DocumentId);
        Assert.Equal(KeyOf(one, "go"), Assert.Single(owner.SelectedKeys));

        project.Workspace.NewScene();
        Assert.Equal(IdOf(one), UiViewportPreview.Current!.Owner!.DocumentId);

        project.Workspace.Activate(second);
        owner = UiViewportPreview.Current!.Owner!;
        Assert.Equal(IdOf(two), owner.DocumentId);
        Assert.Equal(KeyOf(two, "other"), Assert.Single(owner.SelectedKeys));

        two.Session.Select(two.Session.Tree.Named("go"));
        Assert.Equal(KeyOf(two, "go"), Assert.Single(UiViewportPreview.Current!.Owner!.SelectedKeys));
    }

    /// <summary>Undo and redo publish the document they restore, and a clean document publishes none.</summary>
    [Fact]
    public void UndoRedoAndSaveChangeWhatIsPublished()
    {
        var (tab, document, _) = project.Open("a.ui");
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        Assert.Null(Previewed(document));

        Edit(document, "one");
        var one = Previewed(document)!;
        Edit(document, "two");
        var two = Previewed(document)!;
        Assert.NotSame(one.Document, two.Document);
        Assert.NotEqual(one.Version, two.Version);
        Assert.Equal("two", ClassOf(two.Document));

        Assert.True(document.Session.Undo());
        Assert.True(Previewed(document) is null || ClassOf(Previewed(document)!.Document) != "two");

        document.Session.Redo();
        Assert.Equal("two", ClassOf(Previewed(document)!.Document));

        Assert.True(project.Workspace.Save(tab).Succeeded);
        Assert.Null(Previewed(document));
        Assert.Equal(IdOf(document), UiViewportPreview.Current!.Owner!.DocumentId);

        Assert.True(document.Session.Undo());
        Assert.NotEqual("two", ClassOf(Previewed(document)!.Document));

        Assert.True(document.Session.Redo());
        Assert.Null(Previewed(document));
    }

    /// <summary>Selecting does not change a published document, so its renderer is kept.</summary>
    [Fact]
    public void SelectionChangesKeepThePublishedDocument()
    {
        var (_, document, _) = project.Open("a.ui");
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        Edit(document, "one");
        var before = Previewed(document)!;
        var keys = UiViewportPreview.Current!.Owner!.SelectedKeys;

        document.Session.Select(document.Session.Tree.Named("go"));

        Assert.Same(before.Document, Previewed(document)!.Document);
        Assert.NotEqual(keys, UiViewportPreview.Current!.Owner!.SelectedKeys);
    }

    /// <summary>Source that does not parse keeps the last good document, and a document never parsed keeps the saved one.</summary>
    [Fact]
    public void SourceThatDoesNotParseKeepsTheLastGoodDocument()
    {
        var source = """<UI><VisualElement name="root"><Label name="title" text="Hi" /><Repeat name="rep" items="{Rows}"><Label text="x" /></Repeat></VisualElement></UI>""";
        var (_, document, _) = project.Open("a.ui", source);
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        var rep = document.Session.Tree.Named("rep");

        Assert.True(document.Session.SetAttribute(rep, "items", "plain"));
        Assert.True(document.IsDirty);
        Assert.Null(Previewed(document));

        Assert.True(document.Session.SetAttribute(rep, "items", "{Other}"));
        var good = Previewed(document)!.Document;
        Assert.NotNull(good);

        Assert.True(document.Session.SetAttribute(rep, "items", "still plain"));
        Assert.Same(good, Previewed(document)!.Document);
    }

    /// <summary>Closing the last tab and disposing withdraw the state.</summary>
    [Fact]
    public void ClosingTheTabAndDisposingWithdrawTheState()
    {
        var (tab, document, _) = project.Open("a.ui");
        var publisher = new UiViewportPreviewPublisher(project.Workspace);
        Edit(document, "one");
        Assert.NotNull(UiViewportPreview.Current);

        Assert.True(project.Workspace.Close(tab));
        Assert.Null(UiViewportPreview.Current);
        Assert.True(document.IsDisposed);

        var (_, second, _) = project.Open("b.ui");
        Edit(second, "two");
        Assert.NotNull(UiViewportPreview.Current);
        publisher.Dispose();
        publisher.Dispose();
        Assert.Null(UiViewportPreview.Current);
        publisher.Update();
        Assert.Null(UiViewportPreview.Current);
    }

    /// <summary>A published state that is not the publisher's own is left alone when it withdraws.</summary>
    [Fact]
    public void AnotherPublishersStateIsNotWithdrawn()
    {
        project.Open("a.ui");
        var publisher = new UiViewportPreviewPublisher(project.Workspace);
        var other = new UiViewportPreviewState(new Dictionary<Guid, UiPreviewDocument>());
        UiViewportPreview.Set(other);

        publisher.Dispose();

        Assert.Same(other, UiViewportPreview.Current);
    }

    /// <summary>A pick selects the element like a Canvas click, with Additive and Toggle, and shows it in the Inspector.</summary>
    [Fact]
    public void APickSelectsLikeTheCanvas()
    {
        var (_, document, _) = project.Open("a.ui");
        var title = KeyOf(document, "title");
        var other = KeyOf(document, "other");
        var go = KeyOf(document, "go");
        var picker = Picker(Hit(IdOf(document), title));

        Assert.True(picker.TryPick(Pick()));
        Assert.Equal(["title"], Names(document));
        Assert.Contains(project.Selection.Selection.Objects, SubjectOf(document));

        picker = Picker(Hit(IdOf(document), other));
        Assert.True(picker.TryPick(Pick(additive: true)));
        Assert.Equal(["title", "other"], Names(document));

        Assert.True(picker.TryPick(Pick(additive: true)));
        Assert.Equal(["title", "other"], Names(document));

        Assert.True(picker.TryPick(Pick(toggle: true)));
        Assert.Equal(["title"], Names(document));

        Assert.True(picker.TryPick(Pick(toggle: true)));
        Assert.Equal(["title", "other"], Names(document));

        picker = Picker(Hit(IdOf(document), go));
        Assert.True(picker.TryPick(Pick()));
        Assert.Equal(["go"], Names(document));
    }

    /// <summary>
    /// A pick in a document whose tab is open but not active selects there, shows the element in the Inspector with its
    /// own history, owns the outline, and leaves the active tab alone; activating the tab shows the selection again.
    /// </summary>
    [Fact]
    public void APickInAnInactiveTabSelectsThereWithoutActivatingIt()
    {
        var (first, document, _) = project.Open("a.ui");
        var (_, other, _) = project.Open("b.ui");
        using var publisher = new UiViewportPreviewPublisher(project.Workspace);
        var scene = project.Workspace.NewScene();
        var picker = new UiViewportPicker(project.Workspace, project.Selection, publisher,
            Hit(IdOf(document), KeyOf(document, "go")));
        Assert.Equal(IdOf(other), UiViewportPreview.Current!.Owner!.DocumentId);

        Assert.True(picker.TryPick(Pick()));

        Assert.Same(scene, project.Workspace.Active);
        Assert.Equal(["go"], Names(document));
        var subject = Assert.IsType<UiElementSubject>(Assert.Single(project.Selection.Selection.Objects));
        Assert.Same(document, subject.Document);
        Assert.Same(first.History, subject.History);
        Assert.Equal(IdOf(document), UiViewportPreview.Current!.Owner!.DocumentId);
        Assert.Equal(KeyOf(document, "go"), Assert.Single(UiViewportPreview.Current.Owner.SelectedKeys));

        project.Selection.ClearSelection();
        project.Workspace.Activate(first);
        document.BeginFrame();

        Assert.Equal(["go"], Names(document));
        Assert.Contains(project.Selection.Selection.Objects, SubjectOf(document));
    }

    /// <summary>A pick in a document that no tab holds selects the panel's scene node, as the Scene pick would.</summary>
    [Fact]
    public void APickInADocumentWithoutATabSelectsThePanelNode()
    {
        var (_, document, _) = project.Open("a.ui");
        var node = new Node { Name = "Panel" };
        var picker = Picker(Hit(Guid.NewGuid(), KeyOf(document, "go"), node));

        Assert.True(picker.TryPick(Pick()));
        Assert.Same(node, project.Selection.SelectedNode);
        Assert.Empty(document.Session.Selection);

        var second = new Node { Name = "Second" };
        Assert.True(Picker(Hit(Guid.NewGuid(), (1, 1), second)).TryPick(Pick(additive: true)));
        Assert.Equal(2, project.Selection.SelectedNodes.Count);

        Assert.True(Picker(Hit(Guid.NewGuid(), (1, 1), second)).TryPick(Pick(toggle: true)));
        Assert.Same(node, Assert.Single(project.Selection.SelectedNodes));

        Assert.True(Picker(Hit(Guid.NewGuid(), (1, 1), second)).TryPick(Pick()));
        Assert.Same(second, Assert.Single(project.Selection.SelectedNodes));
    }

    /// <summary>A key the open document cannot map falls back to the panel node; with no node it is not handled.</summary>
    [Fact]
    public void AKeyTheDocumentCannotMapFallsBackToTheNode()
    {
        var (_, document, _) = project.Open("a.ui");
        var node = new Node { Name = "Panel" };

        Assert.True(Picker(Hit(IdOf(document), (999, 999), node)).TryPick(Pick()));
        Assert.Same(node, project.Selection.SelectedNode);
        Assert.False(Picker(Hit(IdOf(document), (999, 999))).TryPick(Pick()));
        Assert.Empty(document.Session.Selection);
    }

    /// <summary>Nothing hit, a missing or foreign presenter, and a missing selection are left to the view.</summary>
    [Fact]
    public void APickWithoutAHitIsNotHandled()
    {
        project.Open("a.ui");

        Assert.False(new UiViewportPicker(project.Workspace, project.Selection, null, Miss).TryPick(Pick()));
        Assert.False(new UiViewportPicker(project.Workspace, project.Selection).TryPick(Pick()));
        Assert.False(new UiViewportPicker(project.Workspace, project.Selection).TryPick(Pick() with { Presenter = "x" }));
        Assert.False(new UiViewportPicker(project.Workspace, null, null, Hit(Guid.NewGuid(), (1, 1), new Node()))
            .TryPick(Pick()));
        Assert.Empty(project.Selection.Selection.Objects);
    }

    /// <summary>Locked panel hits fall through without changing document or node selection.</summary>
    [Fact]
    public void LockedPanelHitsFallThrough()
    {
        var (_, document, _) = project.Open("a.ui");
        var node = new Node();
        var view = new SceneViewSettings();
        view.SetLocked(node, true);
        var pick = Pick() with { CanSelectNode = view.CanSelect };

        Assert.False(Picker(Hit(IdOf(document), KeyOf(document, "title"), node)).TryPick(pick));
        Assert.False(Picker(Hit(Guid.NewGuid(), (1, 1), node)).TryPick(pick));
        Assert.Empty(document.Session.Selection);
        Assert.Empty(project.Selection.Selection.Objects);
    }

    /// <summary>A read-only document still selects, and selecting is no edit.</summary>
    [Fact]
    public void ReadOnlyDocumentsStillSelect()
    {
        using var locked = new UiDocumentProject(readOnly: static _ => true);
        var (_, readOnly, _) = locked.Open("a.ui");
        Assert.True(readOnly.IsReadOnly);
        var picker = new UiViewportPicker(locked.Workspace, locked.Selection, null,
            Hit(IdOf(readOnly), KeyOf(readOnly, "title")));

        Assert.True(picker.TryPick(Pick()));

        Assert.Equal(["title"], Names(readOnly));
        Assert.False(readOnly.IsDirty);
    }

    /// <summary>The plugin's lifetime publishes the open tabs and registers its picker, and ends both.</summary>
    [Fact]
    public void TheLiveLifetimePublishesAndRegistersThePicker()
    {
        var (_, document, _) = project.Open("a.ui");
        Edit(document, "one");
        var catalog = new ViewportPickerCatalog();
        using var build = new BuildManager(new BuildAppSettings(), NullLogger.Instance);
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), project.Settings, build);
        importer.StopMonitoring();
        using var creation = new AssetCreationCatalog(new AssetFileSystem(project.Settings, importer),
            project.Settings, build, NullLogger.Instance);
        using var services = new ServiceCollection().AddSingleton(project.Assets).AddSingleton(project.Settings)
            .AddSingleton(importer).AddSingleton(new WorkspaceDocumentKindRegistry())
            .AddSingleton(new InspectorSourceCatalog()).AddSingleton(creation).AddSingleton(project.Workspace)
            .AddSingleton(Substitute.For<IEditorSettings>()).AddSingleton(catalog).BuildServiceProvider();
        var context = new LivePluginContext(services, Substitute.For<IPanelRegistry>(),
            Substitute.For<ICommandRegistry>(), Substitute.For<IMenuRegistry>())
        {
            DocumentKinds = Substitute.For<IDocumentKindRegistry>(),
        };

        var lifetime = new UiLivePlugin().Activate(context);

        Assert.NotNull(Previewed(document));
        Assert.Equal(1, PickerCount(catalog));

        lifetime.Dispose();

        Assert.Null(UiViewportPreview.Current);
        Assert.Equal(0, PickerCount(catalog));
    }

    static int PickerCount(ViewportPickerCatalog catalog) =>
        ((System.Collections.ICollection)typeof(ViewportPickerCatalog)
            .GetField("pickers", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(catalog)!).Count;

    /// <summary>
    /// The positions the baked artifact keeps for each element of a saved document are the ones the source tree maps
    /// back to elements, whatever the line endings, so picking on a clean tab finds the right element.
    /// </summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void BakedPositionsMatchTheSessionTree(string newline)
    {
        var source = string.Join(newline,
            "<?xml version=\"1.0\"?>",
            "<UI xmlns=\"https://turian.mass4.org/ui\">",
            "  <!-- note -->",
            "  <Template name=\"Row\">",
            "    <Label name=\"inner\" text=\"x\" />",
            "  </Template>",
            "  <VisualElement name=\"root\">",
            "    <Label name=\"title\" text=\"Hello\" />",
            "    <Instance template=\"Row\" name=\"first\" />",
            "    <Repeat items=\"{Rows}\" as=\"row\"><Label name=\"row\" text=\"{row}\" /></Repeat>",
            "  </VisualElement>",
            "</UI>");
        var baked = UiDocument.FromJson(UiDocumentAsset.ParseText(source).ToJson());
        var tree = UiSourceTree.Parse(source);
        var index = UiSourcePositions.Index(tree);
        var elements = baked.Elements().Concat(baked.Templates.Values.SelectMany(static t => t.Root.DescendantsAndSelf()))
            .ToList();

        Assert.Equal(6, elements.Count);
        Assert.All(elements, element =>
        {
            Assert.True(index.TryGetValue((element.Line, element.Column), out var found), element.Tag);
            Assert.Equal(element.Tag, found.LocalName);
        });
    }

    UiViewportPicker Picker(UiViewportPicker.HitTester hit) => new(project.Workspace, project.Selection, null, hit);

    static UiViewportPicker.HitTester Hit(Guid id, (int Line, int Column) key, Node? node = null) =>
        (ViewportPick pick, out Guid documentId, out (int Line, int Column) hitKey, out Node? panelNode) =>
        {
            documentId = id;
            hitKey = key;
            panelNode = node;
            return true;
        };

    static bool Miss(ViewportPick pick, out Guid documentId, out (int Line, int Column) key, out Node? panelNode)
    {
        documentId = default;
        key = default;
        panelNode = null;
        return false;
    }

    static Predicate<object> SubjectOf(UiWorkspaceDocument document) =>
        selected => selected is UiElementSubject subject && ReferenceEquals(subject.Document, document);

    static ViewportPick Pick(bool additive = false, bool toggle = false) =>
        new(null!, new Vector2(10, 10), new Vector2(100, 100), ViewportPickSource.Scene, additive, toggle, null);

    static string[] Names(UiWorkspaceDocument document) =>
        [.. document.Session.Selection.Select(id => document.Session.Tree.Find(id)!.Attribute("name")!.Value)];
}
