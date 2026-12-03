namespace Turian.Tests;

/// <summary>
/// How <c>Image</c> and <c>ImageButton</c> are sized: natural size, then stylesheet, then the <c>width</c> and
/// <c>height</c> attributes, then the inline style.
/// </summary>
public sealed class UiImageSizeTests
{
    static SKImage Picture()
    {
        using var bitmap = new SKBitmap(20, 10);
        bitmap.Erase(SKColors.Magenta);
        return SKImage.FromBitmap(bitmap);
    }

    static (float W, float H) SizeOf(string element, string? sheet = null)
    {
        using var image = Picture();
        var ui = new UiFrameHarness($"""<UI><VisualElement style="align-items: start">{element}</VisualElement></UI>""",
            sheet);
        var size = (0f, 0f);
        ui.Renderer.ImageResolver = name => name == "missing" ? null : image;
        ui.Renderer.ElementBoundsSink = (drawn, rect, _) =>
        {
            if (drawn.Name == "target")
            {
                size = (MathF.Round(rect.W), MathF.Round(rect.H));
            }
        };

        ui.Frame();

        Assert.Empty(ui.Renderer.Diagnostics);
        return size;
    }

    /// <summary>Each source of an image's size wins over the ones before it.</summary>
    [Theory]
    [InlineData("", null, 20, 10)]
    [InlineData("width=\"96\" height=\"96\"", null, 96, 96)]
    [InlineData("width=\"40\"", null, 40, 10)]
    [InlineData("height=\"40\"", null, 20, 40)]
    [InlineData("", "Image { width = 50; height = 30; }", 50, 30)]
    [InlineData("width=\"96\" height=\"96\"", "Image { width = 50; height = 30; }", 96, 96)]
    [InlineData("width=\"96\" style=\"width: 64; height: 48\"", "Image { width = 50; height = 30; }", 64, 48)]
    [InlineData("width=\"0\" height=\"0\"", null, 20, 10)]
    public void ImageSizePrecedence(string attributes, string? sheet, float width, float height) =>
        Assert.Equal((width, height), SizeOf($"""<Image name="target" src="a" {attributes} />""", sheet));

    /// <summary>A descendant rule sizes the image like any other element.</summary>
    [Fact]
    public void DescendantRulesSizeTheImage() => Assert.Equal((50f, 10f),
        SizeOf("""<Image name="target" src="a" />""", "VisualElement Image { width = 50; }"));

    /// <summary>The gap that stands in for a missing image takes the same size attributes.</summary>
    [Theory]
    [InlineData("", 32, 32)]
    [InlineData("width=\"96\" height=\"64\"", 96, 64)]
    public void MissingImagePlaceholder(string attributes, float width, float height) =>
        Assert.Equal((width, height), SizeOf($"""<Image name="target" src="missing" {attributes} />"""));

    /// <summary>An image button takes the same attributes, rules and inline style.</summary>
    [Theory]
    [InlineData("width=\"96\" height=\"96\"", null, 96, 96)]
    [InlineData("width=\"96\" height=\"96\"", "ImageButton { width = 50; height = 30; }", 96, 96)]
    [InlineData("width=\"96\" style=\"width: 64; height: 48\"", null, 64, 48)]
    [InlineData("", "ImageButton { width = 50; height = 30; }", 50, 30)]
    public void ImageButtonSizePrecedence(string attributes, string? sheet, float width, float height) =>
        Assert.Equal((width, height),
            SizeOf($"""<ImageButton name="target" image-normal="a" {attributes} />""", sheet));

    /// <summary>The picture is stretched over the sized node.</summary>
    [Fact]
    public void ThePictureFillsTheNode()
    {
        using var image = Picture();
        var ui = new UiFrameHarness("""<UI><Image src="a" width="80" height="60" /></UI>""");
        ui.Renderer.ImageResolver = _ => image;

        var pixels = ui.Frame();

        Assert.True(ui.IsColor(pixels, 75, 55, 255, 0, 255));
        Assert.False(ui.IsColor(pixels, 85, 55, 255, 0, 255));
    }

    /// <summary>Tools see the size attributes of both widgets.</summary>
    [Theory]
    [InlineData("Image")]
    [InlineData("ImageButton")]
    public void SizeAttributesAreDeclared(string tag)
    {
        var properties = UiWidgetCatalog.Find(tag)!.Properties;

        Assert.Equal(typeof(float?), properties.Single(static p => p.Attribute == "width").ValueType);
        Assert.Equal(typeof(float?), properties.Single(static p => p.Attribute == "height").ValueType);
    }
}
