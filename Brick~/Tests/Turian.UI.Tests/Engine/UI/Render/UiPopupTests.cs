namespace Turian.Tests;

/// <summary>The <c>&lt;Popup&gt;</c>, <c>&lt;ModalPopup&gt;</c> and <c>&lt;Dialog&gt;</c> elements.</summary>
public sealed class UiPopupTests
{
    const string sheet = """
        Title, CloseButton { color = transparent; }
        Popup, ModalPopup { width = 80; height = 60; background-color = #0000ff; }
        Dialog { width = 100; height = 70; background-color = #0000ff; }
        Overlay { background-color = #00ff0080; }
        TitleBar { height = 16; background-color = #333333; }
        CloseButton { width = 16; height = 16; background-color = #ff0000; }
        Button, DialogButton { width = 40; height = 16; background-color = #ffff00; color = transparent; }
        Dropdown { width = 60; height = 20; }
        """;

    static IInputHandler Idle => UiFrameHarness.Pointer(-1, -1);

    static IInputHandler Press(float x, float y) => UiFrameHarness.Pointer(x, y, pressed: true);

    static IInputHandler Key(GKey key) => UiFrameHarness.Keys(-1, -1, key);

    sealed class Model
    {
        public bool Open { get; set; } = true;

        public string Result { get; set; } = string.Empty;
    }

    static (UiFrameHarness Ui, Model Model, int[] Closes) Show(string element, string? sheetOverride = null)
    {
        var model = new Model();
        var closes = new int[1];
        var ui = new UiFrameHarness($"<UI>{element}</UI>", sheetOverride ?? sheet);
        ui.Renderer.Bind(model);
        ui.Renderer.Handlers["OnClose"] = () => closes[0]++;
        return (ui, model, closes);
    }

    /// <summary>An open popup draws at its position; a closed one draws nothing.</summary>
    [Fact]
    public void PopupDrawsOnlyWhileOpen()
    {
        var (ui, model, _) = Show("""<Popup x="20" y="20" open="{Open, mode=TwoWay}" />""");

        Assert.True(ui.IsColor(ui.Frames(Idle, Idle), 60, 50, 0, 0, 255));
        model.Open = false;
        Assert.False(ui.IsColor(ui.Frames(Idle, Idle), 60, 50, 0, 0, 255));
    }

    /// <summary>A popup without a position keeps the last place and is drawn on screen.</summary>
    [Fact]
    public void PopupWithoutPositionStaysOnScreen()
    {
        var (ui, _, _) = Show("""<Popup open="true" />""");

        var pixels = ui.Frames(Idle, Idle, Idle);

        Assert.True(UiFrameHarness.Contains(pixels, 0, 0, 255));
    }

    /// <summary>A press outside closes the popup, writes the binding and raises close; one inside does not.</summary>
    [Fact]
    public void PressOutsideClosesThePopup()
    {
        var (ui, model, closes) = Show("""<Popup x="20" y="20" open="{Open, mode=TwoWay}" close="OnClose" />""");

        ui.Frames(Idle, Idle, Press(50, 50), Idle);
        Assert.True(model.Open);

        ui.Frames(Press(190, 110), Idle);
        Assert.False(model.Open);
        Assert.Equal(1, closes[0]);
    }

    /// <summary>Turning off <c>close-on-outside-press</c> keeps the popup open.</summary>
    [Fact]
    public void OutsidePressCanBeDisabled()
    {
        var (ui, model, _) = Show(
            """<Popup x="20" y="20" close-on-outside-press="false" open="{Open, mode=TwoWay}" />""");

        ui.Frames(Idle, Idle, Press(190, 110), Idle);

        Assert.True(model.Open);
    }

    /// <summary>Cancel closes the popup from the keyboard and from a gamepad.</summary>
    [Fact]
    public void CancelClosesThePopup()
    {
        var (ui, model, _) = Show("""<Popup x="20" y="20" open="{Open, mode=TwoWay}" />""");
        ui.Frames(Idle, Idle, Idle);

        ui.Frames(Key(GKey.Escape), Idle);
        Assert.False(model.Open);

        var (pad, padModel, _) = Show("""<Popup x="20" y="20" open="{Open, mode=TwoWay}" />""");
        var gamepad = pad.UseGamepad();
        pad.Frames(Idle, Idle, Idle);
        gamepad.Press(SemanticAction.Cancel);
        pad.Frame(Idle);
        gamepad.Release();
        pad.Frame(Idle);
        Assert.False(padModel.Open);
    }

