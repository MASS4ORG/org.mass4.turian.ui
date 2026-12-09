using System.Globalization;
using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// The element hierarchy as Gaya tree rows plus the two-way selection sync between the session and the tree: the
/// session wins when something else (canvas, undo) changed it, the tree wins when the user clicked a row.
/// </summary>
public sealed class UiHierarchyModel
{
    static readonly HashSet<string> Structural = new(StringComparer.Ordinal)
    {
        "Style", "Template", "Bindings", "Binding",
    };

    const string NotRendered = " (not rendered)";

    readonly List<TreeItem> rows = [];
    UiSourceTree? builtFor;
    int builtRender = -1;
    string? builtFilter;
    List<UiNodeId>? synced;

    /// <summary>Expansion and selection of the tree control; every row starts open.</summary>
    public TreeViewState State { get; } = new() { MultiSelect = true, DefaultExpandedDepth = int.MaxValue };

    /// <summary>Text the rows are narrowed to by label, with the matches' ancestors; empty shows every row.</summary>
    public string Filter { get; set; } = string.Empty;

    /// <summary>The flattened rows, parents before their children.</summary>
    public IReadOnlyList<TreeItem> Rows => rows;

    /// <summary>The row id of an element.</summary>
    /// <param name="id">The element.</param>
    public static string RowId(UiNodeId id) => id.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses a row id back into an element id.</summary>
    /// <param name="row">The row id.</param>
    /// <param name="id">The element, when parsed.</param>
    public static bool TryParse(string row, out UiNodeId id)
    {
        var parsed = int.TryParse(row, NumberStyles.None, CultureInfo.InvariantCulture, out var value);
        id = new UiNodeId(value);
        return parsed;
    }

