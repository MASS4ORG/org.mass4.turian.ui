namespace Turian.Engine.UI;

/// <summary>How an element's width or height is derived by the layout.</summary>
public enum UiSizeKind
{
    /// <summary>A fixed number of pixels.</summary>
    Fixed,
    /// <summary>A share of the space left over in its parent, so the parent's size decides it.</summary>
    Fill,
    /// <summary>Unset or sized from its content, so its children decide it.</summary>
    Fit,
    /// <summary>A percentage of the parent or a rule that combines several of the above.</summary>
    Other,
}

/// <summary>
/// The resolved layout values of one laid-out element, in layout pixels. Read from the node after layout, so they match
/// the rectangle the element was drawn in.
/// </summary>
/// <param name="Padding">Resolved padding inside the element's rectangle.</param>
/// <param name="Margin">Resolved margin outside the element's rectangle.</param>
/// <param name="Gap">Fixed pixel part of the gap between children; a percentage gap is not resolved here.</param>
/// <param name="Direction">The main axis the children flow along.</param>
/// <param name="Width">How the width is derived.</param>
/// <param name="Height">How the height is derived.</param>
/// <param name="GapIsFixed">False when the gap is a percentage or otherwise derived, so <paramref name="Gap"/> is only a part.</param>
/// <param name="IsAbsolute">Whether the element is out of the flow of its siblings.</param>
public readonly record struct UiElementLayout(
    Insets Padding,
    Insets Margin,
    float Gap,
    Axis Direction,
    UiSizeKind Width,
    UiSizeKind Height,
    bool GapIsFixed,
    bool IsAbsolute = false)
{
    /// <summary>Reads the resolved values of a node that has been laid out.</summary>
    /// <param name="node">The element's layout node.</param>
    public static UiElementLayout From(LayoutNode node) => new(
        new Insets(node.PaddingLeftPixels, node.PaddingTopPixels, node.PaddingRightPixels, node.PaddingBottomPixels),
        new Insets(node.MarginLeftPixels, node.MarginTopPixels, node.MarginRightPixels, node.MarginBottomPixels),
        node.Style.Gap.PixelsContribution,
        node.Style.Direction,
        KindOf(node.Style.Width),
        KindOf(node.Style.Height),
        node.Style.Gap.IsPixelsOnly,
        node.Style.IsAbsolute);

    static UiSizeKind KindOf(Size? size)
    {
        if (size is not { } value)
        {
            return UiSizeKind.Fit;
        }

        var percent = float.Abs(value.PercentageContribution) > 0f || float.Abs(value.RatioContribution) > 0f;
        var fit = float.Abs(value.FitContentContribution) > 0f || float.Abs(value.FitLargestContribution) > 0f;
        var expand = float.Abs(value.ExpandContribution) > 0f;
        if (value.IsPixelsOnly)
        {
            return UiSizeKind.Fixed;
        }

        if (expand && !percent && !fit && value.References.IsEmpty)
        {
            return UiSizeKind.Fill;
        }

        return fit && !percent && !expand ? UiSizeKind.Fit : UiSizeKind.Other;
    }
}
