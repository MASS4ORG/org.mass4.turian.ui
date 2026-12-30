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

    /// <summary>
    /// The widget decides when it knows; otherwise a visible background or border makes the element painted.
    /// </summary>
    bool IsPainted(Gui gui, UiElement el, UiWidget? widget)
    {
        if (widget?.Paints is { } decided)
        {
            return decided;
        }

        if (UiValue.TryColor(BackgroundValue(el) ?? Style(gui, el, "background-color"), out var background)
            && background.A > 0)
        {
            return true;
        }

        if (UiValue.Url(Style(gui, el, "background-image")) is not null)
        {
            return true;
        }

        return UiValue.TryColor(Style(gui, el, "border-color"), out var border) && border.A > 0
            && (!UiValue.TryFloat(Style(gui, el, "border-width"), out var width) || width > 0f);
    }
}
