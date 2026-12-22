namespace Turian.Tests;

/// <summary>Group duplicate and move, and safe rename of the references that name an element.</summary>
public sealed class UiStructureEditingTests
{
    const string Header = "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"title\">";
    const string TitleLine = "        <Label name=\"title\" text=\"title is here\" />";
    const string GoLine = "        <Button name=\"go\" focus-left=\"title\" focus-right=\"#title\" "
        + "focus-up=\"id:6f1d2c3e-0000-4000-8000-0000000000ff\" />";

    static readonly string Panels = """
        <UI xmlns="https://turian.mass4.org/ui">
            <VisualElement name="a">
                <Label name="one" />
                <Label name="two" />
                <Label name="three" />
            </VisualElement>
            <VisualElement name="b" />
        </UI>

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    static readonly string References = """
        <UI xmlns="https://turian.mass4.org/ui" initial-focus="title">
            <!-- the header -->
            <VisualElement name="root">
                <Label name="title" text="title is here" />
                <Button name="go" focus-left="title" focus-right="#title" focus-up="id:6f1d2c3e-0000-4000-8000-0000000000ff" />
                <Flyout anchor="title"><MenuItem text="A" /></Flyout>
                <Bindings><Binding element="title" property="text" path="Title" /></Bindings>
                <Label text="no name" />
            </VisualElement>
        </UI>

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    static string Join(params string[] lines) => string.Join("\n", lines);

    static UiBuilderSession Panel() => UiBuilderSession.CreateInMemory(Panels);

    static UiBuilderSession Refs() => UiBuilderSession.CreateInMemory(References);

    /// <summary>Structure edits add line breaks using the source document's existing newline convention.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void InsertAndMove_PreserveTheSourceNewlineStyle(string newline)
    {
        var source = string.Join(newline, "<UI>", "  <VisualElement name=\"a\">", "    <Label name=\"one\" />",
            "  </VisualElement>", "  <VisualElement name=\"b\" />", "</UI>", "");
        var session = UiBuilderSession.CreateInMemory(source);

        Assert.True(session.MoveElements([session.Tree.Named("one")], session.Tree.Named("b"), 0));

        Assert.Contains("</VisualElement>" + newline + "  <VisualElement name=\"b\">" + newline
            + "    <Label name=\"one\" />", session.Source, StringComparison.Ordinal);
        if (newline == "\n")
        {
            Assert.DoesNotContain('\r', session.Source);
        }
        else
        {
            Assert.DoesNotContain('\n', session.Source.Replace("\r\n", string.Empty, StringComparison.Ordinal));
        }
    }

