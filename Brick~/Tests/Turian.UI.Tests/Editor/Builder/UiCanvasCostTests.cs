using System.Diagnostics;

namespace Turian.Tests;

/// <summary>What the canvas costs per frame with the layout overlays on and off, on a document of about two hundred elements.</summary>
public sealed class UiCanvasCostTests(ITestOutputHelper output) : IDisposable
{
    const int Frames = 300;
    const int Warmup = 10;
    const int Items = 200;

    // Generous fixed bound per frame, in milliseconds: the overlays touch one selected element, not the document.
    const double FrameBoundMilliseconds = 50;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    /// <summary>
    /// Draws the canvas for 300 frames with one element selected, with the overlays off and then on. The overlays are
    /// timed against a fixed bound; no seam counts the layout lookups, so the off path is only bounded in time.
    /// </summary>
    [Fact]
    public void OverlayFrameCostStaysUnderAFixedBound()
    {
        var (_, document, _) = project.Open("many.ui", Generate());
        var panel = new UiCanvasPanel(project.Workspace, document.Id);
        driver.Draw(panel);
        Press(panel, GKey.D1);
        document.Session.Select([document.Session.Tree.Named("item100")]);

        var off = Measure(panel, document, overlays: false);
        var on = Measure(panel, document, overlays: true);

        output.WriteLine($"Canvas frame, {Items} elements, one selected: overlays off {off:0.000} ms, on {on:0.000} ms "
                         + $"over {Frames} frames.");
        Assert.True(off < FrameBoundMilliseconds, $"Overlays off took {off:0.000} ms per frame.");
        Assert.True(on < FrameBoundMilliseconds, $"Overlays on took {on:0.000} ms per frame.");
    }

    // The average time of one frame over the measured frames, after a warm-up that renders the preview.
    double Measure(UiCanvasPanel panel, UiWorkspaceDocument document, bool overlays)
    {
        document.Views.SetLayoutOverlays(overlays);
        for (var i = 0; i < Warmup; i++)
        {
            driver.Draw(panel);
        }

        var clock = Stopwatch.StartNew();
        for (var i = 0; i < Frames; i++)
        {
            driver.Draw(panel);
        }

        clock.Stop();
        return clock.Elapsed.TotalMilliseconds / Frames;
    }

    // A root of fixed-size children, each one a leaf that the overlay touches only when it is selected.
    static string Generate()
    {
        var builder = new StringBuilder("<UI>\n  <VisualElement name=\"root\" style=\"width: 1200px; gap: 4; padding: 4\">\n");
        for (var i = 0; i < Items; i++)
        {
            builder.Append($"    <VisualElement name=\"item{i}\" style=\"width: 200px; height: 10px; margin: 1\" />\n");
        }

        return builder.Append("  </VisualElement>\n</UI>\n").ToString();
    }

    void Press(UiCanvasPanel panel, GKey key)
    {
        driver.Input.IsKeyPressed(key).Returns(true);
        driver.Draw(panel);
        driver.Input.IsKeyPressed(key).Returns(false);
        driver.Draw(panel);
    }
}
