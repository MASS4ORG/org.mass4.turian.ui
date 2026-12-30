namespace Turian.Engine.UI;

/// <summary>
/// An image resolved from its <c>src</c> (a path or an <c>asset://</c> reference), at its natural size unless a rule,
/// the size attributes or the inline style size it; a gap stands in until it loads.
/// </summary>
/// <remarks>
/// The properties declare the attributes to tools. The widget reads <c>src</c> through
/// <see cref="UiWidgetContext.Image"/>, so a same-named inline style declaration also names an image, and its node
/// reads the size attributes.
/// </remarks>
[PublicAPI]
[UiWidget(Category = "Display", Description = "Shows an image.")]
public sealed class ImageWidget : UiWidget
{
    /// <summary>Side of the gap that stands in for a missing image.</summary>
    const float placeholderSize = 32f;

    /// <summary>The image path or <c>asset://</c> reference.</summary>
    public string Src { get; set; } = string.Empty;

    /// <summary>
    /// Slice insets as one, two or four numbers (<c>all</c>, <c>x,y</c>, <c>left,top,right,bottom</c>); empty draws
    /// stretched.
    /// </summary>
    public string NineSlice { get; set; } = string.Empty;

    /// <summary>The width in pixels; unset leaves it to the stylesheet, else to the image.</summary>
    public float? Width { get; set; }

    /// <summary>The height in pixels; unset leaves it to the stylesheet, else to the image.</summary>
    public float? Height { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var image = ui.Image("src");
        var width = image?.Width ?? placeholderSize;
        var height = image?.Height ?? placeholderSize;

        // The natural size fills only what no rule set; the size attributes and the inline style then override it.
        var node = ui.Node(configure: n =>
        {
            if (n.Style.Width is null)
            {
                n.Width(width);
            }

            if (n.Style.Height is null)
            {
                n.Height(height);
            }
        });

        using (node.Enter())
        {
            ui.ReportBounds(node);
            if (image is not null)
            {
                UiSlices.Draw(ui.Gui, image, node.Rect, UiSlices.FromAttribute(NineSlice));
            }
        }
    }
}
