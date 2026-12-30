namespace Turian.Engine.UI;

/// <summary>A line of text drawn with the element's font, color and text effects.</summary>
[PublicAPI]
[UiWidget(Category = "Text", Description = "Shows text.")]
public sealed class LabelWidget : UiWidget
{
    /// <summary>The localized text; the element's inner text when the attribute is absent.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => !string.IsNullOrEmpty(Text);

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        // A label is a bare text node until something sizes or places it, which takes a box.
        if (!ui.HasBoxStyle())
        {
            ui.ReportBounds(Draw(ui));
            return;
        }

        var box = ui.Node();
        using (box.Enter())
        {
            ui.ReportBounds(box);
            Draw(ui);
        }
    }

    LayoutNode Draw(UiWidgetContext ui)
    {
        UiValue.TryFloat(ui.Style("font-size"), out var size);
        var hasColor = UiValue.TryColor(ui.Style("color"), out var color);
        var effects = UiTextEffects.Resolve(ui.Style);
        return ui.Gui.DrawText(Text, size, hasColor ? color : null, font: ui.Font(size), effects: effects);
    }
}
