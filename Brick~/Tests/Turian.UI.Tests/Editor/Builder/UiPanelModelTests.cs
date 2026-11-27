namespace Turian.Tests;

/// <summary>Hierarchy rows, selection sync, inspector rules and canvas geometry behind the builder panel.</summary>
public sealed class UiPanelModelTests
{
    const string Document = """
        <UI xmlns="https://turian.mass4.org/ui" xmlns:x="urn:x">
          <Style src="theme.pss" />
          <VisualElement name="root" class="a b">
            <Label name="title" text="Hello" />
            <Button>Go</Button>
            <VisualElement name="box"><Label name="deep" /></VisualElement>
          </VisualElement>
        </UI>
        """;

    static UiBuilderSession Session() => UiBuilderSession.CreateInMemory(Document);

    /// <summary>Rows follow document order with depth, expanders, labels and dimmed configuration elements.</summary>
    [Fact]
    public void Flatten_ProducesDepthLabelsAndTints()
    {
        var tree = Session().Tree;
        var dim = new GuiColor(0x808080ff);
        var rows = UiHierarchyModel.Flatten(tree, dim);

        Assert.Equal(tree.Elements.Count, rows.Count);
        Assert.Equal(["UI", "Style", "VisualElement #root .a.b", "Label #title", "Button", "VisualElement #box", "Label #deep"],
            rows.Select(static r => r.Label));
        Assert.Equal([0, 1, 1, 2, 2, 2, 3], rows.Select(static r => r.Depth));
        Assert.Equal([true, false, true, false, false, true, false], rows.Select(static r => r.HasChildren));
        Assert.Equal(dim, rows[1].Tint);
        Assert.Null(rows[0].Tint);
        Assert.All(rows, static row => Assert.True(UiHierarchyModel.TryParse(row.Id, out var id) && (UiNodeId)row.Tag! == id));
        Assert.False(UiHierarchyModel.TryParse("nope", out _));
    }

    /// <summary>A selection made elsewhere is pushed into the tree and its ancestors open.</summary>
    [Fact]
    public void Refresh_PushesSessionSelectionAndRevealsIt()
    {
        var session = Session();
        var model = new UiHierarchyModel();
        model.Refresh(session);
        var root = UiHierarchyModel.RowId(session.Tree.Named("root"));
        var box = UiHierarchyModel.RowId(session.Tree.Named("box"));
        model.State.SetExpanded(root, false);
        model.State.SetExpanded(box, false);

        session.Select(session.Tree.Named("deep"));
        model.Refresh(session);

        Assert.Equal([UiHierarchyModel.RowId(session.Tree.Named("deep"))], model.State.SelectedIds);
        Assert.False(model.State.IsCollapsed(root));
        Assert.False(model.State.IsCollapsed(box));
        Assert.Null(model.PullSelection());
    }

    /// <summary>Clicks in the tree become one session selection with the active row last, and do not echo back.</summary>
    [Fact]
    public void PullSelection_ReadsMultiSelectionWithActiveLast()
    {
        var session = Session();
        var model = new UiHierarchyModel();
        model.Refresh(session);
        var visible = model.Rows.Select(static r => r.Id).ToList();
        var title = session.Tree.Named("title");
        var box = session.Tree.Named("box");

        model.State.Select(UiHierarchyModel.RowId(title), visible);
        model.State.Select(UiHierarchyModel.RowId(box), visible, toggle: true);
        var pulled = model.PullSelection();

        Assert.Equal(new[] { title, box }, pulled);
        Assert.Null(model.PullSelection());
        session.Select(pulled!);
        model.Refresh(session);
        Assert.Equal(new[] { title, box }, session.Selection);
        Assert.Equal(UiHierarchyModel.RowId(box), model.State.SelectedId);
        Assert.Null(model.PullSelection());
    }

    /// <summary>A new tree rebuilds the rows and a deleted element drops out of the selection sync.</summary>
    [Fact]
    public void Refresh_FollowsEditsToTheTree()
    {
        var session = Session();
        var model = new UiHierarchyModel();
        model.Refresh(session);
        var deep = session.Tree.Named("deep");
        session.Select(deep);
        model.Refresh(session);

        session.DeleteElement(deep);
        model.Refresh(session);

        Assert.Equal(6, model.Rows.Count);
        Assert.Empty(model.State.SelectedIds);
        Assert.Null(model.PullSelection());
    }

