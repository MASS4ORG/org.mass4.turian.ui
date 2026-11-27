namespace Turian.Tests;

/// <summary>Protects save, conflict, failure and external-change behaviour of the session.</summary>
public sealed class UiBuilderSessionFileTests
{
    const string Source = "<UI>\r\n  <!-- retain -->\r\n  <Label name='title' text='A &amp; B' />\r\n</UI>\r\n";

    static byte[] WithBom(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];

    /// <summary>Opening and saving an unchanged file writes nothing and keeps BOM and CRLF bytes.</summary>
    [Fact]
    public void OpenAndNoOpSave_WritesNothingAndKeepsBomCrLfBytes()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.FilePath("screen.ui");
        var original = WithBom(Source);
        File.WriteAllBytes(path, original);
        var stamp = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);
        var session = UiBuilderSession.Open(path);
        Assert.Equal(Source, session.Source);
        Assert.Equal(UiSaveResult.NoChanges, session.Save());
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.False(session.IsDirty);
        Assert.Equal(path, session.Path);
    }

    /// <summary>Saving writes edits with the original BOM and leaves no temporary file.</summary>
    [Fact]
    public void Save_WritesEditsWithTheOriginalEncodingAndLeavesNoTemporaryFile()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.FilePath("screen.ui");
        File.WriteAllBytes(path, WithBom(Source));
        var session = UiBuilderSession.Open(path);
        Assert.True(session.SetAttribute(session.Tree.Named("title"), "text", "New"));
        Assert.True(session.IsDirty);
        Assert.Equal(UiSaveResult.Saved, session.Save());
        Assert.False(session.IsDirty);
        Assert.Equal(WithBom(Source.Replace("A &amp; B", "New", StringComparison.Ordinal)), File.ReadAllBytes(path));
        Assert.Single(Directory.GetFileSystemEntries(Path.GetDirectoryName(path)!));
        Assert.Equal(UiSaveResult.NoChanges, session.Save());
        Assert.Equal(UiExternalChange.None, session.CheckExternalChange());
    }

    /// <summary>UTF-16 files keep their byte order mark and encoding.</summary>
    [Fact]
    public void Utf16Files_KeepTheirByteOrderMarkAndEncoding()
    {
        using var directory = new BuilderTempDirectory();
        foreach (var (name, encoding) in new[]
                 {
                     ("le.ui", (Encoding)new UnicodeEncoding(false, true)),
                     ("be.ui", new UnicodeEncoding(true, true)),
                 })
        {
            var path = directory.FilePath(name);
            File.WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes("<UI a='1'/>")]);
            var session = UiBuilderSession.Open(path);
            Assert.Equal("<UI a='1'/>", session.Source);
            session.SetAttribute(session.Tree.Tag("UI"), "a", "2");
            Assert.Equal(UiSaveResult.Saved, session.Save());
            Assert.Equal([.. encoding.GetPreamble(), .. encoding.GetBytes("<UI a='2'/>")], File.ReadAllBytes(path));
        }
    }

    /// <summary>Files that are not valid text cannot be opened.</summary>
    [Fact]
    public void Open_RejectsInvalidText()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.FilePath("bad.ui");
        File.WriteAllBytes(path, [0x3c, 0xff, 0xfe, 0x3e]);
        Assert.Throws<IOException>(() => UiBuilderSession.Open(path));
        Assert.Throws<FileNotFoundException>(() => UiBuilderSession.Open(directory.FilePath("missing.ui")));
    }

    /// <summary>A file changed on disk is a conflict that keeps the document dirty until overwritten.</summary>
    [Fact]
    public void Save_ReportsConflictWhenTheFileChangedAndKeepsTheDocumentDirty()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI><Label text='old' /></UI>");
        var session = UiBuilderSession.Open(path);
        session.SetAttribute(session.Tree.Tag("Label"), "text", "mine");
        File.WriteAllText(path, "<UI><Label text='external' /></UI>");
        Assert.Equal(UiSaveResult.Conflict, session.Save());
        Assert.True(session.HasConflict);
        Assert.True(session.IsDirty);
        Assert.Equal("<UI><Label text='external' /></UI>", File.ReadAllText(path));
        Assert.Equal(UiSaveResult.Saved, session.Save(overwriteExternal: true));
        Assert.False(session.HasConflict);
        Assert.Equal("<UI><Label text='mine' /></UI>", File.ReadAllText(path));
    }

    /// <summary>A deleted file is a conflict and can be recreated by overwriting.</summary>
    [Fact]
    public void Save_ConflictsWhenTheFileWasDeletedAndCanRecreateIt()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI/>");
        var session = UiBuilderSession.Open(path);
        File.Delete(path);
        Assert.Equal(UiSaveResult.Conflict, session.Save());
        Assert.Equal(UiSaveResult.Saved, session.Save(overwriteExternal: true));
        Assert.Equal("<UI/>", File.ReadAllText(path));
    }

    /// <summary>A failed write keeps the document dirty and a retry succeeds.</summary>
    [Fact]
    public void Save_FailedWriteStaysDirtyAndRetries()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.FilePath("missing/screen.ui");
        var session = UiBuilderSession.Create(path, "<UI/>");
        Assert.True(session.IsDirty);
        Assert.Equal(UiSaveResult.Failed, session.Save());
        Assert.True(session.IsDirty);
        Assert.NotNull(session.LastError);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Assert.Equal(UiSaveResult.Saved, session.Save());
        Assert.False(session.IsDirty);
        Assert.Null(session.LastError);
        Assert.Equal("<UI/>", File.ReadAllText(path));
    }

    /// <summary>Text the encoding cannot represent fails without touching the file.</summary>
    [Fact]
    public void Save_UnencodableTextFailsWithoutWriting()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI/>");
        var session = UiBuilderSession.Open(path);
        session.SetSource("<UI a=\"\ud800\"/>");
        Assert.Equal(UiSaveResult.Failed, session.Save());
        Assert.True(session.IsDirty);
        Assert.Equal("<UI/>", File.ReadAllText(path));
        Assert.Single(Directory.GetFileSystemEntries(directory.FilePath(string.Empty)));
    }

    /// <summary>Creating refuses existing files; a new document is written on save.</summary>
    [Fact]
    public void Create_RefusesExistingFilesAndWritesNewOnes()
    {
        using var directory = new BuilderTempDirectory();
        var existing = directory.Write("a.ui", "<UI/>");
        Assert.Throws<IOException>(() => UiBuilderSession.Create(existing, "<X/>"));
        var path = directory.FilePath("new.ui");
        var session = UiBuilderSession.Create(path, "<UI/>\n");
        Assert.False(File.Exists(path));
        Assert.Equal(UiSaveResult.Saved, session.Save());
        Assert.Equal(new UTF8Encoding(false).GetBytes("<UI/>\n"), File.ReadAllBytes(path));
        Assert.Equal(UiSaveResult.NoChanges, session.Save());
    }

    /// <summary>Saving without a path or on a read-only session reports why.</summary>
    [Fact]
    public void Save_WithoutPathOrWritePermission_ReportsWhy()
    {
        var memory = UiBuilderSession.CreateInMemory("<UI/>");
        Assert.Equal(UiSaveResult.Failed, memory.Save());
        Assert.Equal("No document path is set.", memory.LastError);
        Assert.Equal(UiExternalChange.None, memory.CheckExternalChange());
        Assert.Throws<InvalidOperationException>(() => memory.Reload());
        using var directory = new BuilderTempDirectory();
        var session = UiBuilderSession.Open(directory.Write("a.ui", "<UI/>"));
        session.IsReadOnly = true;
        Assert.Equal(UiSaveResult.ReadOnly, session.Save());
    }

    /// <summary>Undoing to the saved text is clean and edits after a save are separate steps.</summary>
    [Fact]
    public void Undo_ToTheSavedStateIsCleanAndEditsAfterSaveAreSeparateSteps()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI a='0'/>");
        var session = UiBuilderSession.Open(path);
        var ui = session.Tree.Tag("UI");
        session.SetAttribute(ui, "a", "1");
        session.Undo();
        Assert.False(session.IsDirty);
        Assert.Equal(UiSaveResult.NoChanges, session.Save());
        session.SetAttribute(ui, "a", "1");
        Assert.Equal(UiSaveResult.Saved, session.Save());
        session.SetAttribute(ui, "a", "2");
        session.Undo();
        Assert.Equal("<UI a='1'/>", session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>A clean document reloads on external change and keeps surviving selection.</summary>
    [Fact]
    public void CheckExternalChange_ReloadsCleanDocumentsAndKeepsSelection()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI><A/><B/></UI>");
        var session = UiBuilderSession.Open(path);
        var b = session.Tree.Tag("B");
        session.Select(b);
        Assert.Equal(UiExternalChange.None, session.CheckExternalChange());
        File.WriteAllText(path, "<UI><A x='1'/><B/></UI>");
        var version = session.Version;
        Assert.Equal(UiExternalChange.Reloaded, session.CheckExternalChange());
        Assert.Equal("<UI><A x='1'/><B/></UI>", session.Source);
        Assert.Equal([b], session.Selection);
        Assert.True(session.Version > version);
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
    }

    /// <summary>A dirty document reports a conflict and Reload discards its edits.</summary>
    [Fact]
    public void CheckExternalChange_ReportsConflictForDirtyDocumentsAndReloadResolvesIt()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI a='0'/>");
        var session = UiBuilderSession.Open(path);
        session.SetAttribute(session.Tree.Tag("UI"), "a", "mine");
        File.WriteAllText(path, "<UI a='theirs'/>");
        Assert.Equal(UiExternalChange.Conflict, session.CheckExternalChange());
        Assert.True(session.HasConflict);
        Assert.Contains("mine", session.Source, StringComparison.Ordinal);
        session.Reload();
        Assert.Equal("<UI a='theirs'/>", session.Source);
        Assert.False(session.HasConflict);
        Assert.False(session.IsDirty);
        Assert.False(session.CanUndo);
    }

    /// <summary>A file that cannot be read right now is treated as unchanged.</summary>
    [Fact]
    public void CheckExternalChange_TreatsUnreadableFilesAsUnchanged()
    {
        if (OperatingSystem.IsWindows()) { return; }
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI/>");
        var session = UiBuilderSession.Open(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
        try { Assert.Equal(UiExternalChange.None, session.CheckExternalChange()); }
        finally { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    /// <summary>Deleted, undecodable and newly appeared files are reported.</summary>
    [Fact]
    public void CheckExternalChange_HandlesDeletionInvalidTextAndNewFiles()
    {
        using var directory = new BuilderTempDirectory();
        var path = directory.Write("screen.ui", "<UI/>");
        var session = UiBuilderSession.Open(path);
        File.WriteAllBytes(path, [0x3c, 0xff, 0xfe, 0x3e]);
        Assert.Equal(UiExternalChange.Conflict, session.CheckExternalChange());
        Assert.NotNull(session.LastError);
        Assert.Equal("<UI/>", session.Source);
        File.Delete(path);
        Assert.Equal(UiExternalChange.Deleted, session.CheckExternalChange());
        Assert.True(session.HasConflict);

        var created = UiBuilderSession.Create(directory.FilePath("new.ui"), "<UI/>");
        Assert.Equal(UiExternalChange.None, created.CheckExternalChange());
        File.WriteAllText(directory.FilePath("new.ui"), "<Other/>");
        Assert.Equal(UiExternalChange.Conflict, created.CheckExternalChange());
    }
}
