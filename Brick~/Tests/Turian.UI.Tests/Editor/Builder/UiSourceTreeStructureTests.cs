namespace Turian.Tests;

/// <summary>Protects move, duplicate, wrap and the node identity that survives structural edits.</summary>
public sealed class UiSourceTreeStructureTests
{
    const string Tree =
        "<UI>\n  <A name=\"a\" />\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n  <D name=\"d\" />\n</UI>\n";

    static string[] Names(UiSourceTree tree) => [.. tree.Elements.Select(static e => e.Attribute("name")?.Value ?? e.Name)];

    /// <summary>Moving within the parent reorders blocks and keeps ids.</summary>
    [Fact]
    public void MoveElement_ReordersWithinTheParent()
    {
        var tree = UiSourceTree.Parse(Tree);
        var edit = tree.MoveElement(tree.Named("d"), tree.Tag("UI"), 0);
        var next = tree.Apply(edit!);
        Assert.Equal("<UI>\n  <D name=\"d\" />\n  <A name=\"a\" />\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n</UI>\n",
            next.Source);
        Assert.Equal(["UI", "d", "a", "b", "c"], Names(next));
        Assert.Equal(tree.Elements.Select(static e => e.Id.Value).Order(), next.Elements.Select(static e => e.Id.Value).Order());
        Assert.Equal(tree.Named("d"), next.Elements[1].Id);
        Assert.Equal(1, edit!.FocusIndex);
    }

    /// <summary>Moving to the last index appends after the final sibling.</summary>
    [Fact]
    public void MoveElement_AppendsAtTheEnd()
    {
        var tree = UiSourceTree.Parse(Tree);
        Assert.Equal(
            "<UI>\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n  <D name=\"d\" />\n  <A name=\"a\" />\n</UI>\n",
            tree.Result(tree.MoveElement(tree.Named("a"), tree.Tag("UI"), 2)));
    }

    /// <summary>Moving into another parent joins its child list and keeps ids.</summary>
    [Fact]
    public void MoveElement_ReparentsIntoAnExistingChildList()
    {
        var tree = UiSourceTree.Parse(Tree);
        var next = tree.Apply(tree.MoveElement(tree.Named("a"), tree.Named("b"), 1)!);
        Assert.Equal("<UI>\n  <B name=\"b\">\n    <C name=\"c\" />\n    <A name=\"a\" />\n  </B>\n  <D name=\"d\" />\n</UI>\n",
            next.Source);
        Assert.Equal(["UI", "b", "c", "a", "d"], Names(next));
        Assert.Equal(tree.Named("a"), next.Named("a"));
        Assert.Equal(tree.Named("d"), next.Named("d"));
    }

    /// <summary>Moving a block into an empty parent expands it and re-indents the block.</summary>
    [Fact]
    public void MoveElement_ReindentsABlockIntoAnEmptyParent()
    {
        var tree = UiSourceTree.Parse(Tree);
        var next = tree.Apply(tree.MoveElement(tree.Named("b"), tree.Named("d"), 0)!);
        Assert.Equal(
            "<UI>\n  <A name=\"a\" />\n  <D name=\"d\">\n    <B name=\"b\">\n      <C name=\"c\" />\n    </B>\n  </D>\n</UI>\n",
            next.Source);
        Assert.Equal(["UI", "a", "d", "b", "c"], Names(next));
        Assert.Equal(tree.Named("c"), next.Named("c"));
    }

