using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// The widgets and templates a UI document can insert, filtered by a search field. A click inserts into the selection,
/// and a drag drops an entry on the Hierarchy or the Canvas.
/// </summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public sealed class UiPalettePanel(AssetWorkspace workspace, string documentId)
    : UiDocumentPanel(workspace, documentId)
{
    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.palette";

    // The narrowest tile; the tiles of a row share what is left of the panel's width.
    const float TileWidth = 76f;
    const float TileHeight = 52f;
    const float TileGap = 4f;
    const float IconSize = 22f;

    static ThemeTokens Theme => UiBuilderStyle.Theme;

    UiPaletteModel? palette;
    UiSourceTree? builtFor;
    IReadOnlyList<UiSharedTemplate> shared = [];
    IReadOnlyList<UiSharedTemplate>? builtShared;
    string query = string.Empty;
    float rowWidth;

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        var tree = open.Session.Tree;
        if (gui.Pass == Pass.Pass1Build)
        {
            shared = open.SharedTemplates;
        }

        if (palette is null || !ReferenceEquals(builtFor, tree) || !ReferenceEquals(builtShared, shared))
        {
            palette = new UiPaletteModel(tree, shared.Where(template => template.Path != open.Session.Path));
            builtFor = tree;
            builtShared = shared;
        }

        using (gui.Node(-1, -1, "ui/palette").Expand().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap)
                   .Padding(UiBuilderStyle.Gap).Enter())
        {
            gui.TextInput(ref query, placeholder: "Search widgets and templates", id: "ui/palette/search")
                .Width(Size.Expand());
            UiBuilderStyle.Text(gui, "Click or drag to insert", "ui/palette/hint", Theme.InkDim);
            using (gui.Node(-1, -1, "ui/palette/list").Expand().Direction(Axis.Vertical).Enter())
            {
                gui.ScrollY();
                Groups(gui, open);
            }
        }
    }

    void Groups(Gui gui, UiWorkspaceDocument open)
    {
        var entries = palette!.Filter(query);
        if (entries.Count == 0)
        {
            UiBuilderStyle.Text(gui, "No match", "ui/palette/none", Theme.InkDim);
            return;
        }

        var (narrowest, gap) = (Theme.Scale(TileWidth), Theme.Scale(TileGap));
        var columns = Math.Max(1f, MathF.Floor((rowWidth + gap) / (narrowest + gap)));
        // Rounded down, since a row that is a fraction too wide wraps its last tile.
        var width = rowWidth > 0f ? MathF.Floor((rowWidth - ((columns - 1f) * gap)) / columns) : narrowest;
        foreach (var group in entries.GroupBy(static entry => entry.Category, StringComparer.Ordinal))
        {
            // A search shows its matches even in a folded group.
            var folded = query.Trim().Length == 0 && open.FoldedPaletteGroups.Contains(group.Key);
            GroupHeader(gui, open, group.Key, folded);
            if (folded)
            {
                continue;
            }

            using (gui.Node(-1, -1, "ui/palette/tiles/" + group.Key).ExpandWidth().Direction(Axis.Horizontal)
                       .Gap(Theme.Scale(TileGap)).Wrap(0).Enter())
            {
                foreach (var entry in group)
                {
                    Entry(gui, open, entry, width);
                }

                if (gui.Pass == Pass.Pass2Render)
                {
                    rowWidth = gui.CurrentNode.Rect.W;
                }
            }
        }
    }

    // A group title that folds its entries away on a click.
    static void GroupHeader(Gui gui, UiWorkspaceDocument open, string category, bool folded)
    {
        using (gui.Node(-1, UiBuilderStyle.Row, "ui/palette/group/" + category).ExpandWidth()
                   .Direction(Axis.Horizontal).Gap(UiBuilderStyle.Gap).Padding(Theme.Scale(Theme.Spacing), 0)
                   .AlignContentY(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = interactable.OnHover();
            gui.DrawBackgroundRect(hot ? Theme.Hover : Theme.Chrome, Theme.Scale(Theme.RadiusSmall));
            gui.Icon(gui.ResolveIcon(folded ? Icons.CaretRight : Icons.CaretDown), Theme.Text(9f), Theme.InkDim);
            gui.DrawText(category, UiBuilderStyle.FontSize, Theme.InkDim, centerInRect: false);
            if (gui.Pass == Pass.Pass2Render && hot && interactable.OnClick())
            {
                open.Defer(() =>
                {
                    if (!open.FoldedPaletteGroups.Remove(category))
                    {
                        open.FoldedPaletteGroups.Add(category);
                    }
                });
            }
        }
    }

    // One tile: a drag source that carries the entry, and a click that inserts it into the selection. The icon and the
    // name are laid out in the build pass, so every pass must reach them.
    static void Entry(Gui gui, UiWorkspaceDocument open, UiPaletteEntry entry, float width)
    {
        // Two documents can declare templates of the same name.
        var id = "ui/palette/entry/" + entry.Category + "/" + (entry.Source is null ? entry.Name : entry.Source + "/" + entry.Name);
        using (gui.Node(width, Theme.Scale(TileHeight), id).Direction(Axis.Vertical)
                   .Gap(Theme.Scale(TileGap)).AlignContent(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = interactable.OnHover();
            if (!open.IsReadOnly)
            {
                gui.DragSource(id, new UiPaletteDrag(open, entry));
            }

            if (hot)
            {
                gui.DrawBackgroundRect(Theme.Hover, Theme.Scale(Theme.RadiusSmall));
            }

            gui.ClipContent();
            gui.Icon(UiWidgetIcons.For(entry.IconName), Theme.Scale(IconSize), hot ? Theme.Accent : Theme.Ink);
            gui.DrawText(entry.Name, Theme.Text(Theme.FontSizeSmall), hot ? Theme.Ink : Theme.InkDim);
            gui.Tooltip(gui.CurrentNode,
                entry.Description.Length > 0 ? $"{entry.Name}: {entry.Description}" : entry.Name, maxWidth: 320);

            // Releasing without moving past the drag threshold is the click; a drag that ends here is not.
            if (gui.Pass == Pass.Pass2Render && hot && interactable.OnClickCompleted(out _))
            {
                open.Defer(() => InsertIntoSelection(open, entry));
            }
        }
    }

    // The entry goes into or after the primary selection, else into what the document shows.
    static void InsertIntoSelection(UiWorkspaceDocument open, UiPaletteEntry entry)
    {
        if (open.InsertTarget is { } target)
        {
            UiStructure.InsertAtSelection(open, entry, target);
        }
    }
}
