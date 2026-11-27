using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>Sets or adds an attribute; consecutive edits of the same attribute share one undo step.</summary>
    public bool SetAttribute(UiNodeId id, string name, string value) => Edit(t => t.SetAttribute(id, name, value));

    /// <summary>Removes an attribute.</summary>
    public bool RemoveAttribute(UiNodeId id, string name) => Edit(t => t.RemoveAttribute(id, name));

    /// <summary>Sets the text of an element without children; consecutive edits share one undo step.</summary>
    public bool SetText(UiNodeId id, string text) => Edit(t => t.SetText(id, text));

    /// <summary>Renames an element.</summary>
    public bool RenameElement(UiNodeId id, string name) => Edit(t => t.Rename(id, name));

    /// <summary>Inserts a new element and selects it; returns its id, or null when refused.</summary>
    public UiNodeId? InsertElement(UiNodeId parent, int index, string name,
        IEnumerable<(string Name, string Value)>? attributes = null, string? text = null)
        => Edit(t => t.InsertElement(parent, index, name, attributes, text)) ? PrimarySelection : null;

    /// <summary>Inserts the XML of one element as a child and selects it.</summary>
    public UiNodeId? InsertFragment(UiNodeId parent, int index, string xml)
        => Edit(t => t.InsertFragment(parent, index, xml)) ? PrimarySelection : null;

    /// <summary>Returns the element's source without indentation for copying; null for an unknown id.</summary>
    public string? GetFragment(UiNodeId id) => tree.Find(id) is null ? null : tree.GetFragment(id);

    /// <summary>Deletes the elements (and their lines) as one undo step; selected descendants of others are skipped.</summary>
    public bool DeleteElements(IEnumerable<UiNodeId> ids)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        var found = ids.Select(tree.Find).OfType<UiSourceElement>().Distinct().ToList();
        var targets = found.Where(e => !found.Any(o => o.Index < e.Index && e.Index < o.Index + o.SubtreeSize))
            .OrderByDescending(e => e.Index).ToList();
        var working = tree;
        try
        {
            foreach (var target in targets) { working = working.Apply(working.DeleteElement(target.Id)); }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }
        return !ReferenceEquals(working, tree) && Commit(working, null, null);
    }

    /// <summary>Deletes one element.</summary>
    public bool DeleteElement(UiNodeId id) => DeleteElements([id]);

    /// <summary>Moves or reorders an element and keeps it selected.</summary>
    public bool MoveElement(UiNodeId id, UiNodeId newParent, int index) => Edit(t => t.MoveElement(id, newParent, index));

    /// <summary>Inserts a copy after the element and selects it; returns the copy's id.</summary>
    public UiNodeId? DuplicateElement(UiNodeId id) => Edit(t => t.DuplicateElement(id)) ? PrimarySelection : null;

    /// <summary>Wraps an element in a new parent and selects the wrapper; returns its id.</summary>
    public UiNodeId? WrapElement(UiNodeId id, string wrapper, IEnumerable<(string Name, string Value)>? attributes = null)
        => Edit(t => t.WrapElement(id, wrapper, attributes)) ? PrimarySelection : null;

    /// <summary>Replaces the whole source (raw text editing); consecutive replacements share one undo step.</summary>
    public bool SetSource(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        return source != tree.Source && Commit(tree.WithSource(source), "source", null);
    }

    bool Edit(Func<UiSourceTree, UiEdit?> make)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        UiEdit? edit;
        UiSourceTree next;
        try
        {
            edit = make(tree);
            if (edit is null) { return false; }
            next = tree.Apply(edit);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }
        var focus = edit.FocusIndex is { } index && index < next.Elements.Count ? next.Elements[index].Id : (UiNodeId?)null;
        return Commit(next, edit.CoalesceKey, focus);
    }

    bool Commit(UiSourceTree next, string? key, UiNodeId? focus)
    {
        if (key is null || key != lastKey || undo.Count == 0) { undo.Push(new Snapshot(tree, [.. selection])); }
        redo.Clear();
        tree = next;
        selection = [.. (focus is { } one ? [one] : selection).Where(id => tree.Find(id) is not null)];
        lastKey = key;
        LastError = null;
        Touch();
        return true;
    }
}
