namespace Turian.Editor.UI;

/// <summary>A laid-out child's rectangle and its resolved margin, which decide the space between it and its neighbours.</summary>
/// <param name="Rect">The rectangle the child was drawn in, in preview pixels.</param>
/// <param name="Margin">The child's resolved margin.</param>
public readonly record struct UiLayoutBox(Rect Rect, Insets Margin);

/// <summary>
/// The bands the layout overlay draws for padding, margin and gap. Every band is computed from the rectangles and values
/// the runtime resolved, in preview pixels, so the overlay shows what the layout did and nothing else.
/// </summary>
public static class UiLayoutOverlay
{
    /// <summary>The bands inside a rectangle that its padding takes, clipped to the rectangle and never overlapping.</summary>
    /// <param name="rect">The element's rectangle.</param>
    /// <param name="padding">The resolved padding.</param>
    public static List<Rect> Padding(Rect rect, Insets padding)
    {
        var bands = new List<Rect>(4);
        if (rect.W <= 0 || rect.H <= 0)
        {
            return bands;
        }

        var top = Math.Clamp(padding.Top, 0f, rect.H);
        var bottom = Math.Clamp(padding.Bottom, 0f, rect.H - top);
        var left = Math.Clamp(padding.Left, 0f, rect.W);
        var right = Math.Clamp(padding.Right, 0f, rect.W - left);
        var middle = rect.H - top - bottom;
        Add(bands, new Rect(rect.X, rect.Y, rect.W, top));
        Add(bands, new Rect(rect.X, rect.Y + rect.H - bottom, rect.W, bottom));
        Add(bands, new Rect(rect.X, rect.Y + top, left, middle));
        Add(bands, new Rect(rect.X + rect.W - right, rect.Y + top, right, middle));
        return bands;
    }

    /// <summary>The bands outside a rectangle that its margin takes, never overlapping; a negative side draws nothing.</summary>
    /// <param name="rect">The element's rectangle.</param>
    /// <param name="margin">The resolved margin.</param>
    public static List<Rect> Margin(Rect rect, Insets margin)
    {
        var bands = new List<Rect>(4);
        if (rect.W <= 0 || rect.H <= 0)
        {
            return bands;
        }

        var top = Math.Max(0f, margin.Top);
        var bottom = Math.Max(0f, margin.Bottom);
        var left = Math.Max(0f, margin.Left);
        var right = Math.Max(0f, margin.Right);
        Add(bands, new Rect(rect.X - left, rect.Y - top, rect.W + left + right, top));
        Add(bands, new Rect(rect.X - left, rect.Y + rect.H, rect.W + left + right, bottom));
        Add(bands, new Rect(rect.X - left, rect.Y, left, rect.H));
        Add(bands, new Rect(rect.X + rect.W, rect.Y, right, rect.H));
        return bands;
    }

    /// <summary>
    /// One band per pair of neighbouring children along the main axis: it starts after the first child's margin and is
    /// as long as the gap, so it spans exactly the space the layout left between the two margins.
    /// </summary>
    /// <param name="children">The visible children of one container, in paint order.</param>
    /// <param name="direction">The main axis the children flow along.</param>
    /// <param name="gap">The fixed gap in pixels; zero or less draws nothing.</param>
    public static List<Rect> Gaps(IReadOnlyList<UiLayoutBox> children, Axis direction, float gap)
    {
        var bands = new List<Rect>(Math.Max(0, children.Count - 1));
        if (gap <= 0f)
        {
            return bands;
        }

        for (var i = 0; i + 1 < children.Count; i++)
        {
            var a = children[i];
            var b = children[i + 1];
            if (direction == Axis.Horizontal)
            {
                var top = Math.Min(a.Rect.Y, b.Rect.Y);
                var bottom = Math.Max(a.Rect.Y + a.Rect.H, b.Rect.Y + b.Rect.H);
                Add(bands, new Rect(a.Rect.X + a.Rect.W + a.Margin.Right, top, gap, bottom - top));
            }
            else
            {
                var left = Math.Min(a.Rect.X, b.Rect.X);
                var right = Math.Max(a.Rect.X + a.Rect.W, b.Rect.X + b.Rect.W);
                Add(bands, new Rect(left, a.Rect.Y + a.Rect.H + a.Margin.Bottom, right - left, gap));
            }
        }

        return bands;
    }

    static void Add(List<Rect> bands, Rect band)
    {
        if (band.W > 0 && band.H > 0)
        {
            bands.Add(band);
        }
    }
}
