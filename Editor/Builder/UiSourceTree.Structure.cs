using System.Linq;
using System.Text;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    /// <summary>Returns the element's source with its indentation removed, ready for <see cref="InsertFragment"/>.</summary>
    public string GetFragment(UiNodeId id)
    {
        var element = Require(id);
        return Reindent(Slice(element.Span), LineIndent(element.Span.Start), string.Empty);
    }

    /// <summary>Inserts a new element as the child of <paramref name="parent"/> at an element index.</summary>
    public UiEdit InsertElement(UiNodeId parent, int index, string name,
        IEnumerable<(string Name, string Value)>? attributes = null, string? text = null)
    {
        if (!UiXmlText.IsName(name)) { throw new ArgumentException($"'{name}' is not a valid element name.", nameof(name)); }
        var head = "<" + name + AttributeText(attributes);
        var block = text is null ? head + SelfCloseSuffix() : head + ">" + UiXmlText.EscapeText(text) + "</" + name + ">";
        return InsertFragment(parent, index, block);
    }

    /// <summary>Inserts the XML of one element (for example from <see cref="GetFragment"/>) as a child.</summary>
    /// <exception cref="ArgumentException">The fragment is not exactly one well-formed element.</exception>
    public UiEdit InsertFragment(UiNodeId parent, int index, string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var target = RequireClosed(parent);
        var block = xml.Trim();
        var fragment = Parse(block);
        if (!fragment.IsWellFormed || fragment.Document.Children.Count != 1 || fragment.Root is null)
        {
            throw new ArgumentException("The fragment must be exactly one well-formed element.", nameof(xml));
        }
        return InsertEdit("Insert " + fragment.Root.Name, target, [.. target.Elements], index, block, string.Empty,
            fragment.Elements.Count);
    }

    /// <summary>Deletes an element together with the line it occupies.</summary>
    /// <exception cref="InvalidOperationException">The element is the document root.</exception>
    public UiEdit DeleteElement(UiNodeId id)
    {
        var element = Require(id);
        if (element.Parent is not UiSourceElement) { throw new InvalidOperationException("The root element cannot be deleted."); }
        var ids = CurrentIds();
        ids.RemoveRange(element.Index, element.SubtreeSize);
        return CreateEdit("Delete " + element.Name, [RemovalPatch(element)], ids);
    }

    /// <summary>
    /// Moves an element under <paramref name="newParent"/> at <paramref name="index"/>, counted among that parent's
    /// children without the moved element; reorders when the parent is unchanged. Null when nothing changes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The target is the element itself or inside it.</exception>
    public UiEdit? MoveElement(UiNodeId id, UiNodeId newParent, int index)
    {
        var element = RequireClosed(id);
        var target = RequireClosed(newParent);
        RequireMovable(element, target);
        var siblings = target.Elements.Where(e => e != element).ToList();
        if (index < 0 || index > siblings.Count) { throw new ArgumentOutOfRangeException(nameof(index)); }
        if (element.Parent == target && target.Elements.ToList().IndexOf(element) == index) { return null; }
        var insert = InsertPatch(target, siblings, index, Slice(element.Span), LineIndent(element.Span.Start));
        var ids = CurrentIds();
        var moved = ids.GetRange(element.Index, element.SubtreeSize);
        var at = InsertionIndex(target, siblings, index);
        if (at > element.Index) { at -= element.SubtreeSize; }
        ids.RemoveRange(element.Index, element.SubtreeSize);
        ids.InsertRange(at, moved);
        return CreateEdit("Move " + element.Name, [RemovalPatch(element), insert], ids, at);
    }

    static void RequireMovable(UiSourceElement element, UiSourceElement target)
    {
        if (element.Parent is not UiSourceElement) { throw new InvalidOperationException("The root element cannot be moved."); }
        for (UiSourceNode? node = target; node is not null; node = node.Parent)
        {
            if (node == element) { throw new InvalidOperationException("An element cannot move into itself."); }
        }
    }

    /// <summary>Inserts a copy of an element right after it.</summary>
    public UiEdit DuplicateElement(UiNodeId id)
    {
        var element = RequireClosed(id);
        if (element.Parent is not UiSourceElement parent) { throw new InvalidOperationException("The root element cannot be duplicated."); }
        var siblings = parent.Elements.ToList();
        return InsertEdit("Duplicate " + element.Name, parent, siblings, siblings.IndexOf(element) + 1,
            DuplicateSource(element), LineIndent(element.Span.Start), element.SubtreeSize);
    }

    string DuplicateSource(UiSourceElement element)
    {
        var descendants = Elements.Skip(element.Index).Take(element.SubtreeSize).ToArray();
        var identities = new Dictionary<Guid, Guid>();
        var replacements = new List<(UiSpan Span, string Value)>();
        foreach (var child in descendants)
        {
            if (child.Attribute("id") is { } attribute && Guid.TryParse(attribute.Value, out var old) && old != Guid.Empty)
            {
                var fresh = Guid.NewGuid();
                identities.TryAdd(old, fresh);
                replacements.Add((attribute.ValueSpan, fresh.ToString("D")));
            }
        }

        if (identities.Count == 0)
        {
            return Slice(element.Span);
        }

        foreach (var attribute in descendants.SelectMany(static child => child.Attributes))
        {
            if (attribute.Name is ("focus-left" or "focus-right" or "focus-up" or "focus-down" or "focus-next" or "focus-previous")
                && attribute.Value.StartsWith("id:", StringComparison.Ordinal)
                && Guid.TryParse(attribute.Value.AsSpan(3), out var id) && identities.TryGetValue(id, out var fresh))
            {
                replacements.Add((attribute.ValueSpan, $"id:{fresh:D}"));
            }
        }

        var copy = new StringBuilder(Slice(element.Span));
        foreach (var (span, value) in replacements.OrderByDescending(static edit => edit.Span.Start))
        {
            var start = span.Start - element.Span.Start;
            copy.Remove(start, span.Length).Insert(start, value);
        }
        return copy.ToString();
    }

    /// <summary>Wraps an element in a new parent element that takes its place.</summary>
    public UiEdit WrapElement(UiNodeId id, string wrapper, IEnumerable<(string Name, string Value)>? attributes = null)
    {
        var element = RequireClosed(id);
        if (!UiXmlText.IsName(wrapper)) { throw new ArgumentException($"'{wrapper}' is not a valid element name.", nameof(wrapper)); }
        var head = "<" + wrapper + AttributeText(attributes) + ">";
        var block = Slice(element.Span);
        var text = head + block + "</" + wrapper + ">";
        if (BeginsLine(element.Span.Start, out _))
        {
            var indent = LineIndent(element.Span.Start);
            var inner = indent + IndentUnit;
            text = head + NewLine + inner + Reindent(block, indent, inner) + NewLine + indent + "</" + wrapper + ">";
        }
        var ids = CurrentIds();
        ids.Insert(element.Index, null);
        return CreateEdit("Wrap in " + wrapper, [new UiTextPatch(element.Span.Start, element.Span.Length, text)], ids,
            element.Index);
    }

    static string AttributeText(IEnumerable<(string Name, string Value)>? attributes)
    {
        var builder = new StringBuilder();
        foreach (var (name, value) in attributes ?? [])
        {
            if (!UiXmlText.IsName(name)) { throw new ArgumentException($"'{name}' is not a valid attribute name."); }
            builder.Append(' ').Append(name).Append("=\"").Append(UiXmlText.EscapeAttribute(value, '"')).Append('"');
        }
        return builder.ToString();
    }

    UiEdit InsertEdit(string description, UiSourceElement parent, List<UiSourceElement> siblings, int index,
        string block, string fromIndent, int count)
    {
        if (index < 0 || index > siblings.Count) { throw new ArgumentOutOfRangeException(nameof(index)); }
        var patch = InsertPatch(parent, siblings, index, block, fromIndent);
        var ids = CurrentIds();
        var at = InsertionIndex(parent, siblings, index);
        ids.InsertRange(at, Enumerable.Repeat<UiNodeId?>(null, count));
        return CreateEdit(description, [patch], ids, at);
    }

    static int InsertionIndex(UiSourceElement parent, List<UiSourceElement> siblings, int index)
        => index < siblings.Count ? siblings[index].Index : parent.Index + parent.SubtreeSize;

    UiTextPatch InsertPatch(UiSourceElement parent, List<UiSourceElement> siblings, int index, string block,
        string fromIndent)
    {
        if (siblings.Count == 0) { return InsertIntoEmpty(parent, block, fromIndent); }
        var append = index >= siblings.Count;
        var reference = siblings[append ? ^1 : index];
        var indent = LineIndent(reference.Span.Start);
        var text = Reindent(block, fromIndent, indent);
        var offset = append ? reference.Span.End : reference.Span.Start;
        if (!BeginsLine(reference.Span.Start, out _)) { return new UiTextPatch(offset, 0, text); }
        return new UiTextPatch(offset, 0, append ? NewLine + indent + text : text + NewLine + indent);
    }

    UiTextPatch InsertIntoEmpty(UiSourceElement parent, string block, string fromIndent)
    {
        var parentIndent = LineIndent(parent.Span.Start);
        var childIndent = parentIndent + IndentUnit;
        var line = childIndent + Reindent(block, fromIndent, childIndent);
        var body = NewLine + line + NewLine + parentIndent;
        if (parent.IsSelfClosing)
        {
            var start = parent.StartTag.End - 2;
            while (start > parent.NameSpan.End && Source[start - 1] is ' ' or '\t') { start--; }
            return new UiTextPatch(start, parent.Span.End - start, ">" + body + "</" + parent.Name + ">");
        }
        var content = parent.Content;
        if (UiXmlText.IsBlank(Source.AsSpan(content.Start, content.Length)))
        {
            return new UiTextPatch(content.Start, content.Length, body);
        }
        var tail = content.End;
        while (UiXmlText.IsSpace(Source[tail - 1])) { tail--; }
        var lineBreak = Source[tail..content.End].LastIndexOf('\n');
        return lineBreak >= 0 ? new UiTextPatch(tail + lineBreak + 1, 0, line + NewLine)
            : new UiTextPatch(content.End, 0, body);
    }

    UiTextPatch RemovalPatch(UiSourceElement element)
    {
        var begins = BeginsLine(element.Span.Start, out var lineStart);
        var ends = EndsLine(element.Span.End, out var lineEnd);
        if (begins && ends) { return new UiTextPatch(lineStart, lineEnd - lineStart, string.Empty); }
        var end = element.Span.End;
        while (begins && end < Source.Length && Source[end] is ' ' or '\t') { end++; }
        return new UiTextPatch(element.Span.Start, end - element.Span.Start, string.Empty);
    }
}
