namespace Turian.Tests;

/// <summary>Protects attribute, text, rename, insert and delete edits: minimal patches and matching layout.</summary>
public sealed class UiSourceTreeEditTests
{
    const string Page =
        "<UI xmlns=\"urn:ui\">\n  <!-- keep -->\n  <Box name=\"box\">\n    <Label name=\"title\" text=\"old\" />\n  </Box>\n</UI>\n";

    /// <summary>Setting an attribute replaces only its value text and escapes it.</summary>
    [Fact]
    public void SetAttribute_ReplacesOnlyTheValueAndEscapesIt()
    {
        var tree = UiSourceTree.Parse(Page);
        var result = tree.Result(tree.SetAttribute(tree.Named("title"), "text", "A & <B> \"q\""));
        Assert.Equal(Page.Replace("old", "A &amp; &lt;B> &quot;q&quot;", StringComparison.Ordinal), result);
    }

    /// <summary>A single-quoted attribute keeps its quote style.</summary>
    [Fact]
    public void SetAttribute_KeepsSingleQuotes()
    {
        var tree = UiSourceTree.Parse("<A a='x' b=\"y\"/>");
        Assert.Equal("<A a='it&apos;s' b=\"y\"/>", tree.Result(tree.SetAttribute(tree.Tag("A"), "a", "it's")));
    }

    /// <summary>Tabs and line breaks in values are written as character references.</summary>
    [Fact]
    public void SetAttribute_EscapesWhitespaceControlCharacters()
    {
        var tree = UiSourceTree.Parse("<A a=\"x\"/>");
        Assert.Equal("<A a=\"1&#13;&#10;2&#9;3\"/>", tree.Result(tree.SetAttribute(tree.Tag("A"), "a", "1\r\n2\t3")));
    }

    /// <summary>A new attribute is added after the last one, with or without existing attributes.</summary>
    [Fact]
    public void SetAttribute_AddsAfterTheLastAttribute()
    {
        var tree = UiSourceTree.Parse(Page);
        Assert.Equal(Page.Replace("text=\"old\" />", "text=\"old\" class=\"big\" />", StringComparison.Ordinal),
            tree.Result(tree.SetAttribute(tree.Named("title"), "class", "big")));
        var bare = UiSourceTree.Parse("<UI><A/></UI>");
        Assert.Equal("<UI><A x=\"1\"/></UI>", bare.Result(bare.SetAttribute(bare.Tag("A"), "x", "1")));
    }

    /// <summary>A new attribute follows a one-attribute-per-line layout and newline style.</summary>
    [Fact]
    public void SetAttribute_FollowsOneAttributePerLineLayout()
    {
        var tree = UiSourceTree.Parse("<UI>\r\n  <A\r\n      x=\"1\"\r\n      y=\"2\" />\r\n</UI>");
        Assert.Equal("<UI>\r\n  <A\r\n      x=\"1\"\r\n      y=\"2\"\r\n      z=\"3\" />\r\n</UI>",
            tree.Result(tree.SetAttribute(tree.Tag("A"), "z", "3")));
    }

    /// <summary>Unquoted and valueless attributes become quoted when set.</summary>
    [Fact]
    public void SetAttribute_RepairsUnquotedAndValuelessAttributes()
    {
        var tree = UiSourceTree.Parse("<A a=1 b/>");
        Assert.Equal("<A a=\"2\" b/>", tree.Result(tree.SetAttribute(tree.Tag("A"), "a", "2")));
        Assert.Equal("<A a=1 b=\"3\"/>", tree.Result(tree.SetAttribute(tree.Tag("A"), "b", "3")));
    }

    /// <summary>Setting the same decoded value changes nothing, keeping the entity form.</summary>
    [Fact]
    public void SetAttribute_ReturnsNullWhenTheDecodedValueIsUnchanged()
    {
        var tree = UiSourceTree.Parse("<A t=\"a &amp; b\"/>");
        Assert.Null(tree.SetAttribute(tree.Tag("A"), "t", "a & b"));
    }

