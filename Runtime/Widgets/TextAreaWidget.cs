namespace Turian.Engine.UI;

/// <summary>
/// A multi-line text input: Enter inserts a line break, Up and Down move by line, and caret, selection and clipboard
/// are Guinevere's. The text is two-way bindable and raises <c>value-changed</c> when the player edits it; the
/// placeholder shows while it is empty.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A multi-line text input.")]
[UiEvent("value-changed")]
public sealed class TextAreaWidget : UiWidget
{
    /// <summary>Width of the area when neither a rule nor an attribute sizes it.</summary>
    const float defaultWidth = 300f;

    /// <summary>Height of the area when neither a rule nor an attribute sizes it.</summary>
    const float defaultHeight = 100f;

    /// <summary>The text the area starts with.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The localized hint shown while the area is empty.</summary>
    [UiText]
    public string Placeholder { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var current = ui.Value("text", Text);
        var edit = UiTextInputs.State(ui, current);
        var before = edit.Text;
        var node = ui.Node(UiWidgetContext.WithClass(ui.Element.Classes, "focused", edit.IsFocused),
            disabled: !ui.IsEnabled);
        UiInputParts.SizeFallback(ui, node, defaultWidth, defaultHeight);

        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            UiTextInputs.Edit(ui, edit, new UiTextOptions(Placeholder, Multiline: true));
        }

        if (ui.SetValue("text", edit.Text, before))
        {
            ui.Raise("value-changed");
        }
    }
}
