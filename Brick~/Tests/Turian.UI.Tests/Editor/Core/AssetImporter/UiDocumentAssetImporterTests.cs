namespace Turian.Tests;

/// <summary>Tests for <see cref="UiDocumentAssetImporter"/> — validation, JSON baking, dependency recording.</summary>
public sealed class UiDocumentAssetImporterTests
{
    readonly UiDocumentAssetImporter importer = new();

    /// <summary>Only <c>.ui</c> files (any case) are accepted.</summary>
    [Theory]
    [InlineData("menu.ui", true)]
    [InlineData("menu.UI", true)]
    [InlineData("theme.pss", false)]
    [InlineData("button.png", false)]
    [InlineData("", false)]
    public void IsValid_MatchesUiExtension(string path, bool expected) =>
        Assert.Equal(expected, importer.IsValid(path));

    /// <summary>Creating an asset from a path yields a <see cref="UiDocumentAsset"/> with that relative path.</summary>
    [Fact]
    public void CreateAsset_ReturnsUiDocumentAssetWithPath()
    {
        var asset = importer.CreateAsset("Assets/UI/menu.ui");
        var doc = Assert.IsType<UiDocumentAsset>(asset);
        Assert.Equal("Assets/UI/menu.ui", doc.RelativePath);
    }

    /// <summary>Importing bakes a JSON <c>.amui</c> artifact that round-trips to the same document.</summary>
    [Fact]
    public void ImportToCache_WritesRoundTrippableJson()
    {
        using var dir = new TempDir();
        var source = dir.Write("menu.ui",
            """
            <UI xmlns="https://turian.mass4.org/ui" initial-focus="play" cancel="OnBack">
              <VisualElement name="root">
                <Button name="play" focus-down="options">Play</Button>
                <Button name="options">Options</Button>
              </VisualElement>
            </UI>
            """);
        var importDir = dir.Sub("import");

        var artifacts = importer.ImportToCache(importer.CreateAsset("menu.ui"), source, importDir);

        var baked = Path.Combine(importDir, Assert.Single(artifacts));
        Assert.EndsWith(".amui", baked, StringComparison.Ordinal);
        var json = File.ReadAllText(baked);
        Assert.DoesNotContain(Path.GetFileName(dir.Path), json);
        var document = UiDocument.FromJson(json);
        Assert.Equal("root", document.Root.Name);
        Assert.Equal("play", document.InitialFocus);
        Assert.Equal("OnBack", document.CancelHandler);
        Assert.Equal("options", document.Find("play")!.Attributes["focus-down"]);
    }

    /// <summary>Malformed XML bakes an empty document instead of throwing.</summary>
    [Fact]
    public void ImportToCache_MalformedXml_BakesEmptyDocumentWithoutThrowing()
    {
        using var dir = new TempDir();
        var source = dir.Write("bad.ui", "<UI><VisualElement></UI>");
        var importDir = dir.Sub("import");

        var artifacts = importer.ImportToCache(importer.CreateAsset("bad.ui"), source, importDir);

        var baked = Path.Combine(importDir, Assert.Single(artifacts));
        var document = UiDocument.FromJson(File.ReadAllText(baked));
        Assert.Empty(document.Root.Children);
    }

    /// <summary>Referenced files that exist are recorded as dependencies; missing ones are skipped.</summary>
    [Fact]
    public void CreateChildAssets_RecordsReferencedFilesThatExist()
    {
        using var dir = new TempDir();
        dir.Write("theme.pss", ".x { color = #fff; }");
        dir.Write("button.png", "not really a png");
        var source = dir.Write("menu.ui",
            """
            <UI xmlns="https://turian.mass4.org/ui">
              <Style src="theme.pss" />
              <ImageButton image-normal="button.png" image-hover="missing.png" />
            </UI>
            """);

        var context = new RecordingContext();
        _ = importer.CreateChildAssets(Guid.NewGuid(), source, context).ToList();

        Assert.Contains(Path.Combine(dir.Path, "theme.pss"), context.Ensured);
        Assert.Contains(Path.Combine(dir.Path, "button.png"), context.Ensured);
        Assert.DoesNotContain(Path.Combine(dir.Path, "missing.png"), context.Ensured);
    }