    /// <summary>The widgets the "Add child" menu offers, grouped by category, from the loaded assemblies.</summary>
    /// <returns>Categories in name order with the default one last, each with its tags in order.</returns>
    public static IReadOnlyList<(string Category, IReadOnlyList<string> Tags)> AddChildGroups() =>
        [.. UiWidgetCatalog.Widgets.GroupBy(static widget => widget.Category, StringComparer.Ordinal)
            .OrderBy(static group => group.Key == UiWidgetCatalog.DefaultCategory).ThenBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => (group.Key, (IReadOnlyList<string>)[.. group.Select(static widget => widget.Tag)]))];

    /// <summary>
    /// Adds an element with a fresh <c>id</c> as a child of another, with the starter content that keeps a new control
    /// from being blank or unlabeled. It is one undo step.
    /// </summary>
    /// <param name="session">The document.</param>
    /// <param name="parent">The element to add to.</param>
    /// <param name="tag">The tag of the new element.</param>
    /// <param name="index">The position among the children; the last one when null.</param>
    /// <returns>The new element, or null when it was refused.</returns>
    public static UiNodeId? AddChild(UiBuilderSession session, UiNodeId parent, string tag, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Tree.Find(parent) is not { } element)
        {
            return null;
        }

        var at = index ?? element.Elements.Count();
        var id = Guid.NewGuid().ToString("D");
        var starter = UiStarterContent.For(tag);
        return starter.Children.Count == 0
            ? session.InsertElement(parent, at, tag, [("id", id), .. starter.Attributes])
            : session.InsertFragment(parent, at, starter.ToXml(tag, id, session.Tree.IndentUnit, session.Tree.NewLine));
    }

    /// <summary>The text of a row: the tag, then <c>#name</c> and <c>.class</c> when present.</summary>
    /// <param name="element">The element.</param>
    public static string Label(UiSourceElement element)
    {
        var label = element.LocalName;
        if (element.Attribute("name")?.Value is { Length: > 0 } name)
        {
            label += " #" + name;
        }

        var classes = element.Attribute("class")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (classes is { Length: > 0 })
        {
            label += " ." + string.Join('.', classes);
        }

        return label;
    }

    /// <summary>
    /// Flattens a tree into rows; elements that only configure the document are dimmed, and so are the ones the preview
    /// does not draw, which also say so.
    /// </summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="dim">Label color of configuration and unrendered elements.</param>
    /// <param name="preview">The preview that tells which elements it drew, or null to mark none.</param>
    /// <param name="filter">Text the labels must contain, ignoring case, with the matches' ancestors; empty shows all.</param>
    public static List<TreeItem> Flatten(UiSourceTree tree, Guinevere.Color? dim = null,
        UiPreviewSession? preview = null, string? filter = null)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var shown = Matching(tree, filter);
        var list = new List<TreeItem>(tree.Elements.Count);
        foreach (var element in tree.Elements)
        {
            if (shown is not null && !shown.Contains(element.Id))
            {
                continue;
            }

            var unrendered = IsUnrendered(element, preview);
            var hasChildren = element.Elements.Any(child => shown is null || shown.Contains(child.Id));
            list.Add(new TreeItem(RowId(element.Id), Label(element) + (unrendered ? NotRendered : string.Empty),
                UiSourcePositions.Depth(element) - 1, hasChildren, Tag: element.Id,
                Tint: unrendered || Structural.Contains(element.LocalName) ? dim : null));
        }

        return list;
    }

    // The matches of a filter and their ancestors; null when the text is empty and every element shows.
    static HashSet<UiNodeId>? Matching(UiSourceTree tree, string? filter)
    {
        var text = filter?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var shown = new HashSet<UiNodeId>();
        foreach (var element in tree.Elements)
        {
            if (!Label(element).Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
            {
                shown.Add(current.Id);
            }
        }

        return shown;
    }

    /// <summary>
    /// Whether the preview drew nothing visible for an element that is part of the layout: an unselected tab, a closed
    /// window, an empty repeat or one clipped away. False while there is no usable render to compare with.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="preview">The preview, or null.</param>
    public static bool IsUnrendered(UiSourceElement element, UiPreviewSession? preview)
    {
        if (preview is not { IsStale: false } || preview.Bounds.Count == 0)
        {
            return false;
        }

        for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
        {
            if (Structural.Contains(current.LocalName))
            {
                return false;
            }
        }

        return preview.RectsOf(element.Id).Count == 0;
    }

    /// <summary>The paths of the rows with children that the user collapsed.</summary>
    /// <param name="tree">The source tree the rows were built from.</param>
    public List<string> CollapsedPaths(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return [.. tree.Elements.Where(element => element.Elements.Any() && State.IsCollapsed(RowId(element.Id)))
            .Select(UiNodePath.Of)];
    }

    /// <summary>Collapses the rows that paths name; paths that no longer match an element are ignored.</summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="paths">Paths from <see cref="CollapsedPaths"/>.</param>
    public void Restore(UiSourceTree tree, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(tree);
        foreach (var path in paths)
        {
            if (UiNodePath.Find(tree, path) is { } element && element.Elements.Any())
            {
                State.SetExpanded(RowId(element.Id), false);
            }
        }
    }

    /// <summary>
    /// Rebuilds the rows when the session has a different tree or the preview rendered again, and pushes a selection
    /// the session changed since the last sync into the tree, opening the selected rows' ancestors.
    /// </summary>
    /// <param name="session">The document.</param>
    /// <param name="dim">Label color of configuration and unrendered elements.</param>
    /// <param name="preview">The preview whose drawn elements the rows mark, or null.</param>
    public void Refresh(UiBuilderSession session, Guinevere.Color? dim = null, UiPreviewSession? preview = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var render = preview?.RenderCount ?? -1;
        if (!ReferenceEquals(builtFor, session.Tree) || builtRender != render || builtFilter != Filter)
        {
            var treeChanged = !ReferenceEquals(builtFor, session.Tree);
            builtFor = session.Tree;
            builtRender = render;
            builtFilter = Filter;
            rows.Clear();
            rows.AddRange(Flatten(session.Tree, dim, preview, Filter));
            if (treeChanged)
            {
                synced = null;
            }
        }

        if (synced is null || !session.Selection.SequenceEqual(synced))
        {
            synced = [.. session.Selection];
            var active = session.PrimarySelection is { } primary ? RowId(primary) : null;
            State.SetSelection(session.Selection.Select(RowId), active);
            Reveal(session.Tree, session.PrimarySelection);
        }
    }

    /// <summary>
    /// Reads the tree's selection after the user acted on it.
    /// </summary>
    /// <returns>The selected elements with the active one last, or null when the session already has them.</returns>
    public IReadOnlyList<UiNodeId>? PullSelection()
    {
        var ids = new List<UiNodeId>();
        if (Filter.Length > 0)
        {
            // Selected elements the filter hides keep their selection, since the tree has no row to show them with.
            var shown = rows.Select(static row => row.Id).ToHashSet(StringComparer.Ordinal);
            ids.AddRange((synced ?? []).Where(id => !shown.Contains(RowId(id))));
        }

        foreach (var row in State.SelectedIds)
        {
            if (TryParse(row, out var id) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        if (State.SelectedId is { } active && TryParse(active, out var primary) && ids.Remove(primary))
        {
            ids.Add(primary);
        }

        if (ids.SequenceEqual(synced ?? []))
        {
            return null;
        }

        synced = ids;
        return ids;
    }

    void Reveal(UiSourceTree tree, UiNodeId? id)
    {
        if (id is not { } selected || tree.Find(selected) is not { } element)
        {
            return;
        }

        var parent = element.Parent as UiSourceElement;
        for (; parent is not null; parent = parent.Parent as UiSourceElement)
        {
            State.SetExpanded(RowId(parent.Id), true);
        }

        State.Reveal();
    }
}
