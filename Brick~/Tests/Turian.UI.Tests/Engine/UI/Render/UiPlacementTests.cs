namespace Turian.Tests;

/// <summary>Measured rectangles for <c>position: absolute</c> and <c>aspect-ratio</c> at more than one screen size.</summary>
public sealed class UiPlacementTests
{
    static Rect Measure(string xml, int width, int height, string? sheet = null, string name = "a")
    {
        // The root is sized in pixels, since a headless surface reports a slightly larger screen than it has.
        var renderer = new UiRenderer(UiXmlParser.Parse(xml.Replace("SCREEN", $"width:{width}; height:{height}")));
        if (sheet is not null)
        {
            renderer.StyleSheets.Add(StyleSheet.Parse(sheet));
        }

        var rect = new Rect();
        renderer.ElementBoundsSink = (element, bounds, _) =>
        {
            if (element.Name == name)
            {
                rect = bounds;
            }
        };

        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var gui = new Gui { Input = Substitute.For<IInputHandler>() };
        gui.SetStage(Pass.Pass1Build);
        gui.BeginFrame(surface.Canvas);
        renderer.Render(gui);
        gui.CalculateLayout();
        gui.SetStage(Pass.Pass2Render);
        renderer.Render(gui);
        gui.Render();
        gui.EndFrame();
        return rect;
    }

    static string Doc(string style, string content = "") =>
        $"""
         <UI><VisualElement name="root" style="SCREEN">
           <VisualElement name="a" style="{style}">{content}</VisualElement>
           <VisualElement name="b" style="height:30"/>
         </VisualElement></UI>
         """;

    static void Equal(Rect actual, float x, float y, float w, float h)
    {
        Assert.Equal(x, actual.X, 1f);
        Assert.Equal(y, actual.Y, 1f);
        Assert.Equal(w, actual.W, 1f);
        Assert.Equal(h, actual.H, 1f);
    }

    /// <summary>Offsets pin to their edges, opposite offsets stretch, and percentages follow the parent.</summary>
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void Absolute_PinsAndStretches(int w, int h)
    {
        Equal(Measure(Doc("position:absolute; left:10; top:5%; width:100; height:50"), w, h),
            10, h * 0.05f, 100, 50);
        Equal(Measure(Doc("position:absolute; right:10; bottom:20; width:100; height:50"), w, h),
            w - 110, h - 70, 100, 50);
        Equal(Measure(Doc("position:absolute; right:10%; bottom:0; width:25%; height:10%"), w, h),
            w * 0.65f, h * 0.9f, w * 0.25f, h * 0.1f);
        Equal(Measure(Doc("position:absolute; left:10; right:30; top:10%; bottom:10%"), w, h),
            10, h * 0.1f, w - 40, h * 0.8f);
    }

    /// <summary>An element sized by its content is still pinned by its far edge.</summary>
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void Absolute_ContentSized_PinsFarEdge(int w, int h)
    {
        var rect = Measure(Doc("position:absolute; right:0; bottom:0",
            """<VisualElement style="width:60; height:40"/>"""), w, h);

        Equal(rect, w - 60, h - 40, 60, 40);
    }

    /// <summary>An absolute element takes no room from its siblings.</summary>
    [Fact]
    public void Absolute_LeavesTheFlow()
    {
        var sibling = Measure(Doc("position:absolute; left:0; top:0; width:100; height:50"), 800, 600, name: "b");

        Equal(sibling, 0, 0, 800, 30);
    }

