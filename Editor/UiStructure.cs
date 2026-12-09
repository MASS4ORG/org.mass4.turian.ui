using System.Linq;

namespace Turian.Editor.UI;

/// <summary>The rules the structure panels share: where new elements go, what may leave the layout and the clipboard.</summary>
static class UiStructure
{
    /// <summary>Whether an element is part of the layout, as opposed to a style, template or bindings block.</summary>
    public static bool IsVisual(UiSourceElement element) => element.LocalName is not ("Style" or "Template" or "Bindings");

    /// <summary>The element new children go into: the primary selection, else the first visual top-level element, else the root.</summary>
    public static UiNodeId? InsertTarget(UiBuilderSession session)
    {
        if (session.PrimarySelection is { } primary)
        {
            return primary;
        }

        var root = session.Tree.Root;
        return root is null ? null : root.Elements.FirstOrDefault(IsVisual)?.Id ?? root.Id;
    }

    /// <summary>Whether removing the elements keeps a visual top-level element, unless the root had none to keep.</summary>
    public static bool KeepsVisual(UiSourceTree tree, IEnumerable<UiNodeId> removed)
    {
        var gone = removed.ToList();
        var visuals = (tree.Root?.Elements ?? []).Where(IsVisual).ToList();
        return visuals.Count == 0 || visuals.Any(visual => !gone.Contains(visual.Id));
    }

    /// <summary>Whether clipboard text is element XML, which pasting accepts.</summary>
    public static bool HoldsElements(string? text) => text is not null && text.TrimStart().StartsWith('<');

    /// <summary>Whether the selection holds an element that copy, cut, duplicate or delete can act on; the root cannot.</summary>
    public static bool HasElements(UiBuilderSession session) =>
        session.Selection.Any(id => session.Tree.Find(id)?.Parent is UiSourceElement);

    /// <summary>Inserts an entry as the last child of an element as one undo step; null when the element is unknown or refused.</summary>
    public static UiNodeId? AppendChild(UiBuilderSession session, UiPaletteEntry entry, UiNodeId parent) =>
        session.Tree.Find(parent) is { } element ? UiPaletteModel.Insert(session, entry, parent, element.Elements.Count()) : null;
}
