namespace Turian.Tests;

/// <summary>
/// Runs the builder against the local GUI corpora. Corpus files are read in place or copied to a scratch folder and are
/// never written into the repository. Roots come from TURIAN_UI_CORPUS_ROOTS (path-separator list) and default to the
/// public examples; a missing root contributes no cases.
/// </summary>
public sealed class UiCorpusTests
{
    static readonly HashSet<string> ExcludedFolders = new(StringComparer.Ordinal) { "Output", "bin", "obj", ".Cache" };

    /// <summary>Known preview errors as (file name suffix, message, reason); empty while every corpus file renders cleanly.</summary>
    static readonly (string FileSuffix, string Message, string Reason)[] KnownPreviewErrors = [];

    /// <summary>Every <c>.ui</c> file under the corpus roots.</summary>
    public static TheoryData<string> UiFiles() => Discover("*.ui");

    /// <summary>Every <c>.pss</c> file under the corpus roots.</summary>
    public static TheoryData<string> PssFiles() => Discover("*.pss");

    /// <summary>Parsing a corpus document returns its exact text and reports no diagnostics.</summary>
    [Theory]
    [MemberData(nameof(UiFiles))]
    public void Parse_RoundTripsTheSourceByteForByte(string corpusFile)
    {
        if (corpusFile.Length == 0) { return; }

        var text = UiBuilderSession.Open(corpusFile).Source;
        var tree = UiSourceTree.Parse(text);

        Assert.Equal(text, tree.ToString());
        Assert.Empty(tree.Diagnostics);
    }

    /// <summary>Saving an unchanged copy writes nothing, and an edit undone before saving leaves the bytes alone.</summary>
    [Theory]
    [MemberData(nameof(UiFiles))]
    public void NoOpSave_LeavesTheBytesUnchanged(string corpusFile)
    {
        if (corpusFile.Length == 0) { return; }

        using var scratch = new UiCorpusScratch();
        var copy = scratch.Copy(corpusFile);
        var original = File.ReadAllBytes(copy);
        var session = UiBuilderSession.Open(copy);

        Assert.Equal(UiSaveResult.NoChanges, session.Save());
        Assert.Equal(original, File.ReadAllBytes(copy));

        var root = session.Tree.Root;
        Assert.NotNull(root);
        Assert.True(session.SetAttribute(root.Id, "corpus-probe", "1"));
        Assert.True(session.IsDirty);
        Assert.True(session.Undo());
        Assert.False(session.IsDirty);
        Assert.Equal(UiSaveResult.NoChanges, session.Save());
        Assert.Equal(original, File.ReadAllBytes(copy));
    }

    /// <summary>A one-attribute edit on an inner element changes only bytes inside that element's start tag.</summary>
    [Theory]
    [MemberData(nameof(UiFiles))]
    public void MinimalEdit_ChangesOnlyTheTargetStartTag(string corpusFile)
    {
        if (corpusFile.Length == 0) { return; }

        using var scratch = new UiCorpusScratch();
        var copy = scratch.Copy(corpusFile);
        var session = UiBuilderSession.Open(copy);
        var before = session.Source;
        var target = session.Tree.Elements[^1];

        Assert.True(target.HasCompleteStartTag);
        Assert.True(session.SetAttribute(target.Id, "corpus-probe", "1"));
        Assert.Equal(UiSaveResult.Saved, session.Save());

        var after = UiBuilderSession.Open(copy).Source;
        var (changedStart, changedEnd) = ChangedRange(before, after);
        Assert.True(changedStart >= target.StartTag.Start && changedEnd <= target.StartTag.End,
            $"Changed range [{changedStart}, {changedEnd}) escapes the start tag [{target.StartTag.Start}, {target.StartTag.End}).");
        Assert.True(after.Length > before.Length);
    }

