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
        "Style", "Template", "Bindings", "Binding", "Slot",
    };

    const string NotRendered = " (not rendered)";

    static readonly Dictionary<string, Action<Gui>> RowIcons = new(StringComparer.Ordinal);

    readonly List<TreeItem> rows = [];
    readonly HashSet<UiNodeId> seenInstances = [];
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

    /// <summary>The text of a row: the tag, then <c>#name</c>, <c>.class</c> and an instance's template.</summary>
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

        return label + TemplateSuffix(element.LocalName == "Instance" ? element.Attribute("template")?.Value : null);
    }

    /// <summary>
    /// Flattens a tree into rows. Elements that only configure the document are dimmed, and so are the ones the preview
    /// does not draw, which also say so. What a variant or an instance changes has the information color.
    /// </summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="dim">Label color of configuration and unrendered elements.</param>
    /// <param name="preview">The preview that tells which elements it drew and inherited, or null for the source
    /// alone.</param>
    /// <param name="filter">Text the labels must contain, ignoring case, with the matches' ancestors; empty shows
    /// all.</param>
    public static List<TreeItem> Flatten(UiSourceTree tree, Guinevere.Color? dim = null,
        UiPreviewSession? preview = null, string? filter = null)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var outline = preview?.Outline ?? UiOutline.Of(tree);
        // A template that is open on its own is the whole tree.
        var top = preview?.Isolated is { } isolated ? outline.Find(isolated) : outline.Root;
        var list = new List<TreeItem>();
        if (top is not null)
        {
            Add(top, 0);
        }

        return list;

        // Adds a row with the matches below it; false when neither it nor anything inside matches.
        bool Add(UiOutlineNode node, int depth)
        {
            var at = list.Count;
            list.Add(default);
            var children = false;
            foreach (var child in node.Children)
            {
                children |= Add(child, depth + 1);
            }

            var label = node.Label;
            if (!children && !label.Contains(filter?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                list.RemoveAt(at);
                return false;
            }

            var unrendered = IsUnrendered(node, preview);
            var changed = node.Drawn?.LocalChange is { } change and not UiLocalChange.None
                && (node.Inherited is not null || node.Container is not null);
            list[at] = new TreeItem(RowId(node.Id), label + (unrendered ? NotRendered : string.Empty), depth, children,
                RowIcon(node.Tag), node.Id,
                Tint: changed ? UiBuilderStyle.Theme.Info
                    : unrendered || Structural.Contains(node.Tag) ? dim
                    : node.Owner is not null ? UiBuilderStyle.Theme.InkDim
                    : null);
            return true;
        }
    }

    // Which template an instance draws, since most instances have no name.
    internal static string TemplateSuffix(string? template) => string.IsNullOrEmpty(template) ? string.Empty : $" ({template})";

    // One drawing per tag, since the rows are rebuilt on every edit. The tree sets the size and the color.
    static Action<Gui> RowIcon(string tag)
    {
        if (!RowIcons.TryGetValue(tag, out var draw))
        {
            var icon = UiWidgetIcons.For(tag);
            RowIcons[tag] = draw = gui => gui.Icon(icon, tint: UiBuilderStyle.Theme.InkDim);
        }

        return draw;
    }

    /// <summary>
    /// Whether the preview drew nothing visible for an element that is part of the layout: an unselected tab, a closed
    /// window, an empty repeat or one clipped away. False while there is no usable render to compare with.
    /// </summary>
    /// <param name="node">The element.</param>
    /// <param name="preview">The preview, or null.</param>
    public static bool IsUnrendered(UiOutlineNode node, UiPreviewSession? preview)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (preview is not { IsStale: false, Bounds.Count: > 0 } || preview.RectsOf(node.Id).Count > 0)
        {
            return false;
        }

        // The document's own root is never drawn, and neither is what only configures it. An open template is.
        for (var current = node; current is not null; current = current.Parent)
        {
            if (current.Id == preview.Isolated)
            {
                return current != node;
            }

            if (Structural.Contains(current.Tag))
            {
                return false;
            }
        }

        return node.Source is null || node.Parent is not null;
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

        var outline = preview?.Outline;
        foreach (var node in outline?.Nodes ?? [])
        {
            // What an instance only shows of its template stays folded until it is asked for.
            if (node.Tag == "Instance" && node.Children is [{ Source: null }] && seenInstances.Add(node.Id))
            {
                State.SetExpanded(RowId(node.Id), false);
            }
        }

        if (synced is null || !session.Selection.SequenceEqual(synced))
        {
            synced = [.. session.Selection];
            var active = session.PrimarySelection is { } primary ? RowId(primary) : null;
            State.SetSelection(session.Selection.Select(RowId), active);
            Reveal(outline ?? UiOutline.Of(session.Tree), session.PrimarySelection);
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

    void Reveal(UiOutline outline, UiNodeId? id)
    {
        if (id is not { } selected || outline.Find(selected) is not { } node)
        {
            return;
        }

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            State.SetExpanded(RowId(parent.Id), true);
        }

        State.Reveal();
    }
}
