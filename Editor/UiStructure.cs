using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// The rules the structure panels share: where new elements go, what may leave the layout and the clipboard.
/// </summary>
static class UiStructure
{
    /// <summary>Whether an element is part of the layout, as opposed to a style, template or bindings block.</summary>
    public static bool IsVisual(UiSourceElement element) => element.LocalName is not ("Style" or "Template" or "Bindings");

    /// <summary>The first visual top-level element, else the root.</summary>
    public static UiNodeId? DefaultParent(UiSourceTree tree) =>
        tree.Root?.Elements.FirstOrDefault(IsVisual)?.Id ?? tree.Root?.Id;

    /// <summary>
    /// Whether removing the elements keeps a visual top-level element, unless the root had none to keep.
    /// </summary>
    public static bool KeepsVisual(UiSourceTree tree, IEnumerable<UiNodeId> removed)
    {
        var gone = removed.ToList();
        var visuals = (tree.Root?.Elements ?? []).Where(IsVisual).ToList();
        return visuals.Count == 0 || visuals.Any(visual => !gone.Contains(visual.Id));
    }

    /// <summary>Whether an element has room for others: anything but an instance whose template has no slot.</summary>
    public static bool TakesChildren(UiOutline outline, UiOutlineNode node) =>
        node.Tag != "Instance" || outline.TemplateOf(node) is { Template.Slots.Count: > 0 };

    /// <summary>Inserts an entry as the last child of an element, selects it, and says why when it cannot.</summary>
    public static void Append(UiWorkspaceDocument open, UiPaletteEntry entry, UiNodeId parent)
    {
        if (open.Outline.Find(parent) is not { } node)
        {
            return;
        }

        if (!TakesChildren(open.Outline, node))
        {
            open.Notify("The template has no <Slot>, so its instances take no content.");
            return;
        }

        UiPaletteModel.Insert(open.Session, entry, UiOutlineSlot.End(node));
    }

    /// <summary>
    /// Inserts an entry where a click on it means to: into the element when it is a container, else right after it.
    /// </summary>
    public static void InsertAtSelection(UiWorkspaceDocument open, UiPaletteEntry entry, UiNodeId target)
    {
        var node = open.Outline.Find(target);
        if (node is { Tag: "Template", Children: [var content, ..] })
        {
            node = content;
        }

        if (node is { Parent: { } parent, IsTemplateRoot: false } && !UiCanvasDrop.IsContainer(open.Outline, node))
        {
            UiPaletteModel.Insert(open.Session, entry,
                new UiOutlineSlot(parent, parent.Children.TakeWhile(child => child != node).Count() + 1));
        }
        else if (node is not null)
        {
            Append(open, entry, node.Id);
        }
    }

    /// <summary>Whether an element can be dragged elsewhere.</summary>
    public static bool CanMove(UiOutlineNode node) =>
        node is { Parent: not null, IsTemplateRoot: false } && (node.Source is not null || node.Target is not null);

    /// <summary>
    /// Moves elements to a place as one undo step; refused when the layout would lose its last visual element.
    /// </summary>
    public static bool Move(UiWorkspaceDocument open, IReadOnlyList<UiNodeId> ids, UiOutlineSlot slot)
    {
        List<UiOutlineNode> moving = [.. open.Outline.Nodes.Where(node => ids.Contains(node.Id) && CanMove(node))];
        return moving.Count > 0
            && (slot.Parent.Parent is null || open.IsVariant || KeepsVisual(open.Session.Tree, moving.Select(static n => n.Id)))
            && open.Session.MoveTo(moving, slot);
    }

    /// <summary>Whether the selection can be deleted, which must leave a visual top-level element.</summary>
    public static bool CanDelete(UiWorkspaceDocument open) => !open.IsReadOnly
        && open.SelectedNodes is { Count: > 0 } nodes && nodes.All(CanMove)
        && (open.IsVariant || KeepsVisual(open.Session.Tree, open.Session.Selection));

    /// <summary>Whether clipboard text is element XML, which pasting accepts.</summary>
    public static bool HoldsElements(string? text) => text is not null && text.TrimStart().StartsWith('<');

    /// <summary>
    /// Whether the selection holds an element that copy, cut or duplicate can act on; the root cannot.
    /// </summary>
    public static bool HasElements(UiBuilderSession session) =>
        session.Selection.Any(id => session.Tree.Find(id)?.Parent is UiSourceElement);
}
