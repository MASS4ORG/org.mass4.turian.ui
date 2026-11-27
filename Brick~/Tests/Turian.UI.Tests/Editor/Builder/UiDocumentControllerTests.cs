namespace Turian.Tests;

/// <summary>Open, create, save, discard, read-only policy, conflicts and banners of the builder panel's document.</summary>
public sealed class UiDocumentControllerTests : IDisposable
{
    const string Simple = "<UI>\n  <VisualElement name=\"root\" style=\"flex-grow: 1\" />\n</UI>\n";

    readonly BuilderTempDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    static UiDocumentController Controller(bool readOnly = false)
        => new(_ => readOnly) { ExternalCheckInterval = TimeSpan.Zero };

    /// <summary>Opening a document gives a clean, writable session and a preview that renders on update.</summary>
    [Fact]
    public void Open_CreatesSessionAndPreview()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);

        Assert.True(controller.Open(path));
        controller.Update();

        Assert.Equal(path, controller.Session!.Path);
        Assert.False(controller.IsReadOnly);
        Assert.False(controller.Session.IsDirty);
        Assert.Equal(1, controller.Preview!.RenderCount);
        Assert.Empty(controller.Banners());
    }

    /// <summary>Only .ui files are accepted, whatever the case.</summary>
    [Theory]
    [InlineData("a.ui", true)]
    [InlineData("A.UI", true)]
    [InlineData("a.pss", false)]
    [InlineData("ui", false)]
    public void CanOpen_MatchesTheUiExtension(string path, bool expected)
        => Assert.Equal(expected, UiDocumentController.CanOpen(path));

    /// <summary>Host and project read-only flags refuse edits and show a banner.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Open_ReadOnlyByHostOrPolicyRefusesEdits(bool host, bool policy)
    {
        using var controller = Controller(policy);
        controller.Open(directory.Write("a.ui", Simple), host);
        controller.Update();

        Assert.True(controller.IsReadOnly);
        Assert.False(controller.Session!.SetAttribute(controller.Session.Tree.Named("root"), "class", "x"));
        Assert.Equal([UiBannerKind.Error, UiBannerKind.ReadOnly], controller.Banners().Select(static b => b.Kind));
    }

    /// <summary>The project policy is applied again on every update, so it can change while a document is open.</summary>
    [Fact]
    public void Update_ReappliesTheReadOnlyPolicy()
    {
        var readOnly = false;
        using var controller = new UiDocumentController(_ => readOnly);
        controller.Open(directory.Write("a.ui", Simple));
        Assert.False(controller.IsReadOnly);

        readOnly = true;
        controller.Update();

        Assert.True(controller.IsReadOnly);
    }

    /// <summary>A missing or unreadable file becomes an error notice and leaves the open document alone.</summary>
    [Fact]
    public void Open_FailureIsReportedAndKeepsTheCurrentDocument()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);

        Assert.False(controller.Open(directory.FilePath("missing.ui")));

        Assert.Equal(path, controller.Session!.Path);
        Assert.Equal(UiBannerKind.Error, Assert.Single(controller.Banners()).Kind);
        controller.DismissNotice();
        Assert.Empty(controller.Banners());
    }

    /// <summary>A dirty document is never replaced; reopening the same file keeps the edits.</summary>
    [Fact]
    public void Open_RefusesToReplaceUnsavedEdits()
    {
        using var controller = Controller();
        var first = directory.Write("a.ui", Simple);
        var second = directory.Write("b.ui", Simple);
        controller.Open(first);
        var session = controller.Session!;
        session.SetAttribute(session.Tree.Named("root"), "class", "x");

        Assert.True(controller.Open(first));
        Assert.Same(session, controller.Session);
        Assert.True(session.IsDirty);

        Assert.False(controller.Open(second));
        Assert.Same(session, controller.Session);
        Assert.Contains("Save or discard", controller.Notice, StringComparison.Ordinal);
        Assert.False(controller.Create(directory.FilePath("c.ui")));
        Assert.Same(session, controller.Session);
    }

    /// <summary>After saving, another document may be opened and the preview follows it.</summary>
    [Fact]
    public void Open_AfterSaveSwitchesDocuments()
    {
        using var controller = Controller();
        controller.Open(directory.Write("a.ui", Simple));
        var session = controller.Session!;
        session.SetAttribute(session.Tree.Named("root"), "class", "x");
        Assert.True(controller.TrySave(out var error));
        Assert.Null(error);

        Assert.True(controller.Open(directory.Write("b.ui", Simple)));

        Assert.EndsWith("b.ui", controller.Session!.Path, StringComparison.Ordinal);
        Assert.NotSame(session, controller.Session);
        Assert.Contains("class=\"x\"", File.ReadAllText(directory.FilePath("a.ui")), StringComparison.Ordinal);
    }

    /// <summary>A new document is written from the minimal template at once, opens clean, and refuses existing files and read-only places.</summary>
    [Fact]
    public void Create_WritesTheTemplateAndOpensIt()
    {
        using var controller = Controller();
        var path = directory.FilePath("Sub/new.ui");

        Assert.True(controller.Create(path));
        controller.Update();

        Assert.Equal(UiNewDocuments.DocumentSource, File.ReadAllText(path));
        Assert.False(controller.Session!.IsDirty);
        Assert.Empty(controller.Session.Diagnostics);
        Assert.NotNull(controller.Preview!.Image);
        Assert.Empty(UiDiagnosticsList.Collect(controller.Session, controller.Preview));
        Assert.True(controller.TrySave(out _));

        using var second = Controller();
        Assert.False(second.Create(path));
        using var locked = Controller(readOnly: true);
        Assert.False(locked.Create(directory.FilePath("other.ui")));
        Assert.Contains("read-only", locked.Notice, StringComparison.Ordinal);
    }

    /// <summary>Saving without a document, or while read-only, fails with a reason and writes nothing.</summary>
    [Fact]
    public void TrySave_ReportsWhyItFailed()
    {
        using var empty = Controller();
        Assert.False(empty.TrySave(out var error));
        Assert.Equal("No document is open.", error);

        using var locked = Controller();
        var path = directory.Write("a.ui", Simple);
        locked.Open(path, isReadOnly: true);
        Assert.False(locked.TrySave(out error));
        Assert.NotNull(error);
        Assert.Equal(Simple, File.ReadAllText(path));
    }

    /// <summary>Discarding forgets the document and its edits.</summary>
    [Fact]
    public void Discard_ClosesTheDocument()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);
        controller.Session!.SetAttribute(controller.Session.Tree.Named("root"), "class", "x");

        controller.Discard();

        Assert.Null(controller.Session);
        Assert.Null(controller.Preview);
        Assert.Equal(Simple, File.ReadAllText(path));
        controller.Update();
        Assert.False(controller.Reload());
        Assert.True(controller.Open(path));
    }

    /// <summary>A clean document reloads silently-with-notice when the file changes on disk.</summary>
    [Fact]
    public void Update_ReloadsACleanDocumentThatChangedOnDisk()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);

        File.WriteAllText(path, Simple.Replace("root", "renamed", StringComparison.Ordinal));
        controller.Update(checkNow: true);

        Assert.Contains("renamed", controller.Session!.Source, StringComparison.Ordinal);
        var banner = Assert.Single(controller.Banners());
        Assert.Equal(UiBannerKind.Info, banner.Kind);
    }

    /// <summary>A dirty document with a changed file raises a conflict that Reload and Overwrite resolve.</summary>
    [Fact]
    public void Conflict_CanBeResolvedByReloadOrOverwrite()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);
        var session = controller.Session!;
        session.SetAttribute(session.Tree.Named("root"), "class", "mine");
        File.WriteAllText(path, Simple.Replace("flex-grow: 1", "flex-grow: 2", StringComparison.Ordinal));
        controller.Update(checkNow: true);

        Assert.True(session.HasConflict);
        Assert.Equal(UiBannerKind.Conflict, controller.Banners()[0].Kind);
        Assert.False(controller.TrySave(out var error));
        Assert.NotNull(error);
        Assert.Contains("flex-grow: 2", File.ReadAllText(path), StringComparison.Ordinal);

        Assert.True(controller.Overwrite());
        Assert.False(session.HasConflict);
        Assert.Contains("class=\"mine\"", File.ReadAllText(path), StringComparison.Ordinal);

        session.SetAttribute(session.Tree.Named("root"), "class", "again");
        File.WriteAllText(path, Simple);
        controller.Update(checkNow: true);
        Assert.True(session.HasConflict);
        Assert.True(controller.Reload());
        Assert.False(session.HasConflict);
        Assert.False(session.IsDirty);
        Assert.Equal(Simple, session.Source);
        Assert.Empty(controller.Banners());
    }

    /// <summary>The file is not read again before the check interval passes unless asked.</summary>
    [Fact]
    public void Update_ChecksTheFileAtALowRate()
    {
        using var controller = new UiDocumentController(static _ => false) { ExternalCheckInterval = TimeSpan.FromHours(1) };
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);
        File.WriteAllText(path, Simple.Replace("root", "renamed", StringComparison.Ordinal));

        controller.Update();
        Assert.DoesNotContain("renamed", controller.Session!.Source, StringComparison.Ordinal);

        controller.Update(checkNow: true);
        Assert.Contains("renamed", controller.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>A failed reload reports the error instead of throwing.</summary>
    [Fact]
    public void Reload_FailureBecomesANotice()
    {
        using var controller = Controller();
        var path = directory.Write("a.ui", Simple);
        controller.Open(path);
        File.Delete(path);

        Assert.False(controller.Reload());
        Assert.Equal(UiBannerKind.Error, controller.Banners().Last().Kind);
    }

    /// <summary>A path from the save dialog must be a new .ui file inside Assets; a missing extension is added.</summary>
    [Fact]
    public void NewDocuments_AcceptOnlyNewUiFilesInsideAssets()
    {
        var assets = directory.FilePath("Assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, "taken.ui"), Simple);

        Assert.True(UiNewDocuments.TryAccept(assets, Path.Combine(assets, "UI", "Menu"), out var path, out _));
        Assert.Equal(Path.Combine(assets, "UI", "Menu.ui"), path);
        Assert.True(UiNewDocuments.TryAccept(assets, Path.Combine(assets, "Hud.UI"), out path, out _));
        Assert.Equal(Path.Combine(assets, "Hud.UI"), path);

        foreach (var bad in new[] { "", "  ", Path.Combine(assets, "a.txt"), Path.Combine(assets, "taken.ui"),
                     Path.Combine(assets, "..", "outside.ui"), Path.Combine(directory.FilePath("Other"), "x.ui") })
        {
            Assert.False(UiNewDocuments.TryAccept(assets, bad, out path, out var error), bad);
            Assert.NotEmpty(error);
            Assert.Empty(path);
        }

        Assert.False(UiNewDocuments.TryAccept(assets, null, out _, out _));
        Assert.False(UiNewDocuments.TryAccept(string.Empty, "a.ui", out _, out var noProject));
        Assert.Equal("Open a project first.", noProject);
    }

    /// <summary>Templates are written under the first free name, and both parse with their strict parsers.</summary>
    [Fact]
    public void NewDocuments_WriteValidTemplatesUnderFreeNames()
    {
        var folder = directory.FilePath("Assets/UI");

        var first = UiNewDocuments.Write(folder, "NewUI.ui", UiNewDocuments.DocumentSource);
        var second = UiNewDocuments.Write(folder, "NewUI.ui", UiNewDocuments.DocumentSource);
        var sheet = UiNewDocuments.Write(folder, "NewStyle.pss", UiNewDocuments.StyleSheetSource);

        Assert.Equal(Path.Combine(folder, "NewUI.ui"), first);
        Assert.Equal(Path.Combine(folder, "NewUI 1.ui"), second);
        Assert.NotNull(UiXmlParser.Parse(File.ReadAllText(first), first).Root);
        Assert.NotEmpty(UiStyleSheetAsset.LoadContent(sheet).Rules);
    }

    /// <summary>The asset browser offers both entries, each creating a file the importer can adopt.</summary>
    [Fact]
    public void AssetCreation_OffersUiDocumentAndStyleSheet()
    {
        var kinds = new UiAssetCreation().Kinds;
        var assets = directory.FilePath("Assets");

        Assert.Equal(["UI Document", "UI Style Sheet"], kinds.Select(static k => k.MenuPath));
        var created = kinds.Select(kind => kind.Creator!(assets)).ToList();

        Assert.Equal([Path.Combine(assets, "NewUI.ui"), Path.Combine(assets, "NewStyle.pss")], created);
        Assert.All(created, static path => Assert.True(File.Exists(path)));
    }

    /// <summary>A new document gets one stable .meta GUID from the normal importer, kept on a second pass.</summary>
    [Fact]
    public void Create_ThenImporterGivesAStableMetaGuid()
    {
        var project = directory.FilePath("project");
        var assets = Path.Combine(project, "Assets");
        Directory.CreateDirectory(assets);
        new ProjectManifest { Dependencies = { [TestBrick.Id] = $"file:{TestBrick.Folder}" } }.Save(project);
        var settings = new SettingsService();
        settings.Set(new AppSettings { Title = "Game", ProjectAbsoluteDir = project });
        using var importer = new AssetImporter(NullLogger.Instance, new AssetDatabase(), settings);
        using var controller = Controller();
        var path = Path.Combine(assets, "Menu.ui");

        Assert.True(controller.Create(path));
        importer.GenerateMetaFiles(assets);
        var guid = Asset.Load(path + ".meta")!.Id;
        importer.GenerateMetaFiles(assets);

        Assert.NotEqual(Guid.Empty, guid);
        Assert.Equal(guid, Asset.Load(path + ".meta")!.Id);
    }

    /// <summary>Source problems come first; the preview's duplicate parse error is dropped, its warnings are kept.</summary>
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
