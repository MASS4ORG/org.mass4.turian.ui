namespace Turian.Engine.UI;

/// <summary>
/// Style sources of the parts overlays draw without an element of their own, and the stacking order they share. A
/// part is styled by the rule of its tag, such as <c>TitleBar</c> or <c>MenuShortcut</c>.
/// </summary>
static class UiParts
{
    /// <summary>Stacking order of popups, flyouts and menus when their style names no <c>z-index</c>; above windows.</summary>
    public const int PopupLayer = 9_000;

    /// <summary>Stacking order of dialogs when their style names no <c>z-index</c>; above popups, below tooltips.</summary>
    public const int DialogLayer = 9_500;

    public static readonly UiElement Title = new() { Tag = "Title" };
    public static readonly UiElement CloseButton = new() { Tag = "CloseButton" };
    public static readonly UiElement MenuItem = new() { Tag = "MenuItem" };
    public static readonly UiElement MenuSeparator = new() { Tag = "MenuSeparator" };
    public static readonly UiElement MenuShortcut = new() { Tag = "MenuShortcut" };
    public static readonly UiElement MenuTitle = new() { Tag = "MenuTitle" };
}
