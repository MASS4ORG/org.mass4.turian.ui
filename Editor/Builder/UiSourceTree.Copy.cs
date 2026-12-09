using System.Linq;
using System.Text;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    /// <summary>
    /// Inserts copied text of one or more sibling elements as children of a parent, with fresh ids and with the names that
    /// clash with this document renamed.
    /// </summary>
    /// <exception cref="ArgumentException">The text is not one or more well-formed sibling elements.</exception>
    public UiEdit InsertFragments(UiNodeId parent, int index, string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var target = RequireClosed(parent);
        const string open = "<fragments>";
        const string close = "</fragments>";
        var wrapped = Parse(open + xml.Trim() + close);
        var wrapper = wrapped.Root;
        if (!wrapped.IsWellFormed || wrapper is null || wrapped.Document.Children.Count != 1
            || !wrapper.Elements.Any()
            || wrapper.Children.Any(child => child is not UiSourceElement && child.Kind != UiNodeKind.Comment
                && !UiXmlText.IsBlank(wrapped.Slice(child.Span))))
        {
            throw new ArgumentException("The fragments must be one or more well-formed sibling elements.", nameof(xml));
        }

        var pasted = wrapped.Elements.Where(e => e != wrapper).ToArray();
        var rebound = Rebind(pasted, 0, wrapped.Source, freshNames: true);
        var block = rebound[open.Length..^close.Length];
        return InsertEdit("Paste", target, [.. target.Elements], index, block, string.Empty, pasted.Length);
    }

    /// <summary>
    /// The text of copied elements with a fresh <c>id</c> for each and, when <paramref name="freshNames"/> is set, a new
    /// <c>name</c> for each clashing one. References among the copies follow their targets.
    /// </summary>
    /// <param name="copies">The elements being copied, each with its subtree, in document order.</param>
    /// <param name="origin">Offset in the source of <paramref name="text"/>.</param>
    /// <param name="text">The copied source text.</param>
    /// <param name="freshNames">Whether clashing names are renamed.</param>
    string Rebind(IReadOnlyList<UiSourceElement> copies, int origin, string text, bool freshNames)
    {
        var names = freshNames
            ? Elements.Select(static e => e.Attribute("name")?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : null;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        var replacements = new List<(UiSpan Span, string Value)>();
        foreach (var copy in copies)
        {
            if (copy.Attribute("id") is { } id)
            {
                var fresh = Guid.NewGuid().ToString("D");
                ids.TryAdd(id.Value, fresh);
                replacements.Add((id.ValueSpan, fresh));
            }

            if (names is not null && copy.Attribute("name") is { } name && !names.Add(name.Value))
            {
                var fresh = UniqueName(name.Value, names);
                renamed.TryAdd(name.Value, fresh);
                replacements.Add((name.ValueSpan, fresh));
            }
        }

        foreach (var copy in copies)
        {
            foreach (var (span, reference, isId) in References(copy))
            {
                var map = isId ? ids : renamed;
                if (map.TryGetValue(reference, out var fresh)) { replacements.Add((span, fresh)); }
            }
        }

        var result = new StringBuilder(text);
        foreach (var (span, value) in replacements.OrderByDescending(static r => r.Span.Start))
        {
            var start = span.Start - origin;
            result.Remove(start, span.Length).Insert(start, value);
        }
        return result.ToString();
    }

    static string UniqueName(string name, HashSet<string> taken)
    {
        var suffix = 2;
        while (taken.Contains(name + suffix)) { suffix++; }
        var fresh = name + suffix;
        taken.Add(fresh);
        return fresh;
    }
}
