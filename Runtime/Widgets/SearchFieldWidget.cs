namespace Turian.Engine.UI;

/// <summary>
/// A single-line search box: a <c>SearchIcon</c> part, the text input and, while there is text, a <c>ClearButton</c>
/// part. The text is two-way bindable and raises <c>value-changed</c>; Enter raises <c>submit</c>. Clicking the clear
/// button, or Cancel while the box holds text, empties it and takes the Cancel, so Cancel on an empty box still
/// reaches the document.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A search box with an icon and a clear button.")]
[UiEvent("value-changed")]
[UiEvent("submit")]
public sealed class SearchFieldWidget : UiWidget
{
    /// <summary>Gap between the parts when no rule sets one.</summary>
    const float gap = 4f;

    /// <summary>The text the box starts with.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The localized hint shown while the box is empty.</summary>
    [UiText]
    public string Placeholder { get; set; } = "Search";

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var current = ui.Value("text", Text);
        var edit = UiTextInputs.State(ui, current, ":text");
        var before = edit.Text;
        var enabled = ui.IsEnabled;
        var node = ui.Node(UiWidgetContext.WithClass(ui.Element.Classes, "focused", edit.IsFocused),
            modifiers: current.Length == 0 ? UiModifiers.Empty : [], disabled: !enabled,
            configure: n => UiInputParts.Row(ui, ui.Element, n, gap));

        var submitted = false;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            DrawIcon(ui);
            var input = TextNode(ui);
            using (input.Enter())
            {
                submitted = UiTextInputs.Edit(ui, edit, new UiTextOptions(Placeholder, ClaimsCancel: false));
                if (enabled && CancelClears(ui, edit))
                {
                    Clear(ui, edit);
                }
            }

            if (current.Length > 0 && DrawClear(ui, enabled))
            {
                Clear(ui, edit);
                gui.RequestFocus(input.Id, FocusReason.Mouse);
            }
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

    static LayoutNode TextNode(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var node = gui.Node(-1, -1, "search/input").Width(Size.Expand());
        node.Height(TextGeometry.LineHeight(ui.FontSize()));
        return node;
    }

    /// <summary>Whether Cancel pressed while the focused input holds text should clear it, taking the Cancel.</summary>
    static bool CancelClears(UiWidgetContext ui, TextEditState edit)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render || !gui.HasFocus() || !gui.IsCancelPressed || edit.Text.Length == 0)
        {
            return false;
        }

        ui.ClaimCancel();
        return true;
    }

    static void Clear(UiWidgetContext ui, TextEditState edit)
    {
        edit.SetValue(string.Empty);
        ui.ClaimCancel();
    }

    static void DrawIcon(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var size = ui.FontSize();
        var node = UiInputParts.Node(gui, "SearchIcon", size, size, out var style);
        using (node.Enter())
        {
            if (gui.Pass != Pass.Pass2Render || UiInputParts.HasBox(style))
            {
                return;
            }

            var rect = gui.CurrentNode.Rect;
            var ink = UiInputParts.Ink(ui, style);
            var lens = rect.W * 0.65f;
            gui.DrawRectBorder(new Rect(rect.X, rect.Y, lens, lens), ink, 1.5f, lens / 2f);
            gui.DrawLine(new Vector2(rect.X + (lens * 0.85f), rect.Y + (lens * 0.85f)),
                new Vector2(rect.X + rect.W, rect.Y + rect.H), ink, 1.5f);
        }
    }

    /// <summary>Draws the clear button; true on the frame it is clicked.</summary>
    static bool DrawClear(UiWidgetContext ui, bool enabled)
    {
        var gui = ui.Gui;
        var size = ui.FontSize();
        var node = UiInputParts.Node(gui, "ClearButton", size, size, out var style, disabled: !enabled);
        using (node.Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return false;
            }

            if (!UiInputParts.HasBox(style))
            {
                var rect = gui.CurrentNode.Rect;
                var ink = UiInputParts.Ink(ui, style);
                var inset = rect.W * 0.25f;
                gui.DrawLine(new Vector2(rect.X + inset, rect.Y + inset),
                    new Vector2(rect.X + rect.W - inset, rect.Y + rect.H - inset), ink, 1.5f);
                gui.DrawLine(new Vector2(rect.X + rect.W - inset, rect.Y + inset),
                    new Vector2(rect.X + inset, rect.Y + rect.H - inset), ink, 1.5f);
            }

            return enabled && gui.GetInteractable().OnClick();
        }
    }
}
