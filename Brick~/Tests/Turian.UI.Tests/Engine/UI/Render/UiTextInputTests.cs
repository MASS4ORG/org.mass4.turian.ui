namespace Turian.Tests;

/// <summary>The TextArea, PasswordInput, NumberField and SearchField elements.</summary>
public sealed class UiTextInputTests
{
    /// <summary>Text is transparent so platform-dependent glyphs never cover a probed pixel.</summary>
    const string sheet = """
        TextArea, PasswordInput, NumberField, SearchField { color = transparent; background-color = #333333; }
        TextArea { width = 150; height = 60; }
        PasswordInput, NumberField { width = 150; height = 24; }
        SearchField { width = 150; height = 24; }
        SearchIcon { width = 16; height = 16; background-color = #ff0000; }
        ClearButton { width = 16; height = 16; background-color = #00ff00; }
        """;

    sealed class Form
    {
        /// <summary>The bound text.</summary>
        public string Notes { get; set; } = string.Empty;

        /// <summary>The bound number.</summary>
        public double Amount { get; set; } = 3;

        /// <summary>The bound second number.</summary>
        public double Other { get; set; } = 1;

        /// <summary>The bound mixed flag.</summary>
        public bool IsMixed { get; set; }
    }

    static (UiFrameHarness Ui, Form Model) Open(string body)
    {
        var model = new Form();
        var ui = new UiFrameHarness($"<UI>{body}</UI>", sheet);
        ui.Renderer.Bind(model);
        return (ui, model);
    }

    static void Focus(UiFrameHarness ui, float x, float y) =>
        ui.Frames(UiInputKit.Press(x, y), UiFrameHarness.Pointer(x, y));

    static void KeyAt(UiFrameHarness ui, float x, float y, GKey key) => ui.Frame(UiFrameHarness.Keys(x, y, key));

    /// <summary>Typing and Enter edit a multi-line area, write it back and raise the event for each edit.</summary>
    [Fact]
    public void TextAreaEditsSeveralLines()
    {
        var (ui, model) = Open("""<TextArea text="{Notes, mode=TwoWay}" value-changed="OnChanged" />""");
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;

        Focus(ui, 50, 20);
        UiInputKit.Type(ui, 50, 20, "ab");
        UiInputKit.Type(ui, 50, 20, "\n");
        UiInputKit.Type(ui, 50, 20, "c");

        Assert.Equal("ab\nc", model.Notes);
        Assert.Equal(3, changes);
    }

    /// <summary>A dragged selection is painted in the selection color, one line or several.</summary>
    [Theory]
    [InlineData("TextArea", "ab\ncd", 60)]
    [InlineData("PasswordInput", "abcdef", 10)]
    public void SelectionIsPaintedInTheSelectionColor(string tag, string text, float y)
    {
        var (ui, model) = Open($$"""<{{tag}} text="{Notes, mode=TwoWay}" style="selection-color: #00ff00" />""");
        model.Notes = text;
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        Focus(ui, 2, 4);
        var pixels = ui.Frames(UiInputKit.Press(2, 4), UiFrameHarness.Held(140, y - 2));

        Assert.True(UiFrameHarness.Contains(pixels, 0, 255, 0), "the selection should be filled");
    }

    /// <summary>A disabled area takes no input, and a focused one has the area's size.</summary>
    [Fact]
    public void TextAreaDisabledIgnoresInput()
    {
        var (ui, model) = Open("""<TextArea text="{Notes, mode=TwoWay}" enabled="false" />""");

        Focus(ui, 50, 20);
        UiInputKit.Type(ui, 50, 20, "x");

        Assert.Equal(string.Empty, model.Notes);
        Assert.True(ui.IsColor(ui.Frame(UiInputKit.Idle), 100, 50, 0x33, 0x33, 0x33));
    }

    /// <summary>The area has a default size where no rule gives one.</summary>
    [Fact]
    public void TextAreaHasADefaultSize()
    {
        var ui = new UiFrameHarness("""<UI><TextArea style="background-color: #00ff00" /></UI>""", width: 400,
            height: 200);

        var pixels = ui.Frame(UiInputKit.Idle);

        Assert.True(ui.IsColor(pixels, 290, 90, 0, 255, 0));
        Assert.False(ui.IsColor(pixels, 310, 90, 0, 255, 0));
    }

    /// <summary>A password input writes what is typed, raises the events and submits on Enter.</summary>
    [Fact]
    public void PasswordInputEditsAndSubmits()
    {
        var (ui, model) = Open(
            """<PasswordInput text="{Notes, mode=TwoWay}" value-changed="OnChanged" submit="OnSubmit" />""");
        var changes = 0;
        var submits = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;
        ui.Renderer.Handlers["OnSubmit"] = () => submits++;

        Focus(ui, 50, 10);
        UiInputKit.Type(ui, 50, 10, "hunter2");
        KeyAt(ui, 50, 10, GKey.Enter);

        Assert.Equal("hunter2", model.Notes);
        Assert.Equal(1, changes);
        Assert.Equal(1, submits);
    }

