namespace Turian.Tests;

/// <summary>The <c>&lt;Checkbox&gt;</c>, <c>&lt;RadioGroup&gt;</c> and <c>&lt;ButtonGroup&gt;</c> elements.</summary>
public sealed class UiChoiceInputTests
{
    /// <summary>Text is transparent so platform-dependent glyphs never cover a probed pixel.</summary>
    const string sheet = """
        Checkbox, Radio, ButtonGroupItem { color = transparent; }
        Checkbox indicator { width = 16; height = 16; background-color = #333333; }
        Checkbox indicator:checked { background-color = #00ff00; }
        Checkbox indicator:mixed { background-color = #ffff00; }
        Radio { width = 100; height = 20; }
        Radio indicator { width = 12; height = 12; background-color = #333333; }
        Radio indicator:checked { background-color = #00ff00; }
        ButtonGroupItem { width = 40; height = 20; background-color = #333333; }
        ButtonGroupItem:checked { background-color = #00ff00; }
        """;

    sealed class Form
    {
        /// <summary>The bound checkbox value.</summary>
        public bool On { get; set; }

        /// <summary>The bound radio value.</summary>
        public string Quality { get; set; } = "a";

        /// <summary>The bound radio index.</summary>
        public int Index { get; set; }

        /// <summary>The bound button group values.</summary>
        public string Picked { get; set; } = string.Empty;

        /// <summary>The bound button group index.</summary>
        public int PickedIndex { get; set; } = -1;
    }

    static (UiFrameHarness Ui, Form Model) Open(string body)
    {
        var model = new Form();
        var ui = new UiFrameHarness($"<UI>{body}</UI>", sheet);
        ui.Renderer.Bind(model);
        return (ui, model);
    }

    const string checkbox = """<Checkbox name="c" checked="{On, mode=TwoWay}" value-changed="OnChanged" />""";

    /// <summary>A click flips the value, writes the binding back and raises the event once.</summary>
    [Fact]
    public void CheckboxClickTogglesAndWritesBack()
    {
        var (ui, model) = Open(checkbox);
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;

        UiInputKit.Click(ui, 8, 8);
        Assert.True(model.On);
        UiInputKit.Click(ui, 8, 8);

        Assert.False(model.On);
        Assert.Equal(2, changes);
    }

    /// <summary>The indicator part matches <c>:checked</c> and <c>:mixed</c>.</summary>
    [Fact]
    public void CheckboxIndicatorFollowsItsState()
    {
        var (ui, model) = Open(checkbox);
        Assert.True(ui.IsColor(ui.Frame(UiInputKit.Idle), 2, 2, 0x33, 0x33, 0x33));
        model.On = true;
        Assert.True(ui.IsColor(ui.Frames(UiInputKit.Idle, UiInputKit.Idle), 2, 2, 0, 255, 0));

        var mixed = new UiFrameHarness("""<UI><Checkbox checked="true" mixed="true" /></UI>""", sheet);
        Assert.True(mixed.IsColor(mixed.Frame(UiInputKit.Idle), 2, 2, 255, 255, 0));
    }

    /// <summary>Space and the gamepad's Accept flip a focused checkbox; a mixed box becomes checked.</summary>
    [Fact]
    public void CheckboxKeyboardAndGamepadToggle()
    {
        var (ui, model) = Open(checkbox);
        var pad = ui.UseGamepad();
        UiInputKit.Click(ui, 8, 8);

        ui.Frames(UiInputKit.Key(GKey.Space), UiInputKit.Idle);
        Assert.False(model.On);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);
        Assert.True(model.On);

