namespace Turian.Engine.UI;

/// <summary>
/// A modal window centered on the screen while <c>open</c> (two-way bindable), above a dimming <c>Overlay</c> that blocks
/// all input below it. A <c>TitleBar</c> holds the <c>Title</c> (the <c>title</c>) and, with <c>show-close-button</c>, a
/// <c>CloseButton</c> (its <c>close-text</c>); with <c>draggable</c> the title bar moves the dialog until it closes. The
/// children fill a <c>Content</c> part, and <c>DialogButton</c> children a <c>Footer</c> part below it. Closing writes
/// <c>open</c> false and the closing button's <c>result</c> (empty when dismissed by the close button, Cancel or a press
/// outside) to the two-way bindable <c>result</c>, then raises <c>close</c>. Cancel closes it (<c>close-on-cancel</c>)
/// unless a control inside owns it; a press outside does only with <c>close-on-outside-press</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Overlays", Description = "A centered modal window with a title bar and result buttons.")]
[UiEvent("close")]
public sealed class DialogWidget : UiWidget
{
    /// <summary>Whether the dialog shows.</summary>
    public bool Open { get; set; }

    /// <summary>The localized title.</summary>
    [UiText]
    public string Title { get; set; } = string.Empty;

    /// <summary>Whether the title bar has a close button.</summary>
    public bool ShowCloseButton { get; set; } = true;

    /// <summary>The close button's text.</summary>
    public string CloseText { get; set; } = "×";

    /// <summary>Whether dragging the title bar moves the dialog.</summary>
    public bool Draggable { get; set; } = true;

    /// <summary>Whether Cancel closes the dialog.</summary>
    public bool CloseOnCancel { get; set; } = true;

    /// <summary>Whether a press on the overlay outside the dialog closes it.</summary>
    public bool CloseOnOutsidePress { get; set; }

    /// <summary>The result of the last close: the closing button's <c>result</c>, or empty when it was dismissed.</summary>
    public string Result { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var forced = ui.WindowOpenForced;
        var open = ui.Value("open", Open) || forced;
        ui.Value("result", Result);
        var dialog = ui.GetOrAddState<DialogBehavior>("dialog");
        if (!Sync(dialog, open))
        {
            return;
        }

        var layer = (int)ui.StyleFloat("z-index", UiParts.DialogLayer);
        UiPopups.RenderOverlay(ui, layer);
        var position = Place(ui, dialog);
        var node = ui.Node(
            configure: n => n.Direction(Axis.Vertical).AbsoluteScreen(position.X, position.Y).BlockInput());

        var claims = ui.CancelClaims;
        var (closeClicked, scope) = Draw(ui, dialog, node, layer);
        var childClaimedCancel = ui.CancelClaims > claims;
        if (CloseOnCancel)
        {
            ui.ClaimCancel();
        }

        var dismissed = gui.Pass == Pass.Pass2Render
                        && Dismiss(dialog.Popup, gui, node, childClaimedCancel, closeClicked || scope.Requested);
        if (dismissed && !forced)
        {
            ui.SetValue("open", false);
            ui.SetValue("result", scope.Result);
            ui.Raise("close");
        }
    }

    /// <summary>Applies the dialog's closing rules and the requested state; returns whether it shows.</summary>
    bool Sync(DialogBehavior dialog, bool open)
    {
        var popup = dialog.Popup;
        popup.CloseOnCancel = CloseOnCancel;
        popup.CloseOnOutsidePress = CloseOnOutsidePress;
        popup.Sync(open);
        if (!popup.IsOpen || popup.JustOpened)
        {
            dialog.Recenter();
        }

        return popup.IsOpen;
    }

    /// <summary>The top-left corner of the dialog: centered, moved by dragging and kept on screen.</summary>
    static Vector2 Place(UiWidgetContext ui, DialogBehavior dialog)
    {
        var bounds = ui.Gui.LayoutBounds;
        var popup = dialog.Popup;
        var size = popup.HasSize ? popup.Size : new Vector2(ui.StyleFloat("width", fallbackWidth), 0f);
        return OverlayPlacement.Clamp(bounds, OverlayPlacement.Center(bounds, size) + dialog.Offset, size);
    }

