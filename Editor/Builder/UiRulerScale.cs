using System.Globalization;

namespace Turian.Editor.UI;

/// <summary>The tick spacing and tick labels of a canvas ruler, which read in preview pixels whatever the zoom.</summary>
public static class UiRulerScale
{
    /// <summary>The preview distance between ticks: 1, 2 or 5 times a power of ten, the fewest that keeps ticks apart.</summary>
    /// <param name="scale">Screen pixels per preview pixel.</param>
    /// <param name="minSpacing">The least distance between two ticks on screen.</param>
    public static float Step(float scale, float minSpacing)
    {
        if (scale <= 0f || minSpacing <= 0f)
        {
            return 1f;
        }

        var needed = minSpacing / scale;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(needed)));
        foreach (var multiplier in new[] { 1f, 2f, 5f })
        {
            if (multiplier * magnitude >= needed)
            {
                return (float)(multiplier * magnitude);
            }
        }

        return (float)(10 * magnitude);
    }

    /// <summary>The tick positions, in preview pixels, that fall between two preview coordinates.</summary>
    /// <param name="from">The first visible coordinate.</param>
    /// <param name="to">The last visible coordinate.</param>
    /// <param name="step">The distance between ticks, from <see cref="Step"/>.</param>
    public static IEnumerable<float> Ticks(float from, float to, float step)
    {
        if (step <= 0f || to < from)
        {
            yield break;
        }

        for (var index = (long)Math.Ceiling(from / step); index * step <= to; index++)
        {
            yield return index * step;
        }
    }

    /// <summary>The text of a tick.</summary>
    /// <param name="value">The tick's preview coordinate.</param>
    public static string Label(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
