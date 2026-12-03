namespace Turian.Tests;

/// <summary>The <c>&lt;ColorPicker&gt;</c> element: swatch, popup editor and every way of adjusting it.</summary>
public sealed class UiColorPickerTests
{
    const string sheet = "ColorPicker { width = 30; height = 20; color = transparent; }";

    // With no popup rules the fallbacks lay the popup out from (0, 20): 8 padding and gap, a 200 by 140 area,
    // 16 tall strips, a row of channel fields and the hex field.
    const float areaX = 108;
    const float areaTop = 28;
    const float areaHeight = 140;
    const float hueY = 184;
    const float alphaY = 208;
    const float hexY = 266;

    sealed class Theme
    {
        /// <summary>The bound color.</summary>
        public GuiColor Tint { get; set; } = GuiColor.FromArgb(255, 255, 0, 0);
    }

    static (UiFrameHarness Ui, Theme Model) Open(string attributes = "", GuiColor? tint = null)
    {
        var model = new Theme();
        if (tint is { } color)
        {
            model.Tint = color;
        }

        var ui = new UiFrameHarness($$"""
            <UI><ColorPicker name="c" value="{Tint, mode=TwoWay}" value-changed="OnChanged" {{attributes}} /></UI>
            """, sheet, 300, 400);
        ui.Renderer.Bind(model);
        return (ui, model);
    }

    static void OpenPopup(UiFrameHarness ui) => ui.Frames(UiInputKit.Press(15, 10), UiInputKit.Idle);

    static bool PopupShows(UiFrameHarness ui) => ui.IsColor(ui.Frame(UiInputKit.Idle), 4, 30, 38, 38, 42);

    /// <summary>The swatch shows the color, and a translucent one over a checker when alpha is on.</summary>
    [Fact]
    public void SwatchShowsTheColor()
    {
        var (opaque, _) = Open("alpha=\"false\"", GuiColor.FromArgb(255, 0, 200, 0));
        Assert.True(opaque.IsColor(opaque.Frames(UiInputKit.Idle, UiInputKit.Idle), 15, 10, 0, 200, 0));

        var (translucent, _) = Open(tint: GuiColor.FromArgb(0, 0, 200, 0));
        Assert.False(translucent.IsColor(translucent.Frames(UiInputKit.Idle, UiInputKit.Idle), 15, 10, 0, 200, 0),
            "a transparent color should show the checker");
    }

    /// <summary>A click opens the editor below the swatch and Escape or a press outside closes it.</summary>
    [Fact]
    public void PopupOpensAndCloses()
    {
        var (ui, _) = Open();
        Assert.False(PopupShows(ui));

        OpenPopup(ui);
        Assert.True(PopupShows(ui));
        ui.Frames(UiInputKit.Key(GKey.Escape), UiInputKit.Idle);
        Assert.False(PopupShows(ui));

        OpenPopup(ui);
        ui.Frames(UiInputKit.Press(280, 380), UiInputKit.Idle);
        Assert.False(PopupShows(ui));
    }

    /// <summary>Picking on the saturation and value area sets both and keeps the hue.</summary>
    [Fact]
    public void AreaPickSetsSaturationAndValue()
    {
        var (ui, model) = Open();
        var changes = 0;
        ui.Renderer.Handlers["OnChanged"] = () => changes++;
        OpenPopup(ui);

        ui.Frames(UiInputKit.Press(areaX + 99, areaTop + areaHeight - 1), UiInputKit.Idle);

        Assert.True(model.Tint.R < 8 && model.Tint.G < 8 && model.Tint.B < 8, $"value was zero: {model.Tint}");
        Assert.Equal(1, changes);
    }

    /// <summary>Picking on the hue strip sets the hue, and on the alpha strip the alpha.</summary>
    [Fact]
    public void StripPicksSetHueAndAlpha()
    {
        var (ui, model) = Open();
        OpenPopup(ui);

        ui.Frames(UiInputKit.Press(areaX, hueY), UiInputKit.Idle);
        Assert.True(model.Tint.R < 10 && model.Tint.G > 245 && model.Tint.B > 245, $"half way is cyan: {model.Tint}");

        ui.Frames(UiInputKit.Press(areaX, alphaY), UiInputKit.Idle);
        Assert.InRange(model.Tint.A, 124, 132);
    }

    /// <summary>Dragging keeps picking until the button is released.</summary>
    [Fact]
    public void DragKeepsPicking()
    {
        var (ui, model) = Open();
        OpenPopup(ui);

        ui.Frames(UiInputKit.Press(areaX - 99, hueY), UiFrameHarness.Held(areaX + 99, hueY - 40));
        Assert.True(model.Tint.R > 245, $"the hue ran to red again: {model.Tint}");
        ui.Frames(UiFrameHarness.Held(areaX, hueY), UiInputKit.Idle);
        Assert.True(model.Tint.R < 10, $"the drag followed the pointer: {model.Tint}");
        ui.Frames(UiFrameHarness.Pointer(areaX + 50, hueY), UiInputKit.Idle);
        Assert.True(model.Tint.R < 10);
    }