    /// <summary>The preview renders each corpus file in place without error diagnostics and reports unbounded elements.</summary>
    [Theory]
    [MemberData(nameof(UiFiles))]
    public void Preview_RendersWithoutUnexpectedErrors(string corpusFile)
    {
        if (corpusFile.Length == 0) { return; }

        var session = UiBuilderSession.Open(corpusFile);
        using var preview = new UiPreviewSession(session);
        preview.Resize(800, 600);
        preview.Update();

        Assert.NotNull(preview.Image);
        var errors = preview.Diagnostics
            .Where(static d => d.Severity == UiPreviewSeverity.Error)
            .Select(static d => d.ToString())
            .ToList();
        var expected = KnownPreviewErrors
            .Where(k => corpusFile.EndsWith(k.FileSuffix, StringComparison.Ordinal))
            .Select(static k => k.Message)
            .ToList();
        Assert.Equal(expected, errors);

        var unbounded = session.Tree.Elements
            .Where(e => preview.RectsOf(e.Id).Count == 0)
            .Select(static e => $"{e.Name}@{e.StartTag.Start}")
            .ToList();
        Console.WriteLine($"[corpus-bounds] {corpusFile}: {string.Join(", ", unbounded)}");
        foreach (var warning in preview.Diagnostics.Where(static d => d.Severity == UiPreviewSeverity.Warning))
        {
            Console.WriteLine($"[corpus-warning] {corpusFile}: {warning}");
        }
    }

    /// <summary>Every corpus style sheet parses with the runtime strict parser.</summary>
    [Theory]
    [MemberData(nameof(PssFiles))]
    public void StyleSheet_ParsesWithTheRuntimeParser(string corpusFile)
    {
        if (corpusFile.Length == 0) { return; }

        Assert.NotNull(UiStyleSheetAsset.LoadContent(corpusFile));
    }

    static TheoryData<string> Discover(string pattern)
    {
        var data = new TheoryData<string>();
        foreach (var root in CorpusRoots())
        {
            if (!Directory.Exists(root)) { continue; }

            foreach (var file in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
                         .Where(f => !IsExcluded(root, f))
                         .Order(StringComparer.Ordinal))
            {
                data.Add(file);
            }
        }

        if (data.Count == 0) { data.Add(string.Empty); }
        return data;
    }

    static IEnumerable<string> CorpusRoots()
    {
        var configured = Environment.GetEnvironmentVariable("TURIAN_UI_CORPUS_ROOTS");
        return string.IsNullOrWhiteSpace(configured)
            ? ["/mass4/gamedev/turian-examples"]
            : configured.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    }

    static bool IsExcluded(string root, string file)
    {
        var segments = Path.GetRelativePath(root, file).Split(['/', '\\']);
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (ExcludedFolders.Contains(segments[i])) { return true; }
            if (segments[i] == "Bricks" && i + 2 < segments.Length && segments[i + 1] == "NuGet") { return true; }
        }

        return false;
    }

    // Changed span of the original text, computed from the common prefix and the common suffix.
    static (int Start, int End) ChangedRange(string before, string after)
    {
        var limit = Math.Min(before.Length, after.Length);
        var prefix = 0;
        while (prefix < limit && before[prefix] == after[prefix]) { prefix++; }

        var suffix = 0;
        while (suffix < limit - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) { suffix++; }
        return (prefix, before.Length - suffix);
    }
}

/// <summary>Scratch folder for corpus copies; TURIAN_UI_CORPUS_SCRATCH selects its parent, the temp folder otherwise.</summary>
sealed class UiCorpusScratch : IDisposable
{
    readonly string path = Path.Combine(
        Environment.GetEnvironmentVariable("TURIAN_UI_CORPUS_SCRATCH") is { Length: > 0 } root ? root : Path.GetTempPath(),
        "ui-corpus-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates an empty scratch folder.</summary>
    public UiCorpusScratch() => Directory.CreateDirectory(path);

    /// <summary>Copies a corpus file under its own name and returns the copy's path.</summary>
    public string Copy(string source)
    {
        var target = Path.Combine(path, Path.GetFileName(source));
        File.Copy(source, target);
        return target;
    }

    /// <summary>Deletes the scratch folder and its copies.</summary>
    public void Dispose()
    {
        if (Directory.Exists(path)) { Directory.Delete(path, recursive: true); }
    }
}
