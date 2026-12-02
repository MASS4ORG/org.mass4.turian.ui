namespace Turian.Engine.UI;

/// <summary>
/// The plain container: a styled node with a background that lays out its children. Elements whose tag no widget
/// claims render as one.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "A container that lays out its children.")]
public sealed class VisualElementWidget : UiWidget
{
    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui) => Draw(ui);

    /// <summary>Draws the element as a container; a widget that cannot draw itself falls back to it.</summary>
    internal static void Draw(UiWidgetContext ui)
    {
        var node = ui.Node(attributeSize: false);
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            ui.RegisterNavigation(defaultFocusable: false);
            ui.RenderChildren();
        }
    }
}
