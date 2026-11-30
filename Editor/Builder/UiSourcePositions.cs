using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// Maps the line and column the runtime parser records on each <see cref="UiElement"/> back to source elements. The
/// runtime reads positions from <c>System.Xml</c>, which counts <c>\r\n</c>, <c>\r</c> and <c>\n</c> as one line break
/// each and points at the first character of the element name.
/// </summary>
public static class UiSourcePositions
{
    /// <summary>Indexes every element of a tree by the position the runtime would report for it.</summary>
    /// <param name="tree">The source tree.</param>
    public static Dictionary<(int Line, int Column), UiSourceElement> Index(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var index = new Dictionary<(int, int), UiSourceElement>(tree.Elements.Count);
        var source = tree.Source;
        int line = 1, column = 1, offset = 0;
        foreach (var element in tree.Elements)
        {
            var target = Math.Min(element.NameSpan.Start, source.Length);
            for (; offset < target; offset++)
            {
                var c = source[offset];
                if (c == '\n' || (c == '\r' && !(offset + 1 < source.Length && source[offset + 1] == '\n')))
                {
                    line++;
                    column = 1;
                }
                else if (c != '\r')
                {
                    column++;
                }
            }

            index.TryAdd((line, column), element);
        }

        return index;
    }

    /// <summary>The positions the runtime would report for the given elements; unknown ids are skipped.</summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="ids">The elements.</param>
    public static HashSet<(int Line, int Column)> PositionsOf(UiSourceTree tree, IReadOnlyCollection<UiNodeId> ids)
    {
        var positions = new HashSet<(int Line, int Column)>();
        if (ids.Count == 0)
        {
            return positions;
        }

        foreach (var (position, element) in Index(tree))
        {
            if (ids.Contains(element.Id))
            {
                positions.Add(position);
            }
        }

        return positions;
    }

    /// <summary>The 1-based nesting depth of an element: the root is 1.</summary>
    /// <param name="element">The element.</param>
    public static int Depth(UiSourceElement element)
    {
        var depth = 0;
        for (UiSourceNode? node = element; node is UiSourceElement; node = node.Parent)
        {
            depth++;
        }

        return depth;
    }
}
