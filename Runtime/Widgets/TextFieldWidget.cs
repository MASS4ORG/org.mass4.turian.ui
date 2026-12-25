namespace Turian.Engine.UI;

/// <summary>
/// A single-line text input. Caret, selection and clipboard are Guinevere's; the widget paints the field. Its value is
/// two-way bindable and raises <c>value-changed</c> when the player edits it.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A single-line text input.")]
[UiEvent("value-changed")]
public sealed class TextFieldWidget : UiWidget
{
    /// <summary>The text the field starts with.</summary>
    public string Value { get; set; } = string.Empty;

    /// <summary>The localized hint shown while the field is empty.</summary>
    [UiText]
    public string Placeholder { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var current = ui.Value("value", Value);
        var enabled = ui.IsEnabled;

        // The behavior is Guinevere's; only the paint is ours. The state is fetched before the node so last frame's
        // focus can select the styling for this one.
        var edit = TextEditor.State(gui, $"UiTextField:{ui.Identity}", current);
        var before = edit.Text;

        var node = ui.Node(UiWidgetContext.WithClass(ui.Element.Classes, "focused", edit.IsFocused));

        string next;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();

            if (enabled)
            {
                if (gui.Pass == Pass.Pass2Render && gui.HasFocus())
                {
                    ui.ClaimCancel();
                }

                TextEditor.Process(gui, edit, gui.GetInteractable(), ui.FontSize());
            }
            else
            {
                edit.IsFocused = false;
            }

            ui.RegisterNavigation(claimsArrowKeys: true);

            DrawText(ui, edit);
            next = edit.Text;
        }

        if (ui.SetValue("value", next, before))
        {
            ui.Raise("value-changed");
        }
    }

    /// <summary>Paints a field's selection, its value (or placeholder) and its caret.</summary>
    void DrawText(UiWidgetContext ui, TextEditState edit)
    {
        var gui = ui.Gui;
        var size = ui.FontSize();
        var hasColor = UiValue.TryColor(ui.Style("color"), out var color);
        var ink = hasColor ? color : GuiColor.White;

        DrawSelection(ui, edit, size, ink);

        var empty = edit.Text.Length == 0;
        var shown = empty ? Placeholder : edit.Text;
        var shownColor = empty && UiValue.TryColor(ui.Style("placeholder-color"), out var pc) ? pc : ink;

        if (shown.Length > 0)
        {
            gui.DrawText(shown, size, shownColor, font: ui.Font(size), centerInRect: false);
        }

        DrawCaret(gui, edit, size, ink);
    }

    static void DrawSelection(UiWidgetContext ui, TextEditState edit, float size, GuiColor ink)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render || !edit.IsFocused || !edit.HasSelection)
        {
            return;
        }

        var font = TextEditor.MeasuringFont(gui, size);
        var inner = gui.CurrentNode.InnerRect;
        var origin = TextEditor.TextOriginX(gui, font, edit.Text, inner);
        var from = origin + TextEditor.MeasureWidth(font, edit.Text[..edit.SelectionStart]);
        var to = origin + TextEditor.MeasureWidth(font, edit.Text[..edit.SelectionEnd]);

        var selection = UiValue.TryColor(ui.Style("selection-color"), out var color)
            ? color
            : GuiColor.FromArgb(110, ink);
        gui.DrawRect(new Rect(from, inner.Y, Math.Max(1f, to - from), inner.H), selection);
    }

    static void DrawCaret(Gui gui, TextEditState edit, float size, GuiColor ink)
    {
        if (gui.Pass != Pass.Pass2Render || !edit.IsFocused || !edit.ShowCursor)
        {
            return;
        }

        var caretFont = TextEditor.MeasuringFont(gui, size);
        var rect = gui.CurrentNode.InnerRect;
        var caretX = TextEditor.TextOriginX(gui, caretFont, edit.Text, rect)
                     + TextEditor.MeasureWidth(caretFont, edit.Text[..Math.Min(edit.CursorPosition, edit.Text.Length)]);

        gui.DrawRect(new Rect(caretX, rect.Y, 1.5f, rect.H), ink);
    }
}
