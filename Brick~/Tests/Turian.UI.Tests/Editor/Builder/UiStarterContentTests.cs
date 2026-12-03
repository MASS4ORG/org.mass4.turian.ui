namespace Turian.Tests;

/// <summary>What "Add child" writes into a new element so it is not blank, and how Inspector labels are built.</summary>
[Collection(SerialTests.Name)]
public sealed class UiStarterContentTests : IDisposable
{
    readonly UiDocumentProject project = new();

    /// <inheritdoc />
    public void Dispose() => project.Dispose();

    UiWorkspaceDocument Open() => project.Open($"{Guid.NewGuid():N}.ui", """
        <UI>
          <VisualElement name="root">
            <Label name="first" />
          </VisualElement>
        </UI>
        """).Document;

    static UiSourceElement Add(UiWorkspaceDocument document, string tag)
    {
        UiHierarchyModel.AddChild(document.Session, document.Session.Tree.Named("root"), tag);
        return document.Session.Tree.Elements.Single(element => element.LocalName == tag && element.Attribute("id") is not null);
    }

    /// <summary>A new labeled control carries a text, title or placeholder.</summary>
    [Theory]
    [InlineData("Button", "text", "Button")]
    [InlineData("Checkbox", "text", "Checkbox")]
    [InlineData("DialogButton", "text", "Button")]
    [InlineData("Label", "text", "Label")]
    [InlineData("MenuItem", "text", "Menu item")]
    [InlineData("Toggle", "label", "Toggle")]
    [InlineData("Menu", "title", "Menu")]
    [InlineData("Dialog", "title", "Dialog")]
    [InlineData("ModalPopup", "title", "Popup")]
    [InlineData("Popup", "title", "Popup")]
    [InlineData("Window", "title", "Window")]
    [InlineData("TextField", "placeholder", "Text")]
    [InlineData("TextArea", "placeholder", "Text")]
    [InlineData("PasswordInput", "placeholder", "Password")]
    [InlineData("EnumDropdown", "placeholder", "Select")]
    [InlineData("Dropdown", "placeholder", "Select")]
    [InlineData("MultiDropdown", "placeholder", "Select")]
    public void NewControlsAreLabeled(string tag, string attribute, string value)
    {
        var added = Add(Open(), tag);

        Assert.Equal(value, added.Attribute(attribute)?.Value);
        Assert.True(Guid.TryParse(added.Attribute("id")?.Value, out _));
    }

    /// <summary>A control that shows only its children gets some, as one undo step the document renders cleanly.</summary>
    [Theory]
    [InlineData("RadioGroup", "Radio", "text", "Option 1,Option 2")]
    [InlineData("ButtonGroup", "ButtonGroupItem", "text", "Option 1,Option 2")]
    [InlineData("Dropdown", "Option", "text", "Option 1,Option 2")]
    [InlineData("MultiDropdown", "Option", "text", "Option 1,Option 2")]
    [InlineData("Tabs", "Tab", "header", "Tab 1,Tab 2")]
    [InlineData("MenuBar", "Menu", "title", "Menu")]
    public void NewContainersGetStarterChildren(string tag, string child, string attribute, string values)
    {
        var document = Open();
        var source = document.Session.Source;

        var added = Add(document, tag);

        Assert.All(added.Elements, element => Assert.Equal(child, element.LocalName));
        Assert.Equal(values, string.Join(',', added.Elements.Select(element => element.Attribute(attribute)!.Value)));
        Assert.Contains($"\n      <{child} {attribute}=", document.Session.Source, StringComparison.Ordinal);
        Assert.Contains($"\n    </{tag}>", document.Session.Source, StringComparison.Ordinal);
        var ui = new UiFrameHarness(document.Session.Source);
        ui.Frame();
        Assert.Empty(ui.Renderer.Diagnostics);
        document.Session.Undo();
        Assert.Equal(source, document.Session.Source);
    }

    /// <summary>A tag that needs nothing, and an unknown one, get only the id.</summary>
    [Theory]
    [InlineData("VisualElement")]
    [InlineData("Slider")]
    [InlineData("Custom")]
    public void OtherTagsGetOnlyAnId(string tag) => Assert.Equal("id", Assert.Single(Add(Open(), tag).Attributes).Name);

    /// <summary>An unknown parent changes nothing.</summary>
    [Fact]
    public void AddingToAnUnknownParentChangesNothing()
    {
        var document = Open();
        var source = document.Session.Source;

        UiHierarchyModel.AddChild(document.Session, new UiNodeId(int.MaxValue), "Button");

        Assert.Equal(source, document.Session.Source);
    }

    /// <summary>Property and event names read as capitalized words.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("click", "Click")]
    [InlineData("SelectedIndex", "Selected Index")]
    [InlineData("value-changed", "Value Changed")]
    [InlineData("snake_case name", "Snake Case Name")]
    [InlineData("-leading--and-trailing-", "Leading And Trailing")]
    [InlineData("UIScale", "UIScale")]
    [InlineData("ShowUI", "Show UI")]
    [InlineData("x", "X")]
    [InlineData("a-Bc", "A Bc")]
    public void LabelsAreCapitalizedWords(string name, string label) =>
        Assert.Equal(label, UiInspectorModel.Humanize(name));
}
