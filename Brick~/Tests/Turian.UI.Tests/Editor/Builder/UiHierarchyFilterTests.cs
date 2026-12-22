namespace Turian.Tests;

/// <summary>Hierarchy search, the selection that filtered rows keep, and the palette of widgets and templates.</summary>
public sealed class UiHierarchyFilterTests
{
    static readonly string Document = """
        <UI xmlns="https://turian.mass4.org/ui">
            <!-- lists -->
            <VisualElement name="root" class="a b">
                <Label name="title" text="Hello" />
                <Button>Go</Button>
                <VisualElement name="box"><Label name="deep" /></VisualElement>
            </VisualElement>
            <Template name="Card"><VisualElement /></Template>
        </UI>

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    static UiBuilderSession Session() => UiBuilderSession.CreateInMemory(Document);

    static string[] Labels(UiHierarchyModel model) => [.. model.Rows.Select(static r => r.Label)];

    /// <summary>A filter keeps matching rows with their ancestors, ignores case, and empty text restores every row.</summary>
    [Fact]
    public void Filter_KeepsMatchesWithAncestorsAndEmptyShowsAll()
    {
        var session = Session();
        var model = new UiHierarchyModel();

        model.Filter = "deep";
        model.Refresh(session);
        Assert.Equal(["UI", "VisualElement #root .a.b", "VisualElement #box", "Label #deep"], Labels(model));
        Assert.Equal([0, 1, 2, 3], model.Rows.Select(static r => r.Depth));
        Assert.Equal([true, true, true, false], model.Rows.Select(static r => r.HasChildren));

        model.Filter = "LABEL";
        model.Refresh(session);
        Assert.Equal(["UI", "VisualElement #root .a.b", "Label #title", "VisualElement #box", "Label #deep"],
            Labels(model));

        model.Filter = "nothing like this";
        model.Refresh(session);
        Assert.Empty(model.Rows);

        model.Filter = string.Empty;
        model.Refresh(session);
        Assert.Equal(session.Tree.Elements.Count, model.Rows.Count);
    }

    /// <summary>A selected element the filter hides stays selected when the user changes the visible selection.</summary>
    [Fact]
    public void Filter_KeepsHiddenSelectionWhenTheUserSelectsVisibleRows()
    {
        var session = Session();
        var title = session.Tree.Named("title");
        var box = session.Tree.Named("box");
        var deep = session.Tree.Named("deep");
        session.Select([title, deep]);
        var model = new UiHierarchyModel { Filter = "deep" };
        model.Refresh(session);
        var visible = model.Rows.Select(static r => r.Id).ToList();

        model.State.Select(UiHierarchyModel.RowId(deep), visible);
        Assert.Null(model.PullSelection());

        model.State.Select(UiHierarchyModel.RowId(box), visible);
        Assert.Equal([title, box], model.PullSelection());
        session.Select([title, box]);
        model.Refresh(session);
        Assert.Equal([title, box], session.Selection);
    }

    /// <summary>Widgets come in add-child order, and each template of the document follows as an instance.</summary>
    [Fact]
    public void Palette_ListsWidgetsByCategoryThenTemplates()
    {
        var palette = new UiPaletteModel(Session().Tree);

        var widgets = palette.Entries.Where(static e => e.InstanceXml is null).Select(static e => e.Name);
        Assert.Equal(UiHierarchyModel.AddChildGroups().SelectMany(static group => group.Tags), widgets);
        var card = Assert.Single(palette.Entries, static e => e.Category == "Templates");
        Assert.Equal(new UiPaletteEntry("Card", "Templates", string.Empty, "<Instance template=\"Card\" />"), card);
        Assert.Equal(card, palette.Entries[^1]);
    }

    /// <summary>The palette filter matches name, description and category; empty text returns everything.</summary>
    [Fact]
    public void Palette_FilterMatchesNameDescriptionAndCategory()
    {
        var palette = new UiPaletteModel(Session().Tree);

        Assert.Equal(palette.Entries, palette.Filter(string.Empty));
        Assert.Equal(palette.Entries, palette.Filter("   "));
        Assert.Contains(palette.Filter("button"), static e => e.Name == "Button");
        Assert.Contains(palette.Filter("CARD"), static e => e.Name == "Card");
        Assert.Contains(palette.Filter("templates"), static e => e.Name == "Card");
        Assert.Empty(palette.Filter("no such widget anywhere"));
    }

    /// <summary>Inserting a widget uses its starter content at the index and selects it; undo restores the text.</summary>
    [Fact]
    public void Palette_InsertsAWidgetAtAnIndexAsOneUndoStep()
    {
        var session = Session();
        var palette = new UiPaletteModel(session.Tree);
        var root = session.Tree.Named("root");

        var id = UiPaletteModel.Insert(session, palette.Entries.Single(static e => e.Name == "Button"), root, 0);

        Assert.NotNull(id);
        Assert.Equal("Button", session.Tree.Find(id.Value)!.Name);
        Assert.Equal([id.Value], session.Selection);
        Assert.Contains("        <Button id=\"", session.Source, StringComparison.Ordinal);
        Assert.Contains("text=\"Button\" />\n        <Label name=\"title\"", session.Source, StringComparison.Ordinal);

        Assert.True(session.Undo());
        Assert.Equal(Document, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>Inserting a template instance writes the instance element at the index.</summary>
    [Fact]
    public void Palette_InsertsATemplateInstance()
    {
        var session = Session();
        var palette = new UiPaletteModel(session.Tree);
        var root = session.Tree.Named("root");

        var id = UiPaletteModel.Insert(session, palette.Entries.Single(static e => e.Name == "Card"), root, 3);

        Assert.NotNull(id);
        Assert.Equal("Instance", session.Tree.Find(id.Value)!.Name);
        Assert.Contains("        <VisualElement name=\"box\"><Label name=\"deep\" /></VisualElement>\n"
            + "        <Instance template=\"Card\" />\n    </VisualElement>", session.Source, StringComparison.Ordinal);
        Assert.True(session.Undo());
        Assert.Equal(Document, session.Source);
    }

    /// <summary>Out-of-range indexes and read-only sessions are refused with a message and no change.</summary>
    [Fact]
    public void Palette_RefusesBadIndexesAndReadOnlySessions()
    {
        var session = Session();
        var palette = new UiPaletteModel(session.Tree);
        var root = session.Tree.Named("root");
        var button = palette.Entries.Single(static e => e.Name == "Button");

        Assert.Null(UiPaletteModel.Insert(session, button, root, 99));
        Assert.NotNull(session.LastError);
        Assert.Equal(Document, session.Source);

        session.IsReadOnly = true;
        Assert.Null(UiPaletteModel.Insert(session, button, root, 0));
        Assert.Equal(Document, session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>A document that is not edited saves back byte for byte.</summary>
    [Fact]
    public void NoEdit_RoundTripsByteForByte()
    {
        var session = Session();
        var palette = new UiPaletteModel(session.Tree);
        Assert.NotEmpty(palette.Filter("button"));

        Assert.Equal(Document, session.Source);
        Assert.False(session.IsDirty);
    }
}
