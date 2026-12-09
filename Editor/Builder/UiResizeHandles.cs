using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>The three handles of a resize: the right edge changes the width, the bottom edge the height, the corner both.</summary>
public enum UiResizeHandle
{
    /// <summary>The middle of the right edge, which changes the width.</summary>
    Right,
    /// <summary>The middle of the bottom edge, which changes the height.</summary>
    Bottom,
    /// <summary>The bottom-right corner, which changes the axes that can be resized.</summary>
    Corner,
}

/// <summary>Which axes a handle may change, why a disabled one is disabled, and where the handles sit on screen.</summary>
public static class UiResizeHandles
{
    /// <summary>The on-screen square a handle is hit in, in pixels; never less than the drawn size, whatever the zoom.</summary>
    public const float HitSize = 10f;

    /// <summary>The on-screen square a handle is drawn as, in pixels.</summary>
    public const float DrawSize = 8f;

    /// <summary>Whether an element's size may be written as a fixed size: a fixed one, or one its content decides.</summary>
    /// <param name="kind">How the layout derives the size.</param>
    public static bool Enabled(UiSizeKind kind) => kind is UiSizeKind.Fixed or UiSizeKind.Fit;

    /// <summary>The axes a handle changes for an element: a disabled axis is never written.</summary>
    /// <param name="handle">The handle.</param>
    /// <param name="layout">The element's resolved layout.</param>
    public static (bool Width, bool Height) Axes(UiResizeHandle handle, UiElementLayout layout) => handle switch
    {
        UiResizeHandle.Right => (Enabled(layout.Width), false),
        UiResizeHandle.Bottom => (false, Enabled(layout.Height)),
        _ => (Enabled(layout.Width), Enabled(layout.Height)),
    };

    /// <summary>Why a handle cannot resize, for its tooltip; null while it can.</summary>
    /// <param name="handle">The handle.</param>
    /// <param name="layout">The element's resolved layout.</param>
    public static string? Reason(UiResizeHandle handle, UiElementLayout layout)
    {
        var (width, height) = Axes(handle, layout);
        if (width || height)
        {
            return null;
        }

        return handle == UiResizeHandle.Bottom
            ? AxisReason(layout.Height, "Height")
            : AxisReason(layout.Width, "Width");
    }

    /// <summary>The center of a handle on a rectangle, in the same space as the rectangle.</summary>
    /// <param name="rect">The element's rectangle on screen.</param>
    /// <param name="handle">The handle.</param>
    public static Vector2 Center(Rect rect, UiResizeHandle handle) => handle switch
    {
        UiResizeHandle.Right => new Vector2(rect.X + rect.W, rect.Y + (rect.H / 2f)),
        UiResizeHandle.Bottom => new Vector2(rect.X + (rect.W / 2f), rect.Y + rect.H),
        _ => new Vector2(rect.X + rect.W, rect.Y + rect.H),
    };

    /// <summary>The handle under a point on screen, or null when the point is on none of them.</summary>
    /// <param name="rect">The element's rectangle on screen.</param>
    /// <param name="point">The pointer on screen.</param>
    public static UiResizeHandle? HitTest(Rect rect, Vector2 point)
    {
        foreach (var handle in new[] { UiResizeHandle.Corner, UiResizeHandle.Right, UiResizeHandle.Bottom })
        {
            var center = Center(rect, handle);
            if (MathF.Abs(point.X - center.X) <= HitSize / 2f && MathF.Abs(point.Y - center.Y) <= HitSize / 2f)
            {
                return handle;
            }
        }

        return null;
    }

    /// <summary>A measured size in whole preview pixels, at least one.</summary>
    /// <param name="size">The size in preview pixels.</param>
    public static float Round(float size) => Math.Max(1f, MathF.Round(size));

    static string AxisReason(UiSizeKind kind, string axis) => kind switch
    {
        UiSizeKind.Fill => $"{axis} fills the parent (flex-grow); remove flex-grow or set a fixed "
                           + $"{axis.ToLowerInvariant()} in the inspector to resize.",
        _ => $"{axis} is a percentage, ratio or reference; set a fixed {axis.ToLowerInvariant()} in the inspector to resize.",
    };
}
