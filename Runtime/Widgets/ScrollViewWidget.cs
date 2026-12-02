namespace Turian.Engine.UI;

/// <summary>A container that scrolls its children vertically and clips them to its box.</summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "A container that scrolls its children.")]
public sealed class ScrollViewWidget : UiWidget
{
    /// <inheritdoc/>
    protected internal override bool TracksPointer => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var node = ui.Node(attributeSize: false);
        using (node.Enter())
        {
            ui.ReportBounds(node);
            gui.ScrollY();
            gui.ClipContent();
            ui.DrawBackground();
            using (ui.Clip(node))
            {
                ui.RenderChildren();
            }
        }
    }
}
