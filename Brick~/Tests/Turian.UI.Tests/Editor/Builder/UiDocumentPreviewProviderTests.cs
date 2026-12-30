namespace Turian.Tests;

/// <summary>The picture a <c>.ui</c> asset shows, rendered without a graphics device.</summary>
public sealed class UiDocumentPreviewProviderTests : IDisposable
{
    readonly BuilderTempDirectory directory = new();
    readonly UiDocumentPreviewProvider provider = new() { PollInterval = TimeSpan.Zero };

    /// <inheritdoc/>
    public void Dispose() => directory.Dispose();

    /// <inheritdoc/>
    [Fact]
    public void RendersOncePerStateOfTheDocumentAndItsSheets()
    {
        var sheet = directory.Write("menu.pss", ".panel { width = 960; height = 540; background-color = #ff0000; }");
        var document = directory.Write("menu.ui",
            "<UI>\n  <Style src=\"menu.pss\" />\n  <VisualElement class=\"panel\" />\n</UI>\n");

        var first = provider.RenderImage(document, null);

        Assert.NotNull(first);
        Assert.Equal((1280, 720), (first.Width, first.Height));
        var (inside, outside) = Pixels(first);
        Assert.NotEqual(inside, outside);
        Assert.Same(first, provider.RenderImage(document, null));

        File.WriteAllText(sheet, ".panel { width = 960; height = 540; background-color = #00ff00; }");
        var restyled = provider.RenderImage(document, null);

        Assert.NotNull(restyled);
        Assert.NotSame(first, restyled);
        Assert.NotEqual(inside, Pixels(restyled).Inside);
    }

    /// <inheritdoc/>
    [Fact]
    public void ADocumentThatCannotBeShownGivesNoPicture()
    {
        var broken = directory.Write("broken.ui", "<UI><Panel></UI>");

        Assert.Null(provider.RenderImage(broken, null));
        Assert.Null(provider.RenderImage(directory.FilePath("gone.ui"), null));
    }

    /// <summary>A document that only declares templates shows its first one, filling most of the picture.</summary>
    [Fact]
    public void ALibraryOfTemplatesShowsItsFirstTemplate()
    {
        var library = directory.Write("cards.ui", """
            <UI xmlns="https://turian.mass4.org/ui">
              <Template name="Card">
                <VisualElement style="width: 160px; height: 40px; background-color: #ff0000" />
              </Template>
            </UI>
            """);

        using var picture = SKBitmap.FromImage(provider.RenderImage(library, null));

        Assert.Equal(new SKColor(255, 0, 0), picture.GetPixel(640, 100));
        Assert.NotEqual(new SKColor(255, 0, 0), picture.GetPixel(640, 700));
    }

    static (SKColor Inside, SKColor Outside) Pixels(SKImage image)
    {
        using var bitmap = SKBitmap.FromImage(image);
        return (bitmap.GetPixel(10, 10), bitmap.GetPixel(1270, 710));
    }
}
