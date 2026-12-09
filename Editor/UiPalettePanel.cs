using System.Linq;
using Gaya.Sdk;

namespace Turian.Editor.UI;

/// <summary>
/// The widgets and templates a UI document can insert, filtered by a search field. A click inserts into the selection,
/// and a drag drops an entry on the Hierarchy or the Canvas.
/// </summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
/// <param name="shortcuts">The shortcut bindings the hint shows; null shows none.</param>
public sealed class UiPalettePanel(AssetWorkspace workspace, string documentId, IShortcutService? shortcuts = null)
    : UiDocumentPanel(workspace, documentId)
{
    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.palette";

    static ThemeTokens Theme => UiBuilderStyle.Theme;

    UiPaletteModel? palette;
    UiSourceTree? builtFor;
    string query = string.Empty;

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        var tree = open.Session.Tree;
        if (palette is null || !ReferenceEquals(builtFor, tree))
        {
            palette = new UiPaletteModel(tree);
            builtFor = tree;
        }

        using (gui.Node(-1, -1, "ui/palette").Expand().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap)
                   .Padding(UiBuilderStyle.Gap).Enter())
        {
            gui.TextInput(ref query, placeholder: "Search widgets and templates", id: "ui/palette/search")
                .Width(Size.Expand());
            UiBuilderStyle.Text(gui, Hint(), "ui/palette/hint", Theme.InkDim);
            using (gui.Node(-1, -1, "ui/palette/list").Expand().Direction(Axis.Vertical).Enter())
            {
                gui.ScrollY();
                Groups(gui, open);
            }
        }
    }

    // Click or drag inserts; the search shortcut is named because the hierarchy it searches is the other panel.
    string Hint() => shortcuts?.DisplayFor(UiStructureShortcuts.SearchId) is { Length: > 0 } key
        ? $"Click or drag an entry to insert it. {key} searches the hierarchy."
        : "Click or drag an entry to insert it.";

    void Groups(Gui gui, UiWorkspaceDocument open)
    {
        var entries = palette!.Filter(query);
        if (entries.Count == 0)
        {
            UiBuilderStyle.Text(gui, "No match", "ui/palette/none", Theme.InkDim);
            return;
        }

        foreach (var group in entries.GroupBy(static entry => entry.Category, StringComparer.Ordinal))
        {
            UiBuilderStyle.Header(gui, group.Key, "ui/palette/group/" + group.Key);
            foreach (var entry in group)
            {
                Entry(gui, open, entry);
            }
        }
    }

    // One entry: a drag source that carries the entry, and a click that inserts it into the selection.
    static void Entry(Gui gui, UiWorkspaceDocument open, UiPaletteEntry entry)
    {
        var id = "ui/palette/entry/" + entry.Category + "/" + entry.Name;
        using (gui.Node(-1, UiBuilderStyle.Row, id).ExpandWidth().AlignContentY(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = interactable.OnHover();
            if (!open.Session.IsReadOnly)
            {
                gui.DragSource(id, new UiPaletteDrag(open, entry));
            }

            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            gui.DrawBackgroundRect(hot ? Theme.Hover : Theme.Chrome, Theme.Scale(Theme.RadiusSmall));
            gui.DrawText(entry.Name, Theme.Text(Theme.FontSizeSmall), hot ? Theme.Ink : Theme.InkDim);
            if (entry.Description.Length > 0)
            {
                gui.Tooltip(gui.CurrentNode, entry.Description, maxWidth: 320);
            }

            // Releasing without moving past the drag threshold is the click; a drag that ends here is not.
            if (hot && interactable.OnClickCompleted(out _))
            {
                open.Defer(() => InsertIntoSelection(open.Session, entry));
            }
        }
    }

    // The primary selection takes the entry, else the first visual top-level element, as the Add child menu does.
    static void InsertIntoSelection(UiBuilderSession session, UiPaletteEntry entry)
    {
        if (UiStructure.InsertTarget(session) is { } parent)
        {
            UiStructure.AppendChild(session, entry, parent);
        }
    }
}