    /// <summary>Copy and cut never put a password on the platform clipboard.</summary>
    [Theory]
    [InlineData(GKey.C)]
    [InlineData(GKey.X)]
    public void PasswordInputDoesNotCopySecrets(GKey key)
    {
        var (ui, model) = Open("""<PasswordInput text="{Notes, mode=TwoWay}" />""");
        model.Notes = "secret";
        Focus(ui, 50, 10);
        var input = UiFrameHarness.Keys(50, 10, key);
        input.IsKeyDown(GKey.LeftControl).Returns(true);

        ui.Frame(input);

        input.DidNotReceive().SetClipboardText(Arg.Any<string>());
    }

    /// <summary>Engine text reaches the focused bound field only once for each input frame.</summary>
    [Fact]
    public void EngineTextReachesFocusedFieldOnce()
    {
        var (ui, model) = Open("""<TextField value="{Notes, mode=TwoWay}" width="150" height="24" />""");
        var source = new BufferedInputSource();
        ui.UseEngineInput(source);
        source.TypeText("ignored");
        ui.Frame();
        Assert.Equal(string.Empty, model.Notes);

        source.NewFrame();
        source.PushMouseMove(new Vector2(50, 10));
        source.PushMouseDown(SilkMouseButton.Left);
        source.TypeText("é");
        ui.Frame();
        Assert.Empty(model.Notes);
        source.NewFrame();
        source.PushMouseUp(SilkMouseButton.Left);
        ui.Frame();
        Assert.Equal("é", model.Notes);
        source.NewFrame();
        source.TypeText("😀");
        ui.Frame();
        ui.Frame();

        Assert.Equal("é😀", model.Notes);
        source.NewFrame();
        source.TypeText("😀");
        ui.Frame();
        Assert.Equal("é😀😀", model.Notes);
    }

    /// <summary>The secret is not drawn, with a text color that would show the characters or their mask.</summary>
    [Fact]
    public void PasswordInputDrawsOnlyTheMask()
    {
        var ui = new UiFrameHarness("""
            <UI><PasswordInput name="p" text="WWWWWWWW" style="color: #ff0000; width: 150; height: 24" mask-char=" " />
            </UI>
            """);

        Assert.False(UiFrameHarness.Contains(ui.Frame(UiInputKit.Idle), 255, 0, 0));
        var masked = new UiFrameHarness("""
            <UI><PasswordInput text="WWWWWWWW" style="color: #ff0000; width: 150; height: 24" mask-char="#" /></UI>
            """);
        Assert.True(UiFrameHarness.Contains(masked.Frame(UiInputKit.Idle), 255, 0, 0));
    }

    /// <summary>A disabled password input takes no input.</summary>
    [Fact]
    public void PasswordInputDisabledIgnoresInput()
    {
        var (ui, model) = Open("""<PasswordInput text="{Notes, mode=TwoWay}" enabled="false" />""");

        Focus(ui, 50, 10);
        UiInputKit.Type(ui, 50, 10, "x");

        Assert.Equal(string.Empty, model.Notes);
    }

    const string numbers = """
        <NumberField name="a" value="{Amount, mode=TwoWay}" value-changed="OnChanged" min="0" max="10" />
        <NumberField name="b" value="{Other, mode=TwoWay}" />
        """;

    static void Replace(UiFrameHarness ui, float x, float y, string text)
    {
        Focus(ui, x, y);
        KeyAt(ui, x, y, GKey.End);
        for (var i = 0; i < 6; i++)
        {
            KeyAt(ui, x, y, GKey.Backspace);
        }

        UiInputKit.Type(ui, x, y, text);
    }

    /// <summary>Enter commits typed text as a number, clamped to the range.</summary>
    [Fact]
    public void NumberFieldCommitsOnEnterAndClamps()
    {
        var (ui, model) = Open(numbers);
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;

        Replace(ui, 50, 10, "7");
        KeyAt(ui, 50, 10, GKey.Enter);
        Assert.Equal(7, model.Amount);
        Assert.Equal(1, changes);

        Replace(ui, 50, 10, "42");
        KeyAt(ui, 50, 10, GKey.Enter);
        Assert.Equal(10, model.Amount);
    }

    /// <summary>Invalid text reverts to the previous number.</summary>
    [Fact]
    public void NumberFieldRevertsInvalidText()
    {
        var (ui, model) = Open(numbers);

        Replace(ui, 50, 10, "abc");
        KeyAt(ui, 50, 10, GKey.Enter);

        Assert.Equal(3, model.Amount);
    }

    /// <summary>Losing focus commits the text too.</summary>
    [Fact]
    public void NumberFieldCommitsOnFocusLoss()
    {
        var (ui, model) = Open(numbers);

        Replace(ui, 50, 10, "6");
        Assert.Equal(3, model.Amount);
        ui.Frames(UiInputKit.Press(50, 36), UiFrameHarness.Pointer(50, 36), UiFrameHarness.Pointer(50, 36));

        Assert.Equal(6, model.Amount);
    }

