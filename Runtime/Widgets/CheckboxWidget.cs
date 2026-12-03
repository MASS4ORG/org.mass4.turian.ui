namespace Turian.Engine.UI;

/// <summary>
/// A check box with a label: a row whose <c>indicator</c> part is the box (<c>:checked</c> or <c>:mixed</c>),
/// followed by the label. The value is two-way bindable as <c>checked</c> and raises <c>value-changed</c>; Accept or a
/// click flips it, and a mixed box becomes checked.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A check box with a label and an optional mixed state.")]
[UiEvent("value-changed")]
public sealed class CheckboxWidget : UiWidget
{
    /// <summary>Gap between the box and its label when no rule sets one.</summary>
    const float gap = 6f;

    /// <summary>Whether the box starts checked.</summary>
    public bool Checked { get; set; }

    /// <summary>Whether the box shows the mixed mark, as when only some of several things are on.</summary>
    public bool Mixed { get; set; }

    /// <summary>The localized label drawn beside the box.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var on = ui.Value("checked", Checked);
        var enabled = ui.IsEnabled;
        var node = ui.Node(modifiers: UiModifiers.Choice(on, Mixed), disabled: !enabled,
            configure: n => UiInputParts.Row(ui, ui.Element, n, gap));

        var next = on;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            var activated = ui.Activate();
            DrawIndicator(ui, on, enabled);
            ui.DrawLabel(Text);
            if (activated)
            {
                next = !on;
            }
        }

        if (ui.SetValue("checked", next))
        {
            ui.Raise("value-changed");
        }
    }

    void DrawIndicator(UiWidgetContext ui, bool on, bool enabled)
    {
        var gui = ui.Gui;
        var box = UiInputParts.Box(gui, "indicator", UiModifiers.Choice(on, Mixed), enabled, ui.FontSize(),
            out var style);
        using (box.Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            var ink = UiInputParts.Ink(ui, style);
            UiInputParts.DrawBox(gui, style, ink, 2f);
            if (Mixed)
            {
                var rect = gui.CurrentNode.Rect;
                gui.DrawRect(new Rect(rect.X + (rect.W * 0.2f), rect.Y + (rect.H * 0.45f), rect.W * 0.6f,
                    rect.H * 0.1f), ink, 1f);
            }
            else if (on)
            {
                DrawCheck(gui, gui.CurrentNode.Rect, ink);
            }
        }
    }

    static void DrawCheck(Gui gui, Rect rect, GuiColor ink)
    {
        var size = Math.Min(rect.W, rect.H);
        var (cx, cy) = (rect.X + (rect.W * 0.5f), rect.Y + (rect.H * 0.5f));
        var span = size * 0.6f;
        var start = new Vector2(cx - (span * 0.5f), cy);
        var bottom = new Vector2(cx - (span * 0.1f), cy + (span * 0.4f));
        var end = new Vector2(cx + (span * 0.6f), cy - (span * 0.4f));
        gui.DrawLine(start, bottom, ink, 2f);
        gui.DrawLine(bottom, end, ink, 2f);
    }
}
