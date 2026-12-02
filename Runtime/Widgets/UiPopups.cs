namespace Turian.Engine.UI;

/// <summary>What a popup element asks of <see cref="UiPopups.Render"/>.</summary>
/// <param name="Open">The authored open flag.</param>
/// <param name="X">The authored screen x of the left edge, or null.</param>
/// <param name="Y">The authored screen y of the top edge, or null.</param>
/// <param name="Title">The localized title; empty draws no title bar.</param>
/// <param name="Modal">Whether a dimming overlay blocks input below the popup.</param>
/// <param name="Centered">Whether an unset position centers the popup from its last laid-out size.</param>
/// <param name="CloseOnOutsidePress">Whether a press outside closes the popup.</param>
/// <param name="CloseOnCancel">Whether Cancel closes the popup.</param>
readonly record struct UiPopupOptions(bool Open, float? X, float? Y, string Title, bool Modal, bool Centered,
    bool CloseOnOutsidePress, bool CloseOnCancel);

/// <summary>
/// What <c>Popup</c>, <c>ModalPopup</c> and <c>Dialog</c> share: the dimming <c>Overlay</c> node that blocks input below
/// them and the part nodes they are made of. The open and dismiss rules come from Guinevere's
/// <see cref="PopupBehavior"/>.
/// </summary>
static class UiPopups
{
    /// <summary>Width assumed for centering a popup before its first layout.</summary>
    const float fallbackWidth = 240f;

    /// <summary>Draws a popup for the current frame and closes it on Cancel or a press outside, when asked to.</summary>
    public static void Render(UiWidgetContext ui, in UiPopupOptions options)
    {
        var gui = ui.Gui;
        var forced = ui.WindowOpenForced;
        var open = ui.Value("open", options.Open) || forced;
        var popup = ui.GetOrAddState<PopupBehavior>("popup");
        popup.CloseOnOutsidePress = options.CloseOnOutsidePress;
        popup.CloseOnCancel = options.CloseOnCancel;
        popup.Sync(open, Position(ui, popup, options));
        if (!popup.IsOpen)
        {
            return;
        }

        var layer = (int)ui.StyleFloat("z-index", UiParts.PopupLayer);
        if (options.Modal)
        {
            RenderOverlay(ui, layer - 1);
        }

        var position = popup.Position;
        var node = ui.Node(
            configure: n => n.Direction(Axis.Vertical).AbsoluteScreen(position.X, position.Y).BlockInput());
        var claims = ui.CancelClaims;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            gui.SetZIndex(layer);
            gui.SetEscapesAncestorClips();
            ui.DrawBackground();
            RenderTitleBar(ui, options.Title);
            using (var scope = gui.EnterFocusNavigationScope($"{ui.Identity}/focus"))
            {
                scope.SetActive();
                using (gui.StyledNode("Content").Enter())
                {
                    ui.RenderChildren();
                }
            }
        }

        var childClaimedCancel = ui.CancelClaims > claims;
        if (options.CloseOnCancel)
        {
            ui.ClaimCancel();
        }

        if (gui.Pass == Pass.Pass2Render && Dismiss(popup, gui, node, childClaimedCancel) && !forced)
        {
            ui.SetValue("open", false);
            ui.Raise("close");
        }
    }

    /// <summary>
    /// Takes the pointer and Cancel in the render pass, once the popup's content has drawn; returns whether the popup
    /// closed. A control inside that owns Cancel keeps the popup open.
    /// </summary>
    static bool Dismiss(PopupBehavior popup, Gui gui, LayoutNode node, bool childClaimedCancel)
    {
        if (node.Rect.W > 0f && popup.RecordSize(new Vector2(node.Rect.W, node.Rect.H), 0.5f))
        {
            gui.RequestFrame();
        }

        var cancelled = !childClaimedCancel && popup.HandleCancel(gui);
        var pressedOutside = popup.DismissOutside(gui, node);
        popup.ConsumeJustOpened();
        return cancelled || pressedOutside;
    }

    /// <summary>
    /// The popup's corner: the authored coordinates, else the centered corner of a popup that centers, else where it was.
    /// It stays on screen once its size is known.
    /// </summary>
    static Vector2 Position(UiWidgetContext ui, PopupBehavior popup, in UiPopupOptions options)
    {
        var bounds = ui.Gui.LayoutBounds;
        var fallback = options.Centered
            ? popup.CenteredPosition(bounds, new Vector2(ui.StyleFloat("width", fallbackWidth), 0f))
            : popup.Position;
        var position = new Vector2(options.X ?? fallback.X, options.Y ?? fallback.Y);
        return popup.HasSize ? OverlayPlacement.Clamp(bounds, position, popup.Size) : position;
    }

    /// <summary>
    /// Draws the <c>Overlay</c> node: as large as the screen, it blocks every press meant for what is behind the popup.
    /// </summary>
    public static void RenderOverlay(UiWidgetContext ui, int layer)
    {
        var gui = ui.Gui;
        var bounds = gui.LayoutBounds;
        var overlay = gui.StyledNode("Overlay", ui.Element.Classes).Width(bounds.W).Height(bounds.H)
            .AbsoluteScreen(bounds.X, bounds.Y).BlockInput();
        using (overlay.Enter())
        {
            gui.SetZIndex(layer);
            gui.SetEscapesAncestorClips();
        }

        ui.TrackPointer(overlay);
    }

    /// <summary>Draws the <c>TitleBar</c> holding the <c>Title</c> text; nothing for an empty title.</summary>
    static void RenderTitleBar(UiWidgetContext ui, string title)
    {
        if (title.Length == 0)
        {
            return;
        }

        var gui = ui.Gui;
        using (gui.StyledNode("TitleBar").Direction(Axis.Horizontal).Enter())
        {
            using (gui.StyledNode(UiParts.Title.Tag).ExpandWidth().Enter())
            {
                ui.DrawLabel(UiParts.Title, title);
            }
        }
    }
}
