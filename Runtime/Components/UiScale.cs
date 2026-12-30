namespace Turian.Engine.UI;

/// <summary>How a screen-space panel's logical size relates to the framebuffer size.</summary>
public enum UiScaleMode
{
    /// <summary>One UI unit is one physical pixel. The panel is exactly the framebuffer size.</summary>
    ConstantPixelSize = 0,

    /// <summary>
    /// The panel keeps a reference resolution and scales with the framebuffer, so layouts made for
    /// one screen size adapt to others. <see cref="UiScreenMatchMode"/> picks how the width and height ratios combine.
    /// </summary>
    ScaleWithScreenSize = 1,

    /// <summary>
    /// A fixed physical size regardless of resolution. Needs display DPI, which the engine does not
    /// surface yet, so this currently behaves like <see cref="ConstantPixelSize"/>.
    /// </summary>
    ConstantPhysicalSize = 2,
}

/// <summary>How <see cref="UiScaleMode.ScaleWithScreenSize"/> turns the two screen-to-reference ratios into one.</summary>
public enum UiScreenMatchMode
{
    /// <summary>A log-space blend of the width and height ratios, weighted by the match value.</summary>
    MatchWidthOrHeight = 0,

    /// <summary>The smaller ratio, so the whole reference area is always visible.</summary>
    Expand = 1,

    /// <summary>The larger ratio, so the screen is always covered and the reference area may be cut.</summary>
    Shrink = 2,
}

/// <summary>
/// Resolves a framebuffer size and a <see cref="UiScaleMode"/> into the pixel size a Guinevere
/// frame is rasterized at and the canvas scale applied before building it.
/// </summary>
public readonly record struct UiScale(int PixelWidth, int PixelHeight, float CanvasScale)
{
    /// <summary>Clamps a width-to-height match weight to 0..1; NaN becomes the even blend.</summary>
    internal static float SanitiseMatch(float match) => float.IsNaN(match) ? 0.5f : Math.Clamp(match, 0f, 1f);

    /// <summary>
    /// Computes the scale for a panel.
    /// </summary>
    /// <param name="framebufferWidth">Target width in physical pixels, greater than zero.</param>
    /// <param name="framebufferHeight">Target height in physical pixels, greater than zero.</param>
    /// <param name="mode">The scaling mode.</param>
    /// <param name="referenceWidth">Reference width for <see cref="UiScaleMode.ScaleWithScreenSize"/>.</param>
    /// <param name="referenceHeight">Reference height for <see cref="UiScaleMode.ScaleWithScreenSize"/>.</param>
    /// <param name="matchMode">How the two ratios combine.</param>
    /// <param name="matchWidthOrHeight">
    /// For <see cref="UiScreenMatchMode.MatchWidthOrHeight"/>: 0 follows the width, 1 the height.
    /// </param>
    public static UiScale Resolve(
        int framebufferWidth,
        int framebufferHeight,
        UiScaleMode mode,
        int referenceWidth = 1920,
        int referenceHeight = 1080,
        UiScreenMatchMode matchMode = UiScreenMatchMode.MatchWidthOrHeight,
        float matchWidthOrHeight = 0.5f)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(framebufferWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(framebufferHeight);

        if (mode != UiScaleMode.ScaleWithScreenSize || referenceWidth <= 0 || referenceHeight <= 0)
        {
            return new UiScale(framebufferWidth, framebufferHeight, 1f);
        }

        var width = (float)framebufferWidth / referenceWidth;
        var height = (float)framebufferHeight / referenceHeight;
        var scale = matchMode switch
        {
            UiScreenMatchMode.Expand => Math.Min(width, height),
            UiScreenMatchMode.Shrink => Math.Max(width, height),
            _ => MathF.Pow(2f, float.Lerp(MathF.Log2(width), MathF.Log2(height), SanitiseMatch(matchWidthOrHeight))),
        };

        return new UiScale(framebufferWidth, framebufferHeight, scale);
    }
}
