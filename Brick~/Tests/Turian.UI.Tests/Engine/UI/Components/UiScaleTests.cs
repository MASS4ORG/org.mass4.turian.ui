namespace Turian.Tests;

/// <summary>Tests for <see cref="UiScale.Resolve"/> — the framebuffer → logical-size math.</summary>
public sealed class UiScaleTests
{
    /// <summary>Constant pixel size is 1:1 with no canvas scaling.</summary>
    [Fact]
    public void ConstantPixelSize_IsOneToOne()
    {
        var s = UiScale.Resolve(1280, 720, UiScaleMode.ConstantPixelSize);

        Assert.Equal(1280, s.PixelWidth);
        Assert.Equal(720, s.PixelHeight);
        Assert.Equal(1f, s.CanvasScale);
    }

    /// <summary>At exactly the reference resolution the scale factor is 1.</summary>
    [Fact]
    public void ScaleWithScreenSize_AtReference_IsUnitScale()
    {
        var s = UiScale.Resolve(1920, 1080, UiScaleMode.ScaleWithScreenSize);

        Assert.Equal(1f, s.CanvasScale, 3);
    }

    /// <summary>Doubling both dimensions doubles the scale; halving halves it.</summary>
    [Theory]
    [InlineData(3840, 2160, 2f)]
    [InlineData(960, 540, 0.5f)]
    public void ScaleWithScreenSize_TracksResolution(int w, int h, float expected)
    {
        var s = UiScale.Resolve(w, h, UiScaleMode.ScaleWithScreenSize);

        Assert.Equal(expected, s.CanvasScale, 3);
        Assert.Equal(w, s.PixelWidth);
        Assert.Equal(h, s.PixelHeight);
    }

    /// <summary>A wide screen is scaled by width, height, a blend, the smaller ratio or the larger one.</summary>
    [Theory]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, 0f, 2f)]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, 1f, 1f)]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, 0.5f, 1.41421f)]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, -3f, 2f)]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, 7f, 1f)]
    [InlineData(UiScreenMatchMode.MatchWidthOrHeight, float.NaN, 1.41421f)]
    [InlineData(UiScreenMatchMode.Expand, 0f, 1f)]
    [InlineData(UiScreenMatchMode.Shrink, 1f, 2f)]
    public void ScaleWithScreenSize_MatchModes(UiScreenMatchMode mode, float match, float expected)
    {
        var s = UiScale.Resolve(3840, 1080, UiScaleMode.ScaleWithScreenSize, matchMode: mode,
            matchWidthOrHeight: match);

        Assert.Equal(expected, s.CanvasScale, 3);
    }

    /// <summary>The component keeps its match value inside 0..1 and defaults to the even blend.</summary>
    [Fact]
    public void Component_SanitisesMatch()
    {
        var panel = new UiDocumentComponent();
        Assert.Equal(0.5f, panel.MatchWidthOrHeight);
        Assert.Equal(UiScreenMatchMode.MatchWidthOrHeight, panel.ScreenMatchMode);

        panel.MatchWidthOrHeight = 4f;
        Assert.Equal(1f, panel.MatchWidthOrHeight);
        panel.MatchWidthOrHeight = float.NaN;
        Assert.Equal(0.5f, panel.MatchWidthOrHeight);
    }

    /// <summary>Constant physical size falls back to 1:1 until display DPI is available.</summary>
    [Fact]
    public void ConstantPhysicalSize_FallsBackToOneToOne()
    {
        var s = UiScale.Resolve(1280, 720, UiScaleMode.ConstantPhysicalSize);

        Assert.Equal(1f, s.CanvasScale);
    }

    /// <summary>Non-positive dimensions are rejected.</summary>
    [Fact]
    public void Resolve_RejectsNonPositiveFramebuffer()
    {
        Assert.Throws<ArgumentOutOfRangeException>(static () => UiScale.Resolve(0, 100, UiScaleMode.ConstantPixelSize));
        Assert.Throws<ArgumentOutOfRangeException>(static () => UiScale.Resolve(100, -1, UiScaleMode.ConstantPixelSize));
    }
}
