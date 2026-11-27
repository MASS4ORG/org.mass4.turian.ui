using System.Linq;
using System.Text;

namespace Turian.Editor.UI;

/// <summary>
/// Lossless XML concrete syntax tree of a <c>.ui</c> source: tokens and nodes carry exact spans and
/// <see cref="ToString"/> returns the input byte for byte, whether or not it is well formed.
/// </summary>
public sealed partial class UiSourceTree
{
    readonly int[] lineStarts;
    readonly Dictionary<UiNodeId, UiSourceElement> byId = [];
    readonly UiIdSource idSource;
    string? newLine;
    string? indentUnit;

    UiSourceTree(string source, IReadOnlyList<UiNodeId?>? ids, UiIdSource idSource, UiSourceTree? previous)
    {
        Source = source;
        this.idSource = idSource;
        var parsed = UiSourceParser.Parse(source);
        Document = parsed.Document;
        Tokens = parsed.Tokens;
        lineStarts = ComputeLineStarts(source);
        Diagnostics = parsed.Problems.Select(p => ToDiagnostic(p.Message, p.Offset)).ToList();
        Elements = CollectElements(Document);
        AssignIds(ids, previous);
    }

    /// <summary>The exact text this tree was built from.</summary>
    public string Source { get; }
    /// <summary>Synthetic document node whose children are the top-level nodes.</summary>
    public UiSourceNode Document { get; }
    /// <summary>Gap-free token stream; concatenating its spans yields <see cref="Source"/>.</summary>
    public IReadOnlyList<UiToken> Tokens { get; }
    /// <summary>Problems found while reading the source; the tree is still usable when this is not empty.</summary>
    public IReadOnlyList<UiDiagnostic> Diagnostics { get; }
    /// <summary>Every element in document (preorder) order.</summary>
    public IReadOnlyList<UiSourceElement> Elements { get; }
    /// <summary>First top-level element, or null when there is none.</summary>
    public UiSourceElement? Root => Document.Children.OfType<UiSourceElement>().FirstOrDefault();
    /// <summary>Whether the source produced no diagnostics.</summary>
    public bool IsWellFormed => Diagnostics.Count == 0;

    /// <summary>Builds a tree from any text; never throws for user input.</summary>
    public static UiSourceTree Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new UiSourceTree(source, null, new UiIdSource(), null);
    }

    /// <summary>Returns the element with the id, or null when it is not part of this tree.</summary>
    public UiSourceElement? Find(UiNodeId id) => byId.GetValueOrDefault(id);

    /// <summary>Returns the exact source text of a span.</summary>
    public string Slice(UiSpan span) => Source.Substring(span.Start, span.Length);

    /// <summary>Decoded character data of an element's direct text and CDATA children.</summary>
    public string GetText(UiSourceElement element)
    {
        var builder = new StringBuilder();
        foreach (var child in element.Children)
        {
            if (child.Kind == UiNodeKind.Text) { builder.Append(UiXmlText.Decode(Slice(child.Span))); }
            else if (child.Kind == UiNodeKind.CData) { builder.Append(CDataContent(Slice(child.Span))); }
        }
        return builder.ToString();
    }

    /// <summary>Resolves a prefix (empty for the default namespace) by walking <c>xmlns</c> declarations.</summary>
    public string? ResolveNamespace(UiSourceElement element, string prefix)
    {
        var name = prefix.Length == 0 ? "xmlns" : "xmlns:" + prefix;
        for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
        {
            if (current.Attribute(name) is { } declaration) { return declaration.Value; }
        }
        return null;
    }

    /// <summary>Converts an offset to a 1-based line and column.</summary>
    public (int Line, int Column) GetLineColumn(int offset)
    {
        var index = Array.BinarySearch(lineStarts, offset);
        if (index < 0) { index = ~index - 1; }
        return (index + 1, offset - lineStarts[index] + 1);
    }

    /// <inheritdoc />
    public override string ToString() => Source;

    static string CDataContent(string raw)
    {
        var content = raw.AsSpan(9);
        return (content.EndsWith("]]>") ? content[..^3] : content).ToString();
    }

    static int[] ComputeLineStarts(string source)
    {
        var starts = new List<int> { 0 };
        for (var i = source.IndexOf('\n', StringComparison.Ordinal); i >= 0; i = source.IndexOf('\n', i + 1))
        {
            starts.Add(i + 1);
        }
        return [.. starts];
    }

    static List<UiSourceElement> CollectElements(UiSourceNode document)
    {
        var list = new List<UiSourceElement>();
        var stack = new Stack<UiSourceNode>();
        stack.Push(document);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is UiSourceElement element)
            {
                element.Index = list.Count;
                element.SubtreeSize = 1;
                list.Add(element);
            }
            for (var i = node.Children.Count - 1; i >= 0; i--) { stack.Push(node.Children[i]); }
        }
        for (var i = list.Count - 1; i > 0; i--)
        {
            if (list[i].Parent is UiSourceElement parent) { parent.SubtreeSize += list[i].SubtreeSize; }
        }
        return list;
    }

    UiDiagnostic ToDiagnostic(string message, int offset)
    {
        var (line, column) = GetLineColumn(offset);
        return new UiDiagnostic(message, offset, line, column);
    }

    void AssignIds(IReadOnlyList<UiNodeId?>? ids, UiSourceTree? previous)
    {
        if (ids is null || ids.Count != Elements.Count) { ids = previous is null ? [] : MatchIds(previous); }
        for (var i = 0; i < Elements.Count; i++)
        {
            var id = i < ids.Count ? ids[i] : null;
            Elements[i].Id = id ?? idSource.Next();
            byId[Elements[i].Id] = Elements[i];
        }
    }

    // Keeps ids of the unchanged leading and trailing elements when only the text is known.
    List<UiNodeId?> MatchIds(UiSourceTree previous)
    {
        var old = previous.Elements;
        var common = Math.Min(old.Count, Elements.Count);
        var prefix = 0;
        while (prefix < common && Signature(old[prefix]) == Signature(Elements[prefix])) { prefix++; }
        var suffix = 0;
        while (suffix < common - prefix
               && Signature(old[^(suffix + 1)]) == Signature(Elements[^(suffix + 1)])) { suffix++; }
        var ids = new UiNodeId?[Elements.Count];
        for (var i = 0; i < prefix; i++) { ids[i] = old[i].Id; }
        for (var i = 1; i <= suffix; i++) { ids[^i] = old[^i].Id; }
        return [.. ids];
    }

    static string Signature(UiSourceElement element) => element.Name + "|" + element.Attribute("name")?.Value;

    sealed class UiIdSource
    {
        int next;

        public UiNodeId Next() => new(++next);
    }
}
