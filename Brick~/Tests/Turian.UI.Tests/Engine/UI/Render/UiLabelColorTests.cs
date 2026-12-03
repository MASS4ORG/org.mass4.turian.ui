namespace Turian.Tests;

/// <summary>A widget's text takes the color of its node's live style: state classes, ancestors and pseudo states.</summary>
public sealed class UiLabelColorTests
{
    const string sheet = """
        Button, Tab { color = #0000ff; font-size = 40; }
        Button:hover { color = #00ff00; }
        Button:disabled { color = #ffff00; }
        Tabs.pill Tab.selected { color = #ff0000; }
        """;

    /// <summary>A rule with a state class and an ancestor reaches the header text.</summary>
    [Fact]
    public void SelectedTabHeaderTakesTheSelectedColor()
    {
        var ui = new UiFrameHarness("""<UI><Tabs class="pill"><Tab header="WWW" /></Tabs></UI>""", sheet);

        var pixels = ui.Frames(UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));

        Assert.True(UiFrameHarness.Contains(pixels, 255, 0, 0));
        Assert.False(UiFrameHarness.Contains(pixels, 0, 0, 255));
    }

    /// <summary>Resting, hovered and disabled buttons each draw their own text color.</summary>
    [Theory]
    [InlineData("", -1, 0, 0, 255)]
    [InlineData("", 20, 0, 255, 0)]
    [InlineData("enabled=\"false\"", 20, 255, 255, 0)]
    public void ButtonTextFollowsPseudoStates(string attributes, int pointer, int r, int g, int b)
    {
        var ui = new UiFrameHarness($"""<UI><Button text="WWW" {attributes} /></UI>""", sheet);
        var input = UiFrameHarness.Pointer(pointer, pointer);

        var pixels = ui.Frames(input, input, input);

        Assert.True(UiFrameHarness.Contains(pixels, (byte)r, (byte)g, (byte)b));
    }
}