    /// <summary>Draws the dialog node with its parts; returns whether the close button was pressed and the result scope.</summary>
    (bool CloseClicked, UiDialogScope Scope) Draw(UiWidgetContext ui, DialogBehavior dialog, LayoutNode node, int layer)
    {
        var gui = ui.Gui;
        var scope = new UiDialogScope();
        var outerScope = ui.DialogScope;
        ui.DialogScope = scope;
        var closeClicked = false;
        try
        {
            using (node.Enter())
            {
                ui.ReportBounds(node);
                gui.SetZIndex(layer + 1);
                gui.SetEscapesAncestorClips();
                ui.DrawBackground();
                closeClicked = RenderTitleBar(ui, dialog);
                RenderBody(ui);
            }
        }
        finally
        {
            ui.DialogScope = outerScope;
        }

        return (closeClicked, scope);
    }

    /// <summary>Width assumed for centering a dialog before its first layout.</summary>
    const float fallbackWidth = 320f;

    /// <summary>Takes the pointer and Cancel in the render pass once the dialog is drawn; returns whether it closed.</summary>
    static bool Dismiss(PopupBehavior popup, Gui gui, LayoutNode node, bool childClaimedCancel, bool chosen)
    {
        if (node.Rect.W > 0f && popup.RecordSize(new Vector2(node.Rect.W, node.Rect.H), 0.5f))
        {
            gui.RequestFrame();
        }

        var cancelled = !childClaimedCancel && popup.HandleCancel(gui);
        var pressedOutside = popup.DismissOutside(gui, node);
        popup.ConsumeJustOpened();
        if (chosen)
        {
            popup.Close();
        }

        return cancelled || pressedOutside || chosen;
    }

    /// <summary>The title bar with its close button; returns whether the button was pressed.</summary>
    bool RenderTitleBar(UiWidgetContext ui, DialogBehavior dialog)
    {
        var gui = ui.Gui;
        var closeHovered = false;
        var closeClicked = false;
        using (gui.StyledNode("TitleBar").Direction(Axis.Horizontal).Enter())
        {
            using (gui.StyledNode(UiParts.Title.Tag).ExpandWidth().Enter())
            {
                ui.DrawLabel(UiParts.Title, Title);
            }

            if (ShowCloseButton)
            {
                using (gui.StyledNode(UiParts.CloseButton.Tag).Enter())
                {
                    ui.DrawLabel(UiParts.CloseButton, CloseText);
                    if (gui.Pass == Pass.Pass2Render)
                    {
                        var interactable = gui.GetInteractable();
                        closeClicked = interactable.OnClick();
                        closeHovered = interactable.OnHover();
                    }
                }
            }

            if (gui.Pass == Pass.Pass2Render)
            {
                dialog.TitleBar(gui, closeHovered, Draggable);
            }
        }

        return closeClicked;
    }

    /// <summary>The children in the <c>Content</c> part, and the <c>DialogButton</c> children in the <c>Footer</c> part.</summary>
    static void RenderBody(UiWidgetContext ui)
    {
        using var focus = ui.Gui.EnterFocusNavigationScope($"{ui.Identity}/focus");
        focus.SetActive();
        RenderPart(ui, "Content", buttons: false);
        if (ui.Element.Children.Exists(static child => IsButton(child)))
        {
            RenderPart(ui, "Footer", buttons: true);
        }
    }

    static bool IsButton(UiElement child) => child.Tag == DialogButtonWidget.TagName;

    /// <summary>Renders the buttons, or everything else, into a styled part; the footer lays its buttons in a row.</summary>
    static void RenderPart(UiWidgetContext ui, string part, bool buttons)
    {
        var node = ui.Gui.StyledNode(part);
        using (buttons ? node.Direction(Axis.Horizontal).Enter() : node.Enter())
        {
            foreach (var child in ui.Element.Children.Where(child => IsButton(child) == buttons))
            {
                ui.RenderChild(child);
            }
        }
    }
}
