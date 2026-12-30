using System.Linq;

namespace Turian.Editor.UI;

/// <summary>A place among the children of an element, inherited or not.</summary>
/// <param name="Parent">The element that receives something.</param>
/// <param name="Index">The position among its children, without the ones being moved.</param>
public readonly record struct UiOutlineSlot(UiOutlineNode Parent, int Index)
{
    /// <summary>The place behind the last child.</summary>
    /// <param name="parent">The element that receives something.</param>
    public static UiOutlineSlot End(UiOutlineNode parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        return new UiOutlineSlot(parent, parent.Children.Count);
    }
}

// Edits of the structure the author sees. Where the document inherits the place or the element, they are written as the
// <Insert>, <Move> and <Remove> of the variant or the instance.
public sealed partial class UiBuilderSession
{
    const string Unreachable = "Give the element, or one beside it, a name in the document it comes from to change it here.";

    /// <summary>
    /// Inserts the XML of one or more elements as one undo step and selects them. They get fresh ids, and names that
    /// clash with the document's are renamed.
    /// </summary>
    /// <param name="slot">Where they go.</param>
    /// <param name="xml">The elements.</param>
    /// <param name="label">What the undo step is called.</param>
    /// <returns>The new elements; empty when refused.</returns>
    public IReadOnlyList<UiNodeId> InsertAt(UiOutlineSlot slot, string xml, string label = "Insert")
    {
        ArgumentNullException.ThrowIfNull(xml);
        List<UiNodeId> added = [];
        return Restructure(label, working =>
        {
            var (before, after) = Neighbors(slot, []);
            (working, var parent, var index) = Open(working, slot.Parent, before, after, null);
            var known = working.Elements.Select(static e => e.Id).ToHashSet();
            working = working.Apply(working.InsertFragments(parent, index, xml));
            added.AddRange(working.Find(parent)!.Elements.Select(static e => e.Id).Where(id => !known.Contains(id)));
            return (working, added);
        }) ? added : [];
    }

    /// <summary>Moves elements to a place as one undo step, in the order they are given.</summary>
    /// <param name="nodes">The elements; those inside another of them are skipped.</param>
    /// <param name="slot">Where they go.</param>
    /// <returns>Whether the document changed.</returns>
    public bool MoveTo(IReadOnlyList<UiOutlineNode> nodes, UiOutlineSlot slot)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var moving = Outermost(nodes);
        var ids = moving.Select(static n => n.Id).ToList();
        if (moving.Count == 0 || slot.Parent.IsInside(ids))
        {
            return false;
        }

