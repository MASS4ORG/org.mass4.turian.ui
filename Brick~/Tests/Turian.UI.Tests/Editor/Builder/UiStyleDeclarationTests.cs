namespace Turian.Tests;

/// <summary>Setting one inline style declaration: the text it leaves, what it keeps, and how the session records it.</summary>
public sealed class UiStyleDeclarationTests
{
    const string Source = """
        <UI>
          <VisualElement name="a" style="flex-grow: 1; width: 50px; height: 40" />
          <VisualElement name="b" />
        </UI>
        """;

    static string SetOn(string style, string property, string value)
    {
        var session = UiBuilderSession.CreateInMemory($"<UI><VisualElement name=\"a\" style='{style}' /></UI>");
        Assert.True(session.SetStyleDeclaration(session.Tree.Named("a"), property, value));
        return session.Source;
    }

    /// <summary>A missing declaration is appended after the others, and the other declarations stay as they were.</summary>
    [Fact]
    public void AddsADeclarationAfterTheExistingOnes()
    {
        Assert.Equal("<UI><VisualElement name=\"a\" style='flex-grow: 1; width: 120px' /></UI>",
            SetOn("flex-grow: 1", "width", "120px"));
    }

    /// <summary>An existing declaration takes the new value in place, leaving the others, their order and spacing alone.</summary>
    [Fact]
    public void ReplacesOnlyTheNamedDeclaration()
    {
        Assert.Equal("<UI><VisualElement name=\"a\" style='flex-grow:1;width:  120px;height: 40' /></UI>",
            SetOn("flex-grow:1;width:  50px;height: 40", "width", "120px"));
    }

    /// <summary>Quotes inside other declarations, and the attribute's own quote style, survive the change.</summary>
    [Fact]
    public void KeepsQuotesOfOtherDeclarations()
    {
        var session = UiBuilderSession.CreateInMemory(
            "<UI><VisualElement name=\"a\" style='background-image: url(\"x.png\"); width: 5' /></UI>");

        Assert.True(session.SetStyleDeclaration(session.Tree.Named("a"), "width", "9px"));

        Assert.Equal("<UI><VisualElement name=\"a\" style='background-image: url(\"x.png\"); width: 9px' /></UI>",
            session.Source);
    }

    /// <summary>A multi-line style keeps its line breaks, and a new declaration takes the indentation of the last one.</summary>
    [Fact]
    public void KeepsTheFormattingOfAMultiLineStyle()
    {
        const string Multi = """
            <UI>
              <VisualElement name="a" style="
                  flex-grow: 1;
                  width: 10;
              " />
            </UI>
            """;
        var session = UiBuilderSession.CreateInMemory(Multi);
        var a = session.Tree.Named("a");

        Assert.True(session.SetStyleDeclaration(a, "width", "30px"));
        Assert.True(session.SetStyleDeclaration(a, "height", "20px"));

        Assert.Equal("""
            <UI>
              <VisualElement name="a" style="
                  flex-grow: 1;
                  width: 30px;
                  height: 20px;
              " />
            </UI>
            """, session.Source);
    }

    /// <summary>An element without a style gets one, and the tag keeps its other attributes.</summary>
    [Fact]
    public void CreatesTheStyleAttributeWhenAbsent()
    {
        var session = UiBuilderSession.CreateInMemory(Source);

        Assert.True(session.SetStyleDeclaration(session.Tree.Named("b"), "width", "10px"));

        Assert.Equal(Source.Replace("<VisualElement name=\"b\" />", "<VisualElement name=\"b\" style=\"width: 10px\" />"),
            session.Source);
    }

    /// <summary>Setting a declaration to the value it already has is a no-op that reports false and changes nothing.</summary>
    [Fact]
    public void SameValueIsANoOp()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");

        Assert.False(session.SetStyleDeclaration(a, "width", "50px"));

        Assert.Equal(Source, session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>Edits that share a key are one undo step, and undoing it restores the exact original text.</summary>
    [Fact]
    public void SharedKeyIsOneUndoStepThatRestoresTheExactText()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");

        Assert.True(session.SetStyleDeclaration(a, "width", "60px", "drag:1"));
        Assert.True(session.SetStyleDeclaration(a, "width", "70px", "drag:1"));
        Assert.True(session.SetStyleDeclaration(a, "width", "80px", "drag:1"));
        Assert.Contains("width: 80px", session.Source, StringComparison.Ordinal);

        Assert.True(session.Undo());
        Assert.Equal(Source, session.Source);
        Assert.False(session.Undo());
    }

    /// <summary>A read-only session refuses the change and keeps its text.</summary>
    [Fact]
    public void ReadOnlySessionRefuses()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        session.IsReadOnly = true;

        Assert.False(session.SetStyleDeclaration(session.Tree.Named("a"), "width", "10px"));

        Assert.Equal("The document is read-only.", session.LastError);
        Assert.Equal(Source, session.Source);
    }

    /// <summary>A property that is not a name is refused by the tree, and the session keeps its text.</summary>
    [Fact]
    public void InvalidPropertyNameIsRefused()
    {
        var session = UiBuilderSession.CreateInMemory(Source);

        Assert.False(session.SetStyleDeclaration(session.Tree.Named("a"), "wid th", "10px"));

        Assert.Equal(Source, session.Source);
        Assert.NotNull(session.LastError);
    }

    /// <summary>Removing a declaration keeps the text of the others, and the last one takes the attribute with it.</summary>
    [Theory]
    [InlineData("width: 1px; left: 2px; height: 3px", "width: 1px; height: 3px")]
    [InlineData("left: 2px; height: 3px;", "height: 3px;")]
    [InlineData("left: 1px; left: 2px; height: 3px", "height: 3px")]
    [InlineData("left: 2px;", null)]
    public void RemoveStyleDeclaration_KeepsTheOthers(string style, string? expected)
    {
        var tree = UiSourceTree.Parse($"<UI><Label style=\"{style}\" text=\"x\" /></UI>");

        var result = tree.Result(tree.RemoveStyleDeclaration(tree.Tag("Label"), "left"));

        Assert.Equal(expected is null ? "<UI><Label text=\"x\" /></UI>"
            : $"<UI><Label style=\"{expected}\" text=\"x\" /></UI>", result);
        Assert.Null(tree.RemoveStyleDeclaration(tree.Tag("Label"), "top"));
    }

    /// <summary>Several declarations are one undo step, and the last of a property is the one in effect.</summary>
    [Fact]
    public void SetStyleDeclarations_IsOneStep()
    {
        const string source = "<UI><Label style=\"left: 1px; left: 2px\" /></UI>";
        var session = UiBuilderSession.CreateInMemory(source);
        var label = session.Tree.Tag("Label");
        Assert.Equal("2px", UiSourceTree.StyleValue(session.Tree.Find(label)!, "left"));
        Assert.Null(UiSourceTree.StyleValue(session.Tree.Find(label)!, "top"));

        Assert.True(session.SetStyleDeclarations(label, [("left", null), ("top", "4px"), ("position", "absolute")]));
        Assert.Equal("<UI><Label style=\"top: 4px; position: absolute\" /></UI>", session.Source);
        Assert.False(session.SetStyleDeclarations(label, [("top", "4px")]));

        session.Undo();
        Assert.Equal(source, session.Source);
        Assert.False(session.CanUndo);
    }
}