    /// <summary>Row ids round-trip.</summary>
    [Fact]
    public void RowId_RoundTrips()
    {
        Assert.True(UiHierarchyModel.TryParse(UiHierarchyModel.RowId(new UiNodeId(42)), out var id));
        Assert.Equal(new UiNodeId(42), id);
    }

    /// <summary>Name, class and text come first; namespace declarations are hidden; text mirrors the runtime.</summary>
    [Fact]
    public void Fields_OrderStandardRowsFirstAndPickTheTextTarget()
    {
        var session = Session();
        var tree = session.Tree;

        var root = UiInspectorModel.Fields(tree, tree.Elements[0]);
        Assert.Equal(["name", "class", "text"], root.Select(static f => f.Name));
        Assert.All(root, static f => Assert.False(f.Exists));

        var box = UiInspectorModel.Fields(tree, tree.Elements.Single(static e => e.Attribute("name")?.Value == "root"));
        Assert.Equal(["name", "class", "text"], box.Select(static f => f.Name));
        Assert.Equal("a b", box[1].Value);
        Assert.False(box[2].Exists);

        var button = UiInspectorModel.Fields(tree, tree.Elements.Single(static e => e.Name == "Button"));
        Assert.Equal(new UiInspectorField("text", "Go", UiFieldKind.InnerText, true), button[2]);

        var label = UiInspectorModel.Fields(tree, tree.Elements.Single(static e => e.Attribute("name")?.Value == "title"));
        Assert.Equal(new UiInspectorField("text", "Hello", UiFieldKind.Attribute, true), label[2]);
    }

    /// <summary>Other attributes follow in source order, without duplicating the standard rows.</summary>
    [Fact]
    public void Fields_ListOtherAttributesInSourceOrder()
    {
        var tree = UiSourceTree.Parse("<UI xmlns=\"u\"><A z=\"1\" name=\"n\" a=\"2\" x:b=\"3\" xmlns:x=\"urn\" /></UI>");

        var fields = UiInspectorModel.Fields(tree, tree.Elements[1]);

        Assert.Equal(["name", "class", "text", "z", "a", "x:b"], fields.Select(static f => f.Name));
        Assert.True(fields[3].Removable);
        Assert.False(fields[1].Removable);
    }

    /// <summary>Typing into a field is one coalesced undo step; equal and empty-absent values change nothing.</summary>
    [Fact]
    public void Commit_CoalescesTypingAndIgnoresNoOps()
    {
        var session = Session();
        var id = session.Tree.Named("title");
        var field = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[0];

        Assert.False(UiInspectorModel.Commit(session, id, field, field.Value));
        var classField = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[1];
        Assert.False(UiInspectorModel.Commit(session, id, classField, string.Empty));
        Assert.False(session.CanUndo);

        Assert.True(UiInspectorModel.Commit(session, id, field, "t"));
        field = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[0];
        Assert.True(UiInspectorModel.Commit(session, id, field, "ti"));
        field = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[0];
        Assert.True(UiInspectorModel.Commit(session, id, field, "tit"));

        Assert.Equal("tit", session.Tree.Find(id)!.Attribute("name")!.Value);
        Assert.True(session.Undo());
        Assert.Equal("title", session.Tree.Find(id)!.Attribute("name")!.Value);
        Assert.False(session.CanUndo);
    }

    /// <summary>Inner text and added attributes commit through the right session edit.</summary>
    [Fact]
    public void Commit_WritesInnerTextAndNewAttributes()
    {
        var session = Session();
        var button = session.Tree.Elements.Single(static e => e.Name == "Button");
        var text = UiInspectorModel.Fields(session.Tree, button)[2];

        Assert.True(UiInspectorModel.Commit(session, button.Id, text, "Run & Go"));
        Assert.Contains("<Button>Run &amp; Go</Button>", session.Source, StringComparison.Ordinal);

        var title = session.Tree.Named("title");
        var classField = UiInspectorModel.Fields(session.Tree, session.Tree.Find(title)!)[1];
        Assert.True(UiInspectorModel.Commit(session, title, classField, "big"));
        Assert.Equal("big", session.Tree.Find(title)!.Attribute("class")!.Value);
    }