    /// <summary>Turning off <c>close-on-cancel</c> keeps the popup open on Cancel.</summary>
    [Fact]
    public void CancelCanBeDisabled()
    {
        var (ui, model, _) = Show(
            """<Popup x="20" y="20" close-on-cancel="false" open="{Open, mode=TwoWay}" />""");

        ui.Frames(Idle, Idle, Key(GKey.Escape), Idle);

        Assert.True(model.Open);
    }

    /// <summary>Cancel goes to a child's open popup first and only then to the popup.</summary>
    [Fact]
    public void CancelLeavesThePopupToAChildClaim()
    {
        var (ui, model, _) = Show("""
            <Popup x="20" y="20" open="{Open, mode=TwoWay}">
              <Dropdown><Option text="Low" /><Option text="High" /></Dropdown>
            </Popup>
            """);

        ui.Frames(Idle, Idle, Press(40, 30), Idle, Idle, Key(GKey.Escape), Idle);
        Assert.True(model.Open);

        ui.Frames(Key(GKey.Escape), Idle);
        Assert.False(model.Open);
    }

    /// <summary>A modal popup is centered, dims the screen and blocks the content behind it.</summary>
    [Fact]
    public void ModalPopupCentersAndBlocks()
    {
        var model = new Model();
        var ui = new UiFrameHarness("""
            <UI>
              <Button name="behind" click="OnBehind" />
              <ModalPopup open="{Open, mode=TwoWay}" />
            </UI>
            """, sheet);
        var behind = 0;
        ui.Renderer.Bind(model);
        ui.Renderer.Handlers["OnBehind"] = () => behind++;

        var pixels = ui.Frames(Idle, Idle, Idle);
        Assert.True(ui.IsColor(pixels, 100, 60, 0, 0, 255), "centered");
        Assert.False(ui.IsColor(pixels, 5, 110, 0, 0, 0), "dimmed");

        ui.Frames(Press(10, 8), Idle);
        Assert.Equal(0, behind);
        Assert.False(model.Open, "the modal closes on an outside press");
    }

    /// <summary>A dialog shows its title, closes from the close button and raises close.</summary>
    [Fact]
    public void DialogClosesFromItsCloseButton()
    {
        var (ui, model, closes) = Show("""<Dialog title="Hi" open="{Open, mode=TwoWay}" close="OnClose" />""");

        var pixels = ui.Frames(Idle, Idle, Idle);
        Assert.True(ui.IsColor(pixels, 100, 80, 0, 0, 255));

        var button = Enumerable.Range(0, ui.Width * ui.Height).Select(i => (i % ui.Width, i / ui.Width))
            .First(p => ui.IsColor(pixels, p.Item1, p.Item2, 255, 0, 0));
        ui.Frames(Press(button.Item1 + 2, button.Item2 + 2), Idle, Idle);

        Assert.False(model.Open);
        Assert.Equal(1, closes[0]);
    }

    /// <summary>A popup with a title draws a title bar above its content.</summary>
    [Fact]
    public void PopupWithATitleDrawsATitleBar()
    {
        var (ui, _, _) = Show("""<Popup x="20" y="20" title="Hi" open="true" />""");

        var pixels = ui.Frames(Idle, Idle, Idle);

        Assert.True(ui.IsColor(pixels, 60, 24, 51, 51, 51), "title bar");
        Assert.True(ui.IsColor(pixels, 60, 60, 0, 0, 255), "content area");
    }

