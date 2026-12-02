namespace Turian.Engine.UI;

/// <summary>
/// The sizes a menu is measured with. They come from the stylesheet (<c>MenuItem { height }</c>,
/// <c>MenuSeparator { height }</c>, the host's <c>min-width</c> and <c>z-index</c>), so placement and hover hit tests
/// agree with the rows drawn.
/// </summary>
/// <param name="ItemHeight">The height of a row.</param>
/// <param name="SeparatorHeight">The height of a divider.</param>
/// <param name="MinWidth">The narrowest a panel gets.</param>
/// <param name="FontSize">The text size rows are measured with.</param>
/// <param name="Layer">The stacking order of the panels.</param>
readonly record struct UiMenuMetrics(
    float ItemHeight, float SeparatorHeight, float MinWidth, float FontSize, int Layer);

/// <summary>
/// Draws a menu's panels, the root and the cascade of submenus the <see cref="MenuBehavior"/> keeps open, as styled
/// nodes: the panel is a <c>Menu</c> node, each row a <c>MenuItem</c> node (<c>:hover</c>, <c>:focus</c>,
/// <c>:highlighted</c>, <c>:checked</c>, <c>:disabled</c>), with <c>MenuSeparator</c> dividers and a <c>MenuShortcut</c>
/// text.
/// </summary>
sealed class UiMenuPanels(UiWidgetContext ui, UiMenuState state, UiMenuMetrics metrics)
{
    const float defaultItemHeight = 28f;
    const float defaultSeparatorHeight = 9f;
    const float defaultMinWidth = 120f;
    const float rowPadding = 8f;
    const float checkWidth = 18f;
    const float chevronWidth = 20f;
    const float shortcutScale = 0.9f;

    static readonly string[] highlighted = ["highlighted"];
    static readonly string[] checkedRow = ["checked"];
    static readonly string[] highlightedChecked = ["highlighted", "checked"];

    /// <summary>Reads the metrics of the host's menus from its stylesheet.</summary>
    public static UiMenuMetrics Measure(UiWidgetContext ui) => new(
        ui.StyleFloat(UiParts.MenuItem, "height", defaultItemHeight),
        ui.StyleFloat(UiParts.MenuSeparator, "height", defaultSeparatorHeight),
        ui.StyleFloat("min-width", defaultMinWidth),
        ui.FontSize(UiParts.MenuItem),
        (int)ui.StyleFloat("z-index", UiParts.PopupLayer));

    /// <summary>The size of a panel holding <paramref name="items"/>: as wide as its widest row, a row tall each.</summary>
    public Vector2 Size(IReadOnlyList<UiMenuItem> items)
    {
        var hasCheck = HasCheckColumn(items);
        var width = metrics.MinWidth;
        var height = 0f;
        foreach (var item in items)
        {
            height += item.IsSeparator ? metrics.SeparatorHeight : metrics.ItemHeight;
            width = Math.Max(width, RowWidth(item, hasCheck));
        }

        return new Vector2(width, height);
    }

    /// <summary>The width a row needs for its check column, label, submenu arrow and shortcut; 0 for a separator.</summary>
    float RowWidth(UiMenuItem item, bool hasCheck)
    {
        if (item.IsSeparator)
        {
            return 0f;
        }

        var gui = ui.Gui;
        var width = gui.MeasureTextWidth(item.Text, metrics.FontSize) + (rowPadding * 2f)
                    + (hasCheck ? checkWidth : 0f)
                    + (item.HasSubmenu ? chevronWidth : 0f);
        return item.Shortcut.Length > 0
            ? width + gui.MeasureTextWidth(item.Shortcut, metrics.FontSize * shortcutScale) + rowPadding
            : width;
    }

    /// <summary>
    /// Draws the panel of <paramref name="items"/> at <paramref name="position"/> (kept on screen) and, beside it, the
    /// submenu the behavior has open. The panel at depth 0 is the <paramref name="root"/> element's own node.
    /// </summary>
    /// <param name="root">The element that styles the panel at depth 0 and the classes of the submenus.</param>
    /// <param name="baseId">The id of the menu in the behavior's state.</param>
    /// <param name="items">The rows of the panel.</param>
    /// <param name="position">The screen position of the panel's top-left corner.</param>
    /// <param name="depth">How many panels the cascade holds before this one.</param>
    public void Render(UiElement root, string baseId, IReadOnlyList<UiMenuItem> items, Vector2 position, int depth)
    {
        var gui = ui.Gui;
        var size = Size(items);
        var at = OverlayPlacement.Clamp(gui.LayoutBounds, position, size);
        var rect = new Rect(at.X, at.Y, size.X, size.Y);
        state.Menu.AddSubmenuRect(rect);
        var hovered = MenuBehavior.HoveredRow(items, rect, gui.LocalMousePosition, metrics.ItemHeight,
            metrics.SeparatorHeight);
        var open = state.Menu.ResolveBranch(gui, baseId, items, rect, hovered, depth);

        var node = depth == 0
            ? ui.NodeFor(root, attributeSize: false, configure: n => n.AbsoluteScreen(at.X, at.Y).BlockInput())
            : gui.StyledNode("Menu", root.Classes).AbsoluteScreen(at.X, at.Y).BlockInput();
        node.Width(size.X).Height(size.Y);
        var hasCheck = HasCheckColumn(items);
        using (node.Enter())
        {
            ui.ReportBounds(root, node, tracksPointer: true);
            gui.SetZIndex(metrics.Layer);
            gui.SetEscapesAncestorClips();
            if (depth == 0 && ReferenceEquals(root, ui.Element))
            {
                ui.DrawBackground();
            }

            for (var i = 0; i < items.Count; i++)
            {
                RenderRow(items, i, size.X, hasCheck, depth);
            }
        }

        if (open >= 0 && items[open].HasSubmenu)
        {
            var submenu = items[open].Submenu;
            var offset = MenuBehavior.RowOffset(items, open, metrics.ItemHeight, metrics.SeparatorHeight);
            var beside = OverlayPlacement.Beside(gui.LayoutBounds, rect, offset, Size(submenu).X);
            Render(root, $"{baseId}/{items[open].Key}", submenu, beside, depth + 1);
        }
    }

