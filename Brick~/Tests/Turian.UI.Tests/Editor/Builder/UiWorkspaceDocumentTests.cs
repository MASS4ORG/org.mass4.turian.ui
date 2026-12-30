namespace Turian.Tests;

/// <summary>UI documents as workspace tabs: independence, saving, conflicts, deletion, closing and restoring.</summary>
public sealed class UiWorkspaceDocumentTests : IDisposable
{
    readonly UiDocumentProject project = new();

    AssetWorkspace Workspace => project.Workspace;

    /// <inheritdoc />
    public void Dispose() => project.Dispose();

    static void Edit(UiWorkspaceDocument document, string value = "mine") =>
        Assert.True(document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", value));

    static string Changed(string source) => source.Replace("Hello", "Outside", StringComparison.Ordinal);

    /// <summary>Only .ui sources are claimed, whatever the case.</summary>
    [Theory]
    [InlineData("a.ui", true)]
    [InlineData("A.UI", true)]
    [InlineData("a.pss", false)]
    [InlineData("ui", false)]
    public void TheKindClaimsUiSources(string path, bool expected)
    {
        var kind = new UiDocumentKind(project.Host);

        Assert.Equal(expected, kind.CanOpen(path));
        Assert.Equal(("turian.ui", "UI Document"), (kind.Id, kind.Title));
    }

    /// <summary>Two open documents have their own session, dirty state, preview and undo history.</summary>
    [Fact]
    public void TwoDocumentsAreIndependent()
    {
        var (first, one, firstPath) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");

        Edit(one);

        Assert.NotSame(one.Session, two.Session);
        Assert.NotSame(one.Preview, two.Preview);
        Assert.Equal(("a", "turian.ui", firstPath), (first.Title, first.Kind, first.SourcePath));
        Assert.True(first.IsDirty);
        Assert.False(second.IsDirty);
        Assert.True(first.History.CanUndo);
        Assert.False(second.History.CanUndo);
        Assert.Same(first.History, one.Session.History);

        first.History.Undo();
        Assert.False(first.IsDirty);
        first.History.Redo();
        Assert.True(first.IsDirty);
        Assert.Equal(UiDocumentProject.Source, two.Session.Source);
    }

    /// <summary>A closed popup opens in the preview while it is selected, and closes when the selection leaves it.</summary>
    [Fact]
    public void AClosedPopupIsOpenOnlyWhileItIsSelected()
    {
        var (_, document, _) = project.Open("a.ui", """
            <UI>
              <VisualElement name="root" style="flex-grow: 1">
                <Label name="title" text="Hello" />
                <ModalPopup name="settings"><Label name="inside" text="Settings" /></ModalPopup>
              </VisualElement>
            </UI>
            """);
        var tree = document.Session.Tree;

        bool Shown(params UiNodeId[] selection)
        {
            document.Select(selection);
            document.BeginFrame();
            return document.Preview.RectsOf(tree.Named("inside")).Count > 0;
        }

        Assert.True(Shown(tree.Named("settings")));
        Assert.True(Shown(tree.Named("inside")));
        Assert.False(Shown(tree.Named("title")));
        Assert.True(Shown(tree.Named("settings")));
        Assert.False(Shown());
        Assert.False(document.IsDirty);
    }

    /// <summary>Saving writes one document and leaves the other dirty.</summary>
    [Fact]
    public void SaveWritesTheDocument()
    {
        var (first, one, path) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");
        Edit(one);
        Edit(two);
        var changes = 0;
        one.Changed += () => changes++;

        Assert.True(Workspace.Save(first).Succeeded);

        Assert.True(changes > 0);
        Assert.False(first.IsDirty);
        Assert.True(second.IsDirty);
        Assert.Contains("class=\"mine\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.True(first.Save().Succeeded);
    }

    /// <summary>A write that fails keeps the document dirty and is reported.</summary>
    [Fact]
    public void AFailedSaveStaysDirtyAndIsReported()
    {
        var (tab, document, path) = project.Open("a.ui");
        Assert.True(document.Session.SetSource("<UI a=\"\ud800\"/>"));

        var result = Workspace.Save(tab);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
        Assert.True(tab.IsDirty);
        Assert.Equal(UiDocumentProject.Source, File.ReadAllText(path));
        Assert.Single(project.Reported());
        Assert.False(Workspace.Close(tab, UnsavedChanges.Save));
        Assert.False(Workspace.SaveAll());
    }

    /// <summary>A file changed while dirty is a conflict that refuses saving until overwritten.</summary>
    [Fact]
    public void AnOutsideChangeConflictsAndOverwriteResolvesIt()
    {
        var (tab, document, path) = project.Open("a.ui");
        Edit(document);
        var changes = 0;
        tab.Changed += () => changes++;
        File.WriteAllText(path, Changed(UiDocumentProject.Source));

        document.BeginFrame();

        Assert.NotNull(tab.Conflict);
        Assert.True(changes > 0);
        Assert.Equal(UiBannerKind.Conflict, document.Banners[0].Kind);
        var seen = changes;
        document.BeginFrame();
        Assert.Equal(seen, changes);

        Assert.False(Workspace.Save(tab).Succeeded);
        Assert.False(Workspace.SaveAll());
        Assert.Contains("Outside", File.ReadAllText(path), StringComparison.Ordinal);

        Assert.True(Workspace.Save(tab, overwrite: true).Succeeded);

        Assert.Null(tab.Conflict);
        Assert.False(tab.IsDirty);
        Assert.Contains("class=\"mine\"", File.ReadAllText(path), StringComparison.Ordinal);
    }

    /// <summary>A save that finds the file changed raises the conflict itself, before any frame notices.</summary>
    [Fact]
    public void ASaveConflictRaisesChanged()
    {
        var (tab, document, path) = project.Open("a.ui");
        Edit(document);
        File.WriteAllText(path, Changed(UiDocumentProject.Source));
        var changes = 0;
        tab.Changed += () => changes++;

        var result = Workspace.Save(tab);

        Assert.False(result.Succeeded);
        Assert.Equal(tab.Conflict, result.Error);
        Assert.True(changes > 0);
    }

    /// <summary>Reloading drops the edits and their steps and reads the file.</summary>
    [Fact]
    public void ReloadResolvesAConflict()
    {
        var (tab, document, path) = project.Open("a.ui");
        Edit(document);
        File.WriteAllText(path, Changed(UiDocumentProject.Source));
        document.BeginFrame();

        Assert.True(Workspace.Reload(tab));

        Assert.False(tab.IsDirty);
        Assert.Null(tab.Conflict);
        Assert.False(tab.History.CanUndo);
        Assert.Contains("Outside", document.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>A file changed back to what the document knows ends the conflict.</summary>
    [Fact]
    public void ARevertedFileEndsTheConflict()
    {
        var (tab, document, path) = project.Open("a.ui");
        Edit(document);
        File.WriteAllText(path, Changed(UiDocumentProject.Source));
        document.BeginFrame();

        File.WriteAllText(path, UiDocumentProject.Source);
        document.BeginFrame();

        Assert.Null(tab.Conflict);
        Assert.True(tab.IsDirty);
        Assert.True(Workspace.Save(tab).Succeeded);
    }

    /// <summary>A clean document follows the file and says so until dismissed.</summary>
    [Fact]
    public void ACleanDocumentReloadsWithANotice()
    {
        var (tab, document, path) = project.Open("a.ui");
        File.WriteAllText(path, Changed(UiDocumentProject.Source));

        document.BeginFrame();

        Assert.False(tab.IsDirty);
        Assert.Contains("Outside", document.Session.Source, StringComparison.Ordinal);
        Assert.Equal(UiBannerKind.Info, Assert.Single(document.Banners).Kind);
        document.DismissNotice();
        document.BeginFrame();
        Assert.Empty(document.Banners);
    }

    /// <summary>
    /// A deleted source is a conflict even for a clean document, which becomes dirty; only an overwrite writes it
    /// again, with its metadata.
    /// </summary>
    [Fact]
    public void ADeletedSourceNeedsOverwriteWhichRecreatesIt()
    {
        var (tab, document, path) = project.Open("a.ui");
        var meta = File.ReadAllText(path + ".meta");
        var changes = 0;
        tab.Changed += () => changes++;
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);

        document.BeginFrame();

        Assert.True(changes > 0);
        Assert.True(tab.IsDirty);
        Assert.Contains("deleted", tab.Conflict, StringComparison.Ordinal);
        Assert.True(AssetWorkspace.NeedsSavePrompt(tab));
        Assert.False(Workspace.Save(tab).Succeeded);
        Assert.False(Workspace.Close(tab, UnsavedChanges.Save));
        Assert.Same(tab, Assert.Single(Workspace.Documents));
        Assert.False(File.Exists(path));

        Assert.True(Workspace.Save(tab, overwrite: true).Succeeded);

        Assert.Equal(UiDocumentProject.Source, File.ReadAllText(path));
        Assert.Equal(meta, File.ReadAllText(path + ".meta"));
        Assert.False(tab.IsDirty);
        Assert.Null(tab.Conflict);
    }

    /// <summary>A file replaced by something unreadable keeps the content, which an overwrite writes back.</summary>
    [Fact]
    public void AnUnreadableChangeCanBeOverwritten()
    {
        var (tab, document, path) = project.Open("a.ui");
        File.WriteAllBytes(path, [0x3c, 0xff, 0xfe, 0x3e]);

        document.BeginFrame();

        Assert.True(tab.IsDirty);
        Assert.NotNull(tab.Conflict);
        Assert.True(Workspace.Save(tab, overwrite: true).Succeeded);
        Assert.Equal(UiDocumentProject.Source, File.ReadAllText(path));
        Assert.False(tab.IsDirty);
    }

    /// <summary>A read-only source that disappears is a conflict but never unsaved work.</summary>
    [Fact]
    public void ADeletedReadOnlySourceIsNotUnsavedWork()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (tab, document, path) = locked.Open("a.ui");
        File.Delete(path);

        document.BeginFrame();

        Assert.NotNull(tab.Conflict);
        Assert.False(tab.IsDirty);
        Assert.False(locked.Workspace.HasUnsavedChanges);
    }

    /// <summary>A deleted source cannot be reloaded, which keeps the content and says why.</summary>
    [Fact]
    public void ReloadingADeletedSourceKeepsTheContent()
    {
        var (tab, document, path) = project.Open("a.ui");
        File.Delete(path);
        document.BeginFrame();

        Assert.False(Workspace.Reload(tab));

        Assert.True(tab.IsDirty);
        Assert.Equal(UiDocumentProject.Source, document.Session.Source);
        Assert.Single(project.Reported());
        Assert.True(Workspace.Close(tab));
        Assert.True(document.IsDisposed);
    }

    /// <summary>Closing a dirty tab with Save writes it and releases the document.</summary>
    [Fact]
    public void CloseWithSaveWritesAndReleases()
    {
        var (tab, document, path) = project.Open("a.ui");
        Edit(document);
        Assert.True(AssetWorkspace.NeedsSavePrompt(tab));

        Assert.True(Workspace.Close(tab, UnsavedChanges.Save));

        Assert.Empty(Workspace.Documents);
        Assert.True(document.IsDisposed);
        Assert.Null(document.Preview.Image);
        Assert.Contains("class=\"mine\"", File.ReadAllText(path), StringComparison.Ordinal);
        document.BeginFrame();
        document.Dispose();
    }

    /// <summary>A source the project forbids writing refuses edits and saving.</summary>
    [Fact]
    public void AReadOnlyDocumentRefusesEdits()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (tab, document, _) = locked.Open("a.ui");

        Assert.True(tab.IsReadOnly);
        Assert.False(document.Session.SetAttribute(document.Session.Tree.Named("title"), "class", "x"));
        document.BeginFrame();
        Assert.Equal([UiBannerKind.Error, UiBannerKind.ReadOnly], document.Banners.Select(static b => b.Kind));
        Assert.False(tab.IsDirty);
    }

    /// <summary>The project policy is applied again on every frame and announced.</summary>
    [Fact]
    public void TheReadOnlyPolicyIsReappliedEachFrame()
    {
        var readOnly = false;
        using var changing = new UiDocumentProject(_ => readOnly);
        var (tab, document, _) = changing.Open("a.ui");
        var changes = 0;
        tab.Changed += () => changes++;

        readOnly = true;
        document.BeginFrame();

        Assert.True(tab.IsReadOnly);
        Assert.True(changes > 0);
    }

    /// <summary>Opening as read-only keeps the document read-only, whatever the policy says.</summary>
    [Fact]
    public void OpeningReadOnlyStaysReadOnly()
    {
        var tab = Workspace.Open(project.Write("a.ui").Path, readOnly: true)!;

        ((UiWorkspaceDocument)tab.Document!).BeginFrame();

        Assert.True(tab.IsReadOnly);
    }

    /// <summary>A change the importer reports is looked at on the next frame, whatever the check interval.</summary>
    [Fact]
    public void AnImporterSignalChecksTheSourceAtOnce()
    {
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), project.Settings);
        importer.StopMonitoring();
        var path = project.Write("a.ui").Path;
        var history = new DocumentHistory();
        using var document = new UiWorkspaceDocument(
            new DocumentOpenContext(path, Guid.NewGuid().ToString("D"), false, history),
            project.Host with { Importer = importer });
        document.ExternalCheckInterval = TimeSpan.FromHours(1);
        File.WriteAllText(path, Changed(UiDocumentProject.Source));
        document.BeginFrame();
        Assert.DoesNotContain("Outside", document.Session.Source, StringComparison.Ordinal);

