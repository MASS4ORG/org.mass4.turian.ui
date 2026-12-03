namespace Turian.Engine.UI;

/// <summary>
/// A horizontal bar of <c>Menu</c> children. Each title is a <c>MenuTitle</c> node (<c>:open</c>, <c>:focus</c>); pressing
/// or accepting one drops its menu below it, and hovering another title switches to it while a menu is open. Inside a
/// menu the arrow keys, D-pad and Accept move through rows and submenus, Cancel or a press outside closes it. The element's
/// rule styles the bar, <c>Menu</c> the drop-down panels; <c>min-width</c>, <c>z-index</c>, <c>MenuItem { height }</c> and
/// <c>MenuSeparator { height }</c> size them.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A bar of titled drop-down menus.")]
public sealed class MenuBarWidget : UiWidget
{
    const float titlePadding = 10f;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var state = ui.GetOrAddState<UiMenuState>("menu");
        var menus = UiMenus.Collect(ui, bar: true);
        var forced = menus.FindIndex(menu => ui.IsForcedOpen(menu.Element));
        if (forced >= 0 && gui.Pass == Pass.Pass1Build)
        {
            state.Menu.OpenIndex = forced;
        }

        if (state.Menu.OpenIndex >= menus.Count)
        {
            state.Menu.OpenIndex = -1;
        }

        if (gui.Pass == Pass.Pass1Build)
        {
            state.Menu.BeginFrame(gui, ui.Identity);
        }

        var bar = ui.Node(configure: static n => n.Direction(Axis.Horizontal));
        using (bar.Enter())
        {
            ui.ReportBounds(bar);
            ui.DrawBackground();
            if (gui.Pass == Pass.Pass2Render)
            {
                state.Menu.BarRect = bar.Rect;
            }

            state.Menu.SyncTitles(menus.Count);
            for (var i = 0; i < menus.Count; i++)
            {
                RenderTitle(ui, state, menus[i], i);
            }
        }

        RenderOpenMenu(ui, state, menus);
        state.Menu.DismissBarOutside(gui);
    }

    static void RenderTitle(UiWidgetContext ui, UiMenuState state, UiMenuItem menu, int index)
    {
        var gui = ui.Gui;
        var element = menu.Element;
        var open = state.Menu.FrameOpenIndex == index;
        var padded = ui.Style(UiParts.MenuTitle, "padding").Length == 0;
        var node = gui.StyledNode(UiParts.MenuTitle.Tag, element.Classes, element.Name,
            modifiers: open ? UiModifiers.Open : []);
        node.AlignContentY(0.5f);
        if (padded)
        {
            node.Padding(titlePadding, 0f);
        }

        using (node.Enter())
        {
            ui.ReportBounds(element, node, tracksPointer: true);
            if (gui.Pass == Pass.Pass2Render)
            {
                HandleTitle(gui, state, node, index);
            }

            ui.DrawLabel(UiParts.MenuTitle, menu.Text);
        }
    }

    /// <summary>Records where the title was laid out and applies the pointer and Accept to it in the render pass.</summary>
    static void HandleTitle(Gui gui, UiMenuState state, LayoutNode node, int index)
    {
        state.Menu.RecordTitle(index, node.Rect);
        gui.RegisterFocusable(canReceiveFocus: true, isInteractable: true);
        var interactable = gui.GetInteractable();
        var hovered = interactable.OnHover();
        var clicked = interactable.OnClick();
        if (clicked)
        {
            gui.RequestFocus(FocusReason.Mouse);
        }

        state.Menu.UpdateTitle(index, hovered, clicked || (gui.HasFocus() && gui.IsAcceptPressed),
            viaKeyboard: !clicked);
    }

    static void RenderOpenMenu(UiWidgetContext ui, UiMenuState state, List<UiMenuItem> menus)
    {
        var gui = ui.Gui;
        if (OpenMenu(state, menus) is not { } menu || DropdownAnchor(state) is not { } anchor)
        {
            return;
        }

        ui.ClaimCancel();
        var panels = new UiMenuPanels(ui, state, UiMenuPanels.Measure(ui));
        if (gui.Pass == Pass.Pass2Render && state.Menu.HandleKeyboard(gui, menu.Submenu) is UiMenuItem activated)
        {
            UiMenuPanels.Run(state, activated);
        }

        using var scope = gui.EnterFocusNavigationScope($"{ui.Identity}/focus");
        scope.SetActiveWithoutAutoFocus();
        panels.Render(menu.Element, menu.Key, menu.Submenu, new Vector2(anchor.X, anchor.Y + anchor.H), 0);
    }

    /// <summary>The menu the bar had open at the start of the frame, or null when none or it has no rows.</summary>
    static UiMenuItem? OpenMenu(UiMenuState state, List<UiMenuItem> menus)
    {
        var index = state.Menu.FrameOpenIndex;
        return index >= 0 && index < menus.Count && menus[index].Submenu.Count > 0 ? menus[index] : null;
    }

    /// <summary>The rect the open menu hangs below: its title's, else the bar's; null while neither has a size.</summary>
    static Rect? DropdownAnchor(UiMenuState state)
    {
        var menu = state.Menu;
        var anchor = menu.FrameTitleRect(menu.FrameOpenIndex) is { W: > 0f, H: > 0f } title ? title : menu.FrameBarRect;
        return anchor.W > 0f && anchor.H > 0f ? anchor : null;
    }
}
