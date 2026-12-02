namespace Turian.Engine.UI;

/// <summary>
/// A <c>Popup</c> that is always modal and, without <c>x</c> and <c>y</c>, centered on the screen from its last laid-out
/// size. A press outside or Cancel closes it unless switched off; it is drawn and styled like a <c>Popup</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Overlays", Description = "A centered popup that blocks input below it.")]
[UiEvent("close")]
public sealed class ModalPopupWidget : UiWidget
{
    /// <summary>Whether the popup shows.</summary>
    public bool Open { get; set; }

    /// <summary>The screen x of the popup's left edge; centered when unset.</summary>
    public float? X { get; set; }

    /// <summary>The screen y of the popup's top edge; centered when unset.</summary>
    public float? Y { get; set; }

    /// <summary>Whether a press outside the popup closes it.</summary>
    public bool CloseOnOutsidePress { get; set; } = true;

    /// <summary>Whether Cancel closes the popup.</summary>
    public bool CloseOnCancel { get; set; } = true;

    /// <summary>The localized title; empty draws no title bar.</summary>
    [UiText]
    public string Title { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui) => UiPopups.Render(ui,
        new UiPopupOptions(Open, X, Y, Title, Modal: true, Centered: true, CloseOnOutsidePress, CloseOnCancel));
}
