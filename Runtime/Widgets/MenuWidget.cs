namespace Turian.Engine.UI;

/// <summary>
/// A top-level menu of a <c>MenuBar</c>: its <c>title</c> shows in the bar as a <c>MenuTitle</c> node (<c>:open</c>) and
/// its <c>MenuItem</c> and <c>MenuSeparator</c> children drop down below it in a <c>Menu</c> panel. It draws nothing of its
/// own outside a menu bar.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A titled menu of a menu bar.")]
public sealed class MenuWidget : UiWidget
{
    /// <summary>The localized title shown in the menu bar.</summary>
    [UiText]
    public string Title { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        if (ui.MenuCollector is not { } collector)
        {
            ui.Diagnostic("<Menu> draws only inside a <MenuBar>");
            return;
        }

        var menu = UiMenuItem.Entry(ui, Title, string.Empty, enabled: true, isChecked: null);
        collector.Add(menu);
        collector.Push(menu);
        try
        {
            UiMenus.RenderRows(ui, bar: false);
        }
        finally
        {
            collector.Pop();
        }
    }
}
