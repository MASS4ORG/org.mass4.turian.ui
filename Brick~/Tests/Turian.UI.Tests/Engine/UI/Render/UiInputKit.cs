namespace Turian.Tests;

/// <summary>Frames the input widget tests share: idle and pressing pointers, a key, typed text and a gamepad action.</summary>
static class UiInputKit
{
    /// <summary>A pointer away from every widget.</summary>
    public static IInputHandler Idle => UiFrameHarness.Pointer(-1, -1);

    /// <summary>A press at a point.</summary>
    public static IInputHandler Press(float x, float y) => UiFrameHarness.Pointer(x, y, pressed: true);

    /// <summary>A key pressed this frame with the pointer away.</summary>
    public static IInputHandler Key(GKey key) => UiFrameHarness.Keys(-1, -1, key);

    /// <summary>A click: press, then a frame for focus to land.</summary>
    public static void Click(UiFrameHarness ui, float x, float y) => ui.Frames(Press(x, y), Idle);

    /// <summary>Characters typed this frame with the pointer at a point.</summary>
    public static void Type(UiFrameHarness ui, float x, float y, string text)
    {
        var input = UiFrameHarness.Pointer(x, y);
        input.GetTypedCharacters().Returns(text);
        ui.Frame(input);
    }

    /// <summary>Presses a gamepad action for one frame and releases it for the next.</summary>
    public static void Pad(UiFrameHarness ui, FakeGamepad pad, SemanticAction action)
    {
        pad.Press(action);
        ui.Frame(Idle);
        pad.Release();
        ui.Frame(Idle);
    }
}
