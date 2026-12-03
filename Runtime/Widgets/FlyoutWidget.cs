namespace Turian.Engine.UI;

/// <summary>
/// A menu popup of <c>MenuItem</c> and <c>MenuSeparator</c> children, shown while <c>open</c> (two-way bindable). It
/// hangs below the element <c>anchor</c> names (its <c>name</c> or <c>id:guid</c>), above it when there is no room, else at
/// <c>x</c>, <c>y</c>. The element's rule styles the root panel and <c>Menu</c> the submenus beside it; Cancel, a press
/// outside or running a row closes it, writes <c>open</c> and raises <c>close</c>. The stylesheet sets <c>min-width</c>,
/// <c>z-index</c>, <c>MenuItem { height }</c> and <c>MenuSeparator { height }</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A menu popup anchored to an element.")]
[UiEvent("close")]
public sealed class FlyoutWidget : UiWidget
{
    /// <summary>Whether the menu shows.</summary>
    public bool Open { get; set; }

    /// <summary>The element the menu hangs from: its <c>name</c> or <c>id:guid</c>.</summary>
    public string? Anchor { get; set; }

    /// <summary>The screen x of the menu's left edge when it has no anchor.</summary>
    public float? X { get; set; }

    /// <summary>The screen y of the menu's top edge when it has no anchor.</summary>
    public float? Y { get; set; }

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var forced = ui.WindowOpenForced;
        var open = ui.Value("open", Open) || forced;
        var state = ui.GetOrAddState<UiMenuState>("menu");
        var point = new Vector2(X ?? state.Position.X, Y ?? state.Position.Y);
        var anchor = ui.AnchorRect(Anchor);
        if (open && anchor is null && ui.AnchorResolves(Anchor))
        {
            // The anchor has not been laid out yet: stay hidden for this frame instead of painting at the origin.
            ui.Gui.RequestFrame();
            open = false;
        }

        var placement = new UiMenuPlacement(anchor, point);

        if (UiMenus.RenderPopup(ui, state, open, placement, rightClick: false,
                viaKeyboard: ui.Gui.IsKeyboardDriven) && !forced)
        {
            ui.SetValue("open", false);
            ui.Raise("close");
        }
    }
}
