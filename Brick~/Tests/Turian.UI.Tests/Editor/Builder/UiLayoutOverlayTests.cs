namespace Turian.Tests;

/// <summary>The padding, margin and gap bands of the layout overlay, and that the gap bands match the rendered document.</summary>
public sealed class UiLayoutOverlayTests
{
    const string Flow = """
        <UI>
          <VisualElement name="root" style="width: 300; height: 200; padding: 10; gap: 8; flex-direction: row">
            <VisualElement name="fixed" style="width: 50; height: 40; margin: 4" />
            <VisualElement name="fill" style="flex-grow: 1; height: 60" />
            <VisualElement name="fit" style="padding: 5">
              <VisualElement name="fitInner" style="width: 30; height: 20" />
            </VisualElement>
          </VisualElement>
        </UI>
        """;

    const string Column = """
        <UI>
          <VisualElement name="root" style="width: 120; height: 300; gap: 12; flex-direction: column">
            <VisualElement name="top" style="width: 40; height: 30; margin: 3" />
            <VisualElement name="bottom" style="width: 40; height: 50; margin: 3" />
          </VisualElement>
        </UI>
        """;

    static (float X, float Y, float W, float H) Box(Rect rect) => (rect.X, rect.Y, rect.W, rect.H);

    /// <summary>The padding bands sit inside the rectangle, one per side, and never overlap.</summary>
    [Fact]
    public void PaddingBandsSitInsideTheRectangle()
    {
        var bands = UiLayoutOverlay.Padding(new Rect(10, 20, 100, 50), new Insets(1, 2, 3, 4));

        Assert.Equal([
            (10f, 20f, 100f, 2f),
            (10f, 66f, 100f, 4f),
            (10f, 22f, 1f, 44f),
            (107f, 22f, 3f, 44f),
        ], bands.Select(Box));
    }

    /// <summary>Padding larger than the rectangle is clipped to it, so no band leaves the rectangle.</summary>
    [Fact]
    public void OversizedPaddingIsClippedToTheRectangle()
    {
        var bands = UiLayoutOverlay.Padding(new Rect(0, 0, 10, 10), new Insets(20, 20, 20, 20));

        Assert.Equal([(0f, 0f, 10f, 10f)], bands.Select(Box));
    }

    /// <summary>The margin bands sit outside the rectangle, around it on every side.</summary>
    [Fact]
    public void MarginBandsSitOutsideTheRectangle()
    {
        var bands = UiLayoutOverlay.Margin(new Rect(10, 20, 100, 50), new Insets(1, 2, 3, 4));

        Assert.Equal([
            (9f, 18f, 104f, 2f),
            (9f, 70f, 104f, 4f),
            (9f, 20f, 1f, 50f),
            (110f, 20f, 3f, 50f),
        ], bands.Select(Box));
    }

    /// <summary>Gap bands in a row run from the first child's margin, be as long as the gap, and span both children.</summary>
    [Fact]
    public void RowGapBandsAreGapLongAndSpanTheNeighbours()
    {
        var bands = UiLayoutOverlay.Gaps([
            new UiLayoutBox(new Rect(0, 0, 20, 10), new Insets(0, 0, 2, 0)),
            new UiLayoutBox(new Rect(30, 2, 20, 10), default),
        ], Axis.Horizontal, 8f);

        Assert.Equal([(22f, 0f, 8f, 12f)], bands.Select(Box));
    }

    /// <summary>A column's gap bands run down from the first child's margin.</summary>
    [Fact]
    public void ColumnGapBandsAreGapTall()
    {
        var bands = UiLayoutOverlay.Gaps([
            new UiLayoutBox(new Rect(0, 0, 10, 20), new Insets(0, 0, 0, 2)),
            new UiLayoutBox(new Rect(0, 30, 10, 20), default),
            new UiLayoutBox(new Rect(0, 60, 10, 20), default),
        ], Axis.Vertical, 8f);

        Assert.Equal([(0f, 22f, 10f, 8f), (0f, 50f, 10f, 8f)], bands.Select(Box));
    }

    /// <summary>No gap band is drawn for a zero gap or for a single child.</summary>
    [Fact]
    public void NoGapBandWithoutAGapOrASecondChild()
    {
        var one = new UiLayoutBox(new Rect(0, 0, 10, 10), default);

        Assert.Empty(UiLayoutOverlay.Gaps([one, one], Axis.Horizontal, 0f));
        Assert.Empty(UiLayoutOverlay.Gaps([one], Axis.Horizontal, 8f));
    }

    /// <summary>The gap band is exactly the space the runtime left between sibling rectangles, margins excluded.</summary>
    [Fact]
    public void RowGapBandsMatchTheRenderedDistanceBetweenSiblings()
    {
        var session = UiBuilderSession.CreateInMemory(Flow);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var root = preview.LayoutsOf(session.Tree.Named("root"))[0];
        var children = new[] { "fixed", "fill", "fit" }.Select(name => Boxes(preview, session.Tree.Named(name))).ToList();

        var bands = UiLayoutOverlay.Gaps(children.Select(child => child[0]).ToList(), root.Direction, root.Gap);

        Assert.Equal(2, bands.Count);
        for (var i = 0; i < bands.Count; i++)
        {
            var before = children[i][0];
            var after = children[i + 1][0];
            var distance = after.Rect.X - after.Margin.Left - (before.Rect.X + before.Rect.W + before.Margin.Right);
            Assert.Equal(distance, bands[i].W, 0.5f);
            Assert.Equal(root.Gap, bands[i].W, 0.5f);
            Assert.Equal(before.Rect.X + before.Rect.W + before.Margin.Right, bands[i].X, 0.5f);
        }
    }

    /// <summary>The same holds down a column, where the gap is measured between the margins vertically.</summary>
    [Fact]
    public void ColumnGapBandsMatchTheRenderedDistanceBetweenSiblings()
    {
        var session = UiBuilderSession.CreateInMemory(Column);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var root = preview.LayoutsOf(session.Tree.Named("root"))[0];
        var top = Boxes(preview, session.Tree.Named("top"))[0];
        var bottom = Boxes(preview, session.Tree.Named("bottom"))[0];

        var bands = UiLayoutOverlay.Gaps([top, bottom], root.Direction, root.Gap);

        var distance = bottom.Rect.Y - bottom.Margin.Top - (top.Rect.Y + top.Rect.H + top.Margin.Bottom);
        Assert.Equal(Axis.Vertical, root.Direction);
        Assert.True(root.GapIsFixed);
        Assert.Equal(distance, Assert.Single(bands).H, 0.5f);
    }

    // The visible rectangles of an element with their margins, in paint order.
    static List<UiLayoutBox> Boxes(UiPreviewSession preview, UiNodeId id)
    {
        var rects = preview.RectsOf(id);
        var layouts = preview.LayoutsOf(id);
        return [.. rects.Select((rect, i) => new UiLayoutBox(rect, layouts[i].Margin))];
    }
}