        var mixed = new UiFrameHarness("""<UI><Checkbox name="m" checked="{On, mode=TwoWay}" mixed="true" /></UI>""",
            sheet);
        var mixedModel = new Form();
        mixed.Renderer.Bind(mixedModel);
        UiInputKit.Click(mixed, 8, 8);
        Assert.True(mixedModel.On);
    }

    /// <summary>A disabled checkbox never changes.</summary>
    [Fact]
    public void DisabledCheckboxIgnoresInput()
    {
        var (ui, model) = Open("""<Checkbox checked="{On, mode=TwoWay}" enabled="false" />""");

        UiInputKit.Click(ui, 8, 8);
        ui.Frames(UiInputKit.Key(GKey.Space), UiInputKit.Idle);

        Assert.False(model.On);
    }

    const string radios = """
        <RadioGroup name="g" value="{Quality, mode=TwoWay}" selected-index="{Index, mode=TwoWay}"
                    value-changed="OnChanged" {0}>
          <Radio text="A" value="a" /><Radio text="B" value="b" /><Radio text="C" value="c" enabled="false" />
        </RadioGroup>
        """;

    static string Radios(string attributes = "") => radios.Replace("{0}", attributes, StringComparison.Ordinal);

    /// <summary>A click chooses a radio, writes both bindings and raises the event.</summary>
    [Fact]
    public void RadioClickChoosesAndWritesBack()
    {
        var (ui, model) = Open(Radios());
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;

        UiInputKit.Click(ui, 50, 30);

        Assert.Equal("b", model.Quality);
        Assert.Equal(1, model.Index);
        Assert.Equal(1, changes);
        UiInputKit.Click(ui, 50, 30);
        Assert.Equal(1, changes);
    }

    /// <summary>A disabled radio cannot be chosen and the dot and indicator follow the choice.</summary>
    [Fact]
    public void RadioDisabledIsSkippedAndIndicatorFollowsTheChoice()
    {
        var (ui, model) = Open(Radios());

        UiInputKit.Click(ui, 50, 60);
        Assert.Equal("a", model.Quality);

        var pixels = ui.Frame(UiInputKit.Idle);
        Assert.True(ui.IsColor(pixels, 6, 6, 0, 255, 0), "the chosen radio's indicator should match :checked");
        Assert.True(ui.IsColor(pixels, 6, 33, 0x33, 0x33, 0x33));
    }

    /// <summary>The choice follows a bound value alone, a literal value or a literal index.</summary>
    [Fact]
    public void RadioChoiceComesFromTheValueOrTheLiteralAttributes()
    {
        const string group = """
            <RadioGroup {0}><Radio text="A" value="a" /><Radio text="B" value="b" /></RadioGroup>
            """;
        var (bound, model) = Open(group.Replace("{0}", "value=\"{Quality, mode=TwoWay}\"", StringComparison.Ordinal));
        model.Quality = "b";
        Assert.True(bound.IsColor(bound.Frames(UiInputKit.Idle, UiInputKit.Idle), 6, 33, 0, 255, 0));
        UiInputKit.Click(bound, 50, 10);
        Assert.Equal("a", model.Quality);

        var (literal, _) = Open(group.Replace("{0}", "value=\"b\"", StringComparison.Ordinal));
        Assert.True(literal.IsColor(literal.Frame(UiInputKit.Idle), 6, 33, 0, 255, 0));
        UiInputKit.Click(literal, 50, 10);
        Assert.True(literal.IsColor(literal.Frame(UiInputKit.Idle), 6, 6, 0, 255, 0));

        var (indexed, _) = Open(group.Replace("{0}", "selected-index=\"1\"", StringComparison.Ordinal));
        Assert.True(indexed.IsColor(indexed.Frame(UiInputKit.Idle), 6, 33, 0, 255, 0));
    }

    /// <summary>Arrows move focus and the choice along the group, skipping a disabled radio and wrapping.</summary>
    [Fact]
    public void RadioArrowsRoveSkippingDisabled()
    {
        var (ui, model) = Open(Radios());
        UiInputKit.Click(ui, 50, 10);

        ui.Frames(UiInputKit.Key(GKey.Down), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("b", model.Quality);
        ui.Frames(UiInputKit.Key(GKey.Down), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("a", model.Quality);
        ui.Frames(UiInputKit.Key(GKey.End), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("b", model.Quality);
        ui.Frames(UiInputKit.Key(GKey.Home), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("a", model.Quality);
    }

    /// <summary>A horizontal group answers to Left and Right and a gamepad moves it too.</summary>
    [Fact]
    public void RadioHorizontalAndGamepad()
    {
        var (ui, model) = Open(Radios("orientation=\"horizontal\""));
        var pad = ui.UseGamepad();
        UiInputKit.Click(ui, 50, 10);

        ui.Frames(UiInputKit.Key(GKey.Right), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("b", model.Quality);
        UiInputKit.Pad(ui, pad, SemanticAction.Left);
        ui.Frame(UiInputKit.Idle);
        Assert.Equal("a", model.Quality);
    }

    /// <summary>The arrows across the group's axis leave the choice alone.</summary>
    [Theory]
    [InlineData("", GKey.Right, GKey.Left)]
    [InlineData("orientation=\"horizontal\"", GKey.Down, GKey.Up)]
    public void RadioArrowsAcrossTheAxisKeepTheChoice(string attributes, GKey first, GKey second)
    {
        var (ui, model) = Open(Radios(attributes));
        UiInputKit.Click(ui, 50, 10);

        ui.Frames(UiInputKit.Key(first), UiInputKit.Idle, UiInputKit.Key(second), UiInputKit.Idle, UiInputKit.Idle);

        Assert.Equal("a", model.Quality);
    }

    /// <summary>Tab leaves the group at once, since only one radio is a tab stop.</summary>
    [Fact]
    public void RadioGroupIsOneTabStop()
    {
        var (ui, _) = Open(Radios() + """<Button name="after" text="x" width="40" height="20" />""");
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);
        UiInputKit.Click(ui, 50, 10);
        var first = ui.FocusedId;

        ui.Frames(UiInputKit.Key(GKey.Tab), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal("after", ui.FocusedId);
        ui.Frames(UiInputKit.Key(GKey.Tab), UiInputKit.Idle, UiInputKit.Idle);

        Assert.Equal(first, ui.FocusedId);
    }

    /// <summary>A disabled group never changes.</summary>
    [Fact]
    public void RadioDisabledGroupIgnoresInput()
    {
        var (ui, model) = Open(Radios("enabled=\"false\""));

        UiInputKit.Click(ui, 50, 30);

        Assert.Equal("a", model.Quality);
    }

    static string Group(string attributes) => $$"""
        <ButtonGroup name="g" click="OnClick" value-changed="OnChanged" {{attributes}}>
          <ButtonGroupItem text="A" value="a" /><ButtonGroupItem text="B" value="b" />
          <ButtonGroupItem text="C" value="c" enabled="false" />
        </ButtonGroup>
        """;

    /// <summary>Multiple selection toggles items into the bound comma-separated values.</summary>
    [Fact]
    public void ButtonGroupMultipleTogglesValues()
    {
        var (ui, model) = Open(Group("selection=\"multiple\" selected-values=\"{Picked, mode=TwoWay}\""));
        var clicks = 0;
        var changes = 0;
        ui.Renderer.Handlers["OnClick"] = () => clicks++;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;

        UiInputKit.Click(ui, 20, 10);
        UiInputKit.Click(ui, 60, 10);
        Assert.Equal("a,b", model.Picked);
        Assert.True(ui.IsColor(ui.Frame(UiInputKit.Idle), 20, 10, 0, 255, 0));
        UiInputKit.Click(ui, 20, 10);
        UiInputKit.Click(ui, 100, 10);

        Assert.Equal("b", model.Picked);
        Assert.Equal(3, clicks);
        Assert.Equal(3, changes);
    }

    /// <summary>Single selection keeps exactly one item and writes its index and value.</summary>
    [Fact]
    public void ButtonGroupSingleSelectsOne()
    {
        var (ui, model) = Open(Group(
            "selection=\"single\" selected-index=\"{PickedIndex, mode=TwoWay}\" "
            + "selected-values=\"{Picked, mode=TwoWay}\""));

        UiInputKit.Click(ui, 20, 10);
        UiInputKit.Click(ui, 60, 10);

        Assert.Equal(1, model.PickedIndex);
        Assert.Equal("b", model.Picked);
        var pixels = ui.Frame(UiInputKit.Idle);
        Assert.True(ui.IsColor(pixels, 60, 10, 0, 255, 0));
        Assert.True(ui.IsColor(pixels, 20, 10, 0x33, 0x33, 0x33));
    }

    /// <summary>An action group raises click per activation and keeps no selection.</summary>
    [Fact]
    public void ButtonGroupNoneOnlyClicks()
    {
        var (ui, model) = Open(Group("selected-values=\"{Picked, mode=TwoWay}\""));
        var clicks = 0;
        ui.Renderer.Handlers["OnClick"] = () => clicks++;

        UiInputKit.Click(ui, 20, 10);
        UiInputKit.Click(ui, 20, 10);

        Assert.Equal(2, clicks);
        Assert.Equal(string.Empty, model.Picked);
    }

    /// <summary>Arrows move focus only; Enter and Accept activate, and a disabled item is skipped.</summary>
    [Fact]
    public void ButtonGroupKeyboardAndGamepad()
    {
        var (ui, _) = Open(Group("selection=\"none\""));
        var pad = ui.UseGamepad();
        var clicks = 0;
        ui.Renderer.Handlers["OnClick"] = () => clicks++;
        UiInputKit.Click(ui, 20, 10);

        ui.Frames(UiInputKit.Key(GKey.Right), UiInputKit.Idle, UiInputKit.Idle);
        Assert.Equal(1, clicks);
        ui.Frames(UiInputKit.Key(GKey.Enter), UiInputKit.Idle);
        Assert.Equal(2, clicks);
        ui.Frames(UiInputKit.Key(GKey.Right), UiInputKit.Idle, UiInputKit.Idle);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);

        Assert.Equal(3, clicks);
    }

    /// <summary>A vertical group stacks its items, and a disabled group ignores clicks.</summary>
    [Fact]
    public void ButtonGroupVerticalAndDisabled()
    {
        var (ui, model) = Open(Group("selection=\"multiple\" orientation=\"vertical\" "
            + "selected-values=\"{Picked, mode=TwoWay}\""));
        UiInputKit.Click(ui, 20, 30);
        Assert.Equal("b", model.Picked);

        var (off, offModel) = Open(Group("selection=\"multiple\" enabled=\"false\" "
            + "selected-values=\"{Picked, mode=TwoWay}\""));
        UiInputKit.Click(off, 20, 10);
        Assert.Equal(string.Empty, offModel.Picked);
    }
}
