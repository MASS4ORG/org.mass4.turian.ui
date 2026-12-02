namespace Turian.Engine.UI;

/// <summary>
/// A list over a bound <c>items</c> collection whose children are the item template, with the current item named by
/// <c>as</c> (<c>item</c>). Only rows inside the viewport are laid out, so every row is <c>item-height</c> tall and rows
/// are <c>gap</c> apart. The single selection is two-way bindable as <c>selected-index</c> and <c>selected-item</c>,
/// raising <c>selection-changed</c>. Each item is an <c>Item</c> node (<c>:selected</c>, <c>:hover</c>, <c>:focus</c>,
/// <c>:disabled</c>), styled as <c>List Item</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "A scrolling list of rows built from an item template.")]
[UiEvent("selection-changed")]
public class ListWidget : UiWidget
{
    /// <summary>Row height of a list when its style names no <c>item-height</c>.</summary>
    const float defaultItemHeight = 24f;

    /// <summary>Cell width of a grid when its style names no <c>cell-width</c>.</summary>
    const float defaultCellWidth = 64f;

    /// <summary>The index of the selected item; unset or -1 selects nothing.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>The name the current item has inside the item template.</summary>
    public string As { get; set; } = "item";

    /// <inheritdoc/>
    protected internal override bool TracksPointer => true;

    /// <summary>Whether items flow into several columns per row.</summary>
    private protected virtual bool IsGrid => false;

    /// <summary>The fixed number of grid columns; unset fits as many <c>cell-width</c> cells as the width allows.</summary>
    private protected virtual int? FixedColumns => null;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var items = Items(ui);
        var enabled = ui.IsEnabled;
        var list = ui.GetOrAddState<ListBehavior>("list");
        var listKey = ui.StateKey("list");
        var selected = Selection(ui, items);
        if (list.Begin(gui) is { } chosen && chosen != selected && chosen < items.Count)
        {
            selected = chosen;
            ui.WriteBinding("selected-index", chosen);
            ui.WriteBinding("selected-item", items[chosen]);
            ui.Raise("selection-changed");
        }

        ui.SetState("selected", selected);
        var node = ui.Node(disabled: !enabled, configure: static n => n.Direction(Axis.Vertical));

