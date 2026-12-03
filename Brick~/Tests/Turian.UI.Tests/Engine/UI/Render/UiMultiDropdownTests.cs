namespace Turian.Tests;

/// <summary>The <c>&lt;MultiDropdown&gt;</c> element: several choices, select all, clear, input and binding.</summary>
public sealed class UiMultiDropdownTests
{
    /// <summary>Text is transparent so platform-dependent glyphs never cover a probed pixel.</summary>
    const string sheet = """
        MultiDropdown, Option { color = transparent; }
        MultiDropdown { width = 120; height = 24; background-color = #333333; }
        MultiDropdown:empty { background-color = #ff00ff; }
        MultiDropdown:open { background-color = #0000ff; }
        Listbox { flex-direction = column; background-color = #222222; }
        Option { width = expand; height = 20; background-color = #00ffff; }
        Option:selected { background-color = #00ff00; }
        Option:highlighted { background-color = #ff0000; }
        """;

    const string options = """
        <Option text="Low" value="low" /><Option text="Medium" value="medium" /><Option>High</Option>
        """;

    sealed class Graphics
    {
        /// <summary>The bound values.</summary>
        public string Picked { get; set; } = string.Empty;
    }

    static (UiFrameHarness Ui, Graphics Model) Open(string attributes = "")
    {
        var model = new Graphics();
        var ui = new UiFrameHarness($$"""
            <UI><MultiDropdown name="m" selected-values="{Picked, mode=TwoWay}" value-changed="OnChanged"
                               {{attributes}}>{{options}}</MultiDropdown></UI>
            """, sheet, 200, 240);
        ui.Renderer.Bind(model);
        return (ui, model);
    }

    static IInputHandler PressButton => UiInputKit.Press(40, 12);

    /// <summary>Row <paramref name="index"/> of the list: select all, clear, then the options, each 20 tall.</summary>
    static IInputHandler PressRow(int index) => UiInputKit.Press(40, 24 + (index * 20) + 10);

    /// <summary>Choosing options adds and removes them, in option order, and leaves the list open.</summary>
    [Fact]
    public void ChoosingTogglesOptionsAndKeepsTheListOpen()
    {
        var (ui, model) = Open();
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;
        Assert.True(ui.IsColor(ui.Frame(UiInputKit.Idle), 2, 2, 255, 0, 255), "nothing chosen is :empty");

        ui.Frames(PressButton, UiInputKit.Idle);
        ui.Frames(PressRow(3), UiInputKit.Idle);
        ui.Frames(PressRow(2), UiInputKit.Idle);

        Assert.Equal("low,medium", model.Picked);
        Assert.Equal(2, changes);
        var pixels = ui.Frame(UiInputKit.Idle);
        Assert.True(ui.IsColor(pixels, 40, 94, 0, 255, 0), "chosen rows should match :selected");
        Assert.True(ui.IsColor(pixels, 40, 114, 0, 255, 255), "other rows should stay open and unselected");
        ui.Frames(PressRow(2), UiInputKit.Idle);
        Assert.Equal("medium", model.Picked);
    }

    /// <summary>Select all chooses every option and clear removes them all.</summary>
    [Fact]
    public void SelectAllAndClearRows()
    {
        var (ui, model) = Open();
        ui.Frames(PressButton, UiInputKit.Idle);

        ui.Frames(PressRow(0), UiInputKit.Idle);
        Assert.Equal("low,medium,High", model.Picked);
        ui.Frames(PressRow(1), UiInputKit.Idle);

        Assert.Equal(string.Empty, model.Picked);
    }

    /// <summary>A value the options do not have stays in the selection.</summary>
    [Fact]
    public void UnknownSelectedValuesSurvive()
    {
        var (ui, model) = Open();
        model.Picked = "gone";
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        ui.Frames(PressButton, UiInputKit.Idle);
        ui.Frames(PressRow(2), UiInputKit.Idle);

        Assert.Equal("low,gone", model.Picked);
    }

    /// <summary>Keys move the highlight and Enter chooses without closing; Escape closes.</summary>
    [Fact]
    public void KeyboardOperatesTheDropdown()
    {
        var (ui, model) = Open();

        ui.Frames(PressButton, UiInputKit.Key(GKey.Down), UiInputKit.Key(GKey.Enter), UiInputKit.Idle);
        Assert.Equal("low,medium,High", model.Picked);
        Assert.True(ui.IsColor(ui.Frame(UiInputKit.Idle), 40, 94, 0, 255, 0), "the list should stay open");
        ui.Frames(UiInputKit.Key(GKey.Down), UiInputKit.Key(GKey.Enter), UiInputKit.Idle);
        Assert.Equal(string.Empty, model.Picked);
        ui.Frames(UiInputKit.Key(GKey.Escape), UiInputKit.Idle);
        Assert.False(UiFrameHarness.Contains(ui.Frame(UiInputKit.Idle), 0, 255, 255));
    }

    /// <summary>A gamepad opens, moves through and chooses rows.</summary>
    [Fact]
    public void GamepadOperatesTheDropdown()
    {
        var (ui, model) = Open();
        var pad = ui.UseGamepad();
        ui.Frames(PressButton, UiInputKit.Idle, UiInputKit.Key(GKey.Escape), UiInputKit.Idle);

        foreach (var action in new[] { SemanticAction.Accept, SemanticAction.Down, SemanticAction.Down,
                     SemanticAction.Down, SemanticAction.Accept })
        {
            UiInputKit.Pad(ui, pad, action);
        }

        Assert.Equal("low", model.Picked);
    }

    /// <summary>A press outside closes the list and a disabled dropdown never opens.</summary>
    [Fact]
    public void OutsidePressDismissesAndDisabledStaysClosed()
    {
        var (ui, _) = Open();
        ui.Frames(PressButton, UiInputKit.Idle, UiInputKit.Press(190, 110));
        Assert.False(UiFrameHarness.Contains(ui.Frame(UiInputKit.Idle), 0, 255, 255));

        var (off, model) = Open("enabled=\"false\"");
        off.Frames(PressButton, UiInputKit.Idle);
        Assert.False(UiFrameHarness.Contains(off.Frame(UiInputKit.Idle), 0, 255, 255));
        Assert.Equal(string.Empty, model.Picked);
    }

    sealed record Resolution(string Name, int Width);

    sealed class Display
    {
        /// <summary>The bound items.</summary>
        public List<Resolution> Resolutions { get; } = [new("HD", 1280), new("Full HD", 1920)];

        /// <summary>The bound values.</summary>
        public string Picked { get; set; } = string.Empty;
    }

    /// <summary>Bound items are labelled by a member and chosen by that label.</summary>
    [Fact]
    public void BoundItemsAreChosenByLabel()
    {
        var model = new Display();
        var ui = new UiFrameHarness("""
            <UI><MultiDropdown items="{Resolutions}" display-member="Name" selected-values="{Picked, mode=TwoWay}" />
            </UI>
            """, sheet, 200, 240);
        ui.Renderer.Bind(model);

        ui.Frames(PressButton, UiInputKit.Idle);
        ui.Frames(PressRow(3), UiInputKit.Idle);

        Assert.Equal("Full HD", model.Picked);
    }
}
