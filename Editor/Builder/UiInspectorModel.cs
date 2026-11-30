using System.Linq;
using MASS4.Attributes;

namespace Turian.Editor.UI;

/// <summary>Where an inspector field's value is stored in the source.</summary>
public enum UiFieldKind
{
    /// <summary>An attribute of the start tag.</summary>
    Attribute,
    /// <summary>The character data of a leaf element.</summary>
    InnerText,
}

/// <summary>One editable value of an element.</summary>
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
/// Describes selected UI elements to the studio's Inspector and holds the rules that turn an edit there into a session
/// edit. Each commit is one session edit, so typing in a field coalesces into a single undo step.
/// </summary>
public sealed class UiInspectorModel : IInspectorSource
{
    static readonly string[] Standard = ["name", "class", "text"];

    /// <inheritdoc />
    public Type SelectionType => typeof(UiElementSubject);

    /// <inheritdoc />
    public InspectorSchema? Describe(object selection)
    {
        if (selection is not UiElementSubject { IsAlive: true } subject)
        {
            return null;
        }

        var session = subject.Document.Session;
        var element = session.Tree.Find(subject.Id)!;
        var fields = Fields(session.Tree, element).ToList();
        var hasClick = element.LocalName is "Button" or "ImageButton";
        if (hasClick && !fields.Any(static field => IsClick(field.Name)))
        {
            fields.Add(Attribute(element, "click"));
        }

        var properties = fields.Select(field => hasClick && IsClick(field.Name)
            ? ClickProperty(subject, field.Name)
            : Property(subject, field)).ToList();
        if (session.IsReadOnly)
        {
            return new InspectorSchema(UiHierarchyModel.Label(element), properties);
        }

        // An id of its own keeps the draft out of a selection of several elements, which has no Add button.
        properties.Add(new InspectorProperty($"turian.ui.new-attribute.{subject.Key}", "New Attribute", typeof(string),
            () => subject.NewAttribute, value => subject.NewAttribute = value as string ?? string.Empty)
        {
            Tooltip = "The name of an attribute to add to the element.",
        });
        return new InspectorSchema(UiHierarchyModel.Label(element), properties,
        [
            new Autoformers.Button("Add Attribute", () => AddDraft(subject),
                () => IsValidAttributeName(subject.NewAttribute.Trim())),
        ]);
    }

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
            fields.Add(Field(tree, element, name));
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

    // Accessors read the element again each time, since edits and undo replace the tree.
    static InspectorProperty Property(UiElementSubject subject, UiInspectorField described)
    {
        var name = described.Name;
        var session = subject.Document.Session;
        UiInspectorField Current() => session.Tree.Find(subject.Id) is { } element
            ? Field(session.Tree, element, name)
            : new UiInspectorField(name, string.Empty, UiFieldKind.Attribute, false);

        return new InspectorProperty(name, name, typeof(string), () => Current().Value,
            value => Commit(session, subject.Id, Current(), value as string ?? string.Empty))
        {
            IsReadOnly = session.IsReadOnly,
            IsSet = () => Current().Removable,
            Reset = described.Kind == UiFieldKind.Attribute ? () => Remove(session, subject.Id, Current()) : null,
            Attributes = name == "text" ? [new TextAreaAttribute(1, 6)] : [],
        };
    }

    static bool IsClick(string name) => string.Equals(name, "click", StringComparison.OrdinalIgnoreCase);

    static InspectorProperty ClickProperty(UiElementSubject subject, string name)
    {
        const string assetPrefix = "asset://";
        var session = subject.Document.Session;
        UiInspectorField Current() => session.Tree.Find(subject.Id) is { } element
            ? Attribute(element, name)
            : new UiInspectorField(name, string.Empty, UiFieldKind.Attribute, false);

        DataAssetReference<DataAssetEvent> Reference()
        {
            var text = Current().Value;
            return text.StartsWith(assetPrefix, StringComparison.Ordinal)
                   && Guid.TryParse(text.AsSpan(assetPrefix.Length), out var id)
                ? new DataAssetReference<DataAssetEvent>(id)
                : new DataAssetReference<DataAssetEvent>();
        }

        var authored = Current();
        return new InspectorProperty("click", "Click", typeof(DataAssetReference<DataAssetEvent>),
            Reference, value =>
            {
                if (value is DataAssetReference<DataAssetEvent> { IsEmpty: false } reference)
                {
                    Commit(session, subject.Id, Current(), $"{assetPrefix}{reference.AssetId:D}");
                }
                else
                {
                    Remove(session, subject.Id, Current());
                }
            })
        {
            IsReadOnly = session.IsReadOnly,
            IsSet = () => Current().Exists,
            Reset = () => Remove(session, subject.Id, Current()),
            Tooltip = authored.Value.Length > 0 && Reference().IsEmpty
                ? $"Current controller handler: {authored.Value}. Pick an event asset to replace it."
                : "The DataAsset event raised when the button is activated.",
        };
    }

    static void AddDraft(UiElementSubject subject)
    {
        if (Add(subject.Document.Session, subject.Id, subject.NewAttribute))
        {
            subject.NewAttribute = string.Empty;
        }
    }

    static bool IsStart(char c) => char.IsLetter(c) || c is '_' or ':';

    static UiInspectorField Field(UiSourceTree tree, UiSourceElement element, string name)
        => name == "text" ? TextField(tree, element) : Attribute(element, name);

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