    /// <summary>Moving to the same place is a no-op; cycles and bad indexes are refused.</summary>
    [Fact]
    public void MoveElement_ReturnsNullForTheSamePositionAndRejectsInvalidTargets()
    {
        var tree = UiSourceTree.Parse(Tree);
        var ui = tree.Tag("UI");
        Assert.Null(tree.MoveElement(tree.Named("a"), ui, 0));
        Assert.Null(tree.MoveElement(tree.Named("b"), ui, 1));
        Assert.Throws<InvalidOperationException>(() => tree.MoveElement(tree.Named("b"), tree.Named("c"), 0));
        Assert.Throws<InvalidOperationException>(() => tree.MoveElement(tree.Named("b"), tree.Named("b"), 0));
        Assert.Throws<InvalidOperationException>(() => tree.MoveElement(ui, tree.Named("a"), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.MoveElement(tree.Named("a"), ui, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => tree.MoveElement(tree.Named("a"), ui, -1));
    }

    /// <summary>Duplicating copies the block after the original with new ids.</summary>
    [Fact]
    public void DuplicateElement_CopiesAfterTheOriginalWithNewIds()
    {
        var tree = UiSourceTree.Parse(Tree);
        var leaf = tree.Apply(tree.DuplicateElement(tree.Named("c")));
        Assert.Equal(
            "<UI>\n  <A name=\"a\" />\n  <B name=\"b\">\n    <C name=\"c\" />\n    <C name=\"c\" />\n  </B>\n  <D name=\"d\" />\n</UI>\n",
            leaf.Source);
        Assert.Equal(6, leaf.Elements.Select(static e => e.Id).Distinct().Count());
        Assert.Equal(tree.Named("c"), leaf.Elements[3].Id);
        var block = tree.Apply(tree.DuplicateElement(tree.Named("b")));
        Assert.Equal(
            "<UI>\n  <A name=\"a\" />\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n  <D name=\"d\" />\n</UI>\n",
            block.Source);
        Assert.Equal(7, block.Elements.Select(static e => e.Id).Distinct().Count());
        Assert.Equal(tree.Named("d"), block.Elements[^1].Id);
        Assert.Throws<InvalidOperationException>(() => tree.DuplicateElement(tree.Tag("UI")));
    }

    /// <summary>Wrapping nests the block one indentation level deeper.</summary>
    [Fact]
    public void WrapElement_NestsTheBlockOneLevelDeeper()
    {
        var tree = UiSourceTree.Parse(Tree);
        var single = tree.Apply(tree.WrapElement(tree.Named("a"), "Panel", [("class", "x")]));
        Assert.Equal(
            "<UI>\n  <Panel class=\"x\">\n    <A name=\"a\" />\n  </Panel>\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n  <D name=\"d\" />\n</UI>\n",
            single.Source);
        Assert.Equal(tree.Named("a"), single.Named("a"));
        var block = tree.Apply(tree.WrapElement(tree.Named("b"), "Panel"));
        Assert.Equal(
            "<UI>\n  <A name=\"a\" />\n  <Panel>\n    <B name=\"b\">\n      <C name=\"c\" />\n    </B>\n  </Panel>\n  <D name=\"d\" />\n</UI>\n",
            block.Source);
        Assert.Equal(tree.Named("c"), block.Named("c"));
        Assert.Throws<ArgumentException>(() => tree.WrapElement(tree.Named("a"), "1x"));
    }

    /// <summary>Wrapping works for inline elements and the root.</summary>
    [Fact]
    public void WrapElement_WorksInlineAndAroundTheRoot()
    {
        var inline = UiSourceTree.Parse("<UI><A/></UI>");
        Assert.Equal("<UI><P><A/></P></UI>", inline.Result(inline.WrapElement(inline.Tag("A"), "P")));
        var root = UiSourceTree.Parse("<UI>\n  <A/>\n</UI>");
        Assert.Equal("<Root>\n  <UI>\n    <A/>\n  </UI>\n</Root>", root.Result(root.WrapElement(root.Tag("UI"), "Root")));
    }

    /// <summary>Ids survive attribute, insert, delete and rename edits elsewhere.</summary>
    [Fact]
    public void Identity_SurvivesEditsElsewhere()
    {
        var tree = UiSourceTree.Parse(Tree);
        var ids = tree.Elements.Select(static e => e.Id).ToArray();
        var edited = tree.Apply(tree.SetAttribute(tree.Named("a"), "text", "x")!);
        Assert.Equal(ids, edited.Elements.Select(static e => e.Id));
        var inserted = tree.Apply(tree.InsertElement(tree.Tag("UI"), 0, "New"));
        Assert.Equal(6, inserted.Elements.Select(static e => e.Id).Distinct().Count());
        Assert.Equal(tree.Named("c"), inserted.Named("c"));
        Assert.Equal("New", inserted.Elements[1].Name);
        var deleted = tree.Apply(tree.DeleteElement(tree.Named("a")));
        Assert.Null(deleted.Find(tree.Named("a")));
        Assert.Equal(tree.Named("d"), deleted.Named("d"));
        var renamed = tree.Apply(tree.Rename(tree.Named("b"), "Group")!);
        Assert.Equal(ids, renamed.Elements.Select(static e => e.Id));
    }

    /// <summary>Replacing the text keeps ids of unchanged leading and trailing elements.</summary>
    [Fact]
    public void WithSource_KeepsIdsOfUnchangedLeadingAndTrailingElements()
    {
        var tree = UiSourceTree.Parse(Tree);
        var next = tree.WithSource(Tree.Replace("<C name=\"c\" />", "<C name=\"c\" /><X/>", StringComparison.Ordinal));
        Assert.Equal(["UI", "a", "b", "c", "X", "d"], Names(next));
        Assert.Equal(tree.Named("c"), next.Named("c"));
        Assert.Equal(tree.Named("d"), next.Named("d"));
        Assert.Equal(6, next.Elements.Select(static e => e.Id).Distinct().Count());
        Assert.Throws<ArgumentNullException>(() => tree.WithSource(null!));
    }

    /// <summary>Intact elements of a malformed source remain editable; unclosed ones refuse block edits.</summary>
    [Fact]
    public void EditsOnMalformedSources_StillApplyToIntactElements()
    {
        var tree = UiSourceTree.Parse("<UI>\n  <A name=\"a\"/>\n  <B>\n</UI>");
        Assert.False(tree.IsWellFormed);
        var next = tree.Apply(tree.SetAttribute(tree.Named("a"), "x", "1")!);
        Assert.Equal("<UI>\n  <A name=\"a\" x=\"1\"/>\n  <B>\n</UI>", next.Source);
        Assert.Throws<InvalidOperationException>(() => tree.DuplicateElement(tree.Tag("B")));
        Assert.Throws<InvalidOperationException>(() => tree.WrapElement(tree.Tag("B"), "P"));
        Assert.Throws<InvalidOperationException>(() => tree.MoveElement(tree.Tag("B"), tree.Tag("UI"), 0));
    }
}