    /// <summary>Popups, dialogs, bars and toasts report themselves as painted, so the editor can select them.</summary>
    [Fact]
    public void OverlayWidgetsReportThemselvesAsPainted()
    {
        var model = new Model();
        var ui = new UiFrameHarness("""
            <UI>
              <Popup open="true" />
              <ModalPopup open="true" />
              <Dialog open="true"><DialogButton text="Ok" /></Dialog>
              <MenuBar><Menu title="File"><MenuItem text="New" /></Menu></MenuBar>
              <Toast text="Hello" />
            </UI>
            """, sheet);
        var painted = new HashSet<string>();
        ui.Renderer.Bind(model);
        ui.Renderer.PaintedBoundsSink = (element, _, _) => painted.Add(element.Tag);

        ui.Frames(Idle, Idle, Idle, Idle);

        Assert.Superset(new HashSet<string> { "Popup", "ModalPopup", "Dialog", "DialogButton", "MenuBar", "Toast" },
            painted);
    }

    /// <summary>A modal's dimming overlay takes part in pointer tracking next to the popup itself.</summary>
    [Fact]
    public void ModalOverlayIsTrackedForThePointer()
    {
        var plain = TrackedNodes("""<UI><Popup open="true" /></UI>""");
        var modal = TrackedNodes("""<UI><ModalPopup open="true" /></UI>""");

        Assert.True(modal > plain, $"modal {modal} plain {plain}");
    }

    /// <summary>The nodes pointer tracking holds after the build pass of the second frame.</summary>
    static int TrackedNodes(string xml)
    {
        var gui = new Gui();
        var font = Font.FromFamilyName("sans-serif", 14);
        gui.Platform.Register<ITimeCapability>(new ManualClock());
        var renderer = new UiRenderer(UiXmlParser.Parse(xml)) { TrackPointerBounds = true };
        renderer.StyleSheets.Add(StyleSheet.Parse(sheet));
        using var surface = SKSurface.Create(new SKImageInfo(200, 120));
        gui.Input = Idle;
        var count = 0;
        for (var frame = 0; frame < 3; frame++)
        {
            gui.SetStage(Pass.Pass1Build);
            gui.BeginFrame(surface.Canvas, font, font);
            renderer.Render(gui);
            count = renderer.PaintedNodes.Count;
            gui.CalculateLayout();
            gui.SetStage(Pass.Pass2Render);
            renderer.Render(gui);
            gui.Render();
            gui.EndFrame();
        }

        return count;
    }

    /// <summary>A dialog button reports its result and closes the dialog.</summary>
    [Fact]
    public void DialogButtonReportsItsResult()
    {
        var (ui, model, closes) = Show("""
            <Dialog title="Hi" open="{Open, mode=TwoWay}" result="{Result, mode=TwoWay}" close="OnClose">
              <DialogButton text="Ok" result="ok" />
            </Dialog>
            """);

        var pixels = ui.Frames(Idle, Idle, Idle);
        var yellow = Enumerable.Range(0, ui.Width * ui.Height).Select(i => (i % ui.Width, i / ui.Width))
            .First(p => ui.IsColor(pixels, p.Item1, p.Item2, 255, 255, 0));
        ui.Frames(Press(yellow.Item1 + 2, yellow.Item2 + 2), Idle, Idle);

        Assert.False(model.Open);
        Assert.Equal("ok", model.Result);
        Assert.Equal(1, closes[0]);
    }

    /// <summary>Cancel closes a dialog without a result.</summary>
    [Fact]
    public void DialogCancelClosesWithoutResult()
    {
        var (ui, model, _) = Show("""<Dialog open="{Open, mode=TwoWay}" result="{Result, mode=TwoWay}" />""");

        ui.Frames(Idle, Idle, Idle, Key(GKey.Escape), Idle);

        Assert.False(model.Open);
        Assert.Equal(string.Empty, model.Result);
    }

    /// <summary>Dragging the title bar moves the dialog.</summary>
    [Fact]
    public void DialogDragsByItsTitleBar()
    {
        var (ui, _, _) = Show("""<Dialog title="Hi" open="true" />""");
        var before = ui.Frames(Idle, Idle, Idle);
        var top = Enumerable.Range(0, ui.Height).First(y => ui.IsColor(before, 100, y, 51, 51, 51));

        var after = ui.Frames(Press(100, top + 4), UiFrameHarness.Held(120, top + 4), UiFrameHarness.Held(120, top + 4),
            UiFrameHarness.Pointer(120, top + 4), Idle);

        Assert.True(ui.IsColor(after, 120, top + 4, 51, 51, 51));
        Assert.False(ui.IsColor(after, 55, top + 4, 51, 51, 51));
    }
}
