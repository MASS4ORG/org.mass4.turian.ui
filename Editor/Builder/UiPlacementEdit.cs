using System.Globalization;
using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>
/// The style declarations that place an absolutely positioned element. A move keeps the edges the element is pinned to
/// and their units, so an element pinned to the right in percent stays so on every screen size.
/// </summary>
public static class UiPlacementEdit
{
    /// <summary>The declarations that move an element by an offset from where it was.</summary>
    /// <param name="style">The element's inline style when the move began.</param>
    /// <param name="start">Its rectangle then.</param>
    /// <param name="content">The rectangle its offsets are measured in: the parent's, inside its padding.</param>
    /// <param name="delta">How far it moves, in the same units.</param>
    public static IReadOnlyList<(string Property, string? Value)> Move(string style, Rect start, Rect content,
        Vector2 delta)
    {
        ArgumentNullException.ThrowIfNull(style);
        var declarations = new List<(string, string?)>();
        Axis("left", "right", start.X - content.X, content.X + content.W - (start.X + start.W), content.W, delta.X);
        Axis("top", "bottom", start.Y - content.Y, content.Y + content.H - (start.Y + start.H), content.H, delta.Y);
        return declarations;

        void Axis(string near, string far, float before, float after, float length, float moved)
        {
            var (nearValue, farValue) = (UiSourceTree.StyleValue(style, near), UiSourceTree.StyleValue(style, far));
            if (nearValue is not null || farValue is null)
            {
                declarations.Add((near, Format(before + moved, nearValue, length)));
            }

            if (farValue is not null)
            {
                declarations.Add((far, Format(after - moved, farValue, length)));
            }
        }
    }

    /// <summary>The declarations that take an element out of the flow and keep it where it is drawn.</summary>
    /// <param name="rect">Its rectangle.</param>
    /// <param name="content">The parent's rectangle, inside its padding.</param>
    public static IReadOnlyList<(string Property, string? Value)> Pin(Rect rect, Rect content) =>
    [
        ("position", "absolute"), ("left", Pixels(rect.X - content.X)), ("top", Pixels(rect.Y - content.Y)),
        ("width", Pixels(rect.W)), ("height", Pixels(rect.H)),
    ];

    /// <summary>The declarations that put a pinned element back into the flow; its size stays.</summary>
    public static IReadOnlyList<(string Property, string? Value)> Unpin { get; } =
        [("position", null), ("left", null), ("top", null), ("right", null), ("bottom", null)];

    static string Format(float value, string? written, float length) =>
        written is not null && written.EndsWith('%') && length > 0f
            ? (value / length * 100f).ToString("0.##", CultureInfo.InvariantCulture) + "%"
            : Pixels(value);

    // Adding zero turns a negative zero, which would print as "-0px", into zero.
    static string Pixels(float value) => (MathF.Round(value) + 0f).ToString("0", CultureInfo.InvariantCulture) + "px";
}
