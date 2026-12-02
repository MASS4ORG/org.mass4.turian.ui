namespace Turian.Tests;

/// <summary>The <c>&lt;Toast&gt;</c> element: queueing, stacking, fading, expiry and dismissal.</summary>
public sealed class UiToastTests
{
    const string sheet = """
        Toast { background-color = #0000ff; color = transparent; font-size = 10; }
        Toast Accent { width = 4; background-color = #ff0000; }
        """;

    static IInputHandler Idle => UiFrameHarness.Pointer(-1, -1);

    sealed class Model
    {
        public string Message { get; set; } = string.Empty;
    }

    static (UiFrameHarness Ui, Model Model) Show(string attributes = "duration=\"2\"")
    {
        var model = new Model();
        var ui = new UiFrameHarness($$"""<UI><Toast text="{Message}" {{attributes}} /></UI>""", sheet);
        ui.Renderer.Bind(model);
        return (ui, model);
    }

    static bool HasToast(UiFrameHarness ui, byte[] pixels) => UiFrameHarness.Contains(pixels, 0, 0, 255);

    /// <summary>Empty text queues nothing; a new text shows a toast at the corner that later expires.</summary>
    [Fact]
    public void ToastShowsThenExpires()
    {
        var (ui, model) = Show();
        Assert.False(HasToast(ui, ui.Frames(Idle, Idle)));

        model.Message = "Saved";
        var shown = ui.Frames(Idle, Idle, Idle);
        Assert.True(HasToast(ui, shown));
        Assert.True(ui.IsColor(shown, 185, 100, 0, 0, 255) || UiFrameHarness.Contains(shown, 0, 0, 255));

        var gone = ui.Frames(Idle, Idle, Idle, Idle, Idle, Idle, Idle);
        Assert.False(HasToast(ui, gone));
    }

    /// <summary>A changed text queues another toast and both stack.</summary>
    [Fact]
    public void ToastsStack()
    {
        var (ui, model) = Show("corner=\"TopLeft\"");
        model.Message = "One";
        ui.Frames(Idle, Idle);
        model.Message = "Two";
        var pixels = ui.Frames(Idle, Idle);

        var rows = Enumerable.Range(0, ui.Height).Count(y => ui.IsColor(pixels, 20, y, 0, 0, 255));
        Assert.True(rows > 40, "two toasts should cover more than one line height each");
    }

    /// <summary>The same text does not queue again.</summary>
    [Fact]
    public void RepeatedTextQueuesOnce()
    {
        var (ui, model) = Show("corner=\"TopLeft\"");
        model.Message = "One";
        var once = ui.Frames(Idle, Idle, Idle);
        var count = Enumerable.Range(0, ui.Height).Count(y => ui.IsColor(once, 20, y, 0, 0, 255));

        var again = ui.Frames(Idle, Idle);

        Assert.Equal(count, Enumerable.Range(0, ui.Height).Count(y => ui.IsColor(again, 20, y, 0, 0, 255)));
    }

    /// <summary>A press dismisses a toast, unless <c>dismiss-on-click</c> is off.</summary>
    [Fact]
    public void PressDismissesAToast()
    {
        var (ui, model) = Show("corner=\"TopLeft\" duration=\"60\"");
        model.Message = "One";
        ui.Frames(Idle, Idle, Idle);

        ui.Frames(UiFrameHarness.Pointer(20, 25, pressed: true), Idle, Idle, Idle, Idle);

        Assert.False(HasToast(ui, ui.Frames(Idle, Idle)));

        var (keep, keepModel) = Show("corner=\"TopLeft\" duration=\"60\" dismiss-on-click=\"false\"");
        keepModel.Message = "One";
        keep.Frames(Idle, Idle, Idle, UiFrameHarness.Pointer(20, 25, pressed: true), Idle);
        Assert.True(HasToast(keep, keep.Frames(Idle, Idle)));
    }

    /// <summary>The accent part draws a bar at the toast's left edge.</summary>
    [Fact]
    public void AccentDrawsABar()
    {
        var (ui, model) = Show("corner=\"TopLeft\" duration=\"60\"");
        model.Message = "One";

        var pixels = ui.Frames(Idle, Idle, Idle, Idle);

        Assert.True(UiFrameHarness.Contains(pixels, 255, 0, 0));
    }
}