    /// <summary>Project-relative stylesheets and images, as the runtime resolves them, are recorded too.</summary>
    [Fact]
    public void CreateChildAssets_ResolvesProjectRelativeReferences()
    {
        using var dir = new TempDir();
        dir.Write("Assets/Stage/theme.pss", ".x { color = #fff; }");
        dir.Write("Assets/Textures/button.png", "not really a png");
        var source = dir.Write("Assets/Stage/UI/menu.ui",
            """
            <UI xmlns="https://turian.mass4.org/ui">
              <Style src="Assets/Stage/theme.pss" />
              <ImageButton image-normal="Assets/Textures/button.png" image-hover="Assets/Textures/missing.png" />
            </UI>
            """);

        var context = new RecordingContext();
        _ = importer.CreateChildAssets(Guid.NewGuid(), source, context).ToList();

        Assert.Equal(
            [Path.Combine(dir.Path, "Assets", "Stage", "theme.pss"),
                Path.Combine(dir.Path, "Assets", "Textures", "button.png")],
            [.. context.Ensured.Order()]);
    }

    /// <summary>Documents named by instances, template bodies and a variant's base are recorded.</summary>
    [Fact]
    public void CreateChildAssets_RecordsReferencedDocuments()
    {
        using var dir = new TempDir();
        dir.Write("base.ui", "<UI/>");
        dir.Write("cards.ui", "<UI/>");
        dir.Write("icons.ui", "<UI/>");
        var source = dir.Write("menu.ui",
            """
            <UI>
              <Template name="Row"><Instance src="icons.ui" template="Icon"/></Template>
              <Instance src="cards.ui" template="Card"/>
            </UI>
            """);
        var variant = dir.Write("variant.ui", """<UI base="base.ui"/>""");

        var context = new RecordingContext();
        _ = importer.CreateChildAssets(Guid.NewGuid(), source, context).ToList();
        _ = importer.CreateChildAssets(Guid.NewGuid(), variant, context).ToList();

        Assert.Equal(
            [Path.Combine(dir.Path, "base.ui"), Path.Combine(dir.Path, "cards.ui"), Path.Combine(dir.Path, "icons.ui")],
            [.. context.Ensured.Order()]);
    }

    /// <summary>References in slot content, instance changes, variant inserts and parameters are recorded.</summary>
    [Fact]
    public void CreateChildAssets_RecordsReferencesInContentAndChanges()
    {
        using var dir = new TempDir();
        foreach (var name in new[] { "slot.png", "inserted.png", "passed.png", "default.png", "added.png", "back.png", "over.png" })
        {
            dir.Write(name, "x");
        }

        var source = dir.Write("menu.ui",
            """
            <UI>
              <Template name="Row" picture="default.png"><VisualElement/></Template>
              <Instance template="Row" picture="passed.png">
                <Insert into="x"><Image src="inserted.png"/></Insert>
                <Image src="slot.png" style='background-image: url("back.png")'/>
              </Instance>
            </UI>
            """);
        var variant = dir.Write("variant.ui",
            """<UI base="menu.ui"><Insert into="x"><Image src="added.png"/></Insert><Override target="x" style="background-image: over.png"/></UI>""");

        var context = new RecordingContext();
        _ = importer.CreateChildAssets(Guid.NewGuid(), source, context).ToList();
        _ = importer.CreateChildAssets(Guid.NewGuid(), variant, context).ToList();

        Assert.Equal(["added.png", "back.png", "default.png", "inserted.png", "menu.ui", "over.png", "passed.png", "slot.png"],
            context.Ensured.Select(static p => Path.GetFileName(p)).Distinct().Order());
    }

    sealed class RecordingContext : IAssetImportContext
    {
        public List<string> Ensured { get; } = [];

        public Guid EnsureAsset(string absolutePath)
        {
            Ensured.Add(Path.GetFullPath(absolutePath));
            return Guid.NewGuid();
        }

        public void ConfigureTexture(string absolutePath, bool isSrgb, bool flipGreenChannel) { }
    }

    sealed class TempDir : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ui-import-{Guid.NewGuid():N}");

        public TempDir() => Directory.CreateDirectory(Path);

        public string Write(string name, string content)
        {
            var full = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
            return full;
        }

        public string Sub(string name)
        {
            var full = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(full);
            return full;
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { }
        }
    }
}
