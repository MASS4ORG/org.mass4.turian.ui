using System.Linq;
using System.Text;
using MASS4.Attributes;

namespace Turian.Editor.UI;

/// <summary>How the Inspector edits one row of an element.</summary>
enum UiInspectorRowKind
{
    /// <summary>The name, class and text rows every element has.</summary>
    Standard,
    /// <summary>A widget property edited with the editor of its type.</summary>
    Typed,
    /// <summary>A DataAsset event picker for an event the widget declares.</summary>
    Event,
    /// <summary>A written attribute shown as text: unknown to the widget, or a value its property cannot read.</summary>
    Text,
}

/// <summary>One row of an element's Inspector form, before its accessors are built.</summary>
/// <param name="Field">The attribute behind the row as the source has it.</param>
/// <param name="Kind">How the row is edited.</param>
/// <param name="Property">The widget property of a <see cref="UiInspectorRowKind.Typed"/> row.</param>
readonly record struct UiInspectorRow(UiInspectorField Field, UiInspectorRowKind Kind, UiWidgetProperty? Property);

public sealed partial class UiInspectorModel
{
    const string AssetPrefix = "asset://";

    /// <summary>
    /// The rows of an element: name, class and text; one per property of its widget; one event picker per event the
    /// widget declares; then every other written attribute as text, so unknown attributes stay editable.
    /// </summary>
    /// <param name="tag">The element's tag.</param>
    /// <param name="fields">Its attributes, the standard ones first.</param>
    /// <param name="fieldOf">Reads one attribute, written or not.</param>
    internal static IReadOnlyList<UiInspectorRow> Rows(string tag, IReadOnlyList<UiInspectorField> fields,
        Func<string, UiInspectorField> fieldOf)
    {
        var rows = fields.Take(Standard.Length)
            .Select(static field => new UiInspectorRow(field, UiInspectorRowKind.Standard, null)).ToList();
        var claimed = new HashSet<string>(Standard, StringComparer.Ordinal);
        if (UiWidgetCatalog.Find(tag) is { } widget)
        {
            var events = widget.Events.Where(name => !claimed.Contains(name)).Distinct().ToList();
            claimed.UnionWith(events);
            foreach (var property in widget.Properties.Where(property => claimed.Add(property.Attribute)))
            {
                var field = fieldOf(property.Attribute);
                var readable = (!field.Exists && field.Value.Length == 0) || UiAttributeValue.TryParse(field.Value, property.ValueType, out _);
                rows.Add(new UiInspectorRow(field, readable ? UiInspectorRowKind.Typed : UiInspectorRowKind.Text,
                    property));
            }

            rows.AddRange(events.Select(name => new UiInspectorRow(fieldOf(name), UiInspectorRowKind.Event,
                null)));
        }

        rows.AddRange(fields.Skip(Standard.Length).Where(field => claimed.Add(field.Name))
            .Select(static field => new UiInspectorRow(field, UiInspectorRowKind.Text, null)));
        return rows;
    }

    // Accessors read the element again each time, since edits and undo replace the tree.
    static InspectorProperty TypedProperty(UiElementSubject subject, UiWidgetProperty widgetProperty)
    {
        var name = widgetProperty.Attribute;
        var type = widgetProperty.ValueType;
        UiInspectorField Current() => subject.Field(name);

        // The value in effect without one of its own: the base document's for an inherited element, else the widget's.
        var fallback = subject.Inherited is { } inherited
                       && inherited.BaseAttributes.TryGetValue(name, out var original)
                       && UiAttributeValue.TryParse(original, type, out var based)
            ? based
            : widgetProperty.Default;

        object? Read()
        {
            var field = Current();
            return field.Exists && UiAttributeValue.TryParse(field.Value, type, out var parsed) ? parsed : fallback;
        }

        var attributes = widgetProperty.Property.GetCustomAttributes(inherit: true).OfType<Attribute>().ToList();
        // The Inspector has a picker for the engine's Color32 and none for Guinevere's color, so the row shows Color32.
        var shownType = type == typeof(Guinevere.Color) ? typeof(Color32) : type;
        return new InspectorProperty(name, Humanize(widgetProperty.Name), shownType, () => ToRow(Read()), value =>
        {
            value = FromRow(value);
            var field = Current();
            var unchanged = field.Exists
                ? UiAttributeValue.TryParse(field.Value, type, out var held) && Equals(held, value)
                : Equals(fallback, value);
            if (unchanged)
            {
                // Nothing is written for the value already in effect, and a written value that means the same keeps
                // its spelling, such as 07 or #FF0000.
                return;
            }

            if (value is null)
            {
                subject.Erase(field);
            }
            else
            {
                subject.Write(field, UiAttributeValue.Format(value, type));
            }
        })
        {
            IsReadOnly = subject.IsReadOnly,
            Default = ToRow(fallback),
            IsSet = () => Current().Exists,
            Reset = () => subject.Erase(Current()),
            Tooltip = attributes.OfType<TooltipAttribute>().FirstOrDefault()?.Text,
            Attributes = attributes,
        };
    }

    static object? ToRow(object? value) =>
        value is Guinevere.Color color ? new Color32(color.R, color.G, color.B, color.A) : value;

    static object? FromRow(object? value) =>
        value is Color32 color ? Guinevere.Color.FromArgb(color.A, color.R, color.G, color.B) : value;

    static InspectorProperty EventProperty(UiElementSubject subject, string name)
    {
        UiInspectorField Current() => subject.Field(name);

        DataAssetReference<DataAssetEvent> Reference()
        {
            var text = Current().Value;
            return text.StartsWith(AssetPrefix, StringComparison.Ordinal)
                   && Guid.TryParse(text.AsSpan(AssetPrefix.Length), out var id)
                ? new DataAssetReference<DataAssetEvent>(id)
                : new DataAssetReference<DataAssetEvent>();
        }

        var authored = Current();
        var described = name == "click"
            ? "The DataAsset event raised when the button is activated."
            : $"The DataAsset event raised for {name}.";
        return new InspectorProperty(name, Humanize(name), typeof(DataAssetReference<DataAssetEvent>),
            Reference, value =>
            {
                if (value is DataAssetReference<DataAssetEvent> { IsEmpty: false } reference)
                {
                    subject.Write(Current(), $"{AssetPrefix}{reference.AssetId:D}");
                }
                else
                {
                    subject.Erase(Current());
                }
            })
        {
            IsReadOnly = subject.IsReadOnly,
            IsSet = () => Current().Exists,
            Reset = () => subject.Erase(Current()),
            Tooltip = authored.Value.Length > 0 && Reference().IsEmpty
                ? $"Current controller handler: {authored.Value}. Pick an event asset to replace it."
                : described,
        };
    }

    // "SelectedIndex" and "value-changed" read as "Selected Index" and "Value Changed".
    internal static string Humanize(string name) => string.Join(' ',
        name.Split(['-', '_', ' '], StringSplitOptions.RemoveEmptyEntries).Select(SplitCamelCase));

    // Capitalizes a word and splits it before an upper-case letter that follows one that is not.
    static string SplitCamelCase(string word)
    {
        var text = new StringBuilder(word.Length + 4).Append(char.ToUpperInvariant(word[0]));
        foreach (var c in word.AsSpan(1))
        {
            if (char.IsUpper(c) && !char.IsUpper(text[^1]))
            {
                text.Append(' ');
            }

            text.Append(c);
        }

        return text.ToString();
    }
}
