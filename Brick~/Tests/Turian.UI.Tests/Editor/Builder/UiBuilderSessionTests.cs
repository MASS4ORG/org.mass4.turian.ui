namespace Turian.Tests;

/// <summary>Protects the headless session: selection, coalescing undo/redo and edit wrappers.</summary>
public sealed class UiBuilderSessionTests
{
    const string Source = "<UI>\n  <A name=\"a\" text=\"t\" />\n  <B name=\"b\">\n    <C name=\"c\" />\n  </B>\n</UI>\n";

    /// <summary>Typing into one attribute merges into a single undo step.</summary>
    [Fact]
    public void ConsecutiveEditsOfOneAttribute_ShareOneUndoStep()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        Assert.True(session.SetAttribute(a, "text", "t1"));
        Assert.True(session.SetAttribute(a, "text", "t12"));
        Assert.True(session.SetAttribute(a, "text", "t123"));
        Assert.True(session.IsDirty);
        Assert.Contains("text=\"t123\"", session.Source, StringComparison.Ordinal);
        Assert.True(session.Undo());
        Assert.Equal(Source, session.Source);
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
        Assert.True(session.CanRedo);
        Assert.True(session.Redo());
        Assert.Contains("text=\"t123\"", session.Source, StringComparison.Ordinal);
        Assert.False(session.Redo());
    }

    /// <summary>An intervening scene edit separates consecutive UI edits in shared history.</summary>
    [Fact]
    public void InterveningSceneEdit_SeparatesUiEditsInHistory()
    {
        using var directory = new BuilderTempDirectory();
        var history = new DocumentHistory();
        var session = UiBuilderSession.Open(directory.Write("screen.ui", Source), history);
        var a = session.Tree.Named("a");
        Assert.True(session.SetAttribute(a, "text", "t1"));
        Assert.True(session.SetAttribute(a, "text", "t2"));
        var firstSource = session.Source;
        var scene = 1;
        history.Record("Scene", () => scene = 0, () => scene = 1);
        Assert.True(session.SetAttribute(a, "text", "t3"));
        var lastSource = session.Source;

        history.Undo();
        Assert.Equal(firstSource, session.Source);
        Assert.Equal(1, scene);
        history.Undo();
        Assert.Equal(firstSource, session.Source);
        Assert.Equal(0, scene);
        history.Undo();
        Assert.Equal(Source, session.Source);
        Assert.False(history.CanUndo);

        history.Redo();
        Assert.Equal(firstSource, session.Source);
        Assert.Equal(0, scene);
        history.Redo();
        Assert.Equal(firstSource, session.Source);
        Assert.Equal(1, scene);
        history.Redo();
        Assert.Equal(lastSource, session.Source);
        Assert.False(history.CanRedo);
    }

    /// <summary>Another attribute, a selection change or an undo starts a new undo step.</summary>
    [Fact]
    public void DifferentTargetsSelectionsAndUndoBreakCoalescing()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        session.SetAttribute(a, "text", "1");
        session.SetAttribute(a, "other", "x");
        session.SetAttribute(a, "text", "2");
        Assert.True(session.Undo());
        Assert.True(session.Undo());
        Assert.True(session.Undo());
        Assert.False(session.Undo());
        Assert.Equal(Source, session.Source);

        session.SetAttribute(a, "text", "1");
        session.Undo();
        session.SetAttribute(a, "text", "2");
        session.SetAttribute(a, "text", "3");
        session.Undo();
        Assert.Equal(Source, session.Source);

        session.SetAttribute(a, "text", "1");
        session.Select(session.Tree.Named("b"));
        session.Select(a);
        session.SetAttribute(a, "text", "2");
        session.Undo();
        Assert.Contains("text=\"1\"", session.Source, StringComparison.Ordinal);
    }

    /// <summary>Unchanged and refused edits add no history and report why.</summary>
    [Fact]
    public void NoOpEditsAndInvalidEditsLeaveHistoryAlone()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        Assert.False(session.SetAttribute(a, "text", "t"));
        Assert.False(session.RemoveAttribute(a, "missing"));
        Assert.False(session.CanUndo);
        Assert.False(session.SetText(session.Tree.Named("b"), "x"));
        Assert.Contains("child", session.LastError, StringComparison.Ordinal);
        Assert.False(session.SetAttribute(new UiNodeId(999), "x", "y"));
        Assert.False(session.DeleteElement(session.Tree.Tag("UI")));
        Assert.False(session.DeleteElements([new UiNodeId(999)]));
        Assert.False(session.SetSource(Source));
        Assert.False(session.CanUndo);
        Assert.False(session.IsDirty);
    }

    /// <summary>Selection is by node id, supports multiple elements and drops unknown ids.</summary>
    [Fact]
    public void Selection_TracksIdsAndIgnoresUnknownOnes()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var (a, b) = (session.Tree.Named("a"), session.Tree.Named("b"));
        var changes = 0;
        session.Changed += () => changes++;
        session.Select(a);
        Assert.Equal(a, session.PrimarySelection);
        session.ToggleSelection(b);
        Assert.Equal([a, b], session.Selection);
        Assert.Equal(b, session.PrimarySelection);
        session.ToggleSelection(a);
        Assert.Equal([b], session.Selection);
        session.Select(new UiNodeId(999));
        Assert.Empty(session.Selection);
        Assert.Null(session.PrimarySelection);
        session.Select([a, b, a]);
        Assert.Equal(2, session.Selection.Count);
        var version = session.Version;
        session.Select([a, b]);
        Assert.Equal(version, session.Version);
        session.Select((UiNodeId?)null);
        Assert.Empty(session.Selection);
        Assert.Equal(6, changes);
    }

    /// <summary>Inserting selects the new element and undo restores the previous selection.</summary>
    [Fact]
    public void Insert_SelectsTheNewElementAndUndoRestoresTheSelection()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        session.Select(a);
        var created = session.InsertElement(session.Tree.Tag("UI"), 0, "New");
        Assert.NotNull(created);
        Assert.Equal(created, session.PrimarySelection);
        Assert.Equal("New", session.Tree.Find(created.Value)!.Name);
        session.Undo();
        Assert.Equal([a], session.Selection);
        session.Redo();
        Assert.Equal([created.Value], session.Selection);
        Assert.Null(session.InsertElement(session.Tree.Tag("UI"), 0, "1x"));
        Assert.NotNull(session.LastError);
    }

    /// <summary>Deleting several elements is one undo step and ignores selected descendants.</summary>
    [Fact]
    public void DeleteElements_IsOneUndoStepAndSkipsSelectedDescendants()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var (a, b, c) = (session.Tree.Named("a"), session.Tree.Named("b"), session.Tree.Named("c"));
        session.Select([a, b, c]);
        Assert.True(session.DeleteElements([b, c, a]));
        Assert.Equal("<UI>\n</UI>\n", session.Source);
        Assert.Empty(session.Selection);
        Assert.True(session.Undo());
        Assert.Equal(Source, session.Source);
        Assert.Equal([a, b, c], session.Selection);
        Assert.False(session.CanUndo);
    }

    /// <summary>Duplicate, move, wrap, rename, text and fragment edits return ids and keep identities.</summary>
    [Fact]
    public void StructureWrappers_ReturnIdsAndKeepIdentity()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var (a, b, c) = (session.Tree.Named("a"), session.Tree.Named("b"), session.Tree.Named("c"));
        var copy = session.DuplicateElement(a);
        Assert.NotNull(copy);
        Assert.NotEqual(a, copy);
        Assert.True(session.MoveElement(copy.Value, b, 1));
        Assert.Equal(b, session.Tree.Find(copy.Value)!.Parent is UiSourceElement parent ? parent.Id : default);
        var wrapper = session.WrapElement(c, "Panel", [("class", "w")]);
        Assert.Equal(wrapper, session.PrimarySelection);
        Assert.Equal("Panel", session.Tree.Find(wrapper!.Value)!.Name);
        Assert.NotNull(session.Tree.Find(c));
        Assert.True(session.RenameElement(wrapper.Value, "Group"));
        Assert.True(session.SetText(c, "caption"));
        Assert.True(session.RemoveAttribute(a, "text"));
        var pasted = session.InsertFragment(session.Tree.Tag("UI"), 0, session.GetFragment(b)!);
        Assert.NotNull(pasted);
        Assert.Null(session.GetFragment(new UiNodeId(999)));
        Assert.True(session.Tree.IsWellFormed);
        Assert.Empty(session.Diagnostics);
    }

    /// <summary>Raw source replacement coalesces and keeps ids of unchanged leading and trailing elements.</summary>
    [Fact]
    public void SetSource_CoalescesAndKeepsLeadingAndTrailingIds()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        var d = session.Tree.Named("c");
        Assert.True(session.SetSource(Source.Replace("</UI>", "<X/></UI>", StringComparison.Ordinal)));
        Assert.True(session.SetSource(Source.Replace("</UI>", "<X/><Y/></UI>", StringComparison.Ordinal)));
        Assert.Equal(a, session.Tree.Named("a"));
        Assert.Equal(d, session.Tree.Named("c"));
        Assert.True(session.Undo());
        Assert.Equal(Source, session.Source);
        Assert.False(session.CanUndo);
        Assert.Throws<ArgumentNullException>(() => session.SetSource(null!));
    }

    /// <summary>A read-only session refuses every edit.</summary>
    [Fact]
    public void ReadOnlySession_RefusesEveryEdit()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var a = session.Tree.Named("a");
        session.IsReadOnly = true;
        Assert.False(session.SetAttribute(a, "text", "x"));
        Assert.Equal("The document is read-only.", session.LastError);
        Assert.False(session.DeleteElements([a]));
        Assert.False(session.SetSource("<X/>"));
        Assert.Null(session.InsertElement(session.Tree.Tag("UI"), 0, "N"));
        Assert.Equal(Source, session.Source);
    }

    /// <summary>Edits and undo raise Changed and increase Version.</summary>
    [Fact]
    public void Changed_RaisesAndVersionIncreasesOnEdits()
    {
        var session = UiBuilderSession.CreateInMemory(Source);
        var raised = 0;
        session.Changed += () => raised++;
        var version = session.Version;
        session.SetAttribute(session.Tree.Named("a"), "text", "x");
        session.Undo();
        Assert.Equal(2, raised);
        Assert.Equal(version + 2, session.Version);
    }
}
