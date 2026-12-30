namespace Turian.Tests;

/// <summary>
/// Clip-aware picking, preview-only reveal of hidden content, preview data and the unrendered markers.
/// </summary>
public sealed class UiPreviewContentTests
{
    const string Scrolling = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1; flex-direction: column">
            <ScrollView name="scroll" style="height: 100; background-color: #222222">
              <VisualElement name="tall" style="height: 400; flex-shrink: 0; background-color: #ff0000" />
              <VisualElement name="far" style="height: 40; flex-shrink: 0; background-color: #00ff00" />
            </ScrollView>
            <VisualElement name="below" style="height: 50; background-color: #0000ff" />
          </VisualElement>
        </UI>
        """;

    const string Hidden = """
        <UI>
          <Style src="gone.pss" />
          <VisualElement name="root" style="flex-grow: 1">
            <Tabs name="tabs">
              <Tab header="One"><Label name="one" text="1" /></Tab>
              <Tab header="Two"><Label name="two" text="2" /></Tab>
            </Tabs>
            <Window name="win" open="false" title="Dialog" style="width: 120; height: 80">
              <Button name="inwin">Go</Button>
            </Window>
          </VisualElement>
        </UI>
        """;

    const string Rows = """
        <UI>
          <VisualElement>
            <Label name="title" text="{Title}" />
            <Repeat items="{Rows}" as="r"><Label name="row" text="{r.Name}" /></Repeat>
          </VisualElement>
        </UI>
        """;

    static UiPreviewSession Preview(UiBuilderSession session, int width = 400, int height = 300)
    {
        var preview = new UiPreviewSession(session);
        preview.Resize(width, height);
        preview.Update();
        return preview;
    }

    /// <summary>Content outside a ScrollView's viewport is not pickable and has no visible outline.</summary>
    [Fact]
    public void HitTest_RespectsAScrollViewClip()
    {
        var session = UiBuilderSession.CreateInMemory(Scrolling);
        using var preview = Preview(session);
        var tree = session.Tree;
        var scroll = Assert.Single(preview.RectsOf(tree.Named("scroll")));
        var below = Assert.Single(preview.RectsOf(tree.Named("below")));

        var tall = Assert.Single(preview.RectsOf(tree.Named("tall")));
        Assert.True(tall.Y + tall.H <= scroll.Y + scroll.H + 0.5f, "the visible part ends with the viewport");
        Assert.Empty(preview.RectsOf(tree.Named("far")));
        var farBounds = preview.Bounds.Single(b => b.Id == tree.Named("far"));
        Assert.NotNull(farBounds.Clip);
        Assert.Null(farBounds.Visible);

        Assert.Equal(tree.Named("tall"), preview.HitTest(scroll.X + 5, scroll.Y + 5));
        Assert.Equal(tree.Named("below"), preview.HitTest(below.X + 5, below.Y + 5));
        Assert.NotEqual(tree.Named("tall"), preview.HitTest(scroll.X + 5, scroll.Y + scroll.H + 20));
        Assert.NotEqual(tree.Named("far"), preview.HitTest(scroll.X + 5, farBounds.Rect.Y + 5));
    }

    /// <summary>
    /// Nested clipping containers intersect: content is visible only where every one of them shows it.
    /// </summary>
    [Fact]
    public void Bounds_NestedClipsIntersect()
    {
        var session = UiBuilderSession.CreateInMemory("""
            <UI>
              <VisualElement style="flex-grow: 1; flex-direction: column">
                <ScrollView name="outer" style="height: 100">
                  <VisualElement style="height: 50; flex-shrink: 0" />
                  <ScrollView name="inner" style="height: 100; flex-shrink: 0">
                    <VisualElement name="item" style="height: 200; flex-shrink: 0; background-color: #ff0000" />
                  </ScrollView>
                </ScrollView>
              </VisualElement>
            </UI>
            """);
        using var preview = Preview(session);
        var tree = session.Tree;

        var outer = Assert.Single(preview.RectsOf(tree.Named("outer")));
        var item = Assert.Single(preview.RectsOf(tree.Named("item")));

        Assert.Equal(outer.Y + outer.H, item.Y + item.H, 0.5);
        Assert.Equal(50, item.H, 0.5);
    }

    /// <summary>JSON null values and nested objects convert to bindable data.</summary>
    [Fact]
    public void TryParse_ConvertsNullsAndNesting()
    {
        Assert.True(UiPreviewData.TryParse("{ \"a\": null, \"b\": { \"c\": [ 1, 2.5, true, \"x\" ] } }", out var data, out _));

        var root = Assert.IsType<Dictionary<string, object?>>(data);
        Assert.Null(root["a"]);
        var list = Assert.IsType<List<object?>>(Assert.IsType<Dictionary<string, object?>>(root["b"])["c"]);
        Assert.Equal([1d, 2.5d, true, "x"], list);
        Assert.True(UiPreviewData.TryParse(null, out var none, out var error));
        Assert.Null(none);
        Assert.Null(error);
    }

    /// <summary>Bounds without a clip are visible as laid out, and a clip trims or removes them.</summary>
    [Fact]
    public void Bounds_VisiblePartFollowsTheClip()
    {
        var id = new UiNodeId(1);
        var rect = new Rect(10, 10, 100, 50);

        Assert.Equal(rect, new UiElementBounds(id, rect).Visible);
        Assert.Equal(new Rect(10, 10, 40, 50), new UiElementBounds(id, rect, new Rect(0, 0, 50, 200)).Visible);
        Assert.Null(new UiElementBounds(id, rect, new Rect(200, 200, 10, 10)).Visible);
        Assert.Null(new UiElementBounds(id, rect, new Rect(10, 60, 100, 10)).Visible);
    }

    /// <summary>
    /// Revealing an element in an unselected tab or a closed window draws it, without touching the source.
    /// </summary>
    [Fact]
    public void Reveal_ShowsHiddenContentInThePreviewOnly()
    {
        var session = UiBuilderSession.CreateInMemory(Hidden);
        using var preview = Preview(session);
        var tree = session.Tree;
        var source = session.Source;

        Assert.NotEmpty(preview.RectsOf(tree.Named("one")));
        Assert.Empty(preview.RectsOf(tree.Named("two")));
        Assert.Empty(preview.RectsOf(tree.Named("inwin")));
        Assert.False(preview.Reveal(tree.Named("one")));

        Assert.True(preview.Reveal(tree.Named("two")));
        Assert.True(preview.Update());
        Assert.NotEmpty(preview.RectsOf(tree.Named("two")));
        Assert.Empty(preview.RectsOf(tree.Named("one")));

        Assert.True(preview.Reveal(tree.Named("inwin")));
        preview.Update();
        Assert.NotEmpty(preview.RectsOf(tree.Named("inwin")));
        Assert.Empty(preview.RectsOf(tree.Named("two")));
        Assert.False(preview.Reveal(tree.Named("inwin")));

        Assert.True(preview.Reveal(tree.Named("one")));
        preview.Update();
        Assert.NotEmpty(preview.RectsOf(tree.Named("one")));
        Assert.Empty(preview.RectsOf(tree.Named("inwin")));

        preview.Reveal(tree.Named("two"));
        preview.Update();
        Assert.True(preview.Reveal(null));
        preview.Update();
        Assert.NotEmpty(preview.RectsOf(tree.Named("one")));
        Assert.Empty(preview.RectsOf(tree.Named("two")));
        Assert.False(preview.Reveal(null));
        Assert.False(preview.Reveal(new UiNodeId(9999)));
        Assert.Equal(source, session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>The hierarchy marks elements the preview did not draw, and stops once they are revealed.</summary>
    [Fact]
    public void Hierarchy_MarksUnrenderedElements()
    {
        var session = UiBuilderSession.CreateInMemory(Hidden);
        using var preview = Preview(session);
        var tree = session.Tree;

        string Label(string name) => UiHierarchyModel.Flatten(tree, preview: preview)
            .Single(row => row.Id == UiHierarchyModel.RowId(tree.Named(name))).Label;

        Assert.EndsWith("(not rendered)", Label("two"), StringComparison.Ordinal);
        Assert.EndsWith("(not rendered)", Label("inwin"), StringComparison.Ordinal);
        Assert.DoesNotContain("not rendered", Label("one"), StringComparison.Ordinal);
        Assert.DoesNotContain("not rendered", Label("root"), StringComparison.Ordinal);
        var style = tree.Elements.Single(static e => e.Name == "Style");
        Assert.False(UiHierarchyModel.IsUnrendered(UiOutline.Of(tree).Find(style.Id)!, preview));

        preview.Reveal(tree.Named("two"));
        preview.Update();
        Assert.DoesNotContain("not rendered", Label("two"), StringComparison.Ordinal);
        Assert.DoesNotContain("not rendered", UiHierarchyModel.Flatten(tree).Single(row =>
            row.Id == UiHierarchyModel.RowId(tree.Named("two"))).Label, StringComparison.Ordinal);

        session.SetSource("<UI>\n<VisualElement>\n</UI>");
        preview.Update();
        Assert.False(UiHierarchyModel.IsUnrendered(UiOutline.Of(tree).Find(tree.Tag("Tabs"))!, preview));
    }

    /// <summary>Rows follow the preview's renders, so a reveal updates the markers without a document change.</summary>
    [Fact]
    public void Hierarchy_RefreshRebuildsRowsWhenThePreviewRendersAgain()
    {
        var session = UiBuilderSession.CreateInMemory(Hidden);
        using var preview = Preview(session);
        var model = new UiHierarchyModel();
        var two = UiHierarchyModel.RowId(session.Tree.Named("two"));

        model.Refresh(session, null, preview);
        Assert.EndsWith("(not rendered)", model.Rows.Single(row => row.Id == two).Label, StringComparison.Ordinal);

        preview.Reveal(session.Tree.Named("two"));
        preview.Update();
        model.Refresh(session, null, preview);
        Assert.DoesNotContain("not rendered", model.Rows.Single(row => row.Id == two).Label, StringComparison.Ordinal);
    }

    /// <summary>Valid JSON feeds Repeat and bindings; invalid JSON reports and keeps the last good data.</summary>
    [Fact]
    public void DataJson_FeedsBindingsAndKeepsTheLastGoodData()
    {
        var session = UiBuilderSession.CreateInMemory(Rows);
        using var preview = Preview(session);
        var tree = session.Tree;
        Assert.Empty(preview.RectsOf(tree.Named("row")));

        preview.DataJson = "{ \"Title\": \"Hi\", \"Rows\": [ { \"Name\": \"a\" }, { \"Name\": \"b\" } ] }";
        Assert.True(preview.Update());
        Assert.Equal(2, preview.RectsOf(tree.Named("row")).Count);
        Assert.Null(preview.DataError);

        preview.DataJson = "{ \"Rows\": [ ";
        Assert.True(preview.Update());
        Assert.NotNull(preview.DataError);
        Assert.Equal(2, preview.RectsOf(tree.Named("row")).Count);
        var diagnostic = Assert.Single(preview.Diagnostics);
        Assert.Equal(UiPreviewSeverity.Error, diagnostic.Severity);
        Assert.StartsWith("Preview data:", diagnostic.Message, StringComparison.Ordinal);
        Assert.Single(UiDiagnosticsList.Collect(session, preview));

        preview.DataJson = "[1]";
        preview.Update();
        Assert.Contains("object", preview.DataError, StringComparison.Ordinal);
        Assert.Equal(2, preview.RectsOf(tree.Named("row")).Count);

        preview.DataJson = "{ \"Rows\": [ { \"Name\": \"only\" } ] }";
        preview.Update();
        Assert.Null(preview.DataError);
        Assert.Empty(preview.Diagnostics);
        Assert.Single(preview.RectsOf(tree.Named("row")));

        preview.DataJson = "  ";
        preview.Update();
        Assert.Null(preview.DataError);
        Assert.Empty(preview.RectsOf(tree.Named("row")));
        Assert.False(preview.Update());
    }

    /// <summary>Assigning the same text again does not render again.</summary>
    [Fact]
    public void DataJson_SameTextDoesNotRenderAgain()
    {
        using var preview = Preview(UiBuilderSession.CreateInMemory(Rows));
        preview.DataJson = "{ \"Title\": \"x\" }";
        Assert.True(preview.Update());

        preview.DataJson = "{ \"Title\": \"x\" }";

        Assert.False(preview.Update());
        preview.DataJson = null!;
        Assert.True(preview.Update());
        Assert.Equal(string.Empty, preview.DataJson);
    }

    /// <summary>A seed holds every bound path, nests item fields under their collection, and renders rows.</summary>
    [Fact]
    public void Seed_CoversBoundPathsAndRendersRows()
    {
        const string source = """
            <UI>
              <VisualElement>
                <Label binding-text="{BrowserTitle}" />
                <Label text="Score {Player.Score} of {Total}" />
                <List name="cat" binding-items="{Entries}" as="entry" binding-selected-index="{SelectedIndex, mode=TwoWay}">
                  <Label binding-text="{entry.Title}" />
                  <Label binding-text="{entry.Meta.Detail}" />
                </List>
                <Button binding-enabled="{CanOpen}">Go</Button>
                <Repeat items="{Others}"><Label name="other" text="{item.Name}" /></Repeat>
              </VisualElement>
            </UI>
            """;
        var session = UiBuilderSession.CreateInMemory(source);

        var json = UiPreviewData.Seed(session.Tree);

        Assert.True(UiPreviewData.TryParse(json, out var data, out _));
        var root = Assert.IsType<Dictionary<string, object?>>(data);
        Assert.Equal(["BrowserTitle", "Player", "Total", "Entries", "SelectedIndex", "CanOpen", "Others"],
            [.. root.Keys]);
        Assert.Equal(true, root["CanOpen"]);
        Assert.Equal(0d, root["SelectedIndex"]);
        var entry = Assert.IsType<Dictionary<string, object?>>(Assert.Single(Assert.IsType<List<object?>>(root["Entries"])));
        Assert.Equal("Title", entry["Title"]);
        Assert.Equal("Detail", Assert.IsType<Dictionary<string, object?>>(entry["Meta"])["Detail"]);
        Assert.Equal("Name", Assert.IsType<Dictionary<string, object?>>(
            Assert.Single(Assert.IsType<List<object?>>(root["Others"])))["Name"]);

        using var preview = Preview(session);
        preview.DataJson = json;
        preview.Update();
        Assert.Empty(preview.Diagnostics);
        Assert.Single(preview.RectsOf(session.Tree.Named("other")));
        Assert.Equal("{}", UiPreviewData.Seed(UiSourceTree.Parse("<UI><VisualElement/></UI>")));
        Assert.Equal("{}", UiPreviewData.Seed(UiSourceTree.Parse("<UI><VisualElement style=\"width: {Nope}\"/></UI>")));
        Assert.Equal("{}", UiPreviewData.Seed(UiSourceTree.Parse(string.Empty)));
        Assert.Equal("{}", UiPreviewData.Seed(UiSourceTree.Parse("<UI><Label text=\"{ }\" /></UI>")));
    }

    /// <summary>
    /// A path used as a value and as a parent keeps the object, and a path through a collection uses its sample item.
    /// </summary>
    [Fact]
    public void Seed_ResolvesConflictingPathsToObjects()
    {
        var tree = UiSourceTree.Parse("""
            <UI>
              <Label text="{A}" />
              <Label text="{A.B}" />
              <Label text="{Items.First}" />
              <List items="{Items}" as="i"><Label text="{i.X}" /></List>
              <List items="{Items}" as="j"><Label text="{j.Y}" /></List>
              <Label text="{Items.Z}" />
            </UI>
            """);

        UiPreviewData.TryParse(UiPreviewData.Seed(tree), out var data, out _);

        var root = (Dictionary<string, object?>)data!;
        Assert.IsType<Dictionary<string, object?>>(root["A"]);
        var item = (Dictionary<string, object?>)Assert.Single((List<object?>)root["Items"]!)!;
        Assert.Equal(["First", "X", "Y", "Z"], item.Keys.Order(StringComparer.Ordinal));
    }
}
