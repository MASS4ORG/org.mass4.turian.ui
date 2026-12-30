using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    /// <summary>
    /// Sets one declaration of an element's inline <c>style</c>: the last declaration of that property takes the value, or
    /// a new one is appended. The other declarations, their order, quotes and line breaks stay as they are; null when the
    /// style already has the value or the element has no style to change.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <param name="property">The style property, such as <c>width</c>.</param>
    /// <param name="value">The value text, such as <c>120px</c>.</param>
    public UiEdit? SetStyleDeclaration(UiNodeId id, string property, string value)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);
        var element = RequireTag(id);
        if (!UiXmlText.IsName(property))
        {
            throw new ArgumentException($"'{property}' is not a valid style property.", nameof(property));
        }

        var attribute = element.Attribute("style");
        if (attribute is null) { return SetAttribute(id, "style", property + ": " + value); }

        var quote = attribute.Quote == '\0' ? '"' : attribute.Quote;
        var raw = attribute.RawValue;
        var updated = WithDeclaration(raw, property, UiXmlText.EscapeAttribute(value, quote));
        if (updated == raw) { return null; }

        var patch = attribute.Quote == '\0'
            ? new UiTextPatch(attribute.NameSpan.End, attribute.Span.End - attribute.NameSpan.End, "=\"" + updated + "\"")
            : new UiTextPatch(attribute.ValueSpan.Start, attribute.ValueSpan.Length, updated);
        return CreateEdit($"Set {property}", [patch]);
    }

    /// <summary>The value of the last declaration of a property in an element's inline style, or null when it has none.</summary>
    /// <param name="element">The element.</param>
    /// <param name="property">The style property.</param>
    public static string? StyleValue(UiSourceElement element, string property)
    {
        ArgumentNullException.ThrowIfNull(element);
        return StyleValue(element.Attribute("style")?.Value ?? string.Empty, property);
    }

    /// <summary>The value of the last declaration of a property in inline style text, or null when it has none.</summary>
    /// <param name="style">The style text.</param>
    /// <param name="property">The style property.</param>
    public static string? StyleValue(string style, string property)
    {
        ArgumentNullException.ThrowIfNull(style);
        string? value = null;
        foreach (var (from, to) in Segments(style))
        {
            var colon = style.IndexOf(':', from, to - from);
            if (colon >= 0 && style[from..colon].Trim() == property)
            {
                value = style[(colon + 1)..to].Trim();
            }
        }

        return value;
    }

    /// <summary>
    /// Removes every declaration of a property from an element's inline style, and the attribute with the last of them;
    /// null when there is none.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <param name="property">The style property.</param>
    public UiEdit? RemoveStyleDeclaration(UiNodeId id, string property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var element = RequireTag(id);
        if (element.Attribute("style") is not { Quote: not '\0' } attribute || StyleValue(element, property) is null)
        {
            return null;
        }

        var updated = WithoutDeclaration(attribute.RawValue, property);
        return updated.Length == 0
            ? RemoveAttribute(id, "style")
            : CreateEdit($"Remove {property}",
                [new UiTextPatch(attribute.ValueSpan.Start, attribute.ValueSpan.Length, updated)]);
    }

    /// <summary>Inline style text with one declaration set, or removed for a null value.</summary>
    /// <param name="style">The style text.</param>
    /// <param name="property">The style property.</param>
    /// <param name="value">The value, or null to remove the declaration.</param>
    public static string WithStyle(string style, string property, string? value)
    {
        ArgumentNullException.ThrowIfNull(style);
        return value is null ? WithoutDeclaration(style, property) : WithDeclaration(style, property, value);
    }

    // The style text without the declarations of a property; empty when nothing else is left.
    static string WithoutDeclaration(string raw, string property)
    {
        var kept = Segments(raw).Select(segment => raw[segment.Start..segment.End])
            .Where(text => text.IndexOf(':', StringComparison.Ordinal) is var colon
                && (colon < 0 || text[..colon].Trim() != property)).ToList();
        if (kept.All(string.IsNullOrWhiteSpace))
        {
            return string.Empty;
        }

        // Removing the first declaration leaves the space that separated it from the next one.
        var updated = string.Join(';', kept);
        return raw.StartsWith(' ') ? updated : updated.TrimStart(' ');
    }

    // The style text with one declaration set. Only the text of the chosen declaration or the end of the text changes.
    static string WithDeclaration(string raw, string property, string value)
    {
        var declaration = property + ": " + value;
        var segments = Segments(raw);
        for (var s = segments.Count - 1; s >= 0; s--)
        {
            var (from, to) = segments[s];
            var colon = raw.IndexOf(':', from, to - from);
            if (colon < 0 || raw[from..colon].Trim() != property)
            {
                continue;
            }

            var body = raw[(colon + 1)..to];
            var core = body.Trim();
            var head = core.Length == 0 ? " " : body[..(body.Length - body.TrimStart().Length)];
            var tail = core.Length == 0 ? string.Empty : body[body.TrimEnd().Length..];
            return raw[..(colon + 1)] + head + value + tail + raw[to..];
        }

        var end = raw.TrimEnd().Length;
        if (end == 0)
        {
            return declaration;
        }

        // The last declaration's indentation is reused when the style is written over several lines.
        var last = segments.Last(segment => raw[segment.Start..segment.End].Trim().Length > 0);
        var text = raw[last.Start..last.End];
        var lead = text[..(text.Length - text.TrimStart().Length)];
        var separator = lead.Contains('\n', StringComparison.Ordinal) ? lead : " ";
        return raw[..end] + (raw[end - 1] == ';' ? separator + declaration + ";" : ";" + separator + declaration)
               + raw[end..];
    }

    // The ranges of the declarations of a style, split at each semicolon.
    static List<(int Start, int End)> Segments(string raw)
    {
        var segments = new List<(int Start, int End)>();
        var start = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            if (raw[i] == ';')
            {
                segments.Add((start, i));
                start = i + 1;
            }
        }

        segments.Add((start, raw.Length));
        return segments;
    }
}
