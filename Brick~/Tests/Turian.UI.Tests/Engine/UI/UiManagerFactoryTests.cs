namespace Turian.Tests;

/// <summary>Exercises document previews with stylesheets, relative assets and JSON binding contexts.</summary>
public sealed class UiManagerFactoryTests : IDisposable
{
    readonly string directory = Directory.CreateTempSubdirectory("turian-ui-preview-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(directory, recursive: true);

    /// <summary>Preview JSON supports nested objects, lists, numbers, booleans and null values.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenderPng_BindsJson(bool insideAssets)
    {
        var folder = insideAssets ? Path.Combine(directory, "Assets", "UI") : directory;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "panel.ui");
        File.WriteAllText(path, """
            <UI>
              <Style src="theme.pss" /><Style src="missing.pss" />
              <VisualElement style="flex-grow: 1; background-color: {Panel.Color}">
                <Repeat items="{Rows}" as="row"><Label text="{row}" /></Repeat>
              </VisualElement>
            </UI>
            """);
        File.WriteAllText(Path.Combine(folder, "theme.pss"), "Label { font-size = 10; }");
        var png = new UiManagerFactory().RenderPng(path, 100, 100, """
            { "Panel": { "Color": "#ff0000" }, "Rows": ["text", 1, 0.25, true, false, null] }
            """);
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(100, bitmap.Width);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(90, 90));
    }

    string Write(string relative, string content)
    {
        var path = Path.Combine(directory, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    static void WritePng(string path, SKColor color)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(color);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    const string projectRelativeDocument = """
        <UI>
          <Style src="Assets/UI/theme.pss" />
          <VisualElement class="panel"><Image src="Assets/Textures/red.png" style="width: 40; height: 40" /></VisualElement>
        </UI>
        """;

    /// <summary>A stylesheet and an image named by project-relative paths resolve from the project, not the document.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenderPng_ResolvesProjectRelativeStyleAndImage(bool explicitRoot)
    {
        var path = Write("Assets/Stage/UI/panel.ui", projectRelativeDocument);
        Write("Assets/UI/theme.pss", ".panel { width = expand; height = expand; background-color = #0000ff; }");
        WritePng(Path.Combine(directory, "Assets/Textures/red.png"), SKColors.Red);

        var png = new UiManagerFactory().RenderPng(path, 100, 100, null, explicitRoot ? directory : null);

        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 20));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(80, 80));
    }

    /// <summary>With a known project, a document outside an <c>Assets</c> folder still resolves from the project.</summary>
    [Fact]
    public void RenderPng_UsesTheGivenProjectRootOutsideAssets()
    {
        var path = Write("Docs/panel.ui", """
            <UI><Style src="Content/theme.pss" /><VisualElement class="panel" /></UI>
            """);
        Write("Content/theme.pss", ".panel { width = expand; height = expand; background-color = #00ff00; }");

        using var bitmap = SKBitmap.Decode(new UiManagerFactory().RenderPng(path, 60, 60, null, directory));

        Assert.Equal(SKColors.Lime, bitmap.GetPixel(30, 30));
    }

    /// <summary>A path relative to the document keeps working next to the project-relative one.</summary>
    [Fact]
    public void RenderPng_StillAcceptsDocumentRelativeStyle()
    {
        var path = Write("Assets/UI/panel.ui", """<UI><Style src="theme.pss" /><VisualElement class="panel" /></UI>""");
        Write("Assets/UI/theme.pss", ".panel { width = expand; height = expand; background-color = #00ff00; }");

        using var bitmap = SKBitmap.Decode(new UiManagerFactory().RenderPng(path, 60, 60, null, directory));

        Assert.Equal(SKColors.Lime, bitmap.GetPixel(30, 30));
    }

    /// <summary>A root that fills the preview keeps the same inset on every side, as it does in the game.</summary>
    [Fact]
    public void RenderPng_RootFillsThePreviewExactly()
    {
        var path = Write("panel.ui", """
            <UI><Style src="theme.pss" /><VisualElement class="screen"><VisualElement class="inner" /></VisualElement></UI>
            """);
        Write("theme.pss", """
            .screen { width = expand; height = expand; padding = 8; background-color = #ff0000; }
            .inner { width = expand; height = expand; background-color = #00ff00; }
            """);

        using var bitmap = SKBitmap.Decode(new UiManagerFactory().RenderPng(path, 100, 80, null));

        Assert.Equal(SKColors.Lime, bitmap.GetPixel(91, 71));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(92, 71));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(91, 72));
        Assert.Equal(SKColors.Lime, bitmap.GetPixel(8, 8));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(7, 8));
    }

    /// <summary>A binding to a data asset reads from the data context under the asset's whole identity.</summary>
    [Fact]
    public void RenderPng_MocksADataAssetBindingByItsIdentity()
    {
        var id = Guid.NewGuid();
        var path = Write("panel.ui", $$"""
            <UI><VisualElement style="flex-grow: 1; background-color: {asset://{{id}}}" /></UI>
            """);

        using var bitmap = SKBitmap.Decode(new UiManagerFactory().RenderPng(path, 40, 40,
            $$"""{ "asset://{{id}}": "#ff0000" }"""));

        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 20));
    }

    /// <summary>Preview documents can render without a JSON binding context.</summary>
    [Fact]
    public void RenderPng_WithoutData()
    {
        var path = Path.Combine(directory, "panel.ui");
        File.WriteAllText(path, "<UI><VisualElement style=\"flex-grow: 1; background-color: #00ff00\" /></UI>");
        using var bitmap = SKBitmap.Decode(new UiManagerFactory().RenderPng(path, 32, 24, null));
        Assert.Equal(SKColors.Lime, bitmap.GetPixel(16, 12));
    }
}
