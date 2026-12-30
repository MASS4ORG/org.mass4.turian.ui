using System.Linq;
using System.Text.RegularExpressions;

namespace Turian.Editor.UI;

// Reads and writes the element's values: in its own source tag, or in the override of an inherited element.
public sealed partial class UiElementSubject
{
    const string StyleAttribute = "style";

    UiBuilderSession Session => Document.Session;

    /// <summary>
    /// What the element is as a variant or an instance inherits it, or null for an element of the source.
    /// </summary>
    internal UiInheritedElement? Inherited =>
        UiInheritedElement.Owns(Id) ? Document.Preview.Outline.Find(Id)?.Inherited : null;

    /// <summary>Whether its values are only shown, as for an inherited element that an override cannot name.</summary>
    internal bool IsReadOnly => Session.IsReadOnly || Inherited is { Target: null };

    /// <summary>The heading the Inspector shows.</summary>
    internal string Label => Session.Tree.Find(Id) is { } element ? UiHierarchyModel.Label(element)
        : Document.Preview.Outline.Find(Id)?.Label ?? string.Empty;

    /// <summary>The element's tag.</summary>
    internal string Tag => Session.Tree.Find(Id)?.LocalName ?? Inherited?.Element.Tag ?? string.Empty;

    /// <summary>Whether the element is drawn by itself, so inline style declarations place and color it.</summary>
    internal bool HasStyles => !UiWidgetCatalog.IsStructural(Tag)
        && (Inherited is not null || Session.Tree.Find(Id)?.Parent is UiSourceElement);

    /// <summary>The rows the Inspector shows for the element's attributes.</summary>
    internal IReadOnlyList<UiInspectorRow> Rows()
    {
        var fields = Session.Tree.Find(Id) is { } element ? UiInspectorModel.Fields(Session.Tree, element)
            : Inherited is { } inherited ? InheritedFields(inherited) : [];
        return UiInspectorModel.Rows(Tag, [.. fields, .. TemplateFields(fields)], Field);
    }

    /// <summary>
    /// One attribute as it is in effect; <see cref="UiInspectorField.Exists"/> tells whether it is written here.
    /// </summary>
    internal UiInspectorField Field(string name)
    {
        if (Session.Tree.Find(Id) is { } element)
        {
            var field = UiInspectorModel.Field(Session.Tree, element, name);
            return field is { Exists: false, Value.Length: 0 } ? field with { Value = TemplateDefault(name) } : field;
        }

        if (Inherited is not { } inherited)
        {
            return new UiInspectorField(name, string.Empty, UiFieldKind.Attribute, false);
        }

        var written = inherited.OverridesIn(Session.Tree).Select(o => o.Attribute(name)).LastOrDefault(static a => a is not null);
        return new UiInspectorField(name,
            written?.Value ?? inherited.BaseAttributes.GetValueOrDefault(name) ?? TemplateDefault(name),
            UiFieldKind.Attribute, written is not null);
    }

    internal bool Write(UiInspectorField field, string value) => Inherited is { } inherited
        ? value != field.Value && Session.SetOverride(inherited, field.Name, value)
        : UiInspectorModel.Commit(Session, Id, field, value);

    internal bool Erase(UiInspectorField field) => Inherited is { } inherited
        ? field.Exists && Session.SetOverride(inherited, field.Name, null)
        : UiInspectorModel.Remove(Session, Id, field);

    internal bool AddAttribute(string name) => Inherited is { } inherited
        ? UiInspectorModel.IsValidAttributeName(name) && Field(name) is { Exists: false, Value.Length: 0 }
            && Session.SetOverride(inherited, name, string.Empty)
        : UiInspectorModel.Add(Session, Id, name);

    /// <summary>The value of an inline style declaration in effect, or null.</summary>
    internal string? Style(string property) => UiSourceTree.StyleValue(Field(StyleAttribute).Value, property);

    /// <summary>The value in effect: the inline declaration, else what the style sheets set, else null.</summary>
    internal string? EffectiveStyle(string property) => Style(property) ?? Document.Preview.SheetValueOf(Id, property);

    /// <summary>Whether the declaration is written here, and for an inherited element differs from the base.</summary>
    internal bool HasStyle(string property) => Field(StyleAttribute).Exists && Style(property) is { } value
        && (Inherited is not { } inherited || value != BaseStyle(inherited, property));

    /// <summary>
    /// Writes an inline style declaration; null removes it, which gives an inherited element its base value back.
    /// </summary>
    internal void SetStyle(string property, string? value)
    {
        SetStyles([(property, value)], value is null ? null : $"style:{Id.Value}:{property}");
    }

    /// <summary>Writes several inline style declarations as one undo step; a null value removes one.</summary>
    /// <param name="declarations">The properties with their values.</param>
    /// <param name="sharedKey">The undo key of the gesture, or null for a step of its own.</param>
    internal void SetStyles(IReadOnlyList<(string Property, string? Value)> declarations, string? sharedKey)
    {
        if (Inherited is not { } inherited)
        {
            Session.SetStyleDeclarations(Id, declarations, sharedKey);
            return;
        }

        // An override replaces the whole style, so it carries the inherited declarations along.
        var style = declarations.Aggregate(Field(StyleAttribute).Value, (text, declaration) => UiSourceTree.WithStyle(
            text, declaration.Property, declaration.Value ?? BaseStyle(inherited, declaration.Property)));
        var original = inherited.BaseAttributes.GetValueOrDefault(StyleAttribute, string.Empty);
        if (style != Field(StyleAttribute).Value)
        {
            Session.SetOverride(inherited, StyleAttribute, style == original ? null : style, sharedKey);
        }
    }

    static string? BaseStyle(UiInheritedElement inherited, string property) =>
        UiSourceTree.StyleValue(inherited.BaseAttributes.GetValueOrDefault(StyleAttribute, string.Empty), property);

    List<UiInspectorField> InheritedFields(UiInheritedElement inherited)
    {
        var names = UiInspectorModel.Standard
            .Concat(inherited.BaseAttributes.Keys)
            .Concat(inherited.OverridesIn(Session.Tree).SelectMany(static o => o.Attributes).Select(static a => a.Name)
                .Where(static name => name != "target"));
        return [.. names.Distinct(StringComparer.Ordinal).Select(Field)];
    }

    // An instance has a row for each parameter of its template, so they can be filled in without knowing them, and an
    // element inside an instance has one for the slot it goes to.
    IEnumerable<UiInspectorField> TemplateFields(IReadOnlyList<UiInspectorField> fields)
    {
        var names = new List<string>();
        if (Tag == "Instance" && Document.TemplateOf(Id) is var (template, _))
        {
            names.AddRange(template.Defaults.Keys);
            names.AddRange(ParameterPattern().Matches(template.RawXml).Select(static match => match.Groups[1].Value));
        }

        if (Session.Tree.Find(Id)?.Parent is UiSourceElement { LocalName: "Instance" } instance
            && Document.TemplateOf(instance.Id) is var (holder, _) && holder.Slots.Any(static slot => slot.Length > 0))
        {
            names.Add("slot");
        }

        return names.Distinct(StringComparer.Ordinal).Where(name => fields.All(field => field.Name != name)).Select(Field);
    }

    // What an unwritten parameter falls back to: the default its template declares.
    string TemplateDefault(string name) => Tag == "Instance" && Document.TemplateOf(Id) is var (template, _)
        ? template.Defaults.GetValueOrDefault(name, string.Empty)
        : string.Empty;

    [GeneratedRegex(@"\$([A-Za-z_][A-Za-z0-9_-]*)")]
    private static partial Regex ParameterPattern();
}