    /// <summary>The unset axis follows the set one, whether that is pixels or a percentage, in and out of the flow.</summary>
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void AspectRatio_DerivesTheMissingAxis(int w, int h)
    {
        Equal(Measure(Doc("width:50%; aspect-ratio:16/9"), w, h), 0, 0, w * 0.5f, w * 0.5f * 9 / 16);
        Equal(Measure(Doc("height:50%; aspect-ratio:2"), w, h), 0, 0, h, h * 0.5f);
        Equal(Measure(Doc("position:absolute; right:0; bottom:0; height:25%; aspect-ratio:16:9"), w, h),
            w - (h * 0.25f * 16 / 9), h * 0.75f, h * 0.25f * 16 / 9, h * 0.25f);
        Equal(Measure(Doc("position:absolute; left:0; right:0; bottom:0; aspect-ratio:8"), w, h),
            0, h - (w / 8f), w, w / 8f);
    }

    /// <summary>A row parent derives both directions too.</summary>
    [Fact]
    public void AspectRatio_InARow()
    {
        const string Xml = """
                           <UI><VisualElement style="width:800; height:200; flex-direction:row">
                             <VisualElement name="a" style="height:100; aspect-ratio:3"/>
                             <VisualElement name="b" style="width:90; aspect-ratio:1.5"/>
                           </VisualElement></UI>
                           """;

        Equal(Measure(Xml, 800, 600), 0, 0, 300, 100);
        Equal(Measure(Xml, 800, 600, name: "b"), 300, 0, 90, 60);
    }

    /// <summary>Style sheet rules place elements too, including descendant and name selectors; inline wins.</summary>
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void StyleSheet_Places(int w, int h)
    {
        const string Sheet = """
                             VisualElement VisualElement { position = absolute; right = 0; bottom = 0; }
                             .x { height = 10px; }
                             #a { width = 20%; aspect-ratio = 16/9; }
                             """;

        var rect = Measure(Doc(""), w, h, Sheet);
        Equal(rect, w * 0.8f, h - (w * 0.2f * 9 / 16), w * 0.2f, w * 0.2f * 9 / 16);

        var inline = Measure(Doc("right:50"), w, h, Sheet);
        Assert.Equal(w * 0.8f - 50, inline.X, 1f);
    }

    /// <summary>A label pins to a corner with its own size, from inline style or a rule, and reports being absolute.</summary>
    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void Label_IsPlaced(int w, int h)
    {
        const string Xml = """
                           <UI><VisualElement style="SCREEN">
                             <Label name="a" style="position:absolute; right:10; bottom:20; width:100; height:30">hp</Label>
                             <Label name="b" style="position:absolute; right:0; top:0">ammo</Label>
                             <Label name="c">plain</Label>
                           </VisualElement></UI>
                           """;

        Equal(Measure(Xml, w, h), w - 110, h - 50, 100, 30);
        var content = Measure(Xml, w, h, name: "b");
        Assert.Equal(w, content.X + content.W, 1f);
        Assert.InRange(content.W, 1f, 200f);
        const string Bare = """<UI><VisualElement style="SCREEN"><Label name="a">hp</Label></VisualElement></UI>""";
        Equal(Measure(Bare, w, h, "#a { position = absolute; left = 5; bottom = 0; width = 50; height = 20; }"), 5, h - 20, 50, 20);
    }

    /// <summary>A label nothing sizes stays a bare text node; a sized one gains a box around it.</summary>
    [Fact]
    public void Label_OnlyGetsABoxWhenAsked()
    {
        Assert.Equal(Nodes("<Label>hp</Label>"), Nodes("""<Label style="color:#fff; margin:2">hp</Label>"""));
        Assert.Equal(Nodes("<Label>hp</Label>") + 1, Nodes("""<Label style="width:50">hp</Label>"""));
    }

    static int Nodes(string label)
    {
        var renderer = new UiRenderer(UiXmlParser.Parse($"<UI><VisualElement>{label}</VisualElement></UI>"));
        using var surface = SKSurface.Create(new SKImageInfo(100, 100));
        var gui = new Gui { Input = Substitute.For<IInputHandler>() };
        gui.SetStage(Pass.Pass1Build);
        gui.BeginFrame(surface.Canvas);
        renderer.Render(gui);
        return Count(gui.RootNode!);

        static int Count(LayoutNode node) => 1 + node.ChildNodes.Sum(Count);
    }

