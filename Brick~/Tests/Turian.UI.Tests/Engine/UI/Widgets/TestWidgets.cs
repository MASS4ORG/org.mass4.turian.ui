using System.Collections.Concurrent;

namespace Turian.Tests;

/// <summary>The shapes <see cref="MeterWidget"/> can take.</summary>
public enum MeterShape
{
    /// <summary>A circle.</summary>
    Round,

    /// <summary>A square.</summary>
    Square,
}

/// <summary>What a <see cref="MeterWidget"/> was given on its last render, keyed by the element's name.</summary>
public sealed record MeterSeen(
    int Count, float Ratio, GuiColor Tint, MeterShape Shape, Guid Target, int? Limit, string Caption, string Renamed,
    string Hidden, bool Active, string Identity);

/// <summary>A widget defined in the test assembly, standing in for game code: it is found without any registration.</summary>
[UiWidget(Tag = "TestMeter", Category = "Test", Description = "Records the attributes it was given.")]
[UiEvent("pinged")]
public sealed class MeterWidget : UiWidget
{
    /// <summary>What each rendered meter received, by element name.</summary>
    public static ConcurrentDictionary<string, MeterSeen> Seen { get; } = new();

    /// <summary>A whole number.</summary>
    public int Count { get; set; } = 3;

    /// <summary>A fraction.</summary>
    public float Ratio { get; set; } = 0.5f;

    /// <summary>A color.</summary>
    public GuiColor Tint { get; set; } = GuiColor.White;

    /// <summary>An enum.</summary>
    public MeterShape Shape { get; set; } = MeterShape.Round;

    /// <summary>A GUID.</summary>
    public Guid Target { get; set; }

    /// <summary>A nullable number.</summary>
    public int? Limit { get; set; }

    /// <summary>Player-facing text.</summary>
    [UiText]
    public string Caption { get; set; } = "none";

    /// <summary>An attribute with an explicit name.</summary>
    [UiAttribute("custom-name")]
    public string Renamed { get; set; } = "plain";

    /// <summary>Kept out of the attributes.</summary>
    [UiIgnore]
    public string Hidden { get; set; } = "ignored";

    /// <summary>A flag.</summary>
    public bool Active { get; set; }

    /// <summary>Clashes with the reserved <c>class</c> attribute, so it is not an attribute.</summary>
    public string Class { get; set; } = string.Empty;

    /// <summary>Not a supported attribute type.</summary>
    public object? Payload { get; set; }

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        Seen[ui.Element.Name ?? ui.Identity] = new MeterSeen(Count, Ratio, Tint, Shape, Target, Limit, Caption, Renamed,
            Hidden, Active, ui.Identity);

        var node = ui.Node();
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.RenderChildren();
        }

        if (Active && ui.Gui.Pass == Pass.Pass2Render)
        {
            ui.Raise("pinged");
        }
    }
}

/// <summary>A widget with no metadata: its tag is the type name without <c>Widget</c>.</summary>
public sealed class PlainWidget : UiWidget
{
    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui) => VisualElementWidget.Draw(ui);
}
