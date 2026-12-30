namespace Turian.Engine.UI;

/// <summary>
/// The two spellings of nine-slice insets, in source pixels: the <c>nine-slice</c> attribute lists left, top, right and
/// bottom, and the <c>background-slice</c> style lists top, right, bottom and left, as a style sheet does.
/// </summary>
public static class UiSlices
{
    /// <summary>Reads one, two or four numbers: <c>all</c>, <c>x,y</c> or <c>left,top,right,bottom</c>.</summary>
    /// <param name="text">The attribute's text.</param>
    /// <returns>The insets, or null when the text has none.</returns>
    public static Insets? FromAttribute(string? text) => Numbers(text) switch
    {
        [var all] => new Insets(all),
        [var x, var y] => new Insets(x, y),
        [var left, var top, var right, var bottom] => new Insets(left, top, right, bottom),
        _ => null,
    };

    /// <summary>Reads one to four numbers in the order of a style sheet: top, right, bottom and left.</summary>
    /// <param name="text">The declaration's value.</param>
    /// <returns>The insets, or null when the text has none.</returns>
    public static Insets? FromStyle(string? text) => Numbers(text) switch
    {
        [var all] => new Insets(all),
        [var y, var x] => new Insets(x, y),
        [var top, var x, var bottom] => new Insets(x, top, x, bottom),
        [var top, var right, var bottom, var left] => new Insets(left, top, right, bottom),
        _ => null,
    };

    /// <summary>The insets in whole pixels as the <c>nine-slice</c> attribute.</summary>
    /// <param name="insets">The insets.</param>
    public static string ToAttribute(Insets insets) => string.Create(CultureInfo.InvariantCulture,
        $"{insets.Left:0},{insets.Top:0},{insets.Right:0},{insets.Bottom:0}");

    /// <summary>The insets in whole pixels as the <c>background-slice</c> style.</summary>
    /// <param name="insets">The insets.</param>
    public static string ToStyle(Insets insets) => string.Create(CultureInfo.InvariantCulture,
        $"{insets.Top:0} {insets.Right:0} {insets.Bottom:0} {insets.Left:0}");

    internal static void Draw(Gui gui, SKImage image, Rect rect, Insets? insets)
    {
        if (insets is { } border)
        {
            gui.DrawImageNineSlice(image, rect, border);
        }
        else
        {
            gui.DrawImage(image, rect);
        }
    }

    // Text that is no number counts as 0, so one bad value does not lose the others.
    static float[] Numbers(string? text) =>
    [
        .. (text ?? string.Empty)
            .Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static part => part != "none")
            .Select(static part => UiValue.TryFloat(part, out var number) ? number : 0f),
    ];
}
