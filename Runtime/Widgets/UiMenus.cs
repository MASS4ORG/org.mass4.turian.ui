namespace Turian.Engine.UI;

/// <summary>
/// Where a popup menu goes: below (or above) an anchor element's rect when one is known, else at a point. The panel is
/// kept on screen either way.
/// </summary>
/// <param name="Anchor">The screen rect of the element the menu hangs from, or null.</param>
/// <param name="Point">The screen position used when there is no anchor rect.</param>
readonly record struct UiMenuPlacement(Rect? Anchor, Vector2 Point)
{
    /// <summary>The top-left corner of a panel of <paramref name="size"/> inside <paramref name="bounds"/>.</summary>
    public Vector2 Resolve(Rect bounds, Vector2 size) =>
        Anchor is { } rect
            ? OverlayPlacement.Anchored(bounds, rect, size)
            : OverlayPlacement.Clamp(bounds, Point, size);
}

/// <summary>
/// What the menu hosts (<c>Flyout</c>, <c>ContextMenu</c> and <c>MenuBar</c>) share: gathering the rows their child
/// elements describe and drawing a popup menu while it is open.
/// </summary>
static class UiMenus
{
    /// <summary>
    /// Renders the children of the current element through the menu widgets with a collector set, so each row describes
    /// itself, and returns the top-level rows. Children that are not menu rows are reported and skipped.
    /// </summary>
    /// <param name="ui">The host being rendered.</param>
    /// <param name="bar">Whether the children are the <c>Menu</c> elements of a menu bar rather than rows.</param>
    public static List<UiMenuItem> Collect(UiWidgetContext ui, bool bar)
    {
        var collector = new UiMenuCollector();
        var outer = ui.MenuCollector;
        ui.MenuCollector = collector;
        try
        {
            RenderRows(ui, bar);
        }
        finally
        {
            ui.MenuCollector = outer;
        }

        return collector.Items;
    }

    /// <summary>Renders the children of the current element that belong in its menu; reports the rest once.</summary>
    public static void RenderRows(UiWidgetContext ui, bool bar)
    {
        foreach (var child in ui.Element.Children)
        {
            if (child.Tag == "Tooltip")
            {
                continue;
            }

            if (IsRow(child, bar))
            {
                ui.RenderChild(child);
            }
            else
            {
                ui.Diagnostic(bar
                    ? $"<{ui.Tag}> holds <Menu> elements, not <{child.Tag}>"
                    : $"<{ui.Tag}> holds <MenuItem> and <MenuSeparator> elements, not <{child.Tag}>");
            }
        }
    }

    static bool IsRow(UiElement child, bool bar) => child.Repeat is not null || child.Instance is not null
        || (bar ? child.Tag == "Menu" : child.Tag is "MenuItem" or "MenuSeparator");

    /// <summary>
    /// Draws the menu of the current element while <paramref name="open"/>: the keyboard, the panels and dismissal by
    /// a press outside. A menu that opens <paramref name="viaKeyboard"/> selects its first enabled row. Returns whether
    /// the menu closed itself this frame, by an activated row, Cancel or a press outside.
    /// </summary>
    public static bool RenderPopup(UiWidgetContext ui, UiMenuState state, bool open, UiMenuPlacement placement,
        bool rightClick, bool viaKeyboard)
    {
        var gui = ui.Gui;
        state.Menu.BeginPopupFrame(gui, ui.Identity, open, viaKeyboard);
        if (state.Menu.FrameOpenIndex < 0)
        {
            return false;
        }

        var items = Collect(ui, bar: false);
        if (items.Count == 0)
        {
            return false;
        }

        ui.ClaimCancel();
        var panels = new UiMenuPanels(ui, state, UiMenuPanels.Measure(ui));
        if (gui.Pass == Pass.Pass2Render && state.Menu.HandleKeyboard(gui, items) is UiMenuItem activated)
        {
            UiMenuPanels.Run(state, activated);
        }

        var position = placement.Resolve(gui.LayoutBounds, panels.Size(items));
        state.Position = position;
        using (var scope = gui.EnterFocusNavigationScope($"{ui.Identity}/focus"))
        {
            scope.SetActiveWithoutAutoFocus();
            panels.Render(ui.Element, ui.Identity, items, position, 0);
        }

        if (gui.Pass != Pass.Pass2Render)
        {
            return false;
        }

        state.Menu.DismissOutside(gui, rightClick);
        return state.Menu.OpenIndex < 0;
    }
}
