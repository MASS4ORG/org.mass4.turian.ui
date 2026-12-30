namespace Turian.Engine.UI;

/// <summary>
/// One Guinevere context with its input and display, drawn at its own scale into a canvas the owner supplies. A frame
/// is <see cref="Begin"/>, <see cref="Draw"/>, <see cref="End"/>.
/// </summary>
sealed class UiCanvas
{
    readonly UiRuntime.CanvasDisplay display = new();
    readonly Font font = Font.FromFamilyName("sans-serif", 16);
    string? previousFocus;

    public UiCanvas(IUiFrameInput? input, IInputSource? inputSource)
    {
        Gui = new UiRuntime.SurfaceGui(display);
        Navigation = new UiNavigationInput(input ?? new EngineInputHandler(inputSource), inputSource);
        Navigation.ConfigureTextInput(Gui);
        Gui.Input = Navigation;
        Gui.Platform.Register<ISemanticInputCapability>(Navigation);
        Gui.Platform.Register<IDisplayCapability>(display);
    }

    public Gui Gui { get; }

    public UiNavigationInput Navigation { get; }

    /// <summary>Advances time and samples input for a surface of this size in pixels.</summary>
    public void Begin(int width, int height, float deltaTime, float scale, bool interactive)
    {
        Gui.Time.Update(deltaTime);
        Navigation.CanvasScale = scale;
        Navigation.ConfigureTextInput(Gui, interactive);
        previousFocus = Gui.Focus.CurrentFocusedId;
        Navigation.BeginFrame(deltaTime, Gui.Focus.IsTextInputFocused);
        display.Update(width, height, scale);
    }

    /// <summary>Runs both passes of <paramref name="build"/>, leaving the canvas transform as it was.</summary>
    public void Draw(SKCanvas canvas, Action<Gui> build)
    {
        var saved = canvas.Save();
        if (display.ScaleFactor is not 1f)
        {
            canvas.Scale(display.ScaleFactor);
        }

        Gui.SetStage(Pass.Pass1Build);
        Gui.BeginFrame(canvas, font, font);
        build(Gui);
        Gui.CalculateLayout();

        Gui.SetStage(Pass.Pass2Render);
        build(Gui);
        Gui.Render();
        Gui.EndFrame();
        canvas.RestoreToCount(saved);
    }

    public void End()
    {
        Navigation.EndFrame();
        Navigation.UpdateTextFocus(previousFocus);
    }
}
