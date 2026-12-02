namespace Turian.Engine.UI;

/// <summary>
/// A floating panel at screen position <c>x</c>, <c>y</c> shown while <c>open</c> (two-way bindable), over everything but
/// tooltips: an optional <c>TitleBar</c> holding the <c>Title</c> (the <c>title</c>) above a <c>Content</c> part holding
/// the children. With <c>modal</c> an <c>Overlay</c> node, styled by its rule and carrying the popup's classes, blocks input
/// below. A press outside (<c>close-on-outside-press</c>) or Cancel (<c>close-on-cancel</c>, unless a control inside owns
/// it) closes the popup, writes <c>open</c> and raises <c>close</c>. The element's rule styles the panel; <c>z-index</c>
/// sets its layer.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Overlays", Description = "A floating panel that closes on Cancel or a press outside.")]
[UiEvent("close")]
public sealed class PopupWidget : UiWidget
{
    /// <summary>Whether the popup shows.</summary>
    public bool Open { get; set; }

    /// <summary>The screen x of the popup's left edge; it keeps its last position when unset.</summary>
    public float? X { get; set; }

    /// <summary>The screen y of the popup's top edge; it keeps its last position when unset.</summary>
    public float? Y { get; set; }

    /// <summary>Whether a dimming overlay blocks input below the popup.</summary>
    public bool Modal { get; set; }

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
        new UiPopupOptions(Open, X, Y, Title, Modal, Centered: false, CloseOnOutsidePress, CloseOnCancel));
}
