using System.Linq;

namespace Turian.Editor.UI;

/// <summary>A node of the concrete syntax tree; its <see cref="Span"/> covers its exact source text.</summary>
public class UiSourceNode
{
    readonly List<UiSourceNode> children = [];

    internal UiSourceNode(UiNodeKind kind, UiSpan span)
    {
        Kind = kind;
        Span = span;
    }

    /// <summary>Node kind.</summary>
    public UiNodeKind Kind { get; }
    /// <summary>Source range of the whole node.</summary>
    public UiSpan Span { get; internal set; }
    /// <summary>Containing node, or null for the document.</summary>
    public UiSourceNode? Parent { get; private set; }
    /// <summary>Child nodes in source order, including text, comments and whitespace.</summary>
    public IReadOnlyList<UiSourceNode> Children => children;

    internal void Add(UiSourceNode child)
    {
        child.Parent = this;
        children.Add(child);
    }
}

/// <summary>An attribute of an element start tag.</summary>
public sealed class UiSourceAttribute
{
    internal UiSourceAttribute(string name, UiSpan nameSpan, UiSpan span, UiSpan valueSpan, char quote, string raw)
    {
        Name = name;
        NameSpan = nameSpan;
        Span = span;
        ValueSpan = valueSpan;
        Quote = quote;
        RawValue = raw;
        Value = UiXmlText.Decode(raw);
    }

    /// <summary>Qualified attribute name as written.</summary>
    public string Name { get; }
    /// <summary>Range of the name.</summary>
    public UiSpan NameSpan { get; }
    /// <summary>Range from the name to the closing quote.</summary>
    public UiSpan Span { get; }
    /// <summary>Range of the value without quotes.</summary>
    public UiSpan ValueSpan { get; }
    /// <summary>Quote character, or '\0' when the value was not quoted.</summary>
    public char Quote { get; }
    /// <summary>Value exactly as written.</summary>
    public string RawValue { get; }
    /// <summary>Value with entities decoded.</summary>
    public string Value { get; }
}

/// <summary>An element with attributes, children and the exact spans of its tags.</summary>
public sealed class UiSourceElement : UiSourceNode
{
    readonly List<UiSourceAttribute> attributes = [];

    internal UiSourceElement(string name, UiSpan nameSpan, int start) : base(UiNodeKind.Element, new UiSpan(start, start))
    {
        Name = name;
        NameSpan = nameSpan;
        var colon = name.IndexOf(':', StringComparison.Ordinal);
        Prefix = colon > 0 ? name[..colon] : string.Empty;
        LocalName = colon > 0 ? name[(colon + 1)..] : name;
    }

    /// <summary>Stable identity within the session.</summary>
    public UiNodeId Id { get; internal set; }
    /// <summary>Qualified name as written.</summary>
    public string Name { get; }
    /// <summary>Namespace prefix, or empty.</summary>
    public string Prefix { get; }
    /// <summary>Name without prefix.</summary>
    public string LocalName { get; }
    /// <summary>Range of the name in the start tag.</summary>
    public UiSpan NameSpan { get; }
    /// <summary>Range of the start tag including the closing bracket when present.</summary>
    public UiSpan StartTag { get; internal set; }
    /// <summary>Range of the end tag, or null for self-closing and unclosed elements.</summary>
    public UiSpan? EndTag { get; internal set; }
    /// <summary>Whether the start tag ends with <c>/&gt;</c>.</summary>
    public bool IsSelfClosing { get; internal set; }
    /// <summary>Whether the start tag was terminated by <c>&gt;</c> or <c>/&gt;</c>.</summary>
    public bool HasCompleteStartTag { get; internal set; }
    /// <summary>Whether the element is self-closing or has a matching end tag.</summary>
    public bool IsClosed => IsSelfClosing || EndTag is not null;
    /// <summary>Range between the start and end tags (empty for self-closing elements).</summary>
    public UiSpan Content => IsSelfClosing ? new UiSpan(StartTag.End, StartTag.End)
        : new UiSpan(StartTag.End, EndTag?.Start ?? Span.End);
    /// <summary>Position in the preorder list of all elements.</summary>
    public int Index { get; internal set; }
    /// <summary>Number of elements in this subtree, including this one.</summary>
    public int SubtreeSize { get; internal set; }
    /// <summary>Attributes in source order.</summary>
    public IReadOnlyList<UiSourceAttribute> Attributes => attributes;
    /// <summary>Child elements in source order.</summary>
    public IEnumerable<UiSourceElement> Elements => Children.OfType<UiSourceElement>();

    /// <summary>Returns the attribute with the exact qualified name, or null.</summary>
    public UiSourceAttribute? Attribute(string name) => attributes.FirstOrDefault(a => a.Name == name);

    internal void AddAttribute(UiSourceAttribute attribute) => attributes.Add(attribute);
}
