using System.Linq;
using System.Numerics;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    const float NudgeStep = 40f;
    const float WheelStep = 50f;
    const float WheelZoomBase = 1.1f;
    const float KeyZoomFactor = 1.25f;

    bool panning;
    MouseButton panButton;
    Vector2 panAnchor;

    // The wheel pans, Ctrl+wheel zooms about the pointer, and a middle, Space+left or Hand tool drag pans the preview.
    void Navigate(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        var input = gui.Input;
        var hot = gui.GetInteractable().OnHover();
        var pointer = input.MousePosition;
        if (panning)
        {
            consumed = true;
            if (input.IsMouseButtonDown(panButton))
            {
                PanBy(open, image, pointer - panAnchor);
                panAnchor = pointer;
            }
            else
            {
                panning = false;
            }
        }
        else if (hot && (input.IsMouseButtonPressed(MouseButton.Middle)
                         || ((Tool == UiCanvasTool.Hand || SpaceHeld(input))
                             && input.IsMouseButtonPressed(MouseButton.Left))))
        {
            consumed = true;
            panning = true;
            panButton = input.IsMouseButtonPressed(MouseButton.Middle) ? MouseButton.Middle : MouseButton.Left;
            panAnchor = pointer;
        }
        else if (hot && input.IsMouseButtonPressed(MouseButton.Left) && GrabGuide(open, image, pointer))
        {
            consumed = true;
        }

        if (panning || (hot && (Tool == UiCanvasTool.Hand || SpaceHeld(input))))
        {
            gui.RequestCursor(PointerCursor.Hand);
        }

        var wheel = input.MouseWheelDelta;
        if (hot && Math.Abs(wheel) > 0.01f)
        {
            if (CtrlHeld(input))
            {
                ZoomBy(open, image, pointer - new Vector2(viewport.X, viewport.Y), MathF.Pow(WheelZoomBase, wheel));
            }
            else
            {
                PanBy(open, image, ShiftHeld(input) ? new Vector2(wheel * WheelStep, 0) : new Vector2(0, wheel * WheelStep));
            }
        }

        if (focused && !DataOpen && editing is null)
        {
            Keys(input, open, image);
        }
    }

    // Keys act while the Canvas has the focus: zoom steps about the viewport's center, and Ctrl+arrows nudge the preview.
    void Keys(IInputHandler input, UiWorkspaceDocument open, SKImage image)
    {
        var center = new Vector2(viewport.W / 2f, viewport.H / 2f);
        if (Press(input, [KeyboardKey.Equal, KeyboardKey.KeyPadAdd, KeyboardKey.KeyPadEqual]))
        {
            ZoomBy(open, image, center, KeyZoomFactor);
        }
        else if (Press(input, [KeyboardKey.Minus, KeyboardKey.KeyPadSubtract]))
        {
            ZoomBy(open, image, center, 1f / KeyZoomFactor);
        }
        else if (Press(input, [KeyboardKey.D0, KeyboardKey.KeyPad0]))
        {
            open.Views.SetZoom(0f);
        }
        else if (Press(input, [KeyboardKey.D1, KeyboardKey.KeyPad1]))
        {
            ZoomBy(open, image, center, 1f / Scale(open, image));
        }
        else if (Press(input, [KeyboardKey.V], shift: false))
        {
            Tool = UiCanvasTool.Select;
        }
        else if (Press(input, [KeyboardKey.H], shift: false))
        {
            Tool = UiCanvasTool.Hand;
        }

        if (Press(input, [KeyboardKey.Left], ctrl: true))
        {
            PanBy(open, image, new Vector2(-NudgeStep, 0));
        }

        if (Press(input, [KeyboardKey.Right], ctrl: true))
        {
            PanBy(open, image, new Vector2(NudgeStep, 0));
        }

        if (Press(input, [KeyboardKey.Up], ctrl: true))
        {
            PanBy(open, image, new Vector2(0, -NudgeStep));
        }

        if (Press(input, [KeyboardKey.Down], ctrl: true))
        {
            PanBy(open, image, new Vector2(0, NudgeStep));
        }

        KeyNudge(input, open);
        KeyGuides(input, open);
    }

    // Moves the preview by a screen offset, which keeps it partly visible. Panning a fitted preview fixes the zoom at
    // the scale it has, since a fitted preview has only one place.
    void PanBy(UiWorkspaceDocument open, SKImage image, Vector2 delta)
    {
        var view = open.Views.View;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) < 0.01f)
        {
            return;
        }

        if (view.Zoom <= 0f)
        {
            open.Views.SetZoom(Scale(open, image));
        }

        var size = new Vector2(image.Width, image.Height) * view.Zoom;
        var pan = UiCanvasGeometry.ClampPan(new Rect(0, 0, viewport.W, viewport.H), size,
            new Vector2(view.PanX, view.PanY) + delta);
        open.Views.SetPan(pan.X, pan.Y);
    }

    // Scales the zoom by a factor and moves the pan so the preview pixel under the anchor stays under it.
    void ZoomBy(UiWorkspaceDocument open, SKImage image, Vector2 anchor, float factor)
    {
        var placed = Placed(open, image);
        var zoom = UiViewSizes.Scaled(Scale(open, image), factor);
        var pan = UiCanvasGeometry.PanForZoom(new Rect(0, 0, viewport.W, viewport.H), image.Width, image.Height,
            placed, anchor, zoom);
        open.Views.SetZoom(zoom);
        open.Views.SetPan(pan.X, pan.Y);
    }

    void ZoomCenter(UiWorkspaceDocument open, float factor)
    {
        if (open.Preview.Image is { } image)
        {
            ZoomBy(open, image, new Vector2(viewport.W / 2f, viewport.H / 2f), factor);
        }
    }

    // A step of the zoom list: fit, or a fixed scale about the viewport's center.
    void ZoomTo(UiWorkspaceDocument open, float zoom)
    {
        if (zoom <= FitZoom || open.Preview.Image is not { } image)
        {
            open.Views.SetZoom(FitZoom);
        }
        else
        {
            ZoomCenter(open, zoom / Scale(open, image));
        }
    }

    // Screen pixels per preview pixel at the current zoom, which is the fit scale while fitting.
    float Scale(UiWorkspaceDocument open, SKImage image) => Placed(open, image).W / image.Width;

    // A key press whose Ctrl matches exactly; Shift counts only when named, and Alt never does.
    static bool Press(IInputHandler input, KeyboardKey[] keys, bool ctrl = false, bool? shift = null) =>
        keys.Any(input.IsKeyPressed) && CtrlHeld(input) == ctrl
        && (shift is not { } wanted || ShiftHeld(input) == wanted)
        && !(input.IsKeyDown(KeyboardKey.LeftAlt) || input.IsKeyDown(KeyboardKey.RightAlt));

    static bool ShiftHeld(IInputHandler input) =>
        input.IsKeyDown(KeyboardKey.LeftShift) || input.IsKeyDown(KeyboardKey.RightShift);

    static bool SpaceHeld(IInputHandler input) => input.IsKeyDown(KeyboardKey.Space);
}
