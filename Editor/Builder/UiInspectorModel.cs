using System.Linq;

namespace Turian.Editor.UI;

/// <summary>Where an inspector field's value is stored in the source.</summary>
public enum UiFieldKind
{
    /// <summary>An attribute of the start tag.</summary>
    Attribute,
    /// <summary>The character data of a leaf element.</summary>
    InnerText,
}

/// <summary>One editable row of the inspector.</summary>
/// <param name="Name">Attribute name, or <c>text</c> for inner text.</param>
/// <param name="Value">Current decoded value; empty when the attribute is absent.</param>
/// <param name="Kind">Where the value lives in the source.</param>
/// <param name="Exists">Whether the attribute is written in the source (always true for inner text).</param>
public readonly record struct UiInspectorField(string Name, string Value, UiFieldKind Kind, bool Exists)
{
    /// <summary>Whether an explicit action can remove the attribute from the source.</summary>
    public bool Removable => Kind == UiFieldKind.Attribute && Exists;
}

/// <summary>
/// The rows the inspector shows for an element and the rules that turn an edit into a session edit. Each commit is one
/// session edit, so typing in a field coalesces into a single undo step.
/// </summary>
public static class UiInspectorModel
{
    static readonly string[] Standard = ["name", "class", "text"];

    /// <summary>Rows for an element: name, class and text first, then its other attributes in source order.</summary>
    /// <param name="tree">The tree the element belongs to.</param>
    /// <param name="element">The element.</param>
    public static IReadOnlyList<UiInspectorField> Fields(UiSourceTree tree, UiSourceElement element)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(element);
        var fields = new List<UiInspectorField>();
        foreach (var name in Standard)
        {
            fields.Add(name == "text" ? TextField(tree, element) : Attribute(element, name));
        }

        foreach (var attribute in element.Attributes)
        {
            if (!attribute.Name.StartsWith("xmlns", StringComparison.Ordinal) && !Standard.Contains(attribute.Name)
                && fields.All(f => f.Name != attribute.Name))
            {
                fields.Add(new UiInspectorField(attribute.Name, attribute.Value, UiFieldKind.Attribute, true));
            }
        }

        return fields;
    }

    /// <summary>Writes an edited value; nothing changes when it equals the current value.</summary>
    /// <param name="session">The document.</param>
    /// <param name="id">The element.</param>
    /// <param name="field">The row as it was shown.</param>
    /// <param name="value">The edited value.</param>
    /// <returns>True when the session changed.</returns>
    public static bool Commit(UiBuilderSession session, UiNodeId id, UiInspectorField field, string value)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(value);
        if (value == field.Value || (!field.Exists && value.Length == 0))
        {
            return false;
        }

        return field.Kind == UiFieldKind.InnerText
            ? session.SetText(id, value)
            : session.SetAttribute(id, field.Name, value);
    }

    /// <summary>Removes an attribute from the source.</summary>
    /// <param name="session">The document.</param>
    /// <param name="id">The element.</param>
    /// <param name="field">The row to remove.</param>
    /// <returns>True when the session changed.</returns>
    public static bool Remove(UiBuilderSession session, UiNodeId id, UiInspectorField field)
    {
        ArgumentNullException.ThrowIfNull(session);
        return field.Removable && session.RemoveAttribute(id, field.Name);
    }

    /// <summary>Adds an empty attribute, unless the name is invalid or already used.</summary>
    /// <param name="session">The document.</param>
    /// <param name="id">The element.</param>
    /// <param name="name">The new attribute name.</param>
    /// <returns>True when the session changed.</returns>
    public static bool Add(UiBuilderSession session, UiNodeId id, string name)
    {
        ArgumentNullException.ThrowIfNull(session);
        name = name.Trim();
        return IsValidAttributeName(name) && session.Tree.Find(id) is { } element && element.Attribute(name) is null
               && session.SetAttribute(id, name, string.Empty);
    }

    /// <summary>Whether a string is usable as an XML attribute name that is not a namespace declaration.</summary>
    /// <param name="name">The candidate name.</param>
    public static bool IsValidAttributeName(string name)
    {
        if (name.Length == 0 || name.StartsWith("xmlns", StringComparison.Ordinal) || !IsStart(name[0]))
        {
            return false;
        }

        return name.Skip(1).All(static c => IsStart(c) || char.IsAsciiDigit(c) || c is '-' or '.');
    }

    static bool IsStart(char c) => char.IsLetter(c) || c is '_' or ':';

    static UiInspectorField Attribute(UiSourceElement element, string name)
    {
        var attribute = element.Attribute(name);
        var value = attribute?.Value ?? string.Empty;
        return new UiInspectorField(name, value, UiFieldKind.Attribute, attribute is not null);
    }

    // Mirrors the runtime: a text attribute wins; otherwise a leaf's own text; a new value goes into the attribute.
    static UiInspectorField TextField(UiSourceTree tree, UiSourceElement element)
    {
        if (element.Attribute("text") is not null || element.Elements.Any())
        {
            return Attribute(element, "text");
        }

        var inner = tree.GetText(element);
        return inner.Trim().Length > 0
            ? new UiInspectorField("text", inner, UiFieldKind.InnerText, true)
            : Attribute(element, "text");
    }
}
