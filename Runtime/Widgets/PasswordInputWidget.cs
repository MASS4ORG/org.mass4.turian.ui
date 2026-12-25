namespace Turian.Engine.UI;

/// <summary>
/// A single-line text input that shows <c>mask-char</c> for every typed character. The secret is two-way bindable as
/// <c>text</c> and raises <c>value-changed</c> when edited and <c>submit</c> on Enter; it is never drawn, listed in a
/// diagnostic or shown by the authoring preview.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A text input that masks what is typed.")]
[UiEvent("value-changed")]
[UiEvent("submit")]
public sealed class PasswordInputWidget : UiWidget
{
    /// <summary>The secret the field starts with.</summary>
    [UiSecret]
    public string Text { get; set; } = string.Empty;

    /// <summary>The localized hint shown while the field is empty.</summary>
    [UiText]
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>The character drawn in place of each typed one; its first character is used.</summary>
    public string MaskChar { get; set; } = "*";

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

        var submitted = false;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            var mask = MaskChar.Length > 0 ? MaskChar[0] : '*';
            submitted = UiTextInputs.Edit(ui, edit, new UiTextOptions(Placeholder, Mask: mask));
        }

        if (ui.SetValue("text", edit.Text, before))
        {
            ui.Raise("value-changed");
        }

        if (submitted)
        {
            ui.Raise("submit");
        }
    }
}
