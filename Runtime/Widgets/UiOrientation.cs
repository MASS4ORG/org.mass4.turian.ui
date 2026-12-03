namespace Turian.Engine.UI;

/// <summary>The axis a slider or a progress bar runs along.</summary>
[PublicAPI]
public enum UiOrientation
{
    /// <summary>Left to right.</summary>
    Horizontal,

    /// <summary>Bottom to top.</summary>
    Vertical,
}

/// <summary>Pseudo-state class lists the built-in widgets share, kept as arrays so a frame allocates none.</summary>
static class UiModifiers
{
    public static readonly string[] Vertical = ["vertical"];
    public static readonly string[] Dragging = ["dragging"];
    public static readonly string[] VerticalDragging = ["vertical", "dragging"];
    public static readonly string[] Indeterminate = ["indeterminate"];
    public static readonly string[] IndeterminateVertical = ["indeterminate", "vertical"];
    public static readonly string[] Open = ["open"];
    public static readonly string[] Empty = ["empty"];
    public static readonly string[] OpenEmpty = ["open", "empty"];
    public static readonly string[] Selected = ["selected"];
    public static readonly string[] Highlighted = ["highlighted"];
    public static readonly string[] SelectedHighlighted = ["selected", "highlighted"];
    public static readonly string[] Checked = [StyleModifiers.Checked];
    public static readonly string[] Mixed = [StyleModifiers.Mixed];

    /// <summary>The state a choice control matches: <c>mixed</c> over <c>checked</c> over none.</summary>
    public static string[] Choice(bool on, bool mixed) => mixed ? Mixed : on ? Checked : [];

    /// <summary>A part's length property in pixels, a percentage of <paramref name="basis"/>, or the basis itself.</summary>
    public static float PartLength(ResolvedStyle style, string property, float basis) =>
        UiValue.TryLength(style.Get(property), out var length, out var percent)
            ? percent ? length * basis : length
            : basis;
}