    static bool HasCheckColumn(IReadOnlyList<UiMenuItem> items)
    {
        foreach (var item in items)
        {
            if (item.Checked is not null)
            {
                return true;
            }
        }

        return false;
    }

    void RenderRow(IReadOnlyList<UiMenuItem> items, int index, float width, bool hasCheck, int depth)
    {
        var gui = ui.Gui;
        var item = items[index];
        var element = item.Element;
        var selected = state.Menu.IsRowSelected(depth, index);
        var modifiers = (selected, item.Checked == true) switch
        {
            (true, true) => highlightedChecked,
            (true, false) => highlighted,
            (false, true) => checkedRow,
            _ => [],
        };
        var padded = !item.IsSeparator && ui.Style(element, "padding").Length == 0;
        var height = item.IsSeparator ? metrics.SeparatorHeight : metrics.ItemHeight;
        var node = ui.NodeFor(element, modifiers: modifiers, disabled: !item.IsEnabled, attributeSize: false,
            configure: n =>
            {
                n.Width(width).Height(height).Direction(Axis.Horizontal).AlignContentY(0.5f);
                if (padded)
                {
                    n.Padding(rowPadding, 0f);
                }
            });

        using (node.Enter())
        {
            ui.ReportBounds(element, node, tracksPointer: false);
            if (item.IsSeparator)
            {
                return;
            }

            if (gui.Pass == Pass.Pass2Render)
            {
                HandleRow(item, depth, index);
            }

            RenderContent(item, hasCheck);
        }
    }

    /// <summary>Registers the row for focus and applies the pointer to it in the render pass.</summary>
    void HandleRow(UiMenuItem item, int depth, int index)
    {
        var gui = ui.Gui;
        gui.RegisterFocusable(canReceiveFocus: item.IsEnabled, isInteractable: true, claimsArrowKeys: true);
        if (state.Menu.IsKeyboardTarget(depth, index))
        {
            gui.RequestFocus(FocusReason.Keyboard);
        }

        if (gui.GetInteractable().OnClick() && state.Menu.Activate(item, depth, index))
        {
            Run(state, item);
        }
    }

    /// <summary>Runs a leaf row the pointer or Accept activated and closes every menu.</summary>
    public static void Run(UiMenuState state, UiMenuItem item)
    {
        item.Run();
        state.Menu.Complete();
    }

    void RenderContent(UiMenuItem item, bool hasCheck)
    {
        var gui = ui.Gui;
        if (hasCheck)
        {
            RenderCheckColumn(item);
        }

        ui.DrawLabel(item.Element, item.Text);
        gui.Node().Expand();
        RenderTrailing(item);
    }

    /// <summary>The column that holds a check mark for checked rows.</summary>
    void RenderCheckColumn(UiMenuItem item)
    {
        var gui = ui.Gui;
        using (gui.Node(checkWidth, -1f).Enter())
        {
            if (gui.Pass == Pass.Pass2Render && item.Checked == true)
            {
                DrawCheck(gui, Ink(item.Element));
            }
        }
    }

    /// <summary>The arrow of a submenu row, or the shortcut of a leaf row.</summary>
    void RenderTrailing(UiMenuItem item)
    {
        var gui = ui.Gui;
        if (!item.HasSubmenu)
        {
            if (item.Shortcut.Length > 0)
            {
                ui.DrawLabel(UiParts.MenuShortcut, item.Shortcut);
            }

            return;
        }

        using (gui.Node(chevronWidth, -1f).Enter())
        {
            if (gui.Pass == Pass.Pass2Render)
            {
                DrawChevron(gui, Ink(item.Element));
            }
        }
    }

    GuiColor Ink(UiElement element) =>
        UiValue.TryColor(ui.Style(element, "color"), out var color) ? color : GuiColor.White;

    static void DrawCheck(Gui gui, GuiColor ink)
    {
        var rect = gui.CurrentNode.Rect;
        var center = new Vector2(rect.X + (rect.W * 0.5f), rect.Y + (rect.H * 0.5f));
        var corner = center + new Vector2(-1f, 4f);
        gui.DrawLine(center + new Vector2(-5f, 0f), corner, ink, 1.5f);
        gui.DrawLine(corner, center + new Vector2(5f, -5f), ink, 1.5f);
    }

    static void DrawChevron(Gui gui, GuiColor ink)
    {
        var rect = gui.CurrentNode.Rect;
        var center = new Vector2(rect.X + (rect.W * 0.5f), rect.Y + (rect.H * 0.5f));
        var tip = center + new Vector2(2f, 0f);
        gui.DrawLine(center + new Vector2(-2f, -4f), tip, ink, 1.5f);
        gui.DrawLine(tip, center + new Vector2(-2f, 4f), ink, 1.5f);
    }
}
