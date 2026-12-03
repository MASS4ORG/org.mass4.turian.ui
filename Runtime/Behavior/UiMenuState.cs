namespace Turian.Engine.UI;

/// <summary>
/// What a popup menu or a menu bar keeps between frames: the headless <see cref="MenuBehavior"/> that drives its rows,
/// and where a context menu was asked to open.
/// </summary>
sealed class UiMenuState
{
    /// <summary>The menu tree driver: open menu, keyboard path, hover intent and dismissal.</summary>
    public MenuBehavior Menu { get; } = new();

    /// <summary>The screen position the menu was last placed at.</summary>
    public Vector2 Position { get; set; }

    /// <summary>The pointer position of a press that asked to open, applied at the next build pass.</summary>
    public Vector2? OpenAt { get; set; }

    /// <summary>Whether the request in <see cref="OpenAt"/> came from the keyboard or a gamepad rather than the pointer.</summary>
    public bool OpenViaKeyboard { get; set; }
}
