namespace Turian.Engine.UI;

/// <summary>
/// A progress bar: the element's rule styles the track and its <c>fill</c> part the filled span, as in
/// <c>ProgressBar fill { background-color = #4caf50; }</c>. Without a value the bar is <c>:indeterminate</c> and
/// animates a chunk sized and paced by the <c>indeterminate-size</c> and <c>indeterminate-speed</c> properties.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Display", Description = "Shows how far a task has progressed.")]
public sealed class ProgressBarWidget : UiWidget
{
    /// <summary>Fraction of the track an indeterminate bar's moving chunk covers when its style names none.</summary>
    const float defaultIndeterminateSize = 0.3f;

    /// <summary>Track lengths an indeterminate chunk travels per second when its style names none.</summary>
    const float defaultIndeterminateSpeed = 0.7f;

    /// <summary>The current value; unset makes the bar indeterminate.</summary>
    public float? Value { get; set; }

    /// <summary>The value an empty bar stands for.</summary>
    public float Min { get; set; }

    /// <summary>The value a full bar stands for.</summary>
    public float Max { get; set; } = 1f;

    /// <summary>Whether the bar fills left to right or bottom to top.</summary>
    public UiOrientation Orientation { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var fraction = ProgressBehavior.Fraction(Value, Min, Max);
        var vertical = Orientation == UiOrientation.Vertical;
        var node = ui.Node(modifiers: Modifiers(fraction is null, vertical));

        UiInputParts.BarFallback(ui, node, vertical);

        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            if (fraction is null)
            {
                gui.RequestFrame();
            }

            // While no rule styles the bar, it is drawn in the text color.
            var style = gui.ResolvePart("fill", StyleState.None, null);
            var plain = !UiInputParts.HasBox(style);
            if (plain && ui.Style("background-color").Length == 0 && ui.Style("background-image").Length == 0)
            {
                gui.DrawRect(gui.CurrentNode.InnerRect, UiInputParts.Faint(UiInputParts.Ink(ui, style)));
            }

            var chunk = ui.StyleFloat("indeterminate-size", defaultIndeterminateSize);
            var speed = ui.StyleFloat("indeterminate-speed", defaultIndeterminateSpeed);
            var fill = ProgressBehavior.Fill(gui.CurrentNode.InnerRect, fraction, vertical, gui.Clock.Elapsed, chunk,
                speed);
            if (fill.W > 0f && fill.H > 0f)
            {
                if (plain)
                {
                    gui.DrawRect(fill, UiInputParts.Ink(ui, style));
                }
                else
                {
                    gui.DrawStyledBox(style, fill);
                }
            }
        }
    }

    static string[] Modifiers(bool indeterminate, bool vertical) => (indeterminate, vertical) switch
    {
        (true, true) => UiModifiers.IndeterminateVertical,
        (true, false) => UiModifiers.Indeterminate,
        (false, true) => UiModifiers.Vertical,
        _ => [],
    };
}