        using (node.Enter())
        {
            ui.OwnCollectionFocus(node);
            ui.ReportBounds(node);
            gui.ScrollY();
            ui.DrawBackground();
            var scroll = gui.GetScrollState(node.Id);
            list.Measure(gui, Geometry(ui, node, scroll, items.Count));
            using (ui.Clip(node))
            {
                RenderRows(ui, items, new RowContext(list, listKey, node.Id, selected, enabled));
            }

            if (gui.Pass == Pass.Pass2Render)
            {
                RevealCursor(list, scroll);
                if (list.Exit is { } exit)
                {
                    ui.LeaveFocus(exit);
                }
            }
        }
    }

    /// <summary>What every row of one collection shares while it renders.</summary>
    readonly record struct RowContext(ListBehavior List, string Key, string NodeId, int Selected, bool Enabled);

    static IList Items(UiWidgetContext ui)
    {
        ui.TryGetBound("items", out var bound);
        return bound switch
        {
            IList list => list,
            string => Array.Empty<object>(),
            IEnumerable sequence => sequence.Cast<object?>().ToList(),
            _ => Array.Empty<object>(),
        };
    }

    /// <summary>
    /// The selected item: a bound <c>selected-index</c>, else the position of a bound <c>selected-item</c>, else the
    /// last selection, else the literal <c>selected-index</c>; -1 when none.
    /// </summary>
    int Selection(UiWidgetContext ui, IList items)
    {
        if (ui.IsBound("selected-index"))
        {
            return SelectedIndex ?? -1;
        }

        if (ui.TryGetBound("selected-item", out var item))
        {
            return item is null ? -1 : items.IndexOf(item);
        }

        if (ui.GetState<int?>("selected", null) is { } stored)
        {
            return stored;
        }

        return SelectedIndex ?? -1;
    }

    /// <summary>
    /// Cell size, columns and visible rows from the style and last frame's scroll state, keeping the offset within the
    /// content so a shrunk collection does not scroll past its end. Before its first layout a list assumes the layout
    /// bounds, while a grid, whose columns depend on its width, lays out nothing and asks for another frame.
    /// </summary>
    ListGeometry Geometry(UiWidgetContext ui, LayoutNode node, ScrollState? scroll, int count)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass1Build)
        {
            return default;
        }

        var (width, viewport) = ViewportSize(gui, scroll);
        var gap = Math.Max(node.Style.Gap.PixelsContribution, 0f);
        var (columns, cellWidth, rowHeight) = IsGrid
            ? GridCells(ui, gap, width)
            : (1, width, ui.StyleFloat("item-height", defaultItemHeight));
        var geometry = new ListGeometry(count, columns, cellWidth, Math.Max(rowHeight, 1f), gap, 0, -1, viewport);
        if (IsGrid && scroll is not { ViewportSize.X: > 0f })
        {
            gui.RequestFrame();
            return geometry;
        }

        var offset = ClampOffset(scroll, Math.Max(0f, (geometry.Rows * geometry.Stride) - gap - viewport));
        var (first, last) = ListBehavior.VisibleRows(offset, viewport, geometry.Stride, geometry.Rows);
        return geometry with { FirstRow = first, LastRow = last };
    }

    /// <summary>Last frame's viewport, or the layout bounds before the first one is known.</summary>
    static (float Width, float Height) ViewportSize(Gui gui, ScrollState? scroll)
    {
        var bounds = gui.LayoutBounds;
        var viewport = scroll?.ViewportSize ?? Vector2.Zero;
        return (viewport.X > 0f ? viewport.X : bounds.W, viewport.Y > 0f ? viewport.Y : bounds.H);
    }

    /// <summary>The vertical scroll offset, pulled back to <paramref name="end"/> if content shrank.</summary>
    static float ClampOffset(ScrollState? scroll, float end)
    {
        if (scroll is null)
        {
            return 0f;
        }

        if (scroll.ScrollOffset.Y > end)
        {
            scroll.ScrollOffset = scroll.ScrollOffset with { Y = end };
        }

        return scroll.ScrollOffset.Y;
    }

    (int Columns, float CellWidth, float RowHeight) GridCells(UiWidgetContext ui, float gap, float width)
    {
        var fixedColumns = FixedColumns;
        var cellWidth = ui.StyleFloat("cell-width", defaultCellWidth);
        var columns = ListBehavior.Columns(fixedColumns, cellWidth, gap, width);
        if (fixedColumns is > 0)
        {
            cellWidth = Math.Max(1f, (width - (gap * (columns - 1))) / columns);
        }

        return (columns, cellWidth, ui.StyleFloat("cell-height", cellWidth));
    }

    /// <summary>The laid-out rows between spacers that stand in for the rows above and below the viewport.</summary>
    void RenderRows(UiWidgetContext ui, IList items, RowContext context)
    {
        var gui = ui.Gui;
        var geometry = context.List.Geometry;
        if (geometry.FirstRow > 0)
        {
            using (gui.Node(1f, (geometry.FirstRow * geometry.Stride) - geometry.Gap).Enter()) { }
        }

        for (var row = geometry.FirstRow; row <= geometry.LastRow; row++)
        {
            if (!IsGrid)
            {
                RenderItem(ui, items, row, context);
                continue;
            }

            using (gui.ItemKey(row))
            using (gui.Node(-1f, geometry.RowHeight).Direction(Axis.Horizontal).Gap(geometry.Gap).Enter())
            {
                var end = Math.Min((row + 1) * geometry.Columns, items.Count);
                for (var index = row * geometry.Columns; index < end; index++)
                {
                    RenderItem(ui, items, index, context);
                }
            }
        }

        var below = geometry.Rows - 1 - geometry.LastRow;
        if (below > 0)
        {
            using (gui.Node(1f, (below * geometry.Stride) - geometry.Gap).Enter()) { }
        }
    }

    /// <summary>
    /// One item: an <c>Item</c> node holding the template with the item in scope. Element state inside it is keyed by
    /// the item's index, so a template's fields and toggles keep their own values as rows scroll in and out.
    /// </summary>
    void RenderItem(UiWidgetContext ui, IList items, int index, RowContext context)
    {
        var gui = ui.Gui;
        var geometry = context.List.Geometry;
        using var itemKey = gui.ItemKey(index);
        var node = gui.StyledNode("Item", null, null, modifiers: index == context.Selected ? UiModifiers.Selected : [],
            disabled: !context.Enabled).Height(geometry.RowHeight);
        if (IsGrid)
        {
            node.Width(geometry.CellWidth);
        }
        else
        {
            node.ExpandWidth();
        }

        using (ui.EnterRow($"{context.Key}[{index}]/", As, items[index]))
        using (node.Enter())
        {
            if (gui.Pass == Pass.Pass2Render)
            {
                context.List.Item(gui, index, context.NodeId, context.Enabled);
            }

            ui.RenderChildren();
        }
    }

    /// <summary>Scrolls the row the cursor moved to into view for the next frame.</summary>
    static void RevealCursor(ListBehavior list, ScrollState? scroll)
    {
        if (list.RevealRow is not { } row || scroll is null)
        {
            return;
        }

        var geometry = list.Geometry;
        var offset = ListBehavior.Reveal(scroll.ScrollOffset.Y, geometry.Viewport, geometry.Stride, geometry.RowHeight,
            row);
        scroll.ScrollOffset = scroll.ScrollOffset with { Y = offset };
        scroll.ClampScrollPosition();
    }
}
