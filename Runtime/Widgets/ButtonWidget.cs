namespace Turian.Engine.UI;

/// <summary>
/// A styled node with a label: the node paints the box and re-resolves it for <c>:hover</c> and <c>:active</c>, so the
/// whole appearance comes from the document's stylesheet.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A clickable button with a label.")]
[UiEvent("click")]
public sealed class ButtonWidget : UiWidget
{
    /// <summary>The localized label; the element's inner text when the attribute is absent.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var node = ui.Node();
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();

            var clicked = ui.Activate();
            ui.DrawLabel(Text);

            if (clicked)
            {
                ui.Raise("click");
            }
        }
    }
}