    /// <summary>Invalid names, characters, ids and incomplete tags are refused.</summary>
    [Fact]
    public void SetAttribute_RejectsBadArguments()
    {
        var tree = UiSourceTree.Parse("<A x='1'/>");
        var id = tree.Tag("A");
        Assert.Throws<ArgumentException>(() => tree.SetAttribute(id, "bad name", "v"));
        Assert.Throws<ArgumentException>(() => tree.SetAttribute(id, "x", "\u0001"));
        Assert.Throws<ArgumentException>(() => tree.SetAttribute(new UiNodeId(99), "x", "v"));
        Assert.Throws<ArgumentNullException>(() => tree.SetAttribute(id, "x", null!));
        Assert.Throws<InvalidOperationException>(() =>
        {
            var broken = UiSourceTree.Parse("<A x='1'");
            broken.SetAttribute(broken.Tag("A"), "x", "2");
        });
        Assert.NotNull(tree.SetAttribute(id, "x", "\U0001F600"));
    }

    /// <summary>Removing an attribute also removes the whitespace before it.</summary>
    [Fact]
    public void RemoveAttribute_TakesTheLeadingWhitespace()
    {
        var tree = UiSourceTree.Parse(Page);
        var id = tree.Named("title");
        Assert.Equal(Page.Replace(" text=\"old\"", string.Empty, StringComparison.Ordinal),
            tree.Result(tree.RemoveAttribute(id, "text")));
        Assert.Equal(Page.Replace(" name=\"title\"", string.Empty, StringComparison.Ordinal),
            tree.Result(tree.RemoveAttribute(id, "name")));
        Assert.Null(tree.RemoveAttribute(id, "missing"));
    }

    /// <summary>Setting text escapes it and expands self-closing elements.</summary>
    [Fact]
    public void SetText_EscapesAndExpandsSelfClosingElements()
    {
        var text = UiSourceTree.Parse("<A>hi</A>");
        Assert.Equal("<A>a&lt;b]]&gt;</A>", text.Result(text.SetText(text.Tag("A"), "a<b]]>")));
        Assert.Equal("<A></A>", text.Result(text.SetText(text.Tag("A"), string.Empty)));
        var closing = UiSourceTree.Parse("<A x=\"1\" />");
        Assert.Equal("<A x=\"1\">t</A>", closing.Result(closing.SetText(closing.Tag("A"), "t")));
        var bare = UiSourceTree.Parse("<A/>");
        Assert.Equal("<A>t</A>", bare.Result(bare.SetText(bare.Tag("A"), "t")));
    }

    /// <summary>Unchanged text is a no-op; elements with children or without an end tag are refused.</summary>
    [Fact]
    public void SetText_ReturnsNullWhenUnchangedAndRefusesStructure()
    {
        var same = UiSourceTree.Parse("<A>x<!--c-->y</A>");
        Assert.Null(same.SetText(same.Tag("A"), "xy"));
        var empty = UiSourceTree.Parse("<A/>");
        Assert.Null(empty.SetText(empty.Tag("A"), string.Empty));
        var parent = UiSourceTree.Parse("<A><B/></A>");
        Assert.Throws<InvalidOperationException>(() => parent.SetText(parent.Tag("A"), "x"));
        var open = UiSourceTree.Parse("<A>x");
        Assert.Throws<InvalidOperationException>(() => open.SetText(open.Tag("A"), "y"));
        Assert.Throws<ArgumentNullException>(() => same.SetText(same.Tag("A"), null!));
    }

    /// <summary>Renaming rewrites the start and end tag only.</summary>
    [Fact]
    public void Rename_ChangesStartAndEndTag()
    {
        var tree = UiSourceTree.Parse("<UI><A x='1'>t</A><A/></UI>");
        Assert.Equal("<UI><Panel x='1'>t</Panel><A/></UI>", tree.Result(tree.Rename(tree.Elements[1].Id, "Panel")));
        Assert.Equal("<UI><A x='1'>t</A><x:P/></UI>", tree.Result(tree.Rename(tree.Elements[2].Id, "x:P")));
        Assert.Null(tree.Rename(tree.Elements[1].Id, "A"));
        Assert.Throws<ArgumentException>(() => tree.Rename(tree.Elements[1].Id, "1x"));
        var open = UiSourceTree.Parse("<A>");
        Assert.Equal("<B>", open.Result(open.Rename(open.Tag("A"), "B")));
    }

    /// <summary>An inserted element copies the indentation of its siblings.</summary>
    [Fact]
    public void InsertElement_MatchesSiblingIndentation()
    {
        var tree = UiSourceTree.Parse(Page);
        var ui = tree.Tag("UI");
        var button = new[] { ("text", "OK") };
        Assert.Equal(Page.Replace("  </Box>\n", "  </Box>\n  <Button text=\"OK\" />\n", StringComparison.Ordinal),
            tree.Result(tree.InsertElement(ui, 1, "Button", button)));
        Assert.Equal(Page.Replace("  <Box ", "  <Button text=\"OK\" />\n  <Box ", StringComparison.Ordinal),
            tree.Result(tree.InsertElement(ui, 0, "Button", button)));
    }

