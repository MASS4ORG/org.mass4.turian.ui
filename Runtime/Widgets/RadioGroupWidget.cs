namespace Turian.Engine.UI;

/// <summary>
/// A group of <c>&lt;Radio&gt;</c> children (<c>text</c> or inner text, optional <c>value</c> and <c>enabled</c>) of
/// which one is chosen. The choice is two-way bindable as <c>value</c> and as <c>selected-index</c>, and raises
/// <c>value-changed</c>. The group has one tab stop: arrows along <c>orientation</c> move focus and the choice,
/// Home and End jump to the ends. Each radio is the <c>Radio</c> rule (<c>:checked</c>) with an <c>indicator</c> part
/// holding a <c>dot</c> part.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Chooses one of several radio options.")]
[UiEvent("value-changed")]
public sealed class RadioGroupWidget : UiWidget
{
    /// <summary>Gap between the radios, and between a radio's circle and its label, when no rule sets one.</summary>
    const float gap = 6f;

    /// <summary>The value of the chosen radio as text, used when no index is given.</summary>
    public string? Value { get; set; }

    /// <summary>The index of the chosen radio; unset leaves it to <see cref="Value"/>.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>Whether the radios stack top to bottom or sit side by side.</summary>
    public UiOrientation Orientation { get; set; } = UiOrientation.Vertical;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var enabled = ui.IsEnabled;
        var vertical = Orientation == UiOrientation.Vertical;
        var radios = Radios(ui, enabled);
        var selected = Selected(ui, radios);
        var state = ui.GetOrAddState<UiRovingState>("roving");

        var node = ui.Node(modifiers: [], disabled: !enabled, configure: n =>
        {
            n.Direction(vertical ? Axis.Vertical : Axis.Horizontal);
            if (ui.Style("gap").Length == 0)
            {
                n.Gap(gap);
            }
        });
        UiRovingGroup.Begin(state, radios.ConvertAll(static r => r.Enabled), selected, gui.HasFocusWithin(node.Id));

        var chosen = -1;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            for (var i = 0; i < radios.Count; i++)
            {
                if (DrawRadio(ui, radios[i], i == selected, i, state, vertical))
                {
                    chosen = i;
                }
            }
        }

        chosen = state.MovedTo >= 0 ? state.MovedTo : chosen;
        if (chosen >= 0 && chosen != selected)
        {
            ui.SetState("selected", chosen);
            ui.WriteBinding("selected-index", chosen);
            ui.WriteBinding("value", radios[chosen].Value);
            ui.Raise("value-changed");
        }
    }

    static List<Radio> Radios(UiWidgetContext ui, bool groupEnabled)
    {
        var radios = new List<Radio>();
        foreach (var child in ui.Element.Children)
        {
            if (child.Tag == "Radio")
            {
                var label = ui.TextOf(child) ?? string.Empty;
                radios.Add(new Radio(child, label, child.Attributes.GetValueOrDefault("value") ?? label,
                    groupEnabled && ui.IsElementEnabled(child)));
            }
        }

        return radios;
    }

    /// <summary>
    /// The chosen radio: a bound <c>selected-index</c>, else the radio equal to a bound <c>value</c>, else the last
    /// choice, else the literal <c>selected-index</c> or <c>value</c>; -1 when none matches.
    /// </summary>
    int Selected(UiWidgetContext ui, List<Radio> radios)
    {
        if (ui.IsBound("selected-index"))
        {
            return SelectedIndex ?? -1;
        }

        if (ui.IsBound("value"))
        {
            ui.TryGetBound("value", out var bound);
            return IndexOfValue(radios, bound?.ToString());
        }

        return ui.GetState<int?>("selected", null) ?? SelectedIndex ?? IndexOfValue(radios, Value);
    }

    static int IndexOfValue(List<Radio> radios, string? value) =>
        radios.FindIndex(r => string.Equals(r.Value, value, StringComparison.Ordinal));

    static bool DrawRadio(UiWidgetContext ui, Radio radio, bool on, int index, UiRovingState state, bool vertical)
    {
        var gui = ui.Gui;
        var node = ui.NodeFor(radio.Element, modifiers: UiModifiers.Choice(on, false), disabled: !radio.Enabled,
            configure: n =>
            {
                UiInputParts.Row(ui, radio.Element, n, gap);
                if (!HasOwnWidth(ui, radio.Element))
                {
                    // A radio that fits its content must not center it in the group's width, or radios with
                    // shorter labels would start further right than the others.
                    n.AlignContentX(0f);
                }
            });
        using (node.Enter())
        {
            ui.ReportBounds(radio.Element, node, tracksPointer: true);
            var activated = UiRovingGroup.Item(ui, state, index, vertical);
            DrawIndicator(ui, radio, on);
            ui.DrawLabel(radio.Element, radio.Label);
            return activated;
        }
    }

    static bool HasOwnWidth(UiWidgetContext ui, UiElement element) =>
        ui.Style(element, "width").Length > 0 || element.Attributes.ContainsKey("width");

    static void DrawIndicator(UiWidgetContext ui, Radio radio, bool on)
    {
        var gui = ui.Gui;
        var modifiers = UiModifiers.Choice(on, false);
        var size = ui.FontSize(radio.Element);
        var box = UiInputParts.Box(gui, "indicator", modifiers, radio.Enabled, size, out var style);
        using (box.AlignContent(0.5f).Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                DrawDot(gui, on, radio.Enabled, size, modifiers, null);
                return;
            }

            var ink = style.GetColor("color") ?? (UiValue.TryColor(ui.Style(radio.Element, "color"), out var c) ? c
                : GuiColor.White);
            UiInputParts.DrawBox(gui, style, ink, size / 2f);
            DrawDot(gui, on, radio.Enabled, size, modifiers, ink);
        }
    }

    /// <summary>The <c>dot</c> part of a chosen radio: its rule's box, else a disc in the ink.</summary>
    static void DrawDot(Gui gui, bool on, bool enabled, float size, string[] modifiers, GuiColor? ink)
    {
        if (!on)
        {
            return;
        }

        var dot = UiInputParts.Box(gui, "dot", modifiers, enabled, size * 0.4f, out var style);
        using (dot.Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            var rect = gui.CurrentNode.Rect;
            if (UiInputParts.HasBox(style))
            {
                gui.DrawStyledBox(style, rect);
            }
            else if (ink is { } color)
            {
                gui.DrawRect(rect, color, rect.W / 2f);
            }
        }
    }

    readonly record struct Radio(UiElement Element, string Label, string Value, bool Enabled);
}
