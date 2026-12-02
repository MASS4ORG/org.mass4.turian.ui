namespace Turian.Engine.UI;

/// <summary>
/// A row of a <c>Flyout</c>, <c>ContextMenu</c> or <c>Menu</c>: its <c>text</c> (or inner text), an optional
/// <c>shortcut</c> label, <c>enabled</c> and a <c>checked</c> state that makes it checkable (two-way bindable, flipped when
/// the row runs). Running it raises <c>click</c>; nested <c>MenuItem</c> children form its submenu. It draws nothing of
/// its own: the menu draws it as a <c>MenuItem</c> node, <c>:checked</c> while on.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Menus", Description = "A command row of a menu, with an optional submenu.")]
[UiEvent("click")]
public sealed class MenuItemWidget : UiWidget
{
    /// <summary>The localized text of the row; the element's inner text when the attribute is absent.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <summary>The shortcut label shown at the end of the row, such as <c>Ctrl+S</c>.</summary>
    public string Shortcut { get; set; } = string.Empty;

    /// <summary>Whether the row can be run.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Whether the row is checked; unset makes it a plain command, set makes it checkable.</summary>
    public bool? Checked { get; set; }

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        if (ui.MenuCollector is not { } collector)
        {
            ui.Diagnostic("<MenuItem> draws only inside a <Flyout>, <ContextMenu> or <Menu>");
            return;
        }

        var item = UiMenuItem.Entry(ui, Text, Shortcut, Enabled, ui.Value("checked", Checked));
        collector.Add(item);
        collector.Push(item);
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
