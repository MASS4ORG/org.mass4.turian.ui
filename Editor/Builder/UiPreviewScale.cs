namespace Turian.Editor.UI;

/// <summary>
/// How the preview scales the document to the previewed screen, as the panel that shows it in a game would. These are
/// the choices of <see cref="UiScaleMode"/> and <see cref="UiScreenMatchMode"/> that matter for a design.
/// </summary>
public enum UiPreviewScaling
{
    /// <summary>One unit is one screen pixel, so a larger screen shows more room.</summary>
    FixedPixels,
    /// <summary>Scales with the screen's width.</summary>
    MatchWidth,
    /// <summary>Scales with the screen's height.</summary>
    MatchHeight,
    /// <summary>Scales with both, half each.</summary>
    MatchBoth,
    /// <summary>Scales so that the whole reference area stays visible.</summary>
    Expand,
    /// <summary>Scales so that the reference area covers the screen.</summary>
    Shrink,
}

/// <summary>Turns a <see cref="UiPreviewScaling"/> into the scale the runtime would use.</summary>
public static class UiPreviewScale
{
    /// <summary>Screen pixels per unit of the document.</summary>
    /// <param name="scaling">How the document scales.</param>
    /// <param name="width">Screen width in pixels.</param>
    /// <param name="height">Screen height in pixels.</param>
    /// <param name="referenceWidth">The width the document is designed for.</param>
    /// <param name="referenceHeight">The height the document is designed for.</param>
    public static float Resolve(UiPreviewScaling scaling, int width, int height, int referenceWidth, int referenceHeight)
    {
        if (scaling == UiPreviewScaling.FixedPixels)
        {
            return 1f;
        }

        var match = scaling switch
        {
            UiPreviewScaling.Expand => UiScreenMatchMode.Expand,
            UiPreviewScaling.Shrink => UiScreenMatchMode.Shrink,
            _ => UiScreenMatchMode.MatchWidthOrHeight,
        };
        var weight = scaling switch
        {
            UiPreviewScaling.MatchWidth => 0f,
            UiPreviewScaling.MatchHeight => 1f,
            _ => 0.5f,
        };
        return UiScale.Resolve(width, height, UiScaleMode.ScaleWithScreenSize, referenceWidth, referenceHeight, match,
            weight).CanvasScale;
    }

    /// <summary>The name the canvas shows for a choice.</summary>
    /// <param name="scaling">The choice.</param>
    public static string Label(UiPreviewScaling scaling) => scaling switch
    {
        UiPreviewScaling.FixedPixels => "Fixed pixels",
        UiPreviewScaling.MatchWidth => "Scale by width",
        UiPreviewScaling.MatchHeight => "Scale by height",
        UiPreviewScaling.MatchBoth => "Scale by both",
        UiPreviewScaling.Expand => "Fit reference",
        UiPreviewScaling.Shrink => "Fill screen",
        _ => scaling.ToString(),
    };
}
