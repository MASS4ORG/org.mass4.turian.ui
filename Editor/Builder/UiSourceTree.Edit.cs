using System.Linq;
using System.Text;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    /// <summary>Applies an edit made against this tree and returns the rebuilt tree.</summary>
    /// <exception cref="InvalidOperationException">The edit belongs to another tree or its patches overlap.</exception>
    public UiSourceTree Apply(UiEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (!ReferenceEquals(edit.Source, this)) { throw new InvalidOperationException("The edit belongs to another tree."); }
        var builder = new StringBuilder(Source.Length + 64);
        var cursor = 0;
        foreach (var patch in edit.Patches.OrderBy(static p => p.Start).ThenBy(static p => p.Length))
        {
            if (patch.Start < cursor || patch.Start + patch.Length > Source.Length)
            {
                throw new InvalidOperationException("The edit patches overlap or leave the source.");
            }
            builder.Append(Source, cursor, patch.Start - cursor).Append(patch.Text);
            cursor = patch.Start + patch.Length;
        }
        builder.Append(Source, cursor, Source.Length - cursor);
        return new UiSourceTree(builder.ToString(), edit.ElementIds, idSource, this);
    }

    /// <summary>Rebuilds the tree from replacement text, keeping the ids of unchanged leading and trailing elements.</summary>
    public UiSourceTree WithSource(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new UiSourceTree(source, null, idSource, this);
    }

    /// <summary>Sets an attribute value, adding the attribute when missing; null when nothing would change.</summary>
    public UiEdit? SetAttribute(UiNodeId id, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var element = RequireTag(id);
        if (!UiXmlText.IsName(name)) { throw new ArgumentException($"'{name}' is not a valid attribute name.", nameof(name)); }
        var attribute = element.Attribute(name);
        UiTextPatch patch;
        if (attribute is null) { patch = AddAttributePatch(element, name, value); }
        else if (attribute.Quote == '\0')
        {
            var span = new UiSpan(attribute.NameSpan.End, attribute.Span.End);
            patch = new UiTextPatch(span.Start, span.Length, "=\"" + UiXmlText.EscapeAttribute(value, '"') + "\"");
        }
        else if (attribute.Value == value) { return null; }
        else
        {
            patch = new UiTextPatch(attribute.ValueSpan.Start, attribute.ValueSpan.Length,
                UiXmlText.EscapeAttribute(value, attribute.Quote));
        }
        return CreateEdit($"Set {name}", [patch], coalesceKey: $"attribute:{id.Value}:{name}");
    }

    /// <summary>Removes an attribute together with the whitespace before it; null when it does not exist.</summary>
    public UiEdit? RemoveAttribute(UiNodeId id, string name)
    {
        var attribute = RequireTag(id).Attribute(name);
        if (attribute is null) { return null; }
        var start = attribute.Span.Start;
        while (start > 0 && UiXmlText.IsSpace(Source[start - 1])) { start--; }
        return CreateEdit($"Remove {name}", [new UiTextPatch(start, attribute.Span.End - start, string.Empty)]);
    }

    /// <summary>Replaces the character data of an element without child elements; null when unchanged.</summary>
    /// <exception cref="InvalidOperationException">The element has children or is not closed.</exception>
    public UiEdit? SetText(UiNodeId id, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var element = RequireTag(id);
        if (element.Elements.Any()) { throw new InvalidOperationException("The element has child elements."); }
        if (!element.IsClosed) { throw new InvalidOperationException("The element is not closed."); }
        if (GetText(element) == text) { return null; }
        var escaped = UiXmlText.EscapeText(text);
        UiTextPatch patch;
        if (element.IsSelfClosing)
        {
            var start = element.StartTag.End - 2;
            while (start > element.NameSpan.End && Source[start - 1] is ' ' or '\t') { start--; }
            patch = new UiTextPatch(start, element.Span.End - start, ">" + escaped + "</" + element.Name + ">");
        }
        else { patch = new UiTextPatch(element.Content.Start, element.Content.Length, escaped); }
        return CreateEdit("Set text", [patch], coalesceKey: $"text:{id.Value}");
    }

    /// <summary>Renames an element in its start and end tag; null when the name is unchanged.</summary>
    public UiEdit? Rename(UiNodeId id, string name)
    {
        var element = RequireTag(id);
        if (!UiXmlText.IsName(name)) { throw new ArgumentException($"'{name}' is not a valid element name.", nameof(name)); }
        if (element.Name == name) { return null; }
        var patches = new List<UiTextPatch> { new(element.NameSpan.Start, element.NameSpan.Length, name) };
        if (element.EndTag is { } end && Source.AsSpan(end.Start + 2).StartsWith(element.Name, StringComparison.Ordinal))
        {
            patches.Add(new UiTextPatch(end.Start + 2, element.Name.Length, name));
        }
        return CreateEdit($"Rename to {name}", patches);
    }

    UiSourceElement Require(UiNodeId id) => Find(id) ?? throw new ArgumentException($"Unknown element {id}.", nameof(id));

    UiSourceElement RequireTag(UiNodeId id)
    {
        var element = Require(id);
        return element.HasCompleteStartTag ? element : throw new InvalidOperationException("The start tag is incomplete.");
    }

    UiSourceElement RequireClosed(UiNodeId id)
    {
        var element = RequireTag(id);
        return element.IsClosed ? element : throw new InvalidOperationException("The element is not closed.");
    }

    List<UiNodeId?> CurrentIds() => [.. Elements.Select(static e => (UiNodeId?)e.Id)];

    UiEdit CreateEdit(string description, IReadOnlyList<UiTextPatch> patches, List<UiNodeId?>? ids = null,
        int? focusIndex = null, string? coalesceKey = null)
        => new(this, description, patches, ids ?? CurrentIds(), focusIndex, coalesceKey);

    UiTextPatch AddAttributePatch(UiSourceElement element, string name, string value)
    {
        var last = element.Attributes.Count > 0 ? element.Attributes[^1] : null;
        var quote = last is { Quote: not '\0' } ? last.Quote : '"';
        var separator = last is null ? " " : AttributeSeparator(last);
        return new UiTextPatch(last?.Span.End ?? element.NameSpan.End, 0,
            separator + name + "=" + quote + UiXmlText.EscapeAttribute(value, quote) + quote);
    }

    // Reuses the line break and indentation before the last attribute so one-attribute-per-line tags stay that way.
    string AttributeSeparator(UiSourceAttribute last)
    {
        var start = last.Span.Start;
        while (start > 0 && UiXmlText.IsSpace(Source[start - 1])) { start--; }
        var gap = Source[start..last.Span.Start];
        return gap.Contains('\n', StringComparison.Ordinal) ? gap : " ";
    }
}
