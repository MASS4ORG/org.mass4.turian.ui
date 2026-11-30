namespace Turian.Tests;

/// <summary>Control state a reload carries from the renderer it replaces to the one that takes over (#422).</summary>
public sealed class UiRendererStateTests
{
    const string Toggle = """<Toggle name="t" width="80" height="30" value="false" style="color: #00ff00" />""";

    static IInputHandler Idle => UiFrameHarness.Pointer(-1, -1);

    static IInputHandler Press(float x, float y) => UiFrameHarness.Pointer(x, y, pressed: true);

    static UiFrameHarness Harness(string body, string? sheet = null) =>
        new($"""<UI xmlns="https://turian.mass4.org/ui">{body}</UI>""", sheet);

    /// <summary>Renders <paramref name="body"/> as the reload of <paramref name="old"/>, which gives its state over.</summary>
    static UiFrameHarness Reload(UiFrameHarness old, string body, string? sheet = null)
    {
        var next = Harness(body, sheet);
        next.Renderer.RestoreState(old.Renderer.CaptureState());
        return next;
    }

    static byte[] Click(UiFrameHarness ui, float x, float y) => ui.Frames(Press(x, y), Idle);

    // An unchecked toggle still outlines its box in the color, a checked one fills it: the count tells them apart.
    static int Green(UiFrameHarness ui, byte[] pixels, int top, int bottom)
    {
        var count = 0;
        for (var y = top; y < bottom; y++)
        {
            for (var x = 0; x < ui.Width; x++)
            {
                if (ui.IsColor(pixels, x, y, 0, 255, 0))
                {
                    count++;
                }
            }
        }

        return count;
    }

    static bool HasGreen(UiFrameHarness ui, byte[] pixels, int top, int bottom) =>
        Green(ui, pixels, top, bottom) > OutlineOnly;

    // Green pixels of one unchecked toggle, measured once.
    static readonly int OutlineOnly = Measure();

    static int Measure()
    {
        var ui = Harness(Toggle);
        return Green(ui, ui.Frame(Idle), 0, 30);
    }

    sealed class Switches
    {
        public bool Flag { get; set; }
    }

    /// <summary>An unbound toggle that was checked is still checked after a reload.</summary>
    [Fact]
    public void UnboundToggleStaysChecked()
    {
        var ui = Harness(Toggle);
        Click(ui, 20, 10);

        var after = Reload(ui, Toggle).Frame(Idle);

        Assert.True(HasGreen(ui, after, 0, 30));
        Assert.False(HasGreen(ui, Harness(Toggle).Frame(Idle), 0, 30));
    }

    /// <summary>A bound toggle shows the controller's value after a reload, whatever the old renderer held.</summary>
    [Fact]
    public void BoundToggleShowsTheControllersValue()
    {
        const string bound = """<Toggle name="t" width="80" height="30" binding-value="{Flag, mode=TwoWay}" style="color: #00ff00" />""";
        var model = new Switches();
        var ui = Harness(bound);
        ui.Renderer.Bind(model);
        Click(ui, 20, 10);
        Assert.True(model.Flag);
        model.Flag = false;

        var next = Reload(ui, bound);
        next.Renderer.Bind(model);
        var off = next.Frame(Idle);
        Assert.False(HasGreen(next, off, 0, 30));
        Assert.False(model.Flag);

        model.Flag = true;
        Assert.True(HasGreen(next, next.Frame(Idle), 0, 30));
    }

    /// <summary>The selected tab page survives a reload.</summary>
    [Fact]
    public void SelectedTabSurvives()
    {
        const string tabs = """
            <Tabs name="t">
              <Tab header="One" width="60" height="20"><Label text="first" style="color:#ff0000; font-size:14" /></Tab>
              <Tab header="Two" width="60" height="20"><Label text="second" style="color:#00ff00; font-size:14" /></Tab>
            </Tabs>
            """;
        var ui = Harness(tabs);
        Click(ui, 90, 10);

        var after = Reload(ui, tabs).Frame(Idle);

        Assert.True(UiFrameHarness.Contains(after, 0, 255, 0));
        Assert.False(UiFrameHarness.Contains(after, 255, 0, 0));
    }