    /// <summary>Duplicating several elements puts each copy after its original and selects the copies, in one step.</summary>
    [Fact]
    public void DuplicateElements_CopiesEachAfterItsOriginalInOneStep()
    {
        var session = Refs();
        var tree = session.Tree;

        var copies = session.DuplicateElements([tree.Named("go"), tree.Named("title")]);

        Assert.Equal(2, copies.Count);
        Assert.Equal(copies, session.Selection);
        Assert.Equal(Join(
            Header,
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            TitleLine,
            TitleLine,
            GoLine,
            GoLine,
            "        <Flyout anchor=\"title\"><MenuItem text=\"A\" /></Flyout>",
            "        <Bindings><Binding element=\"title\" property=\"text\" path=\"Title\" /></Bindings>",
            "        <Label text=\"no name\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);

        Assert.True(session.Undo());
        Assert.Equal(References, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>Duplicating nothing, or only the root, changes nothing.</summary>
    [Fact]
    public void DuplicateElements_ReturnsNothingWhenNothingIsCopyable()
    {
        var session = Refs();

        Assert.Empty(session.DuplicateElements([session.Tree.Tag("UI")]));
        Assert.Empty(session.DuplicateElements([]));
        Assert.Equal(References, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>Moving several elements into a parent keeps their order from the index on, in one undo step.</summary>
    [Fact]
    public void MoveElements_KeepsDocumentOrderAndUndoesInOneStep()
    {
        var session = Panel();
        var tree = session.Tree;

        Assert.True(session.MoveElements([tree.Named("three"), tree.Named("one")], tree.Named("b"), 0));

        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\">",
            "    <VisualElement name=\"a\">",
            "        <Label name=\"two\" />",
            "    </VisualElement>",
            "    <VisualElement name=\"b\">",
            "        <Label name=\"one\" />",
            "        <Label name=\"three\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);
        Assert.Equal([tree.Named("one"), tree.Named("three")], session.Selection);

        Assert.True(session.Undo());
        Assert.Equal(Panels, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>An element nested in another selected one moves with it; only the outer one stays selected.</summary>
    [Fact]
    public void MoveElements_SkipsElementsInsideAnotherSelectedElement()
    {
        var session = Panel();
        var tree = session.Tree;

        Assert.True(session.MoveElements([tree.Named("one"), tree.Named("a")], tree.Named("b"), 0));

        Assert.Equal([tree.Named("a")], session.Selection);
        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\">",
            "    <VisualElement name=\"b\">",
            "        <VisualElement name=\"a\">",
            "            <Label name=\"one\" />",
            "            <Label name=\"two\" />",
            "            <Label name=\"three\" />",
            "        </VisualElement>",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);
    }

    /// <summary>Moving an element into itself or into its own descendants is refused with a message.</summary>
    [Fact]
    public void MoveElements_RefusesCyclesAndReadOnlySessions()
    {
        var session = Panel();
        var tree = session.Tree;

        Assert.False(session.MoveElements([tree.Named("a")], tree.Named("one"), 0));
        Assert.NotNull(session.LastError);
        Assert.False(session.MoveElements([tree.Named("a")], tree.Named("a"), 0));
        Assert.Equal(Panels, session.Source);
        Assert.False(session.CanUndo);

        session.IsReadOnly = true;
        Assert.False(session.MoveElements([tree.Named("one")], tree.Named("b"), 0));
        Assert.Empty(session.DuplicateElements([tree.Named("one")]));
        Assert.Equal(Panels, session.Source);
    }

    /// <summary>Renaming sets the name and rewrites each reference to the old one; the rest of the text stays.</summary>
    [Fact]
    public void RenameName_RewritesNameReferencesAndKeepsOtherText()
    {
        var session = Refs();
        var title = session.Tree.Named("title");

        Assert.True(session.RenameName(title, "heading"));

        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"heading\">",
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            "        <Label name=\"heading\" text=\"title is here\" />",
            "        <Button name=\"go\" focus-left=\"heading\" focus-right=\"#heading\" "
                + "focus-up=\"id:6f1d2c3e-0000-4000-8000-0000000000ff\" />",
            "        <Flyout anchor=\"heading\"><MenuItem text=\"A\" /></Flyout>",
            "        <Bindings><Binding element=\"heading\" property=\"text\" path=\"Title\" /></Bindings>",
            "        <Label text=\"no name\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);
        Assert.Equal([title], session.Selection);

        Assert.True(session.Undo());
        Assert.Equal(References, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>A name given to an element that has none is added to its start tag.</summary>
    [Fact]
    public void RenameName_AddsTheAttributeWhenMissing()
    {
        var session = Refs();
        var label = session.Tree.Elements.Single(static e => e.Attribute("text")?.Value == "no name").Id;

        Assert.True(session.RenameName(label, "footer"));

        Assert.Contains("        <Label text=\"no name\" name=\"footer\" />\n", session.Source,
            StringComparison.Ordinal);
    }

    /// <summary>Invalid names, names another element has, and read-only sessions are refused with a message.</summary>
    [Theory]
    [InlineData("title")]
    [InlineData("1go")]
    [InlineData("a:b")]
    [InlineData("a b")]
    [InlineData("")]
    public void RenameName_RefusesInvalidAndTakenNames(string name)
    {
        var session = Refs();

        Assert.False(session.RenameName(session.Tree.Named("go"), name));
        Assert.NotNull(session.LastError);
        Assert.Equal(References, session.Source);
        Assert.False(session.CanUndo);

        session.IsReadOnly = true;
        Assert.False(session.RenameName(session.Tree.Named("go"), "next"));
        Assert.Equal(References, session.Source);
    }

    /// <summary>Renaming to the current name is not an edit, and an unchanged document saves byte for byte.</summary>
    [Fact]
    public void RenameName_SameNameIsNoEdit()
    {
        var session = Refs();

        Assert.False(session.RenameName(session.Tree.Named("title"), "title"));
        Assert.False(session.IsDirty);
        Assert.False(session.CanUndo);
        Assert.Equal(References, session.Source);
    }
}
