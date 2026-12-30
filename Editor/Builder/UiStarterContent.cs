using System.Linq;
using System.Text;

namespace Turian.Editor.UI;

/// <summary>
/// What the builder writes into an element it adds, so a new control is visible and labeled. It is ordinary source the
/// author edits or removes; the runtime defaults of the widgets stay as they are.
/// </summary>
/// <param name="Attributes">Attributes of the new element.</param>
/// <param name="Children">Child elements it needs to show anything, each with one text attribute.</param>
sealed record UiStarterContent(
    IReadOnlyList<(string Name, string Value)> Attributes,
    IReadOnlyList<(string Tag, string Name, string Value)> Children)
{
    static readonly UiStarterContent Empty = new([], []);

    static readonly Dictionary<string, UiStarterContent> ByTag = new(StringComparer.Ordinal)
    {
        ["Button"] = Attribute("text", "Button"),
        ["Checkbox"] = Attribute("text", "Checkbox"),
        ["DialogButton"] = Attribute("text", "Button"),
        ["Label"] = Attribute("text", "Label"),
        ["MenuItem"] = Attribute("text", "Menu item"),
        ["Toggle"] = Attribute("label", "Toggle"),
        ["Menu"] = Attribute("title", "Menu"),
        ["Dialog"] = Attribute("title", "Dialog"),
        ["ModalPopup"] = Attribute("title", "Popup"),
        ["Popup"] = Attribute("title", "Popup"),
        ["Window"] = Attribute("title", "Window"),
        ["TextField"] = Attribute("placeholder", "Text"),
        ["TextArea"] = Attribute("placeholder", "Text"),
        ["PasswordInput"] = Attribute("placeholder", "Password"),
        ["EnumDropdown"] = Attribute("placeholder", "Select"),
        ["Dropdown"] = Choices("Option", "text", "Option", Attribute("placeholder", "Select")),
        ["MultiDropdown"] = Choices("Option", "text", "Option", Attribute("placeholder", "Select")),
        ["RadioGroup"] = Choices("Radio", "text", "Option", Empty),
        ["ButtonGroup"] = Choices("ButtonGroupItem", "text", "Option", Empty),
        ["Tabs"] = Choices("Tab", "header", "Tab", Empty),
        ["MenuBar"] = Empty with { Children = [("Menu", "title", "Menu")] },
    };

    /// <summary>The starter content of a tag; empty for a tag that needs none or is unknown.</summary>
    /// <param name="tag">The element tag.</param>
    public static UiStarterContent For(string tag) => ByTag.GetValueOrDefault(tag, Empty);

    /// <summary>Writes the element with its children as one fragment in the style of a document.</summary>
    /// <param name="tag">The element tag.</param>
    /// <param name="tree">The document it is written for.</param>
    public string ToXml(string tag, UiSourceTree tree)
    {
        var xml = new StringBuilder("<").Append(tag);
        foreach (var (name, value) in Attributes.Prepend(("id", Guid.NewGuid().ToString("D"))))
        {
            Write(xml, name, value);
        }

        if (Children.Count == 0)
        {
            return xml.Append(tree.SelfCloseSuffix()).ToString();
        }

        xml.Append('>').Append(tree.NewLine);
        foreach (var (child, name, value) in Children)
        {
            xml.Append(tree.IndentUnit).Append('<').Append(child);
            Write(xml, name, value);
            xml.Append(" />").Append(tree.NewLine);
        }

        return xml.Append("</").Append(tag).Append('>').ToString();
    }

    static void Write(StringBuilder xml, string name, string value) =>
        xml.Append(' ').Append(name).Append("=\"").Append(UiXmlText.EscapeAttribute(value, '"')).Append('"');

    static UiStarterContent Attribute(string name, string value) => new([(name, value)], []);

    // Two numbered items, enough to show that there is a choice.
    static UiStarterContent Choices(string tag, string name, string label, UiStarterContent parent) =>
        parent with { Children = [(tag, name, label + " 1"), (tag, name, label + " 2")] };
}
