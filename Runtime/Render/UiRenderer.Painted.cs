namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    /// <summary>
    /// Like <see cref="ElementBoundsSink"/>, but only for elements that draw something: text, an image, a visible
    /// background or border, or an interactive control. Pure layout containers are not reported. Null by default.
    /// </summary>
    public Action<UiElement, Rect, Rect?>? PaintedBoundsSink { get; set; }

    internal List<LayoutNode> PaintedNodes { get; } = [];
    internal bool TrackPointerBounds { get; set; }

    bool IsPainted(Gui gui, UiElement el)
    {
        switch (el.Tag)
        {
            case "Label":
                return !string.IsNullOrEmpty(ResolveText(el));
            case "Button" or "Image" or "ImageButton" or "TextField" or "Toggle" or "Slider" or "Dropdown"
                or "EnumDropdown" or "ProgressBar" or "Window":
                return true;
        }

        if (UiValue.TryColor(BackgroundValue(el) ?? Style(gui, el, "background-color"), out var background)
            && background.A > 0)
        {
            return true;
        }

        return UiValue.TryColor(Style(gui, el, "border-color"), out var border) && border.A > 0
            && (!UiValue.TryFloat(Style(gui, el, "border-width"), out var width) || width > 0f);
    }
}