    /// <summary>Inserting into a self-closing parent expands it in LF, CRLF and tab layouts.</summary>
    [Fact]
    public void InsertElement_ExpandsSelfClosingParentsInEveryLayout()
    {
        const string expected = "<UI>\n  <Panel>\n    <Label />\n  </Panel>\n</UI>";
        foreach (var (source, result) in new[]
                 {
                     ("<UI>\n  <Panel />\n</UI>", expected),
                     ("<UI>\r\n  <Panel />\r\n</UI>", expected.Replace("\n", "\r\n", StringComparison.Ordinal)),
                     ("<UI>\n\t<Panel />\n</UI>", "<UI>\n\t<Panel>\n\t\t<Label />\n\t</Panel>\n</UI>"),
                 })
        {
            var tree = UiSourceTree.Parse(source);
            Assert.Equal(result, tree.Result(tree.InsertElement(tree.Tag("Panel"), 0, "Label")));
        }
    }

    /// <summary>Empty, inline and mixed-content parents get a sensible layout.</summary>
    [Fact]
    public void InsertElement_HandlesEmptyInlineAndMixedParents()
    {
        var empty = UiSourceTree.Parse("<UI>\n</UI>");
        Assert.Equal("<UI>\n    <A />\n</UI>", empty.Result(empty.InsertElement(empty.Tag("UI"), 0, "A")));
        var none = UiSourceTree.Parse("<UI></UI>");
        Assert.Equal("<UI>\n    <A />\n</UI>", none.Result(none.InsertElement(none.Tag("UI"), 0, "A")));
        var inline = UiSourceTree.Parse("<UI><A/><B/></UI>");
        Assert.Equal("<UI><A/><C/><B/></UI>", inline.Result(inline.InsertElement(inline.Tag("UI"), 1, "C")));
        var mixed = UiSourceTree.Parse("<P>hello</P>");
        Assert.Equal("<P>hello\n    <B />\n</P>", mixed.Result(mixed.InsertElement(mixed.Tag("P"), 0, "B")));
        var lines = UiSourceTree.Parse("<P>\n  text\n</P>");
        Assert.Equal("<P>\n  text\n    <B />\n</P>", lines.Result(lines.InsertElement(lines.Tag("P"), 0, "B")));
    }

    /// <summary>Text content of an inserted element is escaped.</summary>
    [Fact]
    public void InsertElement_WritesEscapedTextContent()
    {
        var tree = UiSourceTree.Parse("<UI>\n  <A/>\n</UI>");
        var result = tree.Result(tree.InsertElement(tree.Tag("UI"), 1, "Label", [("name", "x")], "A&B"));
        Assert.Equal("<UI>\n  <A/>\n  <Label name=\"x\">A&amp;B</Label>\n</UI>", result);
    }

