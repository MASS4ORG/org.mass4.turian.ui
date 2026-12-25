namespace Turian.Engine.UI;

/// <summary>How a text editor of the brick looks and behaves.</summary>
/// <param name="Placeholder">The localized hint shown while the text is empty.</param>
/// <param name="Multiline">Whether Enter inserts a line break and the text may span lines.</param>
/// <param name="Mask">The character shown for each typed one, or null to show the text.</param>
/// <param name="ClaimsCancel">Whether Cancel while focused is taken by the editor.</param>
readonly record struct UiTextOptions(string Placeholder, bool Multiline = false, char? Mask = null,
    bool ClaimsCancel = true);

/// <summary>
/// The text editing the text input widgets share: Guinevere's <c>TextEditor</c> does the caret, selection and
/// clipboard, and this paints the selection, the text or the placeholder and the caret in the current node.
/// </summary>
static class UiTextInputs
{
    /// <summary>The edit state of a widget's text, following the value the document holds.</summary>
    public static TextEditState State(UiWidgetContext ui, string current, string suffix = "") =>
        TextEditor.State(ui.Gui, $"Ui{ui.Tag}:{ui.Identity}{suffix}", current);

    /// <summary>
    /// Runs and paints the editor in the current node, which is the focus target. The node registers for navigation.
    /// </summary>
    /// <returns>Whether Enter submitted a single-line editor this frame.</returns>
    public static bool Edit(UiWidgetContext ui, TextEditState edit, UiTextOptions options)
    {
        var gui = ui.Gui;
        var size = ui.FontSize();
        if (options.Multiline)
        {
            gui.ClipContent();
        }

        Process(ui, edit, options, size);
        ui.RegisterNavigation(claimsArrowKeys: true);
        Paint(ui, edit, options, size);
        return Submitted(ui, edit, options);
    }

    static void Process(UiWidgetContext ui, TextEditState edit, UiTextOptions options, float size)
    {
        var gui = ui.Gui;
        if (!ui.IsEnabled)
        {
            edit.IsFocused = false;
            return;
        }

        if (options.ClaimsCancel && gui.Pass == Pass.Pass2Render && gui.HasFocus())
        {
            ui.ClaimCancel();
        }

        if (options.Mask is null || gui.Pass != Pass.Pass2Render)
        {
            TextEditor.Process(gui, edit, gui.GetInteractable(), size, options.Multiline, MaskOf(edit, options));
            return;
        }

        var clipboard = gui.Platform.Require<IClipboard>();
        gui.Platform.Register<IClipboard>(new PrivateClipboard(clipboard));
        try
        {
            TextEditor.Process(gui, edit, gui.GetInteractable(), size, options.Multiline, MaskOf(edit, options));
        }
        finally
        {
            gui.Platform.Register<IClipboard>(clipboard);
        }
    }

    sealed class PrivateClipboard(IClipboard clipboard) : IClipboard
    {
        public string GetClipboardText() => clipboard.GetClipboardText();

        public void SetClipboardText(string text) { }
    }

    static bool Submitted(UiWidgetContext ui, TextEditState edit, UiTextOptions options)
    {
        var gui = ui.Gui;
        return ui.IsEnabled && !options.Multiline && gui.Pass == Pass.Pass2Render && edit.IsFocused
            && gui.Input.IsKeyPressed(KeyboardKey.Enter);
    }

    static string? MaskOf(TextEditState edit, UiTextOptions options) =>
        options.Mask is { } mask ? new string(mask, edit.Text.Length) : null;

    /// <summary>Paints the selection, the text or placeholder and the caret in the current node.</summary>
    public static void Paint(UiWidgetContext ui, TextEditState edit, UiTextOptions options, float size)
    {
        var gui = ui.Gui;
        var shown = MaskOf(edit, options) ?? edit.Text;
        var ink = UiValue.TryColor(ui.Style("color"), out var color) ? color : GuiColor.White;
        PaintSelection(ui, edit, shown, options.Multiline, size, ink);

        var empty = edit.Text.Length == 0;
        var text = empty ? options.Placeholder : shown;
        if (text.Length > 0)
        {
            var textColor = empty && UiValue.TryColor(ui.Style("placeholder-color"), out var hint) ? hint : ink;
            gui.DrawText(text, size, textColor, font: ui.Font(size), centerInRect: false);
        }

        PaintCaret(gui, edit, shown, options.Multiline, size, ink);
    }

    static void PaintSelection(UiWidgetContext ui, TextEditState edit, string shown, bool multiline, float size,
        GuiColor ink)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render || !edit.IsFocused || !edit.HasSelection)
        {
            return;
        }

        var fill = UiValue.TryColor(ui.Style("selection-color"), out var color) ? color : GuiColor.FromArgb(110, ink);
        FillSelection(gui, edit, shown, multiline, size, fill);
    }

    static void FillSelection(Gui gui, TextEditState edit, string shown, bool multiline, float size, GuiColor fill)
    {
        var inner = gui.CurrentNode.InnerRect;
        if (multiline)
        {
            foreach (var rect in TextGeometry.SelectionRectsMultiline(gui, edit, shown, size, inner))
            {
                gui.DrawRect(rect, fill);
            }
        }
        else if (TextGeometry.SelectionRect(gui, edit, shown, size, inner) is { } selection)
        {
            gui.DrawRect(selection, fill);
        }
    }

    static void PaintCaret(Gui gui, TextEditState edit, string shown, bool multiline, float size, GuiColor ink)
    {
        if (gui.Pass != Pass.Pass2Render || !edit.IsFocused || !edit.ShowCursor)
        {
            return;
        }

        var inner = gui.CurrentNode.InnerRect;
        var caret = multiline
            ? TextGeometry.CaretRectMultiline(gui, edit, shown, size, inner)
            : TextGeometry.CaretRect(gui, edit, shown, size, inner);
        if (caret is { } rect)
        {
            gui.DrawRect(rect, ink);
        }
    }
}
