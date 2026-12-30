using System.Globalization;

namespace Turian.Editor.UI;

/// <summary>Whether an element is laid out with its siblings or placed by its offsets.</summary>
public enum UiStylePosition
{
    /// <summary>Laid out by its parent, after the sibling before it.</summary>
    Flow,
    /// <summary>Out of the flow, at its left, top, right and bottom offsets.</summary>
    Absolute,
}

/// <summary>The direction an element lays its children out in.</summary>
public enum UiStyleDirection
{
    /// <summary>One below the other.</summary>
    Column,
    /// <summary>One beside the other.</summary>
    Row,
}

/// <summary>Where children sit in the free room of an axis.</summary>
public enum UiStyleAlign
{
    /// <summary>At the left or the top.</summary>
    Start,
    /// <summary>In the middle.</summary>
    Center,
    /// <summary>At the right or the bottom.</summary>
    End,
}

public sealed partial class UiInspectorModel
{
    // The inline style declarations the runtime reads, by Inspector section.
    static readonly (string Category, (string Name, Type Type, string Tooltip)[] Rows)[] StyleSections =
    [
        ("Position",
        [
            ("position", typeof(UiStylePosition), "Flow follows the siblings; Absolute places the element by its offsets."),
            ("left", typeof(string), "Distance from the parent's left edge, in pixels or %."),
            ("top", typeof(string), "Distance from the parent's top edge, in pixels or %."),
            ("right", typeof(string), "Distance from the parent's right edge, in pixels or %."),
            ("bottom", typeof(string), "Distance from the parent's bottom edge, in pixels or %."),
        ]),
        ("Size",
        [
            ("width", typeof(string), "Pixels, or % of the parent."),
            ("height", typeof(string), "Pixels, or % of the parent."),
            ("aspect-ratio", typeof(string), "Width to height, such as 16/9; sets the side that has no size."),
            ("flex-grow", typeof(string), "The share of the parent's free room the element takes."),
            ("min-width", typeof(string), "Smallest width in pixels."),
            ("max-width", typeof(string), "Largest width in pixels."),
            ("min-height", typeof(string), "Smallest height in pixels."),
            ("max-height", typeof(string), "Largest height in pixels."),
        ]),
        ("Layout",
        [
            ("flex-direction", typeof(UiStyleDirection), "The direction the children are laid out in."),
            ("align-items", typeof(UiStyleAlign), "Where the children sit horizontally."),
            ("justify-content", typeof(UiStyleAlign), "Where the children sit vertically."),
            ("align-self", typeof(UiStyleAlign), "Where the element sits across its parent's direction."),
            ("gap", typeof(string), "Room between the children, in pixels."),
        ]),
        ("Spacing",
        [
            ("padding", typeof(string), "Room inside the edges: one value, or top, right, bottom and left."),
            ("margin", typeof(string), "Room outside the edges: one value, or top, right, bottom and left."),
        ]),
        ("Text and Background",
        [
            ("color", typeof(Color32), "Text color."),
            ("font-size", typeof(string), "Text size in pixels."),
            ("font", typeof(string), "Font file or family."),
            ("background-color", typeof(Color32), "Fill color."),
            ("background-image", typeof(string), "Image file or asset that fills the element."),
            ("background-slice", typeof(string),
                "Corners the background image keeps when it stretches: top, right, bottom and left, in its pixels."),
            ("border-radius", typeof(string), "Corner radius in pixels."),
        ]),
    ];

    // One row per declaration, in sections of their own, showing what a style sheet sets while the element says
    // nothing.
    // A value its editor cannot read, such as a named color, is edited as text.
    static IEnumerable<InspectorProperty> StyleProperties(UiElementSubject subject)
    {
        foreach (var (category, rows) in StyleSections)
        {
            foreach (var (name, type, tooltip) in rows)
            {
                var value = subject.EffectiveStyle(name);
                yield return StyleProperty(subject, name,
                    value is null || ReadStyle(value, type) is not null ? type : typeof(string)) with
                {
                    Category = category,
                    Tooltip = tooltip,
                };
            }
        }
    }

    /// <summary>The declarations an editor of their type cannot read, which decides what the Inspector shows.</summary>
    internal static string StyleShape(UiElementSubject subject)
    {
        var shape = string.Empty;
        foreach (var (_, rows) in StyleSections)
        {
            foreach (var (name, type, _) in rows)
            {
                shape += subject.EffectiveStyle(name) is { } value && ReadStyle(value, type) is null ? name + ' ' : string.Empty;
            }
        }

        return shape;
    }

    static InspectorProperty StyleProperty(UiElementSubject subject, string name, Type type) =>
        new("style." + name, Humanize(name), type,
            () => StyleRow(subject, name, type),
            value =>
            {
                // A row that writes back what it already shows must not declare anything.
                if (!Equals(value, StyleRow(subject, name, type)))
                {
                    subject.SetStyle(name, WriteStyle(value));
                }
            })
        {
            IsReadOnly = subject.IsReadOnly,
            Default = DefaultOf(type),
            IsSet = () => subject.HasStyle(name),
            Reset = () => subject.SetStyle(name, null),
        };

    static object? StyleRow(UiElementSubject subject, string name, Type type) =>
        subject.EffectiveStyle(name) is { } value ? ReadStyle(value, type) : DefaultOf(type);

    static object? DefaultOf(Type type) => type == typeof(string) ? string.Empty : Activator.CreateInstance(type);

    static object? ReadStyle(string text, Type type)
    {
        if (type == typeof(string)) { return text; }
        if (type == typeof(Color32)) { return UiValue.TryColor(text, out var color) ? ToRow(color) : null; }
        if (type == typeof(UiStylePosition)) { return text == "absolute" ? UiStylePosition.Absolute : null; }
        if (type == typeof(UiStyleDirection))
        {
            return text switch { "row" => UiStyleDirection.Row, "column" => UiStyleDirection.Column, _ => null };
        }

        return text switch
        {
            "flex-start" or "start" => UiStyleAlign.Start,
            "center" => UiStyleAlign.Center,
            "flex-end" or "end" => UiStyleAlign.End,
            _ => null,
        };
    }

    // The text of a declaration, or null for one that is better left out.
    static string? WriteStyle(object? value) => value switch
    {
        string text => text.Trim() is { Length: > 0 } trimmed ? trimmed : null,
        UiStylePosition.Absolute => "absolute",
        UiStyleDirection direction => direction == UiStyleDirection.Row ? "row" : "column",
        UiStyleAlign align => align switch
        {
            UiStyleAlign.Center => "center",
            UiStyleAlign.End => "flex-end",
            _ => "flex-start",
        },
        Color32 color => string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}")
            + (color.A == byte.MaxValue ? string.Empty : color.A.ToString("X2", CultureInfo.InvariantCulture)),
        _ => null,
    };
}
