using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>
    /// Inserts a copy after each element as one undo step and selects the copies. The root and elements inside another
    /// selected element are skipped.
    /// </summary>
    public IReadOnlyList<UiNodeId> DuplicateElements(IEnumerable<UiNodeId> ids)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return []; }
        var targets = Targets(ids).Select(static e => e.Id).ToList();
        if (targets.Count == 0) { return []; }

        var working = tree;
        var copies = new List<UiNodeId>();
        try
        {
            foreach (var target in targets)
            {
                var original = working.Find(target)!;
                working = working.Apply(working.DuplicateElement(original.Id));
                copies.Add(working.Elements[original.Index + original.SubtreeSize].Id);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return [];
        }

        return CommitSelection(working, "Duplicate", null, copies) ? copies : [];
    }

    /// <summary>
    /// Moves the elements under a parent as one undo step, keeping their document order from <paramref name="index"/> on,
    /// where the index counts the parent's children without the moved ones. Refused when the parent is one of them or
    /// inside one.
    /// </summary>
    public bool MoveElements(IEnumerable<UiNodeId> ids, UiNodeId newParent, int index)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        var targets = Targets(ids).Select(static e => e.Id).ToList();
        if (targets.Count == 0 || tree.Find(newParent) is null) { return false; }

        var working = tree;
        try
        {
            for (var k = 0; k < targets.Count; k++)
            {
                if (working.MoveElement(targets[k], newParent, index + k) is { } edit)
                {
                    working = working.Apply(edit);
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }

        return !ReferenceEquals(working, tree) && CommitSelection(working, "Move", null, targets);
    }
}