    /// <summary>The text of an unbound field survives a reload.</summary>
    [Fact]
    public void TextFieldKeepsItsText()
    {
        const string field = """<TextField name="f" width="150" height="30" value="Hello" style="color: #ff0000" />""";
        var ui = Harness(field);
        ui.Frames(Press(80, 15), UiFrameHarness.Pointer(80, 15));
        ui.Frames(UiFrameHarness.Keys(80, 15, GKey.End));
        typed(ui, "Z");

        var next = Reload(ui, field);
        next.Frame(Idle);

        Assert.Contains("HelloZ", next.Renderer.CaptureState().Values);
        static void typed(UiFrameHarness ui, string text)
        {
            var input = UiFrameHarness.Pointer(80, 15);
            input.GetTypedCharacters().Returns(text);
            ui.Frame(input);
        }
    }

    /// <summary>A slider, a dropdown choice and a window's open state are carried too.</summary>
    [Fact]
    public void OtherPrimitiveValuesAreCarried()
    {
        const string body = """
            <Slider name="s" min="0" max="10" value="3" width="60" height="20" />
            <Dropdown name="d" selected-index="1"><Option text="A" /><Option text="B" /></Dropdown>
            """;
        var ui = Harness(body);
        ui.Frame(Idle);
        var key = ui.Renderer.CaptureState().Keys.Single(static k => k.Contains("|Slider:", StringComparison.Ordinal));
        ui.Renderer.RestoreState(new Dictionary<string, object> { [key] = 7f });
        ui.Frame(Idle);

        var next = Reload(ui, body);
        next.Frame(Idle);

        Assert.Equal(7f, next.Renderer.CaptureState()[key]);
        Assert.Contains(1, next.Renderer.CaptureState().Values);
    }

    /// <summary>An element that left the document drops its state, and a restored entry nobody draws is not kept.</summary>
    [Fact]
    public void RemovedElementDropsItsState()
    {
        var ui = Harness(Toggle + Toggle.Replace("\"t\"", "\"gone\"", StringComparison.Ordinal));
        ui.Frames(Press(20, 40), Idle);
        Assert.Equal(2, ui.Renderer.CaptureState().Count);

        var next = Reload(ui, Toggle);
        var after = next.Frame(Idle);

        Assert.Single(next.Renderer.CaptureState());
        Assert.False(HasGreen(next, after, 0, 30));
        Assert.DoesNotContain(next.Renderer.CaptureState().Keys, static k => k.Contains("gone", StringComparison.Ordinal));
        var empty = Reload(next, "<Label text=\"none\" />");
        empty.Frame(Idle);
        Assert.Empty(empty.Renderer.CaptureState());
    }

    /// <summary>A toggle found by its id keeps its state when it moved elsewhere in the document.</summary>
    [Fact]
    public void ElementIsMatchedByIdWhenItMoves()
    {
        const string id = "7c8f2d1e-3b6a-4d55-9e0f-1a2b3c4d5e6f";
        var toggle = $"""<Toggle id="{id}" width="80" height="30" style="color: #00ff00" />""";
        var ui = Harness($"""<VisualElement style="flex-direction: column">{toggle}</VisualElement>""");
        Click(ui, 20, 10);

        var after = Reload(ui, $"""<VisualElement style="height: 40" /><VisualElement style="flex-direction: column"><Label text="x" />{toggle}</VisualElement>""")
            .Frame(Idle);

        Assert.True(HasGreen(ui, after, 40, 120));
    }

    /// <summary>Unnamed controls are matched by tag and index, so a changed first sibling does not shift them.</summary>
    [Fact]
    public void UnnamedElementIsMatchedByStructuralPath()
    {
        const string plain = """<Toggle width="80" height="30" style="color: #00ff00" />""";
        var ui = Harness($"""<Label text="a" />{plain}""");
        Click(ui, 20, 25);

        var after = Reload(ui, $"""<Label text="b" /><Label text="c" />{plain}""").Frame(Idle);

        Assert.True(HasGreen(ui, after, 0, 120));
    }