    /// <summary>A headless image lays out in units of the canvas scale and rasterizes in pixels.</summary>
    [Fact]
    public void RenderPng_CanvasScale()
    {
        var renderer = new UiRenderer(UiXmlParser.Parse(
            """
            <UI><VisualElement name="a"
              style="position:absolute; right:0; bottom:0; width:50; height:40; background-color:#ff0000"/></UI>
            """));
        var rect = new Rect();
        renderer.ElementBoundsSink = (_, bounds, _) => rect = bounds;

        var png = UiImageRenderer.RenderPng(
            gui => UiManager.DrawLayer(gui, Guid.Empty, renderer.Render, new Vector2(200, 100), 0),
            400, 200, canvasScale: 2f);

        Equal(rect, 150, 60, 50, 40);
        using var image = SKBitmap.Decode(png);
        Assert.Equal(400, image.Width);
        Assert.Equal(SKColors.Red, image.GetPixel(302, 122));
        Assert.Equal(SKColors.Red, image.GetPixel(397, 197));
        Assert.NotEqual(SKColors.Red, image.GetPixel(296, 116));
    }

    /// <summary>The layout values say whether an element left the flow.</summary>
    [Fact]
    public void Layout_ReportsAbsolute()
    {
        var renderer = new UiRenderer(UiXmlParser.Parse(Doc("position:absolute; left:0").Replace("SCREEN", "")));
        var absolute = new Dictionary<string, bool>(StringComparer.Ordinal);
        renderer.ElementLayoutSink = (element, layout) => absolute[element.Name!] = layout.IsAbsolute;

        UiImageRenderer.RenderPng(renderer.Render, 200, 200);

        Assert.True(absolute["a"]);
        Assert.False(absolute["b"]);
    }

    /// <summary>Ratios read from a slash, a colon or a number; anything else is ignored.</summary>
    [Theory]
    [InlineData("16/9", 1.7777f)]
    [InlineData("4 : 3", 1.3333f)]
    [InlineData("2", 2f)]
    [InlineData("0", 0f)]
    [InlineData("1/0", 0f)]
    [InlineData("a/b", 0f)]
    [InlineData("1/2/3", 0f)]
    [InlineData(null, 0f)]
    public void Aspect_Parsing(string? text, float expected)
    {
        var parsed = UiStyleApplier.TryAspect(text, out var ratio);

        Assert.Equal(expected > 0f, parsed);
        if (parsed)
        {
            Assert.Equal(expected, ratio, 3);
        }
    }

    /// <summary>A sized, named label repeats per row, per instance and per list row without clashing.</summary>
    [Theory]
    [InlineData("""<Repeat items="{rows}" as="row"><Label name="a" width="40">x</Label></Repeat>""", 2)]
    [InlineData("""
                <Template name="T"><Label name="a" width="40">x</Label></Template>
                <Instance template="T"/><Instance template="T"/>
                """, 2)]
    [InlineData("""
                <ListView items="{rows}" as="row" style="width: 200; height: 120">
                  <Label name="a" width="40">x</Label>
                </ListView>
                """, 1)]
    public void SizedNamedLabel_RepeatedInOneParent(string body, int places)
    {
        var renderer = new UiRenderer(UiXmlParser.Parse($"<UI>{body}</UI>"));
        renderer.Bind(new Dictionary<string, object?> { ["rows"] = new[] { 1, 2 } });
        var drawn = new List<Rect>();
        renderer.ElementBoundsSink = (element, rect, _) =>
        {
            if (element.Tag == "Label")
            {
                drawn.Add(rect);
            }
        };

        UiImageRenderer.RenderPng(renderer.Render, 400, 300);

        Assert.True(drawn.Select(static r => r.Y).Distinct().Count() >= places);
    }
}
