using Autoformers;
using MASS4.Attributes;

namespace Turian.Tests;

/// <summary>Selected UI elements in the studio's Inspector: publishing the selection and editing through it.</summary>
[Collection(SerialTests.Name)]
public sealed class UiInspectorSourceTests : IDisposable
{
    readonly UiDocumentProject project = new();

    AssetWorkspace Workspace => project.Workspace;

    IReadOnlyList<object> Selected => project.Selection.Selection.Objects;

    /// <inheritdoc />
    public void Dispose() => project.Dispose();

    static FormField Field(InspectorForm form, string label) =>
        form.Model.Sections.SelectMany(static section => section.Fields).Single(field => field.Label == label);

    static InspectorPropertyBinding Binding(FormField field) => Assert.IsType<InspectorPropertyBinding>(field.Target);

    static UiElementSubject Subject(object selected) => Assert.IsType<UiElementSubject>(selected);

    static void Select(UiWorkspaceDocument document, params string[] names) =>
        document.Select(names.Select(document.Session.Tree.Named));

    static string? Attribute(UiWorkspaceDocument document, string element, string name) =>
        document.Session.Tree.Find(document.Session.Tree.Named(element))!.Attribute(name)?.Value;

    /// <summary>A document's selected element shows in the Inspector, whose edits go to that document's history.</summary>
    [Fact]
    public void ASelectedElementIsEditedIntoItsDocument()
    {
        var (first, one, _) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");
        Workspace.Activate(first);
        one.BeginFrame();

        Select(one, "title");
        var subject = Subject(Assert.Single(Selected));
        using var form = project.Inspect();

        Assert.Same(one, subject.Document);
        Assert.Equal("Label #title", form.Model.Sections[0].Title);
        Assert.Equal(["name", "class", "text", "New Attribute"],
            form.Model.Sections[0].Fields.Select(static field => field.Label));
        var text = Field(form, "text");
        Assert.Equal("Hello", text.GetValue());
        Assert.IsType<TextAreaAttribute>(Assert.Single(Binding(text).Property.Attributes));
        Assert.Empty(Binding(Field(form, "name")).Property.Attributes);

        Assert.True(text.SetValue("Changed"));

        Assert.Equal("Changed", Attribute(one, "title", "text"));
        Assert.True(first.IsDirty);
        Assert.True(first.History.CanUndo);
        Assert.False(second.History.CanUndo);
        Assert.False(two.Session.IsDirty);
        first.History.Undo();
        Assert.Equal("Hello", text.GetValue());
    }

    /// <summary>Button click references use the Studio asset picker, without rewriting existing controller handlers.</summary>
    [Theory]
    [InlineData("Button", "")]
    [InlineData("ImageButton", "click=\"OnStart\"")]
    public void ClickUsesADataAssetEventReference(string tag, string attributes)
    {
        var (tab, document, _) = project.Open("buttons.ui", $"<UI><{tag} name=\"go\" {attributes} /></UI>");
        Select(document, "go");
        using var form = project.Inspect();
        var field = Assert.IsType<ReferenceField>(ReferenceField.TryCreate(Field(form, "Click")));
        Assert.Equal(typeof(DataAssetAsset), field.TargetType);
        Assert.Equal(typeof(DataAssetEvent), field.DataAssetPayloadType);
        Assert.True(field.IsEmpty);
        Assert.False(tab.IsDirty);
        var original = Attribute(document, "go", "click");
        var id = Guid.NewGuid();

        Assert.True(field.Set(id));
        Assert.Equal($"asset://{id:D}", Attribute(document, "go", "click"));
        Assert.Equal(id, field.CurrentId);
        Assert.True(field.Clear());
        Assert.Null(Attribute(document, "go", "click"));
        tab.History.Undo();
        tab.History.Undo();
        Assert.Equal(original, Attribute(document, "go", "click"));
    }

    /// <summary>Each document's selection shows while it is active, and returns when it is active again.</summary>
    [Fact]
    public void TheActiveDocumentOwnsTheSelection()
    {
        var (first, one, _) = project.Open("a.ui");
        var (second, two, _) = project.Open("b.ui");
        Workspace.Activate(first);
        Select(one, "title");

        two.Session.Select(two.Session.Tree.Named("go"));
        Assert.Same(one, Subject(Assert.Single(Selected)).Document);

        Workspace.Activate(second);
        two.BeginFrame();
        Assert.Same(two, Subject(Assert.Single(Selected)).Document);

        Workspace.Activate(first);
        one.BeginFrame();
        var shown = Subject(Assert.Single(Selected));
        Assert.Equal((one, one.Session.Tree.Named("title")), (shown.Document, shown.Id));
        Assert.Same(shown, one.SubjectOf(shown.Id));
    }

    /// <summary>Selecting the same element again shows it even after another panel took the selection.</summary>
    [Fact]
    public void SelectingAgainTakesTheSelectionBack()
    {
        var (_, document, _) = project.Open("a.ui");
        Select(document, "title");
        var asset = new object();
        project.Selection.Select(asset);

        document.BeginFrame();
        Assert.Same(asset, project.Selection.SelectedObject);
        Select(document, "title");

        Assert.Same(document, Subject(Assert.Single(Selected)).Document);
    }

    /// <summary>Clearing a document's selection takes back its elements only.</summary>
    [Fact]
    public void AnEmptySelectionTakesBackOnlyItsOwnElements()
    {
        var (_, document, _) = project.Open("a.ui");
        var asset = new object();
        project.Selection.Select(asset);

        document.Select([]);
        Assert.Same(asset, project.Selection.SelectedObject);

        Select(document, "title");
        document.Select([]);
        Assert.Empty(Selected);
    }