    /// <summary>Attributes can be removed and added by name with validation.</summary>
    [Fact]
    public void RemoveAndAdd_ChangeTheAttributeSet()
    {
        var session = Session();
        var id = session.Tree.Named("title");
        var text = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[2];

        Assert.True(UiInspectorModel.Remove(session, id, text));
        Assert.Null(session.Tree.Find(id)!.Attribute("text"));
        Assert.False(UiInspectorModel.Remove(session, id, text with { Exists = false }));
        Assert.False(UiInspectorModel.Remove(session, id, new UiInspectorField("text", "x", UiFieldKind.InnerText, true)));

        Assert.True(UiInspectorModel.Add(session, id, " tooltip "));
        Assert.Equal(string.Empty, session.Tree.Find(id)!.Attribute("tooltip")!.Value);
        Assert.False(UiInspectorModel.Add(session, id, "tooltip"));
        Assert.False(UiInspectorModel.Add(session, id, "1bad"));
        Assert.False(UiInspectorModel.Add(session, id, "xmlns:y"));
        Assert.False(UiInspectorModel.Add(session, new UiNodeId(9999), "ok"));
    }

    /// <summary>Read-only sessions refuse every inspector edit and report why.</summary>
    [Fact]
    public void Commit_ReadOnlySessionRefuses()
    {
        var session = Session();
        session.IsReadOnly = true;
        var id = session.Tree.Named("title");
        var field = UiInspectorModel.Fields(session.Tree, session.Tree.Find(id)!)[0];

        Assert.False(UiInspectorModel.Commit(session, id, field, "changed"));
        Assert.False(UiInspectorModel.Remove(session, id, field));
        Assert.NotNull(session.LastError);
        Assert.False(session.IsDirty);
    }

    /// <summary>Attribute names follow the XML name rules the source tree can write.</summary>
    [Theory]
    [InlineData("tooltip", true)]
    [InlineData("binding-text", true)]
    [InlineData("x:y", true)]
    [InlineData("_a", true)]
    [InlineData("", false)]
    [InlineData("1a", false)]
    [InlineData("a b", false)]
    [InlineData("a=b", false)]
    [InlineData("xmlns", false)]
    [InlineData("xmlns:x", false)]
    public void IsValidAttributeName_FollowsXmlRules(string name, bool expected)
        => Assert.Equal(expected, UiInspectorModel.IsValidAttributeName(name));

    /// <summary>The preview fits inside the canvas, centered, without magnifying.</summary>
    [Fact]
    public void Fit_CentersAndNeverMagnifies()
    {
        var area = new Rect(10, 20, 400, 200);

        var wide = UiCanvasGeometry.Fit(1000, 250, area);
        Assert.Equal(400f, wide.W, 0.01);
        Assert.Equal(100f, wide.H, 0.01);
        Assert.Equal(10f, wide.X, 0.01);
        Assert.Equal(70f, wide.Y, 0.01);

        var small = UiCanvasGeometry.Fit(100, 50, area);
        Assert.Equal(100f, small.W, 0.01);
        Assert.Equal(160f, small.X, 0.01);
        Assert.Equal(95f, small.Y, 0.01);

        Assert.Equal(0f, UiCanvasGeometry.Fit(0, 50, area).W, 0.001);
        Assert.Equal(0f, UiCanvasGeometry.Fit(100, 50, new Rect(0, 0, 0, 10)).W, 0.001);
        Assert.Equal(400f, UiCanvasGeometry.Fit(100, 50, area, 4f).W, 0.01);
    }

    /// <summary>Screen points and preview pixels convert both ways at the drawn scale.</summary>
    [Fact]
    public void Mapping_ConvertsBetweenScreenAndPreview()
    {
        var placed = new Rect(100, 50, 200, 100);

        var point = UiCanvasGeometry.ToPreview(placed, 400, new Vector2(150, 100));
        Assert.Equal(new Vector2(100, 100), point);
        Assert.Null(UiCanvasGeometry.ToPreview(placed, 400, new Vector2(99, 100)));
        Assert.Null(UiCanvasGeometry.ToPreview(placed, 400, new Vector2(300, 100)));
        Assert.Null(UiCanvasGeometry.ToPreview(new Rect(0, 0, 0, 0), 400, new Vector2(0, 0)));

        var screen = UiCanvasGeometry.ToScreen(placed, 400, new Rect(40, 20, 80, 60));
        Assert.Equal(120f, screen.X, 0.01);
        Assert.Equal(60f, screen.Y, 0.01);
        Assert.Equal(40f, screen.W, 0.01);
        Assert.Equal(30f, screen.H, 0.01);
        Assert.Equal(0f, UiCanvasGeometry.ToScreen(placed, 0, new Rect(1, 1, 1, 1)).W, 0.001);
    }
}
