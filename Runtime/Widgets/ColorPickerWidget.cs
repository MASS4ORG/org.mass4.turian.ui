namespace Turian.Engine.UI;

/// <summary>
/// A color swatch that opens a popup editor: a saturation and value area, a hue strip, an alpha strip, channel number
/// fields and a hex field. The color is two-way bindable as <c>value</c> (<c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c> or
/// <c>#rrggbbaa</c>, written as hex) and raises <c>value-changed</c>; <c>alpha</c> turns the alpha edit on or off and
/// <c>mode</c> picks the channels of the number fields. Accept or a click opens it, Cancel or a press outside closes
/// it, and every part is adjustable by pointer, keys and gamepad.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A color swatch that opens a color editor.")]
[UiEvent("value-changed")]
public sealed class ColorPickerWidget : UiWidget
{
    /// <summary>Size of the swatch when neither a rule nor an attribute sizes it.</summary>
    const float swatchWidth = 28f;

    /// <summary>Height of the swatch when neither a rule nor an attribute sizes it.</summary>
    const float swatchHeight = 20f;

    /// <summary>The color the picker starts with.</summary>
    public GuiColor Value { get; set; } = GuiColor.White;

    /// <summary>Whether the alpha channel can be edited.</summary>
    public bool Alpha { get; set; } = true;

    /// <summary>The channels the number fields edit.</summary>
    public UiColorMode Mode { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var enabled = ui.IsEnabled;
        var current = ui.Value("value", Value);
        var state = ui.GetOrAddState<UiColorPickerState>("picker");
        state.Begin(gui);
        if (!enabled)
        {
            state.Popup.Close();
        }

        state.Color = Hsva.Sync(state.Color, current);
        var open = state.Popup.IsOpen;
        var node = ui.Node(modifiers: open ? UiModifiers.Open : [], disabled: !enabled);
        UiInputParts.SizeFallback(ui, node, swatchWidth, swatchHeight);

        using (node.Enter())
        {
            ui.ReportBounds(node);
            var activated = ui.Activate();
            DrawSwatch(ui, current);
            if (gui.Pass == Pass.Pass2Render)
            {
                state.SwatchRect = node.LocalToScreen(node.Rect);
                TakeFocus(gui, state);
            }

            if (activated)
            {
                state.Request(!open);
            }
        }

        var next = open ? UiColorPickerPopup.Draw(ui, state, current, Alpha, Mode) : current;
        if (!Alpha)
        {
            next = GuiColor.FromArgb(255, next);
        }

        if (ui.SetValue("value", next, Alpha ? current : GuiColor.FromArgb(255, current)))
        {
            ui.Raise("value-changed");
        }
    }

    /// <summary>The swatch gives focus back after the popup closed by key or gamepad.</summary>
    static void TakeFocus(Gui gui, UiColorPickerState state)
    {
        if (state.FocusSwatch)
        {
            state.FocusSwatch = false;
            gui.RequestFocus(FocusReason.Keyboard);
        }
    }

    /// <summary>Fills the swatch with the color over a checker, so a translucent color shows as one.</summary>
    void DrawSwatch(UiWidgetContext ui, GuiColor color)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        var rect = gui.CurrentNode.InnerRect;
        var shown = Alpha ? color : GuiColor.FromArgb(255, color);
        if (Alpha)
        {
            ColorPaint.FillChecker(gui, rect, GuiColor.FromArgb(255, 70, 70, 74), GuiColor.FromArgb(255, 110, 110, 116),
                cell: 5f);
        }

        gui.DrawRect(rect, shown);
        if (ui.Style("border-color").Length == 0)
        {
            gui.DrawRectBorder(gui.CurrentNode.Rect, GuiColor.FromArgb(255, 120, 120, 128), 1f, 2f);
        }
    }
}
