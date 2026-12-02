namespace Turian.Tests;

/// <summary>The renderer's side of the widget contract: dispatch by tag, typed properties, text and fallbacks.</summary>
public sealed class UiWidgetRenderTests
{
    static readonly Guid target = Guid.Parse("0d1f2b6e-4c1a-4b34-9b0d-0f6f2d7c1a11");

    /// <summary>Authored attributes arrive as typed property values; the explicit attribute name is honoured.</summary>
    [Fact]
    public void AuthoredAttributesAreAssigned()
    {
        var frames = Show($"""
            <TestMeter name="authored" count="7" ratio="0.25" tint="#ff0000" shape="square" target="{target}"
                limit="9" caption="Hi" custom-name="renamed" hidden="nope" active="false" />
            """);

        frames.Frame();

        var seen = MeterWidget.Seen["authored"];
        Assert.Equal(7, seen.Count);
        Assert.Equal(0.25f, seen.Ratio);
        Assert.Equal(GuiColor.FromArgb(255, 255, 0, 0), seen.Tint);
        Assert.Equal(MeterShape.Square, seen.Shape);
        Assert.Equal(target, seen.Target);
        Assert.Equal(9, seen.Limit);
        Assert.Equal("Hi", seen.Caption);
        Assert.Equal("renamed", seen.Renamed);
        Assert.Equal("ignored", seen.Hidden);
        Assert.False(seen.Active);
        Assert.Empty(frames.Renderer.Diagnostics);
    }

    /// <summary>An absent attribute leaves the value a freshly constructed widget has.</summary>
    [Fact]
    public void MissingAttributesKeepTheDefaults()
    {
        Show("""<TestMeter name="defaults" />""").Frame();

        var seen = MeterWidget.Seen["defaults"];
        Assert.Equal(3, seen.Count);
        Assert.Equal(0.5f, seen.Ratio);
        Assert.Equal(GuiColor.White, seen.Tint);
        Assert.Equal(MeterShape.Round, seen.Shape);
        Assert.Equal(Guid.Empty, seen.Target);
        Assert.Null(seen.Limit);
        Assert.Equal("none", seen.Caption);
        Assert.Equal("plain", seen.Renamed);
    }

    /// <summary>A bound value converts to the property type every frame, so it follows the data.</summary>
    [Fact]
    public void BoundValuesConvertEveryFrame()
    {
        var data = new MeterData { Count = 11L, Ratio = 0.75d, Shape = "Square", Tint = "#00ff00" };
        var frames = Show("""
            <TestMeter name="bound" count="{Count}" binding-ratio="{Ratio}" binding-shape="{Shape}"
                binding-tint="{Tint}" ratio="0.1" />
            """, renderer => renderer.Bind(data));

        frames.Frame();
        var first = MeterWidget.Seen["bound"];
        data.Count = 12L;
        data.Ratio = 0.5d;
        frames.Frame();
        var second = MeterWidget.Seen["bound"];

        Assert.Equal(11, first.Count);
        Assert.Equal(0.75f, first.Ratio);
        Assert.Equal(MeterShape.Square, first.Shape);
        Assert.Equal(GuiColor.FromArgb(255, 0, 255, 0), first.Tint);
        Assert.Equal(12, second.Count);
        Assert.Equal(0.5f, second.Ratio);
        Assert.Empty(frames.Renderer.Diagnostics);
    }

    /// <summary>A value that does not parse keeps the default and is reported once, however many frames draw it.</summary>
    [Fact]
    public void UnparseableValueKeepsTheDefaultAndReportsOnce()
    {
        var reported = new List<string>();
        var frames = Show("""
            <TestMeter name="broken" count="many" /><TestMeter name="broken2" count="many" />
            """, renderer => renderer.DiagnosticReported += reported.Add);

        frames.Frame();
        frames.Frame();

        Assert.Equal(3, MeterWidget.Seen["broken"].Count);
        Assert.Equal(3, MeterWidget.Seen["broken2"].Count);
        var message = Assert.Single(frames.Renderer.Diagnostics);
        Assert.Contains("TestMeter", message);
        Assert.Contains("count", message);
        Assert.Contains("many", message);
        Assert.Equal(frames.Renderer.Diagnostics, reported);
    }

