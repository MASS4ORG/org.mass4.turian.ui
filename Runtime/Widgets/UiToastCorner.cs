namespace Turian.Engine.UI;

/// <summary>The screen corner a <c>Toast</c> stacks its notifications in.</summary>
[PublicAPI]
public enum UiToastCorner
{
    /// <summary>Top-left corner, stacking downward.</summary>
    TopLeft,

    /// <summary>Top-right corner, stacking downward.</summary>
    TopRight,

    /// <summary>Bottom-left corner, stacking upward.</summary>
    BottomLeft,

    /// <summary>Bottom-right corner, stacking upward.</summary>
    BottomRight,
}
