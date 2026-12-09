namespace Turian.Tests;

/// <summary>The layout sink reports values for the same elements, in the same order, as the bounds sink.</summary>
public sealed class UiElementLayoutTests
{
    const string Ui = """
        <UI>
          <VisualElement name="root" style="width: 200; height: 120; padding: 6; gap: 4; flex-direction: row">
            <VisualElement name="a" style="width: 40; height: 30; margin: 2" />
            <VisualElement name="b" style="flex-grow: 1; height: 30" />
          </VisualElement>
        </UI>
        """;

    static byte[] Render(UiRenderer renderer) =>
        UiImageRenderer.RenderPng(gui => renderer.Render(gui), 200, 120);

    /// <summary>Each bounds callback is followed by a layout callback for the same element.</summary>
    [Fact]
    public void Sink_ReportsEachBoundsCallbackWithItsLayout()
    {
        var bounds = new List<UiElement>();
        var layouts = new List<UiElement>();
        var renderer = new UiRenderer(UiXmlParser.Parse(Ui))
        {
            ElementBoundsSink = (element, _, _) => bounds.Add(element),
            ElementLayoutSink = (element, _) => layouts.Add(element),
        };

        Render(renderer);

        Assert.NotEmpty(bounds);
        Assert.Equal(bounds, layouts);
    }

    /// <summary>The layout sink reads values only and never changes the pixels drawn.</summary>
    [Fact]
    public void Sink_DoesNotChangeTheRenderedPixels()
    {
        var plain = Render(new UiRenderer(UiXmlParser.Parse(Ui)));
        var observed = Render(new UiRenderer(UiXmlParser.Parse(Ui))
        {
            ElementBoundsSink = static (_, _, _) => { },
            ElementLayoutSink = static (_, _) => { },
        });

        Assert.Equal(plain, observed);
    }

    /// <summary>The reported values equal the authored padding, margin and gap and the derived size kinds.</summary>
    [Fact]
    public void Sink_ReportsTheResolvedValuesOfNamedElements()
    {
        var values = new Dictionary<string, UiElementLayout>(StringComparer.Ordinal);
        var renderer = new UiRenderer(UiXmlParser.Parse(Ui))
        {
            ElementLayoutSink = (element, layout) =>
            {
                if (element.Name is { } name)
                {
                    values[name] = layout;
                }
            },
        };

        Render(renderer);

        Assert.Equal(new Insets(6, 6, 6, 6), values["root"].Padding);
        Assert.Equal(4, values["root"].Gap, 0.5);
        Assert.Equal(Axis.Horizontal, values["root"].Direction);
        Assert.Equal(new Insets(2, 2, 2, 2), values["a"].Margin);
        Assert.Equal(UiSizeKind.Fixed, values["a"].Width);
        Assert.Equal(UiSizeKind.Fill, values["b"].Width);
    }
}