    /// <summary>Fragments are re-indented to the target and must be exactly one well-formed element.</summary>
    [Fact]
    public void InsertFragment_ReindentsMultiLineBlocksAndValidates()
    {
        var tree = UiSourceTree.Parse(Page);
        var ui = tree.Tag("UI");
        var result = tree.Result(tree.InsertFragment(ui, 1, "\n<Box>\r\n  <Label/>\r\n</Box>\n"));
        Assert.Equal(Page.Replace("  </Box>\n", "  </Box>\n  <Box>\n    <Label/>\n  </Box>\n", StringComparison.Ordinal), result);
        Assert.Throws<ArgumentException>(() => tree.InsertFragment(ui, 0, "<A/><B/>"));
        Assert.Throws<ArgumentException>(() => tree.InsertFragment(ui, 0, "text"));
        Assert.Throws<ArgumentException>(() => tree.InsertFragment(ui, 0, "<A>"));
        Assert.Throws<ArgumentException>(() => tree.InsertFragment(ui, 0, string.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.InsertFragment(ui, 5, "<A/>"));
        Assert.Throws<ArgumentException>(() => tree.InsertElement(ui, 0, "1x"));
        Assert.Throws<ArgumentException>(() => tree.InsertElement(ui, 0, "A", [("1x", "v")]));
        var open = UiSourceTree.Parse("<A>");
        Assert.Throws<InvalidOperationException>(() => open.InsertElement(open.Tag("A"), 0, "B"));
    }

    /// <summary>A copied fragment has its indentation removed.</summary>
    [Fact]
    public void GetFragment_RemovesIndentationForCopying()
    {
        var tree = UiSourceTree.Parse(Page);
        Assert.Equal("<Box name=\"box\">\n  <Label name=\"title\" text=\"old\" />\n</Box>", tree.GetFragment(tree.Named("box")));
    }

    /// <summary>Deleting removes the element's lines including children; the root cannot be deleted.</summary>
    [Fact]
    public void DeleteElement_RemovesTheWholeLineAndItsChildren()
    {
        var tree = UiSourceTree.Parse(Page);
        Assert.Equal("<UI xmlns=\"urn:ui\">\n  <!-- keep -->\n  <Box name=\"box\">\n  </Box>\n</UI>\n",
            tree.Result(tree.DeleteElement(tree.Named("title"))));
        Assert.Equal("<UI xmlns=\"urn:ui\">\n  <!-- keep -->\n</UI>\n", tree.Result(tree.DeleteElement(tree.Named("box"))));
        Assert.Throws<InvalidOperationException>(() => tree.DeleteElement(tree.Tag("UI")));
    }

    /// <summary>Deleting handles inline, shared-line, trailing and CRLF layouts.</summary>
    [Fact]
    public void DeleteElement_HandlesInlineSharedLineAndCrLfLayouts()
    {
        var inline = UiSourceTree.Parse("<UI><A/><B/></UI>");
        Assert.Equal("<UI><B/></UI>", inline.Result(inline.DeleteElement(inline.Tag("A"))));
        var shared = UiSourceTree.Parse("<UI>\n  <A/> <B/>\n</UI>");
        Assert.Equal("<UI>\n  <B/>\n</UI>", shared.Result(shared.DeleteElement(shared.Tag("A"))));
        var trailing = UiSourceTree.Parse("<UI>\n  <A/>\n  <B/> ");
        Assert.Equal("<UI>\n  <A/>\n", trailing.Result(trailing.DeleteElement(trailing.Tag("B"))));
        var crlf = UiSourceTree.Parse("<UI>\r\n  <A/>\r\n  <B/>\r\n</UI>");
        Assert.Equal("<UI>\r\n  <B/>\r\n</UI>", crlf.Result(crlf.DeleteElement(crlf.Tag("A"))));
    }

    /// <summary>Hand-made edits are validated: overlapping or out-of-range patches are refused.</summary>
    [Fact]
    public void Apply_RejectsOverlappingAndOutOfRangePatches()
    {
        var tree = UiSourceTree.Parse("<A x='1'/>");
        var ids = new UiNodeId?[] { tree.Tag("A") };
        Assert.Throws<InvalidOperationException>(() =>
            tree.Apply(new UiEdit(tree, "overlap", [new(0, 4, "a"), new(2, 2, "b")], ids)));
        Assert.Throws<InvalidOperationException>(() => tree.Apply(new UiEdit(tree, "range", [new(5, 99, "a")], ids)));
        var padded = tree.Apply(new UiEdit(tree, "pad", [new(10, 0, " "), new(0, 0, " ")], ids));
        Assert.Equal(" <A x='1'/> ", padded.Source);
        Assert.Equal(tree.Tag("A"), padded.Tag("A"));
    }

    /// <summary>Without any indented child, insertion falls back to four spaces and inline siblings.</summary>
    [Fact]
    public void InsertElement_FallsBackToFourSpacesWhenNoIndentIsKnown()
    {
        var tree = UiSourceTree.Parse("<UI><A/><B />\n</UI>");
        Assert.Equal("<UI><A/><B>\n    <X/>\n</B>\n</UI>", tree.Result(tree.InsertElement(tree.Tag("B"), 0, "X")));
    }

    /// <summary>An edit applies only to the tree it was made for.</summary>
    [Fact]
    public void Apply_RejectsForeignEditsAndNull()
    {
        var tree = UiSourceTree.Parse("<A x='1'/>");
        var edit = tree.SetAttribute(tree.Tag("A"), "x", "2");
        Assert.Throws<InvalidOperationException>(() => UiSourceTree.Parse("<A x='1'/>").Apply(edit!));
        Assert.Throws<ArgumentNullException>(() => tree.Apply(null!));
        Assert.Equal("Set x", edit!.Description);
        Assert.Equal("attribute:1:x", edit.CoalesceKey);
        Assert.Single(edit.Patches);
    }
}