    /// <summary>A mixed field shows a dash where a value would be, and a value entered clears the flag.</summary>
    [Fact]
    public void NumberFieldMixedShowsADashUntilAValueIsEntered()
    {
        const string style = "style=\"color: #ff0000; width: 150; height: 24\" format=\";;\"";
        var mixed = new UiFrameHarness($"""<UI><NumberField value="3" mixed="true" {style} /></UI>""");
        var plain = new UiFrameHarness($"""<UI><NumberField value="3" {style} /></UI>""");
        Assert.True(UiFrameHarness.Contains(mixed.Frames(UiInputKit.Idle, UiInputKit.Idle), 255, 0, 0));
        Assert.False(UiFrameHarness.Contains(plain.Frames(UiInputKit.Idle, UiInputKit.Idle), 255, 0, 0));

        var (ui, model) = Open("""<NumberField value="{Amount, mode=TwoWay}" mixed="{IsMixed, mode=TwoWay}" />""");
        model.IsMixed = true;

        Replace(ui, 50, 10, "7");
        KeyAt(ui, 50, 10, GKey.Enter);

        Assert.Equal(7, model.Amount);
        Assert.False(model.IsMixed);
    }

    /// <summary>A disabled number field keeps its value.</summary>
    [Fact]
    public void NumberFieldDisabledIgnoresInput()
    {
        var (ui, model) = Open("""<NumberField value="{Amount, mode=TwoWay}" enabled="false" />""");

        Replace(ui, 50, 10, "9");
        KeyAt(ui, 50, 10, GKey.Enter);

        Assert.Equal(3, model.Amount);
    }

    static (UiFrameHarness Ui, Form Model) Search(string text = "")
    {
        var (ui, model) = Open(
            """<SearchField text="{Notes, mode=TwoWay}" value-changed="OnChanged" submit="OnSubmit" />""");
        model.Notes = text;
        return (ui, model);
    }

    /// <summary>The icon is always drawn and the clear button only while there is text.</summary>
    [Fact]
    public void SearchFieldShowsTheClearButtonOnlyWithText()
    {
        var (empty, _) = Search();
        var emptyPixels = empty.Frames(UiInputKit.Idle, UiInputKit.Idle);
        Assert.True(empty.IsColor(emptyPixels, 8, 12, 255, 0, 0), "the icon part should be drawn");
        Assert.False(empty.IsColor(emptyPixels, 142, 12, 0, 255, 0));

        var (filled, _) = Search("hi");
        var pixels = filled.Frames(UiInputKit.Idle, UiInputKit.Idle);
        Assert.True(filled.IsColor(pixels, 142, 12, 0, 255, 0), "the clear button should show");
    }

    /// <summary>Clicking the clear button empties the box, raises the change and takes Cancel.</summary>
    [Fact]
    public void SearchFieldClearButtonClears()
    {
        var (ui, model) = Search("hi");
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        ui.Frame(UiInputKit.Press(142, 12));

        Assert.Equal(string.Empty, model.Notes);
        Assert.Equal(1, changes);
        Assert.True(ui.Renderer.CancelClaims > 0);
    }

    /// <summary>Cancel clears a box with text and takes the key; on an empty box it is left for the document.</summary>
    [Fact]
    public void SearchFieldCancelClaimRules()
    {
        var (ui, model) = Search("hi");
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);
        Focus(ui, 60, 12);

        KeyAt(ui, 60, 12, GKey.Escape);
        Assert.Equal(string.Empty, model.Notes);
        Assert.True(ui.Renderer.CancelClaims > 0);

        KeyAt(ui, 60, 12, GKey.Escape);
        Assert.Equal(0, ui.Renderer.CancelClaims);
    }

    /// <summary>Typing writes the text and Enter raises submit.</summary>
    [Fact]
    public void SearchFieldTypesAndSubmits()
    {
        var (ui, model) = Search();
        var submits = 0;
        ui.Renderer.Handlers["OnSubmit"] = () => submits++;

        Focus(ui, 60, 12);
        UiInputKit.Type(ui, 60, 12, "cat");
        KeyAt(ui, 60, 12, GKey.Enter);

        Assert.Equal("cat", model.Notes);
        Assert.Equal(1, submits);
    }

    /// <summary>A disabled search field neither types nor clears.</summary>
    [Fact]
    public void SearchFieldDisabledIgnoresInput()
    {
        var model = new Form { Notes = "hi" };
        var ui = new UiFrameHarness("""<UI><SearchField text="{Notes, mode=TwoWay}" enabled="false" /></UI>""", sheet);
        ui.Renderer.Bind(model);
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        ui.Frame(UiInputKit.Press(142, 12));
        Focus(ui, 60, 12);
        UiInputKit.Type(ui, 60, 12, "x");

        Assert.Equal("hi", model.Notes);
    }
}
