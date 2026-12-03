namespace Turian.Tests;

/// <summary>Where the <c>&lt;RadioGroup&gt;</c> places its radios.</summary>
public sealed class UiRadioLayoutTests
{
    /// <summary>Text is transparent so platform-dependent glyphs never cover a probed pixel.</summary>
    const string sheet = """
        Radio { color = transparent; align-items = center; }
        Radio indicator { width = 12; height = 12; background-color = #ff0000; }
        """;

    const string labels = """
        <Radio text="Hi" /><Radio text="A much longer radio label" /><Radio text="Mid size" />
        """;

    /// <summary>The leftmost red pixel of every row band that has any, top to bottom.</summary>
    static List<int> IndicatorLefts(UiFrameHarness ui, byte[] pixels)
    {
        var lefts = new List<int>();
        var inBand = false;
        for (var y = 0; y < ui.Height; y++)
        {
            var left = -1;
            for (var x = 0; x < ui.Width && left < 0; x++)
            {
                left = ui.IsColor(pixels, x, y, 255, 0, 0) ? x : -1;
            }

            if (left >= 0 && !inBand)
            {
                lefts.Add(left);
            }

            inBand = left >= 0;
        }

        return lefts;
    }

    /// <summary>In a vertical group every radio starts at the group's left edge, whatever its label's width.</summary>
    [Fact]
    public void VerticalRadiosShareTheirLeftEdge()
    {
        var ui = new UiFrameHarness($"<UI><RadioGroup>{labels}</RadioGroup></UI>", sheet);

        var lefts = IndicatorLefts(ui, ui.Frames(UiInputKit.Idle, UiInputKit.Idle));

        Assert.Equal(3, lefts.Count);
        Assert.Single(lefts.Distinct());
    }

    /// <summary>A horizontal group still lays its radios out side by side, each after the one before.</summary>
    [Fact]
    public void HorizontalRadiosSitSideBySide()
    {
        var ui = new UiFrameHarness($"""<UI><RadioGroup orientation="horizontal">{labels}</RadioGroup></UI>""", sheet,
            width: 400);

        var pixels = ui.Frames(UiInputKit.Idle, UiInputKit.Idle);
        var reds = 0;
        for (var x = 0; x < ui.Width; x++)
        {
            var column = ui.IsColor(pixels, x, 6, 255, 0, 0);
            reds += column && (x == 0 || !ui.IsColor(pixels, x - 1, 6, 255, 0, 0)) ? 1 : 0;
        }

        Assert.Equal(3, reds);
    }
}
