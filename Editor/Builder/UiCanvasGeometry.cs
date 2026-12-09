using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>
/// Maps between the preview image's pixels and the screen rectangle it is drawn into. Zoom, pan, rulers and guides all
/// read this one geometry; the rectangles it takes are relative to the canvas viewport unless the caller says otherwise.
/// </summary>
public static class UiCanvasGeometry
{
    /// <summary>The fewest screen pixels of a panned preview that stay inside the canvas viewport.</summary>
    public const float MinVisible = 32f;

    /// <summary>The largest centered rectangle with the image's aspect ratio inside <paramref name="available"/>.</summary>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="imageHeight">Image height in pixels.</param>
    /// <param name="available">The area the image may use.</param>
    /// <param name="maxScale">The largest scale: one never magnifies a small design beyond its pixels.</param>
    public static Rect Fit(float imageWidth, float imageHeight, Rect available, float maxScale = 1f)
    {
        if (imageWidth <= 0 || imageHeight <= 0 || available.W <= 0 || available.H <= 0)
        {
            return new Rect(available.X, available.Y, 0, 0);
        }

        var scale = Math.Min(Math.Min(available.W / imageWidth, available.H / imageHeight), maxScale);
        var width = imageWidth * scale;
        var height = imageHeight * scale;
        var x = available.X + ((available.W - width) / 2f);
        var y = available.Y + ((available.H - height) / 2f);
        return new Rect(x, y, width, height);
    }

    /// <summary>
    /// The rectangle the image takes at a canvas zoom: fitted into the area, or scaled by a factor and centered with
    /// the pan applied. Pan is ignored while fitting.
    /// </summary>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="imageHeight">Image height in pixels.</param>
    /// <param name="available">The viewport the image may use.</param>
    /// <param name="zoom">0 to fit, otherwise the scale factor.</param>
    /// <param name="pan">The offset from the centered position in screen pixels.</param>
    public static Rect Place(float imageWidth, float imageHeight, Rect available, float zoom, Vector2 pan)
    {
        if (zoom <= 0.001f || imageWidth <= 0 || imageHeight <= 0)
        {
            return Fit(imageWidth, imageHeight, available);
        }

        var size = new Vector2(imageWidth * zoom, imageHeight * zoom);
        var origin = Centered(available, size) + ClampPan(available, size, pan);
        return new Rect(origin.X, origin.Y, size.X, size.Y);
    }

    /// <summary>The pan that keeps a preview of this size partly inside the viewport: at least <see cref="MinVisible"/> pixels of it.</summary>
    /// <param name="available">The viewport.</param>
    /// <param name="size">The preview's size on screen.</param>
    /// <param name="pan">The requested offset from the centered position.</param>
    public static Vector2 ClampPan(Rect available, Vector2 size, Vector2 pan) => new(
        ClampAxis(pan.X, available.X, available.W, size.X),
        ClampAxis(pan.Y, available.Y, available.H, size.Y));

    /// <summary>
    /// The pan that keeps the preview pixel under <paramref name="anchor"/> under it when the zoom changes to
    /// <paramref name="zoom"/>.
    /// </summary>
    /// <param name="available">The viewport.</param>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="imageHeight">Image height in pixels.</param>
    /// <param name="placed">Where the preview is drawn now, in the same space as <paramref name="anchor"/>.</param>
    /// <param name="anchor">The point that must not move, such as the pointer.</param>
    /// <param name="zoom">The new scale factor.</param>
    public static Vector2 PanForZoom(Rect available, float imageWidth, float imageHeight, Rect placed, Vector2 anchor,
        float zoom)
    {
        if (imageWidth <= 0 || placed.W <= 0 || zoom <= 0.001f)
        {
            return Vector2.Zero;
        }

        var oldScale = placed.W / imageWidth;
        var pixel = (anchor - new Vector2(placed.X, placed.Y)) / oldScale;
        var size = new Vector2(imageWidth, imageHeight) * zoom;
        var origin = anchor - (pixel * zoom);
        return ClampPan(available, size, origin - Centered(available, size));
    }

    /// <summary>Converts a screen point to preview pixels.</summary>
    /// <param name="placed">Where the image is drawn on screen.</param>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="point">The screen point.</param>
    /// <returns>The pixel, or null when the point is outside the drawn image.</returns>
    public static Vector2? ToPreview(Rect placed, float imageWidth, Vector2 point)
    {
        if (placed.W <= 0 || imageWidth <= 0 || point.X < placed.X || point.Y < placed.Y
            || point.X >= placed.X + placed.W || point.Y >= placed.Y + placed.H)
        {
            return null;
        }

        return ToPreviewUnclamped(placed, imageWidth, point);
    }

    /// <summary>Converts a screen point to preview pixels, even when the point lies outside the drawn image.</summary>
    /// <param name="placed">Where the image is drawn on screen; its width must be positive.</param>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="point">The screen point.</param>
    public static Vector2 ToPreviewUnclamped(Rect placed, float imageWidth, Vector2 point)
    {
        var scale = imageWidth / placed.W;
        return new Vector2((point.X - placed.X) * scale, (point.Y - placed.Y) * scale);
    }

    /// <summary>Converts a rectangle in preview pixels to screen space.</summary>
    /// <param name="placed">Where the image is drawn on screen.</param>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="rect">The rectangle in preview pixels.</param>
    public static Rect ToScreen(Rect placed, float imageWidth, Rect rect)
    {
        var scale = imageWidth > 0 ? placed.W / imageWidth : 0f;
        return new Rect(placed.X + (rect.X * scale), placed.Y + (rect.Y * scale), rect.W * scale, rect.H * scale);
    }

    static Vector2 Centered(Rect available, Vector2 size) => new(
        available.X + ((available.W - size.X) / 2f),
        available.Y + ((available.H - size.Y) / 2f));

    // The preview may move until only MinVisible pixels of it (or all of it, if smaller) remain inside the viewport.
    static float ClampAxis(float pan, float start, float length, float size)
    {
        var visible = Math.Min(MinVisible, Math.Min(size, length));
        var centered = start + ((length - size) / 2f);
        return Math.Clamp(pan, start + visible - size - centered, start + length - visible - centered);
    }
}