        typeof(AssetImporter).GetMethod("NotifyAssetsChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(importer, null);
        document.BeginFrame();

        Assert.Contains("Outside", document.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>The session of tabs records UI documents by asset id, which opens them again as UI documents.</summary>
    [Fact]
    public void CapturedTabsRestoreAsUiDocuments()
    {
        var first = project.Write("a.ui").Asset;
        var second = project.Write("b.ui").Asset;
        Workspace.Open(first);
        var shown = Workspace.Open(second);
        var captured = Workspace.Capture();

        Workspace.CloseAll();
        foreach (var asset in captured.OpenAssetIds.Select(id => id == first.Id ? first : second))
        {
            Workspace.Open(asset);
        }

        Assert.Equal([first.Id, second.Id], captured.OpenAssetIds);
        Assert.Equal(second.Id, captured.ActiveAssetId);
        Assert.All(Workspace.Documents, static tab => Assert.IsType<UiWorkspaceDocument>(tab.Document));
        Assert.Equal(shown.Id, Workspace.Active!.Id);
    }

    /// <summary>Removing the kind closes clean tabs, which return with it; a dirty tab stays and can be saved.</summary>
    [Fact]
    public void RemovingTheKindKeepsOnlyDirtyTabs()
    {
        var (_, clean, _) = project.Open("a.ui");
        var (dirtyTab, dirty, path) = project.Open("b.ui");
        Edit(dirty);

        project.Registration.Dispose();

        Assert.True(clean.IsDisposed);
        Assert.Same(dirtyTab, Assert.Single(Workspace.Documents));
        Assert.Contains("unsaved changes", Assert.Single(project.Reported()), StringComparison.Ordinal);
        Assert.True(Workspace.Save(dirtyTab).Succeeded);
        Assert.Contains("class=\"mine\"", File.ReadAllText(path), StringComparison.Ordinal);

        project.Registry.Add(new UiDocumentKind(project.Host));

        Assert.Equal(2, Workspace.Documents.Count);
        Assert.All(Workspace.Documents, static tab => Assert.False(tab.IsDirty));
    }

    /// <summary>A source that is not text opens nothing and is reported.</summary>
    [Fact]
    public void AnUnreadableSourceOpensNothing()
    {
        var path = project.Write("a.ui").Path;
        File.WriteAllBytes(path, [0x3c, 0xff, 0xfe, 0x3e]);

        Assert.Null(Workspace.Open(path));

        Assert.Single(project.Reported());
    }

    /// <summary>Size, zoom, collapsed rows, selection and data come back when the document is opened again.</summary>
    [Fact]
    public void TheViewIsRememberedAcrossReopening()
    {
        const string source = """
            <UI>
              <VisualElement name="group"><Label name="inside" text="1" /></VisualElement>
              <Label name="other" text="2" />
              <Button name="go">Go</Button>
            </UI>
            """;
        var (tab, document, path) = project.Open("a.ui", source);
        var tree = document.Session.Tree;
        var group = UiNodePath.Of(tree.Find(tree.Named("group"))!);
        document.Views.SetSize(390, 844);
        document.Views.SetZoom(2f);
        document.Views.SetData("{ \"Score\": 3 }");
        document.Views.SetCollapsed([group]);
        document.Session.Select([tree.Named("other"), tree.Named("go")]);
        document.BeginFrame();
        Workspace.Close(tab);

        var reopened = (UiWorkspaceDocument)Workspace.Open(path)!.Document!;
        reopened.BeginFrame();

        Assert.Equal((390, 844), (reopened.Preview.Width, reopened.Preview.Height));
        Assert.Equal(2f, reopened.Views.View.Zoom, 0.001f);
        Assert.Equal("{ \"Score\": 3 }", reopened.Preview.DataJson);
        var tree2 = reopened.Session.Tree;
        Assert.Equal([tree2.Named("other"), tree2.Named("go")], reopened.Session.Selection);
        Assert.Equal([group], reopened.Hierarchy.CollapsedPaths(tree2));
        Assert.Contains("a.ui", project.Stored, StringComparison.Ordinal);
        Assert.Equal(source, File.ReadAllText(path));
    }

    /// <summary>Selecting an element of an unselected tab reveals it in the preview, never in the source.</summary>
    [Fact]
    public void SelectingHiddenContentRevealsItInThePreviewOnly()
    {
        const string tabs = """
            <UI>
              <VisualElement name="root" style="flex-grow: 1">
                <Tabs name="tabs">
                  <Tab header="One"><Label name="one" text="1" /></Tab>
                  <Tab header="Two"><Label name="two" text="2" /></Tab>
                </Tabs>
              </VisualElement>
            </UI>
            """;
        var (tab, document, _) = project.Open("a.ui", tabs);
        var two = document.Session.Tree.Named("two");
        Assert.Empty(document.Preview.RectsOf(two));

        document.Session.Select(two);
        document.BeginFrame();
        document.BeginFrame();

        Assert.NotEmpty(document.Preview.RectsOf(two));
        Assert.False(tab.IsDirty);
        Assert.Equal(tabs, document.Session.Source);
    }

    /// <summary>Rows collapsed in the tree are remembered after a moment, without a click on anything else.</summary>
    [Fact]
    public async Task CollapsedRowsAreRememberedAfterAMoment()
    {
        var (_, document, _) = project.Open("a.ui");
        var root = document.Session.Tree.Named("root");
        document.Hierarchy.State.SetExpanded(UiHierarchyModel.RowId(root), false);

        await Task.Delay(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);
        document.BeginFrame();

        Assert.Equal([UiNodePath.Of(document.Session.Tree.Find(root)!)], document.Views.View.Collapsed);
    }

    /// <summary>A deferred action runs once, at the start of the next frame.</summary>
    [Fact]
    public void DeferredActionsRunAtTheNextFrame()
    {
        var (tab, document, _) = project.Open("a.ui");
        var runs = 0;
        document.Defer(() => runs++);
        Assert.Equal(0, runs);

        document.BeginFrame();
        document.BeginFrame();
        document.Defer(() => Workspace.Close(tab));
        document.Defer(() => runs++);
        document.BeginFrame();

        Assert.Equal(1, runs);
        Assert.True(document.IsDisposed);
    }
}
