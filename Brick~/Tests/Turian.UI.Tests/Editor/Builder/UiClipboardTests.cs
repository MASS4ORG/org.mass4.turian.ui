namespace Turian.Tests;

/// <summary>Copy, cut and paste on the session: pure XML, one undo step each, fresh ids and rebound references.</summary>
public sealed class UiClipboardTests
{
    static readonly string Document = """
        <UI xmlns="https://turian.mass4.org/ui" initial-focus="title">
            <!-- the header -->
            <VisualElement name="root">
                <Label name="title" text="Hi" focus-right="title" />
                <Button name="go" text="Go" focus-left="title" />
                <Label name="other" />
            </VisualElement>
        </UI>

        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    const string Title = "<Label name=\"title\" text=\"Hi\" focus-right=\"title\" />";
    const string Go = "<Button name=\"go\" text=\"Go\" focus-left=\"title\" />";

    static string Join(params string[] lines) => string.Join("\n", lines);

    static UiBuilderSession Session() => UiBuilderSession.CreateInMemory(Document);

    /// <summary>Copies serialize the selection in document order, skipping the root and nested selections.</summary>
    [Fact]
    public void CopyElements_SerializesInDocumentOrderAndSkipsRootAndNestedElements()
    {
        var session = Session();
        var tree = session.Tree;
        var root = tree.Named("root");

        Assert.Equal(Title, session.CopyElements([tree.Named("title")]));
        Assert.Equal(Join(Title, Go), session.CopyElements([tree.Named("go"), tree.Named("title")]));
        Assert.Equal(Join(
            "<VisualElement name=\"root\">",
            "    " + Title,
            "    " + Go,
            "    <Label name=\"other\" />",
            "</VisualElement>"), session.CopyElements([tree.Named("title"), root]));
        Assert.Null(session.CopyElements([tree.Tag("UI")]));
        Assert.Null(session.CopyElements([]));
        Assert.Equal(Document, session.Source);
    }

    /// <summary>Cut copies and deletes as one undo step, which restores the exact original text.</summary>
    [Fact]
    public void CutElements_CopiesAndDeletesAsOneUndoStep()
    {
        var session = Session();

        Assert.True(session.CutElements([session.Tree.Named("go")], out var xml));
        Assert.Equal(Go, xml);
        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"title\">",
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            "        " + Title,
            "        <Label name=\"other\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);

        Assert.True(session.Undo());
        Assert.Equal(Document, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>A cut with nothing copyable changes nothing and records no step.</summary>
    [Fact]
    public void CutElements_LeavesTheTreeWhenNothingCanBeCopied()
    {
        var session = Session();

        Assert.False(session.CutElements([session.Tree.Tag("UI")], out var xml));
        Assert.Null(xml);
        Assert.Equal(Document, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>Pasting appends copies as last children, renames clashing names and rebinds references among them.</summary>
    [Fact]
    public void PasteElements_AppendsCopiesWithFreshNamesAndRebindsTheirReferences()
    {
        var session = Session();
        var copied = session.CopyElements([session.Tree.Named("title"), session.Tree.Named("go")])!;

        var pasted = session.PasteElements(copied, session.Tree.Named("root"));

        Assert.Equal(2, pasted.Count);
        Assert.Equal(pasted, session.Selection);
        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"title\">",
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            "        " + Title,
            "        " + Go,
            "        <Label name=\"other\" />",
            "        <Label name=\"title2\" text=\"Hi\" focus-right=\"title2\" />",
            "        <Button name=\"go2\" text=\"Go\" focus-left=\"title2\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);

        Assert.True(session.Undo());
        Assert.Equal(Document, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>As a sibling, pasted copies follow the target, and the root takes them as its last child.</summary>
    [Fact]
    public void PasteElements_AsSiblingFollowsTheTargetAndRootAppends()
    {
        var session = Session();
        var copied = session.CopyElements([session.Tree.Named("title"), session.Tree.Named("go")])!;

        session.PasteElements(copied, session.Tree.Named("title"), asSibling: true);
        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"title\">",
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            "        " + Title,
            "        <Label name=\"title2\" text=\"Hi\" focus-right=\"title2\" />",
            "        <Button name=\"go2\" text=\"Go\" focus-left=\"title2\" />",
            "        " + Go,
            "        <Label name=\"other\" />",
            "    </VisualElement>",
            "</UI>",
            ""), session.Source);

        session.Undo();
        session.PasteElements("<Label name=\"x\" />", session.Tree.Tag("UI"), asSibling: true);
        Assert.Equal(Join(
            "<UI xmlns=\"https://turian.mass4.org/ui\" initial-focus=\"title\">",
            "    <!-- the header -->",
            "    <VisualElement name=\"root\">",
            "        " + Title,
            "        " + Go,
            "        <Label name=\"other\" />",
            "    </VisualElement>",
            "    <Label name=\"x\" />",
            "</UI>",
            ""), session.Source);
    }

    /// <summary>Invalid XML, loose text and unknown targets are refused with a message and no change.</summary>
    [Theory]
    [InlineData("<Label")]
    [InlineData("loose text")]
    [InlineData("<Label /><Label")]
    [InlineData("")]
    public void PasteElements_RefusesInvalidXml(string xml)
    {
        var session = Session();

        Assert.Empty(session.PasteElements(xml, session.Tree.Named("root")));
        Assert.NotNull(session.LastError);
        Assert.Equal(Document, session.Source);
        Assert.False(session.CanUndo);
    }

    /// <summary>Pasted ids get fresh GUIDs; references to them follow, and references outside the set stay.</summary>
    [Fact]
    public void PasteElements_GivesPastedIdsFreshValuesAndKeepsOutsideReferences()
    {
        const string outside = "6f1d2c3e-0000-4000-8000-0000000000ff";
        const string first = "6f1d2c3e-0000-4000-8000-000000000001";
        const string second = "6f1d2c3e-0000-4000-8000-000000000002";
        var session = UiBuilderSession.CreateInMemory(
            $"<UI xmlns=\"u\">\n    <VisualElement name=\"root\">\n"
            + $"        <Label id=\"{first}\" name=\"a\" />\n"
            + $"        <Button id=\"{second}\" name=\"b\" focus-left=\"id:{first}\" focus-right=\"id:{outside}\" />\n"
            + "    </VisualElement>\n</UI>\n");
        var copied = session.CopyElements([session.Tree.Named("a"), session.Tree.Named("b")])!;

        var pasted = session.PasteElements(copied, session.Tree.Named("root"));

        var label = session.Tree.Find(pasted[0])!;
        var button = session.Tree.Find(pasted[1])!;
        var labelId = label.Attribute("id")!.Value;
        Assert.True(Guid.TryParse(labelId, out var fresh) && fresh != Guid.Empty);
        Assert.NotEqual(first, labelId);
        Assert.NotEqual(second, button.Attribute("id")!.Value);
        Assert.Equal("id:" + labelId, button.Attribute("focus-left")!.Value);
        Assert.Equal("id:" + outside, button.Attribute("focus-right")!.Value);
        Assert.Equal(4, session.Tree.Elements.Select(static e => e.Attribute("id")?.Value).OfType<string>()
            .Distinct().Count());
        Assert.Contains($"id=\"{first}\" name=\"a\"", session.Source, StringComparison.Ordinal);
    }

    /// <summary>Duplicating gives every copy fresh ids while the names stay, as before.</summary>
    [Fact]
    public void DuplicateElement_NeverSharesAnIdWithItsOriginal()
    {
        var session = UiBuilderSession.CreateInMemory(
            "<UI xmlns=\"u\">\n    <Label id=\"6f1d2c3e-0000-4000-8000-000000000001\" name=\"a\" />\n</UI>\n");
        var original = session.Tree.Named("a");

        var copy = session.DuplicateElement(original)!.Value;

        Assert.NotEqual(original, copy);
        var ids = session.Tree.Elements.Select(static e => e.Attribute("id")?.Value).OfType<string>().ToList();
        Assert.Equal(2, ids.Count);
        Assert.Equal(2, ids.Distinct().Count());
        Assert.Equal(2, session.Tree.Elements.Count(static e => e.Attribute("name")?.Value == "a"));
    }

    /// <summary>Read-only sessions refuse cut and paste, and copy still reads the document.</summary>
    [Fact]
    public void ReadOnlySession_RefusesCutAndPasteAndKeepsCopy()
    {
        var session = Session();
        session.IsReadOnly = true;

        Assert.False(session.CutElements([session.Tree.Named("go")], out var xml));
        Assert.Null(xml);
        Assert.NotNull(session.LastError);
        Assert.Empty(session.PasteElements(Go, session.Tree.Named("root")));
        Assert.Equal(Go, session.CopyElements([session.Tree.Named("go")]));
        Assert.Equal(Document, session.Source);
        Assert.False(session.IsDirty);
    }
}
