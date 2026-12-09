namespace Turian.Tests;

/// <summary>Which resize handles an element's size kinds enable, why the others are disabled, and where they are hit.</summary>
public sealed class UiResizeHandleTests
{
    static UiElementLayout Layout(UiSizeKind width, UiSizeKind height) =>
        new(default, default, 0f, Axis.Vertical, width, height, true);

    /// <summary>A fixed or content-sized axis can be written, while a fill or a percentage cannot.</summary>
    [Theory]
    [InlineData(UiSizeKind.Fixed, true)]
    [InlineData(UiSizeKind.Fit, true)]
    [InlineData(UiSizeKind.Fill, false)]
    [InlineData(UiSizeKind.Other, false)]
    public void AnAxisIsEnabledOnlyForFixedOrFit(UiSizeKind kind, bool enabled)
    {
        Assert.Equal(enabled, UiResizeHandles.Enabled(kind));
    }

    /// <summary>The right handle changes the width, the bottom handle the height, and the corner whichever is enabled.</summary>
    [Fact]
    public void EachHandleChangesItsAxes()
    {
        var fixedFill = Layout(UiSizeKind.Fixed, UiSizeKind.Fill);
        Assert.Equal((true, false), UiResizeHandles.Axes(UiResizeHandle.Right, fixedFill));
        Assert.Equal((false, false), UiResizeHandles.Axes(UiResizeHandle.Bottom, fixedFill));
        Assert.Equal((true, false), UiResizeHandles.Axes(UiResizeHandle.Corner, fixedFill));
        Assert.Equal((false, true), UiResizeHandles.Axes(UiResizeHandle.Bottom, Layout(UiSizeKind.Other, UiSizeKind.Fit)));
    }

    /// <summary>A disabled handle gives the reason from the size kind of its axis, and an enabled one gives none.</summary>
    [Fact]
    public void ADisabledHandleGivesTheReasonOfItsAxis()
    {
        var layout = Layout(UiSizeKind.Fill, UiSizeKind.Other);

        Assert.Equal("Width fills the parent (flex-grow); remove flex-grow or set a fixed width in the inspector to resize.",
            UiResizeHandles.Reason(UiResizeHandle.Right, layout));
        Assert.Contains("percentage", UiResizeHandles.Reason(UiResizeHandle.Bottom, layout), StringComparison.Ordinal);
        Assert.Contains("Width", UiResizeHandles.Reason(UiResizeHandle.Corner, layout), StringComparison.Ordinal);
        Assert.Null(UiResizeHandles.Reason(UiResizeHandle.Right, Layout(UiSizeKind.Fixed, UiSizeKind.Fill)));
        Assert.Null(UiResizeHandles.Reason(UiResizeHandle.Corner, Layout(UiSizeKind.Fixed, UiSizeKind.Fill)));
    }

    /// <summary>A press hits the handle it is on, with a hit area of ten pixels, and misses beyond it.</summary>
    [Fact]
    public void HitTestFindsTheHandleWithinItsHitArea()
    {
        var rect = new Rect(100, 50, 200, 100);

        Assert.Equal(UiResizeHandle.Corner, UiResizeHandles.HitTest(rect, new Vector2(300, 150)));
        Assert.Equal(UiResizeHandle.Corner, UiResizeHandles.HitTest(rect, new Vector2(305, 155)));
        Assert.Equal(UiResizeHandle.Right, UiResizeHandles.HitTest(rect, new Vector2(304, 100)));
        Assert.Equal(UiResizeHandle.Bottom, UiResizeHandles.HitTest(rect, new Vector2(200, 152)));
        Assert.Null(UiResizeHandles.HitTest(rect, new Vector2(306, 100)));
        Assert.Null(UiResizeHandles.HitTest(rect, new Vector2(200, 100)));
    }

    /// <summary>A measured size rounds to whole pixels and never drops below one.</summary>
    [Theory]
    [InlineData(12.6f, 13f)]
    [InlineData(12.4f, 12f)]
    [InlineData(0.2f, 1f)]
    [InlineData(-30f, 1f)]
    public void MeasuredSizesAreWholePixelsOfAtLeastOne(float size, float expected)
    {
        Assert.Equal(expected, UiResizeHandles.Round(size));
    }
}
