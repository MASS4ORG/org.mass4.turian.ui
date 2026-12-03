namespace Turian.Engine.UI;

/// <summary>The channels a color picker's number fields edit.</summary>
[PublicAPI]
public enum UiColorMode
{
    /// <summary>Red, green and blue.</summary>
    Rgb,

    /// <summary>Hue, saturation and value.</summary>
    Hsv,

    /// <summary>Hue, saturation and lightness.</summary>
    Hsl,
}