        return Restructure("Move", working =>
        {
            var (before, after) = Neighbors(slot, ids);
            foreach (var node in moving)
            {
                working = node.Source is null
                    ? MoveInherited(working, node, slot.Parent, before, after)
                    : MoveSource(working, node, slot.Parent, before, after);
                before = node;
            }

            return (working, ids);
        });
    }

    /// <summary>
    /// Deletes elements as one undo step. An inherited one is taken out of this document only.
    /// </summary>
    /// <param name="nodes">The elements.</param>
    /// <returns>Whether the document changed.</returns>
    public bool Delete(IReadOnlyList<UiOutlineNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return Restructure("Delete", working =>
        {
            foreach (var node in Outermost(nodes))
            {
                if (node.Source is not null)
                {
                    working = WithoutSource(working, node.Id);
                    continue;
                }

                if (node.IsTemplateRoot || node.Target is not { } target)
                {
                    throw new InvalidOperationException(node.IsTemplateRoot
                        ? "The outermost element of a base or a template cannot be deleted." : Unreachable);
                }

                foreach (var change in node.Inherited!.ChangesIn(working).Select(static e => e.Id).ToList())
                {
                    working = working.Apply(working.DeleteElement(change));
                }

                working = AddChange(working, node.Container!.Value, UiChangeKind.Remove, [("target", target)]).Tree;
            }

            return (working, null);
        });
    }

    /// <summary>Whether a variant or an instance takes out elements it inherits.</summary>
    /// <param name="container">The variant's root or the instance.</param>
    public bool HasRemoved(UiNodeId container) => Removed(container).Count > 0;

    /// <summary>Puts back the inherited elements that a variant or an instance takes out, as one undo step.</summary>
    /// <param name="container">The variant's root or the instance.</param>
    public bool RestoreRemoved(UiNodeId container) => RemoveElements(Removed(container), "Restore removed elements");

    List<UiNodeId> Removed(UiNodeId container) => [.. (tree.Find(container)?.Elements ?? [])
        .Where(static e => e.LocalName == nameof(UiChangeKind.Remove)).Select(static e => e.Id)];

    bool Restructure(string label, Func<UiSourceTree, (UiSourceTree Tree, IReadOnlyList<UiNodeId>? Select)> edit)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        try
        {
            var (next, select) = edit(tree);
            return next.Source != tree.Source && CommitSelection(next, label, null, select);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }
    }

    static List<UiOutlineNode> Outermost(IReadOnlyList<UiOutlineNode> nodes)
    {
        var ids = nodes.Select(static n => n.Id).ToHashSet();
        return [.. nodes.Where(node => node.Parent?.IsInside(ids) != true)];
    }

    static (UiOutlineNode? Before, UiOutlineNode? After) Neighbors(UiOutlineSlot slot, IReadOnlyList<UiNodeId> moving)
    {
        var siblings = slot.Parent.Children.Where(child => !moving.Contains(child.Id)).ToList();
        return slot.Index < 0 || slot.Index > siblings.Count
            ? throw new ArgumentOutOfRangeException(nameof(slot))
            : (slot.Index > 0 ? siblings[slot.Index - 1] : null, slot.Index < siblings.Count ? siblings[slot.Index] : null);
    }

    /// <summary>
    /// The source element and index for something new between two siblings, with a new <c>&lt;Insert&gt;</c> when
    /// nothing
    /// around the place stands in the source.
    /// </summary>
    static (UiSourceTree Tree, UiNodeId Parent, int Index) Open(UiSourceTree working, UiOutlineNode parent,
        UiOutlineNode? before, UiOutlineNode? after, UiNodeId? moved)
    {
        if ((Beside(before, 1) ?? Beside(after, 0)) is { } place)
        {
            return (working, place.Parent, place.Index);
        }

        var isInstance = parent.Tag == "Instance";
        if (working.Find(parent.Id) is { } source
            && (parent.Container is null || isInstance || (before is null && after is null)))
        {
            // The content of an instance goes in front of the changes it makes to its template.
            return (working, source.Id, source.Elements.Count(child =>
                child.Id != moved && !(isInstance && UiOutline.IsChange(child))));
        }

        var (kind, anchor) = Anchor(parent, isInstance ? null : before, isInstance ? null : after);
        var (next, change) = AddChange(working, parent.Container!.Value, UiChangeKind.Insert, [(kind, anchor)]);
        return (next, change, 0);

        (UiNodeId Parent, int Index)? Beside(UiOutlineNode? sibling, int offset)
        {
            if (sibling?.Source is null || working.Find(sibling.Id)?.Parent is not UiSourceElement holder
                || (holder.Id != parent.Id && holder.LocalName != nameof(UiChangeKind.Insert)))
            {
                return null;
            }

            return (holder.Id, holder.Elements.Where(e => e.Id != moved).TakeWhile(e => e.Id != sibling.Id).Count() + offset);
        }
    }

    // The attribute and the target that put something between two siblings.
    static (string Place, string Target) Anchor(UiOutlineNode parent, UiOutlineNode? before, UiOutlineNode? after) =>
        after is null && parent.Target is { } last ? ("into", last)
        : after?.Target is { } next ? ("before", next)
        : before?.Target is { } previous ? ("after", previous)
        : parent.Target is { } into ? ("into", into)
        : throw new InvalidOperationException(Unreachable);

    static UiSourceTree MoveSource(UiSourceTree working, UiOutlineNode node, UiOutlineNode parent, UiOutlineNode? before,
        UiOutlineNode? after)
    {
        var from = working.Find(node.Id)?.Parent as UiSourceElement;
        (working, var target, var index) = Open(working, parent, before, after, node.Id);
        var next = working.MoveElement(node.Id, target, index) is { } edit ? working.Apply(edit) : working;
        return from is null ? next : WithoutEmptyInsert(next, from.Id);
    }

    static UiSourceTree MoveInherited(UiSourceTree working, UiOutlineNode node, UiOutlineNode parent,
        UiOutlineNode? before, UiOutlineNode? after)
    {
        if (node.IsTemplateRoot || node.Target is not { } target)
        {
            throw new InvalidOperationException(node.IsTemplateRoot
                ? "The outermost element of a base or a template cannot be moved." : Unreachable);
        }

        if (parent.Container != node.Container)
        {
            throw new InvalidOperationException("An inherited element can only move inside the document or template it comes from.");
        }

        var (place, anchor) = Anchor(parent, before, after);
        if (InstanceOf(anchor) != InstanceOf(target))
        {
            throw new InvalidOperationException("An element of a template can only move inside that template.");
        }

        // A second move of the same element replaces the first; earlier ones may be what later changes build on.
        if (working.Find(node.Container!.Value)!.Elements.LastOrDefault() is { LocalName: nameof(UiChangeKind.Move) } last
            && last.Attribute("target")?.Value == target)
        {
            working = working.Apply(working.DeleteElement(last.Id));
        }

        return AddChange(working, node.Container.Value, UiChangeKind.Move, [("target", target), (place, anchor)]).Tree;
    }

    // The path to the instance whose template a target is in.
    static string InstanceOf(string target) => target[..(target.LastIndexOf('/') + 1)];

    /// <summary>Appends a change element to a variant or an instance.</summary>
    static (UiSourceTree Tree, UiNodeId Id) AddChange(UiSourceTree working, UiNodeId container, UiChangeKind kind,
        IEnumerable<(string Name, string Value)> attributes)
    {
        var prefix = working.Root is { Prefix.Length: > 0 } root ? root.Prefix + ":" : string.Empty;
        var edit = working.InsertElement(container, working.Find(container)!.Elements.Count(), prefix + kind, attributes);
        working = working.Apply(edit);
        return (working, working.Elements[edit.FocusIndex!.Value].Id);
    }

    static UiSourceTree WithoutSource(UiSourceTree working, UiNodeId id)
    {
        if (working.Find(id) is not { } element)
        {
            return working;
        }

        working = working.Apply(working.DeleteElement(id));
        return element.Parent is UiSourceElement parent ? WithoutEmptyInsert(working, parent.Id) : working;
    }

    static UiSourceTree WithoutEmptyInsert(UiSourceTree working, UiNodeId id) =>
        working.Find(id) is { LocalName: nameof(UiChangeKind.Insert) } insert && !insert.Elements.Any()
            ? working.Apply(working.DeleteElement(id))
            : working;
}
