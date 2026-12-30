namespace Turian.Engine.UI;

/// <summary>
/// A slider over <c>min</c> to <c>max</c> with an optional <c>step</c> and a <c>value</c> a two-way binding writes
/// back,
/// raising <c>value-changed</c>. The element's rule styles the box (<c>:vertical</c>, <c>:dragging</c>,
/// <c>:disabled</c>) and its drawn parts <c>track</c>, <c>fill</c> and <c>thumb</c> (<c>:focus</c> while focused), each
/// sized by its own rule.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Picks a number by dragging a thumb.")]
[UiEvent("value-changed")]
public sealed class SliderWidget : UiWidget
{
    const float plainTrack = 4f;

    /// <summary>The lowest value.</summary>
    public float Min { get; set; }

    /// <summary>The highest value.</summary>
    public float Max { get; set; } = 1f;

    /// <summary>The snap interval; zero or less is continuous.</summary>
    public float Step { get; set; }

    /// <summary>The starting value; <c>min</c> when unset.</summary>
    public float? Value { get; set; }

    /// <summary>Whether the slider runs left to right or bottom to top.</summary>
    public UiOrientation Orientation { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var (min, max) = Max < Min ? (Max, Min) : (Min, Max);
        var step = Math.Max(Step, 0f);
        var vertical = Orientation == UiOrientation.Vertical;
        var enabled = ui.IsEnabled;
        var current = SliderBehavior.Snap(ui.Value("value", Value) ?? min, min, max, step);
        var slider = ui.GetOrAddState<SliderBehavior>("slider");
        if (!enabled)
        {
            slider.Release();
        }

        var node = ui.Node(modifiers: Modifiers(vertical, slider.Dragging), disabled: !enabled);

        UiInputParts.BarFallback(ui, node, vertical);

        var next = current;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            if (gui.Pass == Pass.Pass2Render)
            {
                var area = gui.CurrentNode.InnerRect;
                if (enabled)
                {
                    next = slider.Update(gui, area, current, min, max, step, vertical);
                }

                DrawParts(ui, area, ProgressBehavior.Fraction(next, min, max) ?? 0f, vertical);
            }

            ui.RegisterNavigation(claimsArrowKeys: true);
            if (enabled && gui.Pass == Pass.Pass2Render)
            {
                ExitFocus(ui, vertical);
            }
        }

        if (ui.SetValue("value", next, current))
        {
            ui.Raise("value-changed");
        }
    }

    static string[] Modifiers(bool vertical, bool dragging) => (vertical, dragging) switch
    {
        (true, true) => UiModifiers.VerticalDragging,
        (true, false) => UiModifiers.Vertical,
        (false, true) => UiModifiers.Dragging,
        _ => [],
    };

    /// <summary>Arrow keys along the slider's axis change its value, so focus leaves it only across the axis.</summary>
    static void ExitFocus(UiWidgetContext ui, bool vertical)
    {
        var gui = ui.Gui;
        if (!gui.HasFocus())
        {
            return;
        }

        var previous = vertical ? FocusDirection.Left : FocusDirection.Up;
        var next = vertical ? FocusDirection.Right : FocusDirection.Down;
        if (gui.IsNavigationPressed(previous))
        {
            ui.LeaveFocus(previous);
        }
        else if (gui.IsNavigationPressed(next))
        {
            ui.LeaveFocus(next);
        }
    }

    /// <summary>
    /// The track across the area, the fill up to the value and the thumb centred on it. A part's thickness and the
    /// thumb's size come from its rule's <c>width</c> and <c>height</c>, defaulting to the area's thickness. While no
    /// rule styles any part, all three are drawn in the text color.
    /// </summary>
    static void DrawParts(UiWidgetContext ui, Rect area, float fraction, bool vertical)
    {
        var gui = ui.Gui;
        var thickness = vertical ? area.W : area.H;
        var trackStyle = gui.ResolvePart("track", StyleState.None, null);
        var fillStyle = gui.ResolvePart("fill", StyleState.None, null);
        var thumbStyle = gui.ResolvePart("thumb", gui.HasFocus() ? StyleState.Focus : StyleState.None, null);
        var plain = !UiInputParts.HasBox(trackStyle) && !UiInputParts.HasBox(fillStyle) && !UiInputParts.HasBox(thumbStyle);
        var track = Band(area, UiModifiers.PartLength(trackStyle, vertical ? "width" : "height",
            plain ? Math.Min(thickness, plainTrack) : thickness), vertical);

        var filled = vertical
            ? new Rect(track.X, track.Y + (track.H * (1f - fraction)), track.W, track.H * fraction)
            : new Rect(track.X, track.Y, track.W * fraction, track.H);
        var thumbW = UiModifiers.PartLength(thumbStyle, "width", thickness);
        var thumbH = UiModifiers.PartLength(thumbStyle, "height", thickness);
        var center = vertical
            ? new Vector2(area.X + (area.W / 2f), filled.Y)
            : new Vector2(filled.X + filled.W, area.Y + (area.H / 2f));
        if (plain)
        {
            var ink = UiInputParts.Ink(ui, thumbStyle);
            gui.DrawRect(track, UiInputParts.Faint(ink), plainTrack / 2f);
            gui.DrawRect(filled, ink, plainTrack / 2f);
            gui.DrawCircle(center, Math.Min(thumbW, thumbH) / 2f, ink);
            return;
        }

        gui.DrawStyledBox(trackStyle, track);
        gui.DrawStyledBox(fillStyle, filled);
        gui.DrawStyledBox(thumbStyle, new Rect(center.X - (thumbW / 2f), center.Y - (thumbH / 2f), thumbW, thumbH));
    }

    /// <summary>A band of <paramref name="thickness"/> centred across <paramref name="area"/>.</summary>
    static Rect Band(Rect area, float thickness, bool vertical)
    {
        if (vertical)
        {
            var w = Math.Min(thickness, area.W);
            return new Rect(area.X + ((area.W - w) / 2f), area.Y, w, area.H);
        }

        var h = Math.Min(thickness, area.H);
        return new Rect(area.X, area.Y + ((area.H - h) / 2f), area.W, h);
    }
}