    /// <summary>One edit over several elements is a single step, however many keystrokes it takes.</summary>
    [Fact]
    public void AMultiSelectionEditIsOneStep()
    {
        var (tab, document, _) = project.Open("a.ui");
        Select(document, "title", "other");
        using var form = project.Inspect();
        Assert.Equal("2 Objects", form.Model.Sections[0].Title);
        Assert.Equal(["name", "class", "text"], form.Model.Sections[0].Fields.Select(static field => field.Label));
        var text = Field(form, "text");
        Assert.True(text.HasMixedValue);

        foreach (var typed in new[] { "S", "Sa", "Same" })
        {
            using (project.Inspectors.GroupEdits(Selected, "Edit 2 Objects"))
            {
                Assert.True(text.SetValue(typed));
            }
        }

        Assert.Equal("Same", Attribute(document, "title", "text"));
        Assert.Equal("Same", Attribute(document, "other", "text"));
        tab.History.Undo();
        Assert.Equal(UiDocumentProject.Source, document.Session.Source);
        Assert.False(tab.History.CanUndo);
        tab.History.Redo();
        Assert.Equal("Same", Attribute(document, "other", "text"));
    }

    /// <summary>A group holds the changes of different fields over several elements together.</summary>
    [Fact]
    public void AGroupHoldsDifferentFieldsTogether()
    {
        var (tab, document, _) = project.Open("a.ui");
        Select(document, "title", "other");
        using var form = project.Inspect();

        using (project.Inspectors.GroupEdits(Selected, "Edit 2 Objects"))
        {
            Field(form, "class").SetValue("x");
            Field(form, "name").SetValue("same");
        }

        Assert.Equal("Edit 2 Objects", tab.History.UndoLabel);
        tab.History.Undo();
        Assert.Equal(UiDocumentProject.Source, document.Session.Source);
        Assert.False(tab.History.CanUndo);
    }

    /// <summary>Resetting a property removes the attribute; inner text has nothing to remove.</summary>
    [Fact]
    public void ResetRemovesTheAttribute()
    {
        var (_, document, _) = project.Open("a.ui");
        Select(document, "title");
        using (var form = project.Inspect())
        {
            var text = Binding(Field(form, "text"));
            Assert.True(text.IsSet);
            Assert.False(Binding(Field(form, "class")).IsSet);

            text.Reset();

            Assert.Null(Attribute(document, "title", "text"));
            Assert.False(text.IsSet);
        }

        Select(document, "go");
        using var button = project.Inspect();
        var inner = Binding(Field(button, "text"));
        Assert.Equal("Go", Field(button, "text").GetValue());
        Assert.False(inner.IsSet);
        Assert.False(inner.CanReset);
        Assert.True(Field(button, "text").SetValue("Run"));
        Assert.Contains(">Run</Button>", document.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>A valid typed name is added as an attribute, which asks the form to be built again.</summary>
    [Fact]
    public void ANewAttributeIsAddedFromTheDraft()
    {
        var (tab, document, _) = project.Open("a.ui");
        Select(document, "title");
        using var form = project.Inspect();
        var add = Assert.Single(form.Model.Sections[0].Buttons);
        Assert.False(add.IsEnabled);

        Field(form, "New Attribute").SetValue("1bad");
        Assert.False(add.IsEnabled);
        add.Invoke();
        Assert.False(tab.IsDirty);
        Assert.False(form.IsStale);

        Field(form, "New Attribute").SetValue("tooltip");
        Assert.False(tab.History.CanUndo);
        Assert.True(add.IsEnabled);
        add.Invoke();

        Assert.Equal(string.Empty, Attribute(document, "title", "tooltip"));
        Assert.True(form.IsStale);
        Assert.Equal(string.Empty, Subject(Assert.Single(Selected)).NewAttribute);
        using var rebuilt = project.Inspect();
        Assert.Equal(string.Empty, Field(rebuilt, "tooltip").GetValue());
    }

    /// <summary>A read-only document shows its values without a way to change them.</summary>
    [Fact]
    public void AReadOnlyElementOnlyShowsItsValues()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (_, document, _) = locked.Open("a.ui");
        Select(document, "title");

        using var form = locked.Inspect();

        Assert.All(form.Model.Sections.SelectMany(static section => section.Fields),
            static field => Assert.True(field.IsReadOnly));
        Assert.Empty(form.Model.Sections[0].Buttons);
        Assert.DoesNotContain(form.Model.Sections[0].Fields, static field => field.Label == "New Attribute");
    }

    /// <summary>Values follow undo, and a subject lives while its element and document do.</summary>
    [Fact]
    public void SubjectsLiveAsLongAsTheirElement()
    {
        var (tab, document, _) = project.Open("a.ui");
        Select(document, "title");
        var subject = Subject(Assert.Single(Selected));
        var model = new UiInspectorModel();
        var schema = model.Describe(subject)!;
        var invalidated = 0;
        subject.Invalidated += () => invalidated++;
        Assert.Equal(typeof(UiElementSubject), model.SelectionType);
        Assert.Equal($"{document.Id}/{subject.Id.Value}", subject.Key);
        Assert.Same(tab.History, subject.History);

        document.Session.DeleteElement(subject.Id);

        Assert.False(subject.IsAlive);
        Assert.Equal(1, invalidated);
        Assert.Null(model.Describe(subject));
        Assert.Null(model.Describe(new object()));
        Assert.Equal(string.Empty, schema.Properties[0].Get());
        schema.Properties[0].Set("ignored");
        Assert.False(schema.Properties[0].IsSet!());

        tab.History.Undo();
        Assert.True(subject.IsAlive);
        Assert.Equal("title", schema.Properties[0].Get());
        Workspace.Close(tab);
        Assert.False(subject.IsAlive);
    }
}