    /// <summary>A <c>[UiText]</c> property receives the localized value, looked up by its <c>-key</c> attribute.</summary>
    [Fact]
    public void TextPropertiesAreLocalized()
    {
        var frames = Show("""
            <TestMeter name="keyed" caption="Hello" caption-key="greeting" />
            <TestMeter name="literal" caption="Bye" />
            <TestMeter name="absent" />
            """, static renderer =>
        {
            renderer.TextResolver = static (key, source) => $"{key ?? "-"}:{source}";
            renderer.PrepareText();
        });

        frames.Frame();

        Assert.Equal("greeting:Hello", MeterWidget.Seen["keyed"].Caption);
        Assert.Equal("-:Bye", MeterWidget.Seen["literal"].Caption);
        Assert.Equal("none", MeterWidget.Seen["absent"].Caption);
    }

    /// <summary>An event a widget declares, which the parser does not know, is wired by a plain attribute.</summary>
    [Fact]
    public void DeclaredEventsFireFromTheirAttribute()
    {
        var pings = 0;
        var frames = Show("""<TestMeter name="pinger" active="true" pinged="OnPing" />""",
            renderer => renderer.Handlers["OnPing"] = () => pings++);

        frames.Frame();

        Assert.Equal(1, pings);
    }

    /// <summary>A widget occurrence has its own identity, also when a repeat draws it several times.</summary>
    [Fact]
    public void EachOccurrenceHasItsOwnIdentity()
    {
        var data = new MeterRows { Rows = [1, 2] };
        var frames = Show("""
            <VisualElement name="repeatroot"><Repeat items="{Rows}"><TestMeter /></Repeat></VisualElement>
            """, renderer => renderer.Bind(data));

        frames.Frame();

        var identities = MeterWidget.Seen.Keys.Where(static key => key.StartsWith("repeatroot/")).ToList();
        Assert.Equal(2, identities.Count);
        Assert.NotEqual(identities[0], identities[1]);
    }

    /// <summary>An instance whose element no longer renders is dropped after the frame, so a changing list stays bounded.</summary>
    [Fact]
    public void InstancesOfElementsThatStoppedRenderingAreDropped()
    {
        var data = new MeterRows { Rows = [1, 2, 3, 4, 5] };
        var frames = Show("""
            <VisualElement name="shrinkroot"><Repeat items="{Rows}"><TestMeter /></Repeat></VisualElement>
            """, renderer => renderer.Bind(data));

        frames.Frame();
        var full = frames.Renderer.WidgetInstanceCount;
        data.Rows = [1, 2];
        frames.Frame();
        var shrunk = frames.Renderer.WidgetInstanceCount;
        data.Rows = [];
        frames.Frame();

        Assert.Equal(shrunk + 3, full);
        Assert.Equal(frames.Renderer.WidgetInstanceCount + 2, shrunk);
    }

    /// <summary>A tag no widget claims renders as a container, with children, and is reported once per renderer.</summary>
    [Fact]
    public void UnknownTagRendersAsContainerAndReportsOnce()
    {
        var drawn = new List<string>();
        var frames = Show("""
            <Mystery name="outer"><Label name="inner" text="child" /></Mystery><Mystery />
            <Tab /><Option />
            """, renderer => renderer.ElementBoundsSink = (element, _, _) => drawn.Add(element.Name ?? element.Tag));

        frames.Frame();
        frames.Frame();

        Assert.Contains("outer", drawn);
        Assert.Contains("inner", drawn);
        var message = Assert.Single(frames.Renderer.Diagnostics);
        Assert.Contains("<Mystery>", message);
    }

    /// <summary>Elements of a tag the built-ins own still render through their widget classes.</summary>
    [Fact]
    public void BuiltInTagsRenderThroughTheirWidgets()
    {
        var frames = Show("""<Label text="x" /><Toggle label="t" /><ProgressBar value="0.5" />""");

        frames.Frame();

        Assert.Empty(frames.Renderer.Diagnostics);
    }

    static UiFrameHarness Show(string body, Action<UiRenderer>? configure = null)
    {
        var frames = new UiFrameHarness($"""
            <UI xmlns="https://turian.mass4.org/ui"><VisualElement>{body}</VisualElement></UI>
            """);
        configure?.Invoke(frames.Renderer);
        return frames;
    }

    /// <summary>A data context a binding reads.</summary>
    sealed class MeterData
    {
        public long Count { get; set; }

        public double Ratio { get; set; }

        public string Shape { get; set; } = string.Empty;

        public string Tint { get; set; } = string.Empty;
    }

    /// <summary>A data context holding the rows of a repeat.</summary>
    sealed class MeterRows
    {
        public int[] Rows { get; set; } = [];
    }
}
