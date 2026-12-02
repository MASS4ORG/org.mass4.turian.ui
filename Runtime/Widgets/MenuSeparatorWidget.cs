namespace Turian.Engine.UI;

/// <summary>
/// A divider between the rows of a <c>Flyout</c>, <c>ContextMenu</c> or <c>Menu</c>. It draws nothing of its own: the
/// menu draws it as a <c>MenuSeparator</c> node whose <c>height</c> the stylesheet sets.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A divider between menu rows.")]
public sealed class MenuSeparatorWidget : UiWidget
{
    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        if (ui.MenuCollector is not { } collector)
        {
            ui.Diagnostic("<MenuSeparator> draws only inside a <Flyout>, <ContextMenu> or <Menu>");
            return;
        }

        collector.Add(UiMenuItem.Separator(ui));
    }
}