    /// <summary>A typed hex commits on Enter, and one that is not a color reverts.</summary>
    [Fact]
    public void HexFieldCommitsOnEnter()
    {
        var (ui, model) = Open();
        OpenPopup(ui);
        ui.Frames(UiInputKit.Press(areaX, hexY), UiFrameHarness.Pointer(areaX, hexY));
        for (var i = 0; i < 12; i++)
        {
            ui.Frame(UiFrameHarness.Keys(areaX, hexY, GKey.End));
            ui.Frame(UiFrameHarness.Keys(areaX, hexY, GKey.Backspace));
        }

        UiInputKit.Type(ui, areaX, hexY, "#00ff00");
        ui.Frame(UiFrameHarness.Keys(areaX, hexY, GKey.Enter));

        Assert.Equal(GuiColor.FromArgb(255, 0, 255, 0), model.Tint);

        UiInputKit.Type(ui, areaX, hexY, "zz");
        ui.Frame(UiFrameHarness.Keys(areaX, hexY, GKey.Enter));
        Assert.Equal(GuiColor.FromArgb(255, 0, 255, 0), model.Tint);
    }

    /// <summary>The value round trips through hex: a short spelling reads and the written one is hex.</summary>
    [Fact]
    public void HexRoundTrips()
    {
        var ui = new UiFrameHarness("""<UI><ColorPicker value="#f80" /></UI>""", sheet);
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        Assert.Equal("#FF8800", UiAttributeValue.Format(GuiColor.FromArgb(255, 255, 136, 0), typeof(GuiColor)),
            ignoreCase: true);
        Assert.Equal("#FF880080", UiAttributeValue.Format(GuiColor.FromArgb(128, 255, 136, 0), typeof(GuiColor)),
            ignoreCase: true);
        Assert.True(UiAttributeValue.TryParse("#f808", typeof(GuiColor), out var parsed));
        Assert.Equal(GuiColor.FromArgb(136, 255, 136, 0), parsed);
    }

    /// <summary>With alpha off the value stays opaque however the popup is edited.</summary>
    [Fact]
    public void AlphaOffKeepsTheColorOpaque()
    {
        var (ui, model) = Open("alpha=\"false\"", GuiColor.FromArgb(128, 255, 0, 0));
        OpenPopup(ui);

        ui.Frames(UiInputKit.Press(areaX, hueY), UiInputKit.Idle);

        Assert.Equal(255, model.Tint.A);
    }

    /// <summary>Keys open the editor, adjust the area, and Escape hands focus back.</summary>
    [Fact]
    public void KeyboardOperatesThePicker()
    {
        var (ui, model) = Open("mode=\"hsv\"", GuiColor.FromArgb(255, 128, 128, 128));

        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);
        var focus = ui.FocusedId;
        ui.Frames(UiInputKit.Key(GKey.Enter), UiInputKit.Idle);
        Assert.True(PopupShows(ui), $"focus {focus} now {ui.FocusedId}");
        ui.Frames(UiInputKit.Key(GKey.Right), UiInputKit.Idle, UiInputKit.Key(GKey.Right), UiInputKit.Idle);
        Assert.True(model.Tint.R > model.Tint.G, $"saturation grew: {model.Tint}");

        ui.Frames(UiInputKit.Key(GKey.Escape), UiInputKit.Idle, UiInputKit.Idle);
        Assert.False(PopupShows(ui));
        ui.Frames(UiInputKit.Key(GKey.Enter), UiInputKit.Idle);
        Assert.True(PopupShows(ui));
    }

    /// <summary>A gamepad opens the editor and moves the hue with the directions.</summary>
    [Fact]
    public void GamepadOperatesThePicker()
    {
        var (ui, model) = Open(tint: GuiColor.FromArgb(255, 128, 128, 128));
        var pad = ui.UseGamepad();
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);

        UiInputKit.Pad(ui, pad, SemanticAction.Accept);
        ui.Frame(UiInputKit.Idle);
        UiInputKit.Pad(ui, pad, SemanticAction.Right);
        UiInputKit.Pad(ui, pad, SemanticAction.Up);

        Assert.True(PopupShows(ui));
        Assert.NotEqual(GuiColor.FromArgb(255, 128, 128, 128), model.Tint);
        UiInputKit.Pad(ui, pad, SemanticAction.Cancel);
        Assert.False(PopupShows(ui));
    }

    /// <summary>The strips step with the directions, Home and End, and the tab actions move on.</summary>
    [Fact]
    public void GamepadAndKeysAdjustTheStrips()
    {
        var (ui, model) = Open();
        var pad = ui.UseGamepad();
        ui.Frames(UiInputKit.Idle, UiInputKit.Idle);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);

        UiInputKit.Pad(ui, pad, SemanticAction.NextTab);
        UiInputKit.Pad(ui, pad, SemanticAction.Right);
        Assert.True(model.Tint.G > 0, $"the hue stepped: {model.Tint}");
        ui.Frames(UiInputKit.Key(GKey.Home), UiInputKit.Idle);
        Assert.Equal(0, model.Tint.G);
        ui.Frames(UiInputKit.Key(GKey.End), UiInputKit.Idle);
        Assert.Equal(0, model.Tint.G);

        UiInputKit.Pad(ui, pad, SemanticAction.Down);
        UiInputKit.Pad(ui, pad, SemanticAction.Left);
        UiInputKit.Pad(ui, pad, SemanticAction.Up);
        UiInputKit.Pad(ui, pad, SemanticAction.PreviousTab);

        Assert.True(PopupShows(ui));
    }

    /// <summary>A disabled picker never opens or changes.</summary>
    [Fact]
    public void DisabledPickerStaysClosed()
    {
        var (ui, model) = Open("enabled=\"false\"");

        OpenPopup(ui);

        Assert.False(PopupShows(ui));
        Assert.Equal(GuiColor.FromArgb(255, 255, 0, 0), model.Tint);
    }
}
