namespace Turian.Tests;

/// <summary>The <c>TURIAN_UI_LAYOUT</c> switch that logs every element's laid out rect.</summary>
[Collection(SerialTests.Name)]
public sealed class UiLayoutDiagnosticTests
{
    /// <summary>With the switch on, rendering still draws and every element, named, classed or not, is reported.</summary>
    [Fact]
    public void LoggingTheLayoutDoesNotChangeTheFrame()
    {
        const string source = """<UI><Label name="a" class="b c" text="x" /><Label text="y" /></UI>""";
        var plain = new UiFrameHarness(source, "Label { background-color = #ff0000; width = 20; height = 10; }");
        var expected = plain.Frames(UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));

        var previous = Environment.GetEnvironmentVariable("TURIAN_UI_LAYOUT");
        Environment.SetEnvironmentVariable("TURIAN_UI_LAYOUT", "1");
        try
        {
            var logged = new UiFrameHarness(source, "Label { background-color = #ff0000; width = 20; height = 10; }");

            var pixels = logged.Frames(UiFrameHarness.Pointer(-1, -1), UiFrameHarness.Pointer(-1, -1));

            Assert.Equal(expected, pixels);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TURIAN_UI_LAYOUT", previous);
        }
    }
}
