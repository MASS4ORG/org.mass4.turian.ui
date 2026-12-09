namespace Turian.Tests;

/// <summary>Resolved layout values the preview captures next to each element's rectangles.</summary>
public sealed class UiPreviewLayoutTests
{
    const string Sample = """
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

    const string Corpus = """
        <UI>
          <Template name="Badge"><VisualElement class="badge" style="width: 30; height: 20" /></Template>
          <VisualElement name="list" style="flex-direction: column; gap: 4; padding: 2 6">
            <Repeat items="{Rows}" as="row"><Label name="row" text="{row}" /></Repeat>
            <VisualElement name="row2" style="flex-direction: row; gap: 3">
              <Instance template="Badge" />
              <Instance template="Badge" />
            </VisualElement>
            <VisualElement name="empty" style="height: 0" />
          </VisualElement>
        </UI>
        """;

    static Rect Only(UiPreviewSession preview, UiNodeId id) => Assert.Single(preview.RectsOf(id));

    static UiElementLayout OnlyLayout(UiPreviewSession preview, UiNodeId id) => Assert.Single(preview.LayoutsOf(id));

    /// <summary>The captured padding, margin, gap and size kinds match the authored values.</summary>
    [Fact]
    public void Layouts_CarryTheResolvedValuesOfEachElement()
    {
        var session = UiBuilderSession.CreateInMemory(Sample);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var tree = session.Tree;

        var root = OnlyLayout(preview, tree.Named("root"));
        Assert.Equal(new Insets(10, 10, 10, 10), root.Padding);
        Assert.Equal(8, root.Gap, 0.5);
        Assert.Equal(Axis.Horizontal, root.Direction);
        Assert.Equal(UiSizeKind.Fixed, root.Width);
        Assert.Equal(UiSizeKind.Fixed, root.Height);

        var fixedChild = OnlyLayout(preview, tree.Named("fixed"));
        Assert.Equal(new Insets(4, 4, 4, 4), fixedChild.Margin);
        Assert.Equal(UiSizeKind.Fixed, fixedChild.Width);

        var fill = OnlyLayout(preview, tree.Named("fill"));
        Assert.Equal(UiSizeKind.Fill, fill.Width);
        Assert.Equal(UiSizeKind.Fixed, fill.Height);

        var fit = OnlyLayout(preview, tree.Named("fit"));
        Assert.Equal(new Insets(5, 5, 5, 5), fit.Padding);
        Assert.Equal(UiSizeKind.Fit, fit.Width);
        Assert.Equal(UiSizeKind.Fit, fit.Height);
    }

    /// <summary>A child sits at its parent's padding plus its own margin, and siblings are a gap apart.</summary>
    [Fact]
    public void Layouts_AgreeWithTheLaidOutRectangles()
    {
        var session = UiBuilderSession.CreateInMemory(Sample);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var tree = session.Tree;
        var root = OnlyLayout(preview, tree.Named("root"));
        var fixedChild = OnlyLayout(preview, tree.Named("fixed"));
        var rootRect = Only(preview, tree.Named("root"));
        var fixedRect = Only(preview, tree.Named("fixed"));
        var fillRect = Only(preview, tree.Named("fill"));
        var fitRect = Only(preview, tree.Named("fit"));
        var fitInner = Only(preview, tree.Named("fitInner"));

        Assert.Equal(root.Padding.Left + fixedChild.Margin.Left, fixedRect.X - rootRect.X, 0.5);
        Assert.Equal(root.Padding.Top + fixedChild.Margin.Top, fixedRect.Y - rootRect.Y, 0.5);
        Assert.Equal(root.Gap, fillRect.X - (fixedRect.X + fixedRect.W) - fixedChild.Margin.Right, 0.5);
        Assert.Equal(OnlyLayout(preview, tree.Named("fit")).Padding.Left, fitInner.X - fitRect.X, 0.5);
        Assert.Equal(30 + 10, fitRect.W, 0.5);
    }

    /// <summary>Every source element has one layout per rectangle, including elements that map to nothing.</summary>
    [Fact]
    public void Layouts_CountMatchesRectsForEveryElementOfACorpus()
    {
        var session = UiBuilderSession.CreateInMemory(Corpus);
        using var preview = new UiPreviewSession(session)
        {
            Data = new Dictionary<string, object?> { ["Rows"] = new List<object?> { "a", "b", "c" } },
        };
        preview.Resize(400, 300);
        preview.Update();

        foreach (var element in session.Tree.Elements)
        {
            Assert.Equal(preview.RectsOf(element.Id).Count, preview.LayoutsOf(element.Id).Count);
        }

        Assert.Equal(3, preview.LayoutsOf(session.Tree.Named("row")).Count);
        Assert.Empty(preview.LayoutsOf(session.Tree.Named("empty")));
    }

    /// <summary>Layouts are cleared with the bounds, so a re-render that draws fewer rows drops the extra ones.</summary>
    [Fact]
    public void Layouts_ClearWithTheBoundsOnRerender()
    {
        var session = UiBuilderSession.CreateInMemory(Corpus);
        using var preview = new UiPreviewSession(session)
        {
            Data = new Dictionary<string, object?> { ["Rows"] = new List<object?> { "a", "b", "c" } },
        };
        preview.Resize(400, 300);
        preview.Update();
        Assert.Equal(3, preview.LayoutsOf(session.Tree.Named("row")).Count);

        preview.Data = new Dictionary<string, object?> { ["Rows"] = new List<object?> { "a" } };
        preview.Update();

        Assert.Single(preview.LayoutsOf(session.Tree.Named("row")));
        var row = session.Tree.Named("row");
        Assert.Equal(preview.RectsOf(row).Count, preview.LayoutsOf(row).Count);
    }
}
