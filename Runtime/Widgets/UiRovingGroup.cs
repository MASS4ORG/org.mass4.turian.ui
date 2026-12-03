namespace Turian.Engine.UI;

/// <summary>What a radio or button group remembers between frames: its single tab stop and the arrow move.</summary>
sealed class UiRovingState
{
    /// <summary>The item holding the group's tab stop, or -1 while no item is enabled.</summary>
    public int Active { get; set; } = -1;

    /// <summary>An arrow key moved <see cref="Active"/>; that item takes keyboard focus when it next renders.</summary>
    public bool FocusPending { get; set; }

    /// <summary>The item an arrow key moved to this frame, or -1.</summary>
    public int MovedTo { get; set; } = -1;

    /// <summary>Whether each item can be reached, as of this frame.</summary>
    public bool[] Enabled { get; private set; } = [];

    /// <summary>Sizes <see cref="Enabled"/> to <paramref name="count"/> items.</summary>
    public void Resize(int count)
    {
        if (Enabled.Length != count)
        {
            Enabled = new bool[count];
        }
    }
}

/// <summary>
/// The shared item handling of the groups with one tab stop (radio group, button group): the stop rests on the
/// selection while focus is outside, arrows along the axis move it, Home and End jump, and the cross axis leaves the
/// group.
/// </summary>
static class UiRovingGroup
{
    /// <summary>Starts a frame: sets which items are reachable and settles the tab stop on an enabled item.</summary>
    /// <param name="state">The group's state.</param>
    /// <param name="enabled">Whether each item is enabled, already folded with the group's own flag.</param>
    /// <param name="preferred">The selected item the stop rests on while focus is outside, or -1.</param>
    /// <param name="focusWithin">Whether focus is on one of the items.</param>
    public static void Begin(UiRovingState state, IReadOnlyList<bool> enabled, int preferred, bool focusWithin)
    {
        state.Resize(enabled.Count);
        for (var i = 0; i < enabled.Count; i++)
        {
            state.Enabled[i] = enabled[i];
        }

        state.MovedTo = -1;
        var wanted = !focusWithin && IsReachable(state, preferred) ? preferred : state.Active;
        state.Active = IsReachable(state, wanted) ? wanted : RovingFocus.EdgeEnabled(state.Enabled, last: false);
    }

    /// <summary>
    /// Handles the current node as item <paramref name="index"/> in the render pass: registers it as a focus target
    /// (the tab stop, or the focused item), takes focus an arrow moved to it and reads the move keys.
    /// </summary>
    /// <returns>Whether a click, Accept or the gamepad's accept action activated the item.</returns>
    public static bool Item(UiWidgetContext ui, UiRovingState state, int index, bool vertical)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render)
        {
            return false;
        }

        var enabled = state.Enabled[index];
        var focused = gui.HasFocus();
        var clicked = enabled && gui.GetInteractable().OnClick();
        if (clicked)
        {
            state.Active = index;
        }

        gui.RegisterFocusable(enabled && (state.Active == index || focused), enabled, claimsArrowKeys: true);
        if (!enabled)
        {
            return false;
        }

        if (clicked)
        {
            gui.RequestFocus(FocusReason.Mouse);
            return true;
        }

        if (!focused)
        {
            TakePendingFocus(gui, state, index);
            return false;
        }

        Move(ui, state, vertical);
        return gui.IsAcceptPressed;
    }

    static bool IsReachable(UiRovingState state, int index) =>
        index >= 0 && index < state.Enabled.Length && state.Enabled[index];

    static void TakePendingFocus(Gui gui, UiRovingState state, int index)
    {
        if (state.FocusPending && state.Active == index)
        {
            state.FocusPending = false;
            gui.RequestFocus(FocusReason.Keyboard);
            gui.RequestFrame();
        }
    }

    static void Move(UiWidgetContext ui, UiRovingState state, bool vertical)
    {
        var gui = ui.Gui;
        var (previous, next) = vertical ? (FocusDirection.Up, FocusDirection.Down)
            : (FocusDirection.Left, FocusDirection.Right);
        var target = -1;
        if (gui.IsNavigationPressed(next))
        {
            target = RovingFocus.NextEnabled(state.Enabled, state.Active, 1);
        }
        else if (gui.IsNavigationPressed(previous))
        {
            target = RovingFocus.NextEnabled(state.Enabled, state.Active, -1);
        }
        else if (gui.Input.IsKeyPressed(KeyboardKey.Home) || gui.Input.IsKeyPressed(KeyboardKey.End))
        {
            var key = gui.Input.IsKeyPressed(KeyboardKey.Home) ? KeyboardKey.Home : KeyboardKey.End;
            target = RovingFocus.TargetFor(key, vertical, state.Enabled, state.Active);
        }
        else
        {
            LeaveAcross(ui, vertical);
        }

        if (target >= 0)
        {
            state.Active = target;
            state.MovedTo = target;
            state.FocusPending = true;
            gui.RequestFrame();
        }
    }

    /// <summary>Arrows across the group's axis go to the neighbouring control, as they do for a lone one.</summary>
    static void LeaveAcross(UiWidgetContext ui, bool vertical)
    {
        var gui = ui.Gui;
        var across = vertical ? (FocusDirection.Left, FocusDirection.Right) : (FocusDirection.Up, FocusDirection.Down);
        if (gui.IsNavigationPressed(across.Item1))
        {
            ui.LeaveFocus(across.Item1);
        }
        else if (gui.IsNavigationPressed(across.Item2))
        {
            ui.LeaveFocus(across.Item2);
        }
    }
}