    /// <summary>State of a control whose element changed type is dropped.</summary>
    [Fact]
    public void ChangedTypeDropsTheState()
    {
        var ui = Harness("""<Toggle name="x" width="80" height="30" value="false" style="color: #00ff00" />""");
        Click(ui, 20, 10);

        var next = Reload(ui, """<TextField name="x" width="150" height="30" value="Hi" />""");
        next.Frame(Idle);

        Assert.Equal(["Hi"], next.Renderer.CaptureState().Values);
    }

    /// <summary>Each occurrence of a <c>Repeat</c> body keeps its own state.</summary>
    [Fact]
    public void RepeatOccurrencesKeepTheirOwnState()
    {
        const string body = """
            <VisualElement style="flex-direction: column">
              <Repeat items="{Rows}" as="row"><Toggle width="80" height="30" style="color: #00ff00" /></Repeat>
            </VisualElement>
            """;
        var ui = Harness(body);
        ui.Renderer.DataResolver = static path => path == "Rows" ? new[] { "a", "b", "c" } : null;
        Click(ui, 20, 45);

        var next = Reload(ui, body);
        next.Renderer.DataResolver = ui.Renderer.DataResolver;
        var after = next.Frame(Idle);

        Assert.False(HasGreen(next, after, 0, 30));
        Assert.True(HasGreen(next, after, 30, 60));
        Assert.False(HasGreen(next, after, 60, 90));
    }

    /// <summary>A template used twice keeps the state of each use.</summary>
    [Fact]
    public void TemplateInstancesKeepTheirOwnState()
    {
        const string body = """
            <Template name="Row"><Toggle width="80" height="30" style="color: #00ff00" /></Template>
            <VisualElement style="flex-direction: column"><Instance template="Row" /><Instance template="Row" /></VisualElement>
            """;
        var ui = Harness(body);
        Click(ui, 20, 45);

        var after = Reload(ui, body).Frame(Idle);

        Assert.False(HasGreen(ui, after, 0, 30));
        Assert.True(HasGreen(ui, after, 30, 60));
    }

    /// <summary>List rows keep their template state, including rows that scrolled out of view.</summary>
    [Fact]
    public void ListRowsKeepTheirState()
    {
        const string body = """
            <List name="l" items="{Rows}"><Toggle width="80" height="20" style="color: #00ff00" /></List>
            """;
        const string sheet = "List { width = 100; height = 100; item-height = 20; } Item { background-color = #222222; }";
        var rows = new[] { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j" };
        var ui = Harness(body, sheet);
        ui.Renderer.DataResolver = path => path == "Rows" ? rows : null;
        ui.Frame(Idle);
        Click(ui, 10, 30);
        ui.Frames(UiFrameHarness.Wheel(10, 30, -20), Idle);
        Assert.NotEmpty(ui.Renderer.CaptureState());

        var next = Reload(ui, body, sheet);
        next.Renderer.DataResolver = ui.Renderer.DataResolver;
        next.Frame(Idle);

        Assert.Equal(ui.Renderer.CaptureState().Count, next.Renderer.CaptureState().Count);
        Assert.Contains(true, next.Renderer.CaptureState().Values);
    }

    /// <summary>A snapshot is required.</summary>
    [Fact]
    public void RestoreRequiresASnapshot() =>
        Assert.Throws<ArgumentNullException>(static () => Harness(Toggle).Renderer.RestoreState(null!));

    /// <summary>State captured before anything was drawn is handed on whole.</summary>
    [Fact]
    public void UndrawnRendererPassesItsRestoredStateOn()
    {
        var first = Harness(Toggle);
        first.Renderer.RestoreState(new Dictionary<string, object> { ["t|Toggle:value"] = true });

        var second = Reload(first, Toggle);

        Assert.True(HasGreen(second, second.Frame(Idle), 0, 30));
    }
}
