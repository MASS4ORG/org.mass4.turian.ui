namespace Turian.Engine.UI;

/// <summary>
/// A menu of <c>MenuItem</c> and <c>MenuSeparator</c> children that opens at the pointer on a right press inside its
/// parent element, or below the parent on the context action while focus is inside it. <c>open</c> is two-way bindable;
/// Cancel, a press outside or running a row closes it, writes <c>open</c> and raises <c>close</c>. It is drawn like a
/// <c>Flyout</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A menu that opens at the pointer on a right press inside its parent.")]
[UiEvent("close")]
public sealed class ContextMenuWidget : UiWidget
{
    /// <summary>Whether the menu shows.</summary>
    public bool Open { get; set; }

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var forced = ui.WindowOpenForced;
        var open = ui.Value("open", Open);
        var state = ui.GetOrAddState<UiMenuState>("menu");
        var viaKeyboard = false;
        if (gui.Pass == Pass.Pass1Build && state.OpenAt is { } at)
        {
            state.OpenAt = null;
            state.Position = at;
            viaKeyboard = state.OpenViaKeyboard;
            ui.SetValue("open", true);
            open = true;
        }

        var placement = new UiMenuPlacement(null, state.Position);
        if (UiMenus.RenderPopup(ui, state, open || forced, placement, rightClick: true, viaKeyboard) && !forced)
        {
            ui.SetValue("open", false);
            ui.Raise("close");
        }

        if (!forced)
        {
            RequestOpen(ui, state);
        }
    }

    /// <summary>Notes where a right press, or the context action, asks the menu to open; it opens at the next build pass.</summary>
    static void RequestOpen(UiWidgetContext ui, UiMenuState state)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        if (gui.Input.IsMouseButtonPressed(MouseButton.Right) && gui.GetInteractable().OnHover())
        {
            state.OpenAt = gui.Input.MousePosition;
            state.OpenViaKeyboard = false;
        }
        else if (gui.IsSemanticActionPressed(SemanticAction.Context) && gui.HasFocusWithin())
        {
            var parent = gui.CurrentNode.LocalToScreen(gui.CurrentNode.Rect);
            state.OpenAt = new Vector2(parent.X, parent.Y + parent.H);
            state.OpenViaKeyboard = true;
        }
    }
}
