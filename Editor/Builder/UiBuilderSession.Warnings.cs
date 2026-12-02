using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    (UiSourceTree Tree, int Revision, IReadOnlyList<UiDiagnostic> Warnings)? warned;

    /// <summary>
    /// Elements whose tag is neither a discovered widget nor a document tag, which render as plain containers. They
    /// follow the loaded widgets, so a reload that adds or removes a widget changes them; the source is never touched.
    /// </summary>
    public IReadOnlyList<UiDiagnostic> Warnings
    {
        get
        {
            var revision = UiWidgetCatalog.Revision;
            if (warned is not { } known || !ReferenceEquals(known.Tree, tree) || known.Revision != revision)
            {
                warned = (tree, revision, UnknownTags(tree));
            }

            return warned.Value.Warnings;
        }
    }

    static UiDiagnostic[] UnknownTags(UiSourceTree tree) =>
    [
        .. tree.Elements
            .Where(element => element.Parent is UiSourceElement && !InGrammarOnlySection(element)
                              && UiWidgetCatalog.Find(element.LocalName) is null
                              && !UiWidgetCatalog.IsStructural(element.LocalName))
            .Select(element =>
            {
                var (line, column) = tree.GetLineColumn(element.NameSpan.Start);
                return new UiDiagnostic($"Unknown element <{element.LocalName}>: no widget claims the tag, so it "
                                        + "renders as a container", element.NameSpan.Start, line, column);
            }),
    ];

    // Style and Bindings hold rules and binding declarations, not widgets.
    static bool InGrammarOnlySection(UiSourceElement element)
    {
        for (var node = element.Parent as UiSourceElement; node is not null; node = node.Parent as UiSourceElement)
        {
            if (node.LocalName is "Style" or "Bindings")
            {
                return true;
            }
        }

        return false;
    }
}
