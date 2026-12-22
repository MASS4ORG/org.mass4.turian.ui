namespace Turian.Tests;

/// <summary>Tests for <see cref="UiStyleSheetAssetImporter"/> — extension match, validation, artifact copy.</summary>
public sealed class UiStyleSheetAssetImporterTests
{
    readonly UiStyleSheetAssetImporter importer = new();

    /// <summary>Only <c>.pss</c> files (any case) are accepted.</summary>
    [Theory]
    [InlineData("theme.pss", true)]
    [InlineData("theme.PSS", true)]
    [InlineData("theme.uss", false)]
    [InlineData("menu.ui", false)]
    [InlineData("", false)]
    public void IsValid_MatchesPssExtension(string path, bool expected) =>
        Assert.Equal(expected, importer.IsValid(path));

    /// <summary>Creating an asset from a path yields a <see cref="UiStyleSheetAsset"/> with that relative path.</summary>
    [Fact]
    public void CreateAsset_ReturnsUiStyleSheetAsset()
    {
        var asset = importer.CreateAsset("Assets/UI/theme.pss");
        var sheet = Assert.IsType<UiStyleSheetAsset>(asset);
        Assert.Equal("Assets/UI/theme.pss", sheet.RelativePath);
    }

    /// <summary>Importing copies a valid sheet to the cache unchanged.</summary>
    [Fact]
    public void ImportToCache_CopiesValidSheet()
    {
        var root = Path.Combine(Path.GetTempPath(), $"pss-import-{Guid.NewGuid():N}");
        var importDir = Path.Combine(root, "import");
        Directory.CreateDirectory(importDir);
        try
        {
            var source = Path.Combine(root, "theme.pss");
            File.WriteAllText(source,
                ".btn { background-color = #39435a; } .btn:hover { background-color = #4a90e2; }");

            var artifacts = importer.ImportToCache(importer.CreateAsset("theme.pss"), source, importDir);

            var copied = Path.Combine(importDir, Assert.Single(artifacts));
            Assert.True(File.Exists(copied));
            Assert.Contains(".btn", File.ReadAllText(copied), StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>A malformed sheet is still copied through instead of failing the import.</summary>
    [Fact]
    public void ImportToCache_MalformedSheet_CopiesSourceWithoutThrowing()
    {
        var root = Path.Combine(Path.GetTempPath(), $"pss-bad-{Guid.NewGuid():N}");
        var importDir = Path.Combine(root, "import");
        Directory.CreateDirectory(importDir);
        try
        {
            var source = Path.Combine(root, "bad.pss");
            File.WriteAllText(source, ".btn { color = #fff; "); // unterminated block

            var artifacts = importer.ImportToCache(importer.CreateAsset("bad.pss"), source, importDir);

            Assert.True(File.Exists(Path.Combine(importDir, Assert.Single(artifacts))));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    static List<string> FontsOf(string sheet, Action<string>? prepare = null, string relative = "Assets/UI/theme.pss")
    {
        var root = Path.Combine(Path.GetTempPath(), $"pss-fonts-{Guid.NewGuid():N}");
        try
        {
            var source = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(source)!);
            File.WriteAllText(source, sheet);
            prepare?.Invoke(root);

            var ensured = new List<string>();
            var context = Substitute.For<IAssetImportContext>();
            context.EnsureAsset(Arg.Do<string>(path =>
                    ensured.Add(Path.GetRelativePath(root, path).Replace('\\', '/'))))
                .Returns(Guid.NewGuid());
            Assert.Empty(new UiStyleSheetAssetImporter().CreateChildAssets(Guid.NewGuid(), source, context));
            return ensured;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static void Touch(string root, string relative)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "font");
    }

    /// <summary>A <c>font-family</c> path that exists in the project is recorded once; names and missing files are not.</summary>
    [Fact]
    public void CreateChildAssets_RecordsFontFilesTheSheetNames()
    {
        var ensured = FontsOf("""
            Label { font-family = "Assets/Fonts/Inter-Regular.ttf"; }
            .h1 { font-family = "Assets/Fonts/Inter-Regular.ttf"; }
            .h2 { font-family = "Assets/Fonts/Inter-Bold.otf"; }
            .name { font-family = "sans-serif"; }
            .gone { font-family = "Assets/Fonts/Missing.ttf"; }
            """, static root =>
        {
            Touch(root, "Assets/Fonts/Inter-Regular.ttf");
            Touch(root, "Assets/Fonts/Inter-Bold.otf");
        });

        Assert.Equal(["Assets/Fonts/Inter-Bold.otf", "Assets/Fonts/Inter-Regular.ttf"], [.. ensured.Order()]);
    }

    /// <summary>A sheet that does not parse records nothing instead of failing the scan.</summary>
    [Fact]
    public void CreateChildAssets_MalformedSheetRecordsNothing() =>
        Assert.Empty(FontsOf(".btn { font-family = \"Assets/f.ttf\"; ", static root => Touch(root, "Assets/f.ttf")));

    /// <summary>Stylesheets are strict PSS: CSS <c>prop: value;</c>, <c>--name</c> and <c>var()</c> are rejected.</summary>
    [Theory]
    [InlineData(".btn { color: #fff; }")]
    [InlineData("--accent: #4a90e2;")]
    [InlineData("$accent = #4a90e2; .btn { color = var(--accent); }")]
    public void CssSyntaxIsRejected(string css)
    {
        var path = Path.Combine(Path.GetTempPath(), $"css-{Guid.NewGuid():N}.pss");
        File.WriteAllText(path, css);
        try
        {
            Assert.ThrowsAny<FormatException>(() => UiStyleSheetAsset.LoadContent(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
