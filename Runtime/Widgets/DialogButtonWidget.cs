namespace Turian.Engine.UI;

/// <summary>
/// A button of a <c>Dialog</c>, drawn in its <c>Footer</c> part: a styled node with a label, like a <c>Button</c>.
/// Activating it raises <c>click</c> and closes the dialog with its <c>result</c>. Outside a dialog it only raises
/// <c>click</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Overlays", Description = "A button that closes its dialog with a result.")]
[UiEvent("click")]
public sealed class DialogButtonWidget : UiWidget
{
    internal const string TagName = "DialogButton";

    /// <summary>The localized label; the element's inner text when the attribute is absent.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <summary>What the dialog's <c>result</c> becomes when this button closes it, such as <c>ok</c> or <c>cancel</c>.</summary>
    public string Result { get; set; } = string.Empty;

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
                ui.DialogScope?.Choose(Result);
            }
        }
    }
}
