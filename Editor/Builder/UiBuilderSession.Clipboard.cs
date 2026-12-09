using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>The XML of the elements in document order, for pasting; null when nothing can be copied.</summary>
    public string? CopyElements(IEnumerable<UiNodeId> ids)
    {
        var targets = Targets(ids);
        return targets.Count == 0 ? null : string.Join(tree.NewLine, targets.Select(e => tree.GetFragment(e.Id)));
    }

    /// <summary>Copies the elements to XML and deletes them as one undo step; nothing changes when the copy is null.</summary>
    public bool CutElements(IEnumerable<UiNodeId> ids, out string? xml)
    {
        xml = null;
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        var targets = Targets(ids).Select(static e => e.Id).ToList();
        xml = CopyElements(targets);
        if (xml is null || !RemoveElements(targets, "Cut"))
        {
            xml = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Inserts copied XML as the last children of an element, or right after it when <paramref name="asSibling"/> is set
    /// and it is not the root. Pasted elements get fresh ids and clashing names are renamed; the pasted roots are selected.
    /// </summary>
    public IReadOnlyList<UiNodeId> PasteElements(string xml, UiNodeId target, bool asSibling = false)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (IsReadOnly) { LastError = ReadOnlyMessage; return []; }
        if (tree.Find(target) is not { } element) { LastError = $"Unknown element {target}."; return []; }

        var parent = element;
        var index = element.Elements.Count();
        if (asSibling && element.Parent is UiSourceElement owner)
        {
            parent = owner;
            index = owner.Elements.ToList().IndexOf(element) + 1;
        }

        UiEdit edit;
        UiSourceTree next;
        try
        {
            edit = tree.InsertFragments(parent.Id, index, xml);
            next = tree.Apply(edit);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return [];
        }

        var first = edit.FocusIndex ?? 0;
        var added = next.Elements.Count - tree.Elements.Count;
        var newParent = next.Find(parent.Id);
        var roots = next.Elements.Skip(first).Take(added)
            .Where(e => ReferenceEquals(e.Parent, newParent)).Select(static e => e.Id).ToList();
        return CommitSelection(next, "Paste", null, roots) ? roots : [];
    }

    // The elements to act on, in document order: the found ones that are not the root and not inside another of them.
    List<UiSourceElement> Targets(IEnumerable<UiNodeId> ids)
    {
        var found = ids.Select(tree.Find).OfType<UiSourceElement>()
            .Where(static e => e.Parent is UiSourceElement).Distinct().ToList();
        return [.. found.Where(e => !found.Any(o => o.Index < e.Index && e.Index < o.Index + o.SubtreeSize))
            .OrderBy(static e => e.Index)];
    }
}
