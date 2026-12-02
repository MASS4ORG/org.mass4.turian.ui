namespace Turian.Engine.UI;

/// <summary>
/// An image resolved from its <c>src</c> (a path or an <c>asset://</c> reference); a gap of the same size stands in
/// until it loads. The property declares the attribute to tools; the widget reads it through
/// <see cref="UiWidgetContext.Image"/>, so an inline style declaration of the same name also works.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Display", Description = "Shows an image.")]
public sealed class ImageWidget : UiWidget
{
    /// <summary>The image path or <c>asset://</c> reference.</summary>
    public string Src { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var image = ui.Image("src");
        UiValue.TryLength(ui.Style("width"), out var w, out _);
        UiValue.TryLength(ui.Style("height"), out var h, out _);

        if (image is not null)
        {
            ui.ReportBounds(ui.Gui.Image(image, w > 0 ? w : -1, h > 0 ? h : -1));
            return;
        }

        var placeholder = ui.Gui.Node(w > 0 ? w : 32, h > 0 ? h : 32);
        using (placeholder.Enter()) { }
        ui.ReportBounds(placeholder);
    }
}
