namespace Turian.Engine.UI;

/// <summary>
/// A checkbox with a label: a drawn box (so a document with no stylesheet still shows a control) and the label, in a
/// horizontal node that carries a <c>checked</c> class while on. The value is two-way bindable and raises
/// <c>value-changed</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A checkbox with a label.")]
[UiEvent("value-changed")]
public sealed class ToggleWidget : UiWidget
{
    /// <summary>Gap between the box and its label.</summary>
    const float markGap = 6f;

    /// <summary>Whether the toggle starts on.</summary>
    public bool Value { get; set; }

    /// <summary>The localized label drawn beside the box.</summary>
    [UiText]
    public string Label { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var on = ui.Value("value", Value);

        var classes = UiWidgetContext.WithClass(ui.Element.Classes, "checked", on);
        var node = ui.Node(classes, configure: static n => n.Direction(Axis.Horizontal).Gap(markGap));

        var next = on;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();

            var clicked = ui.Activate();
            DrawMark(ui, on);
            ui.DrawLabel(Label);

            if (clicked)
            {
                next = !on;
            }
        }

        if (ui.SetValue("value", next))
        {
            ui.Raise("value-changed");
        }
    }

    /// <summary>
    /// The toggle's box, drawn rather than styled as its own node, while <c>border-color</c> and <c>color</c> let a
    /// stylesheet restyle it.
    /// </summary>
    static void DrawMark(UiWidgetContext ui, bool on)
    {
        var gui = ui.Gui;
        var size = ui.FontSize();

        using (gui.Node(size, size, "toggle/mark").Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            var ink = UiValue.TryColor(ui.Style("color"), out var c) ? c : GuiColor.White;
            var outline = UiValue.TryColor(ui.Style("border-color"), out var b) ? b : ink;
            var rect = gui.CurrentNode.Rect;

            gui.DrawRectBorder(rect, outline, 1f, 2f);

            if (!on)
            {
                return;
            }

            var inset = size * 0.25f;
            gui.DrawRect(new Rect(rect.X + inset, rect.Y + inset, rect.W - (inset * 2f), rect.H - (inset * 2f)),
                ink, 1f);
        }
    }
}
