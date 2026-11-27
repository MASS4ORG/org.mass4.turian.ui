using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>Maps between the preview image's pixels and the screen rectangle it is drawn into.</summary>
public static class UiCanvasGeometry
{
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

    /// <summary>The rectangle the image takes at a canvas zoom: fitted into the area or scaled by a factor.</summary>
    /// <param name="imageWidth">Image width in pixels.</param>
    /// <param name="imageHeight">Image height in pixels.</param>
    /// <param name="available">The area the image may use when it fits.</param>
    /// <param name="zoom">0 to fit, otherwise the scale factor.</param>
    public static Rect Place(float imageWidth, float imageHeight, Rect available, float zoom) =>
        zoom > 0.001f && imageWidth > 0 && imageHeight > 0
            ? new Rect(available.X, available.Y, imageWidth * zoom, imageHeight * zoom)
            : Fit(imageWidth, imageHeight, available);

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
}
