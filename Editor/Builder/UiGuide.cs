using System.Text.Json.Serialization;

namespace Turian.Editor.UI;

/// <summary>Which way a canvas guide runs.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UiGuideAxis
{
    /// <summary>A line across the preview at a height.</summary>
    Horizontal,
    /// <summary>A line down the preview at an x position.</summary>
    Vertical,
}

/// <summary>A guide the user placed on the canvas. It is view state: the document never holds it.</summary>
/// <param name="Axis">Which way the guide runs.</param>
/// <param name="Position">Its coordinate in preview pixels: the y of a horizontal guide, the x of a vertical one.</param>
public readonly record struct UiGuide(UiGuideAxis Axis, float Position);

/// <summary>Snaps a value to the nearest guide or edge close enough to it, as a dragged guide or a resize does.</summary>
public static class UiGuideSnap
{
    /// <summary>The nearest position within the threshold, or the value itself when none is that close.</summary>
    /// <param name="value">The value in preview pixels.</param>
    /// <param name="guides">The positions to snap to, such as guides or element edges.</param>
    /// <param name="thresholdInPreviewPixels">How far a position may be from the value and still capture it.</param>
    public static float Snap(float value, IReadOnlyList<float> guides, float thresholdInPreviewPixels)
    {
        var best = value;
        var bestDistance = float.PositiveInfinity;
        foreach (var guide in guides)
        {
            var distance = Math.Abs(guide - value);
            if (distance <= thresholdInPreviewPixels && distance < bestDistance)
            {
                best = guide;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Snaps the start, center or end of a moving span, whichever is nearest to a position.</summary>
    /// <param name="start">Where the span started before the move.</param>
    /// <param name="length">Its length.</param>
    /// <param name="delta">How far it has moved.</param>
    /// <param name="lines">The positions to snap to.</param>
    /// <param name="threshold">How far a position may be from the span's points and still capture them.</param>
    /// <returns>The adjusted move and the position it snapped to, or null when none was near.</returns>
    public static (float Delta, float? Line) SnapSpan(float start, float length, float delta, IReadOnlyList<float> lines,
        float threshold)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var best = (Delta: delta, Line: (float?)null);
        var bestDistance = threshold;
        foreach (var line in lines)
        {
            foreach (var point in (ReadOnlySpan<float>)[start, start + (length / 2f), start + length])
            {
                var offset = line - (point + delta);
                if (Math.Abs(offset) < bestDistance)
                {
                    best = (delta + offset, line);
                    bestDistance = Math.Abs(offset);
                }
            }
        }

        return best;
    }
}
