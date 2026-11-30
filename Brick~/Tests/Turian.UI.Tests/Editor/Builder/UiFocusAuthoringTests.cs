namespace Turian.Tests;

/// <summary>Checks that authoring focus links preserves element identities and the document undo history.</summary>
public sealed class UiFocusAuthoringTests
{
    /// <summary>Writing a link gives an unnamed target a stable identity in the same undo step.</summary>
    [Fact]
    public void AssigningATargetIsOneUndoStep()
    {
        using var project = new UiDocumentProject();
        const string xml = "<UI><Box><Button name=\"source\"/><Button/></Box></UI>";
        var (tab, open, _) = project.Open("focus.ui", xml);
        var session = open.Session;
        var origin = session.Tree.Named("source");
        var target = session.Tree.Elements.Last().Id;

        Assert.True(session.SetFocusTarget(origin, "focus-right", target));
        var id = Guid.Parse(session.Tree.Find(target)!.Attribute("id")!.Value);
        Assert.Equal($"id:{id:D}", session.Tree.Find(origin)!.Attribute("focus-right")!.Value);
        tab.History.Undo();
        Assert.Equal(xml, session.Source);
        tab.History.Redo();
        Assert.Equal(id, Guid.Parse(session.Tree.Find(target)!.Attribute("id")!.Value));
    }

    /// <summary>A duplicate has fresh identities and links to its own copied target.</summary>
    [Fact]
    public void DuplicateRemapsInternalGuidLinks()
    {
        var id = Guid.NewGuid();
        var document = UiSourceTree.Parse($"<UI><Box><Button focus-right=\"id:{id:D}\"/><Button id=\"{id:D}\"/></Box></UI>");
        var duplicate = document.Apply(document.DuplicateElement(document.Elements[1].Id));
        var children = duplicate.Root!.Elements.ToArray();
        var original = children[0].Elements.ToArray();
        var copied = children[1].Elements.ToArray();
        var fresh = Guid.Parse(copied[1].Attribute("id")!.Value);

        Assert.NotEqual(id, fresh);
        Assert.Equal($"id:{id:D}", original[0].Attribute("focus-right")!.Value);
        Assert.Equal($"id:{fresh:D}", copied[0].Attribute("focus-right")!.Value);
    }
}
