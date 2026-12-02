namespace Turian.Engine.UI;

/// <summary>
/// Look-free dialog behavior for one dialog: the open and dismiss rules of <see cref="PopupBehavior"/> plus dragging the
/// title bar, which moves the dialog away from the center until it closes. Kept in the brick because the drag state
/// belongs to the element, not to Guinevere core.
/// </summary>
sealed class DialogBehavior
{
    Vector2 dragStart;

    /// <summary>The open flag, the opening-press guard and the laid-out size of the dialog.</summary>
    public PopupBehavior Popup { get; } = new();

    /// <summary>How far the dialog was dragged from the center.</summary>
    public Vector2 Offset { get; private set; }

    /// <summary>Whether the title bar is being dragged.</summary>
    public bool Dragging { get; private set; }

    /// <summary>Centers the dialog again, as when it opens.</summary>
    public void Recenter()
    {
        Offset = Vector2.Zero;
        Dragging = false;
    }

    /// <summary>
    /// Drags the dialog by its title bar in the render pass; the current node is the title bar. A press that starts on
    /// <paramref name="closeHovered"/> (the close button) does not start a drag.
    /// </summary>
    public void TitleBar(Gui gui, bool closeHovered, bool draggable)
    {
        if (!draggable || (!Dragging && closeHovered) || !gui.GetInteractable().OnDrag(out var drag))
        {
            Dragging = false;
            return;
        }

        if (!Dragging)
        {
            Dragging = true;
            dragStart = Offset;
        }

        Offset = dragStart + drag.CurrentPosition - drag.Origin;
    }
}

/// <summary>
/// The result a dialog's buttons ask for while the dialog renders them: a button that is activated records its result
/// here and the dialog closes with it once its content is drawn.
/// </summary>
sealed class UiDialogScope
{
    /// <summary>Whether a button asked to close the dialog this pass.</summary>
    public bool Requested { get; private set; }

    /// <summary>The result of the button that asked to close, or empty.</summary>
    public string Result { get; private set; } = string.Empty;

    /// <summary>Records that a button with <paramref name="result"/> was activated.</summary>
    public void Choose(string result)
    {
        Requested = true;
        Result = result;
    }
}
