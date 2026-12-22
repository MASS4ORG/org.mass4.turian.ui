namespace Turian.Tests;

/// <summary>A panel with <see cref="UiDocumentComponent.FitToSafeArea"/> lays out inside the service's safe rectangle.</summary>
public sealed class UiSafeAreaTests
{
    const string Ui = """
        <UI>
          <VisualElement name="root" style="width: 100%; height: 100%; flex-direction: column">
            <VisualElement name="topLeft" style="width: 40; height: 30; align-self: start" />
            <VisualElement style="flex-grow: 1" />
            <VisualElement name="bottomRight" style="width: 40; height: 30; align-self: end" />
          </VisualElement>
        </UI>
        """;

    static readonly SafeAreaInsets PresetAInsets = new(0, 141, 0, 102);
    static readonly SafeAreaInsets PresetBInsets = new(0, 48, 0, 40);

    static SafeAreaService Service(Int2 screen, SafeAreaInsets insets)
    {
        var service = new SafeAreaService();
        service.SetScreen(screen);
        service.SetInsets(insets);
        return service;
    }

    /// <summary>Lays the document out through the manager's layer rule and returns each named element's rect.</summary>
    static Dictionary<string, Rect> Layout(UiDocumentComponent panel, int width, int height)
    {
        var rects = new Dictionary<string, Rect>(StringComparer.Ordinal);
        UiFrameHarness? harness = null;
        harness = new UiFrameHarness(Ui, width: width, height: height)
        {
            Build = () => gui =>
            {
                var (origin, size) = UiManager.LayerArea(panel, new Vector2(width, height));
                UiManager.DrawLayer(gui, Guid.Empty, harness!.Renderer.Render, size, 0, origin);
            },
        };
        harness.Renderer.ElementBoundsSink = (element, rect, _) =>
        {
            if (element.Name is { } name)
            {
                rects[name] = rect;
            }
        };
        harness.Frame();
        return rects;
    }

    /// <summary>Anchored elements stay inside the safe rect, and follow it when the preset changes.</summary>
    [Fact]
    public void FitToSafeArea_KeepsAnchoredElementsInsideAndFollowsPresetSwitch()
    {
        var service = Service(new Int2(1170, 2532), PresetAInsets);
        var panel = new UiDocumentComponent { FitToSafeArea = true, SafeArea = service };

        var a = Layout(panel, 1170, 2532);
        Assert.True(a["topLeft"].Y >= 141f - 0.5f);
        Assert.True(a["bottomRight"].Y + a["bottomRight"].H <= 2532f - 102f + 0.5f);

        service.SetScreen(new Int2(1640, 2360));
        service.SetInsets(PresetBInsets);
        var b = Layout(panel, 1640, 2360);
        Assert.Equal(48f, b["topLeft"].Y, 0.5);
        Assert.Equal(2360f - 40f, b["bottomRight"].Y + b["bottomRight"].H, 0.5);
    }

    /// <summary>The overlay may be rasterised at another size than the screen; the safe rect scales with it.</summary>
    [Fact]
    public void LayerArea_ScalesTheSafeRectToTheOverlaySize()
    {
        var panel = new UiDocumentComponent
        {
            FitToSafeArea = true,
            SafeArea = Service(new Int2(1000, 2000), new SafeAreaInsets(100, 200, 100, 200)),
        };

        var (origin, size) = UiManager.LayerArea(panel, new Vector2(500, 1000));

        Assert.Equal(new Vector2(50, 100), origin);
        Assert.Equal(new Vector2(400, 800), size);
    }

    /// <summary>Without the flag, without a service or before the screen is known, the whole surface is used.</summary>
    [Fact]
    public void LayerArea_UsesTheWholeSurfaceUnlessFittingToAKnownSafeArea()
    {
        var full = new Vector2(300, 600);
        var service = Service(new Int2(300, 600), PresetAInsets);

        Assert.Equal((Vector2.Zero, full), UiManager.LayerArea(new UiDocumentComponent { SafeArea = service }, full));
        Assert.Equal((Vector2.Zero, full), UiManager.LayerArea(new UiDocumentComponent { FitToSafeArea = true }, full));
        Assert.Equal(
            (Vector2.Zero, full),
            UiManager.LayerArea(new UiDocumentComponent { FitToSafeArea = true, SafeArea = new SafeAreaService() }, full));
    }

    /// <summary>Recorded bounds and pointer hit-tests share one space: a painted node's screen rect equals its recorded rect.</summary>
    [Fact]
    public void FitToSafeArea_RecordedBoundsMatchHitTestSpace()
    {
        var panel = new UiDocumentComponent
        {
            FitToSafeArea = true,
            SafeArea = Service(new Int2(1170, 2532), PresetAInsets),
        };
        Rect recorded = default;
        List<LayoutNode> painted = [];
        UiFrameHarness? harness = null;
        harness = new UiFrameHarness(Ui.Replace("width: 40; height: 30;", "width: 40; height: 30; background-color: red;"),
            width: 1170, height: 2532)
        {
            Build = () => gui =>
            {
                var (origin, size) = UiManager.LayerArea(panel, new Vector2(1170, 2532));
                UiManager.DrawLayer(gui, Guid.Empty, harness!.Renderer.Render, size, 0, origin);
                if (gui.Pass == Pass.Pass1Build)
                {
                    painted = [.. harness.Renderer.PaintedNodes];
                }
            },
        };
        harness.Renderer.TrackPointerBounds = true;
        harness.Renderer.ElementBoundsSink = (element, rect, _) =>
        {
            if (element.Name == "topLeft")
            {
                recorded = rect;
            }
        };
        harness.Frame();

        var node = painted.First(n => n.Rect.Y < 1000f);
        var screen = node.LocalToScreen(node.Rect);
        Assert.Equal(recorded.X, screen.X, 0.5);
        Assert.Equal(recorded.Y, screen.Y, 0.5);
    }

    /// <summary>With the flag off, elements ignore the insets and sit at the screen edges.</summary>
    [Fact]
    public void FitToSafeAreaOff_IgnoresTheInsets()
    {
        var panel = new UiDocumentComponent { SafeArea = Service(new Int2(1170, 2532), PresetAInsets) };

        var rects = Layout(panel, 1170, 2532);

        Assert.Equal(0f, rects["topLeft"].Y, 0.5);
        Assert.Equal(2532f, rects["bottomRight"].Y + rects["bottomRight"].H, 0.5);
    }
}
