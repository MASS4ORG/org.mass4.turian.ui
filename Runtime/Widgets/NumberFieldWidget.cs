namespace Turian.Engine.UI;

/// <summary>
/// A numeric text input. A click places the caret; the text commits on Enter or when focus leaves, invalid text
/// reverts to the previous number, and the value stays within <c>min</c> and <c>max</c>. The number is two-way
/// bindable as <c>value</c> and raises <c>value-changed</c>; <c>format</c> is the .NET number format it is shown in.
/// While <c>mixed</c> is set the field shows a dash until a value is entered.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A numeric text input that commits on Enter or focus loss.")]
[UiEvent("value-changed")]
public sealed class NumberFieldWidget : UiWidget
{
    /// <summary>The number the field starts with.</summary>
    public double Value { get; set; }

    /// <summary>The lowest allowed number; unset leaves the field unbounded below.</summary>
    public double? Min { get; set; }

    /// <summary>The highest allowed number; unset leaves the field unbounded above.</summary>
    public double? Max { get; set; }

    /// <summary>The number format the value is shown in, such as <c>0.##</c>.</summary>
    public string Format { get; set; } = "0.##";

    /// <summary>Whether the field shows a dash, for differing values, until a value is entered.</summary>
    public bool Mixed { get; set; }

    const string MixedDash = "—";

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var (low, high) = NumberFieldBehavior.Order(Min ?? double.MinValue, Max ?? double.MaxValue);
        var current = Math.Clamp(ui.Value("value", Value), low, high);
        var field = ui.GetOrAddState<NumberFieldBehavior>("number");
        field.BeginFrame(gui);
        var mixed = ui.Value("mixed", Mixed);
        field.Sync(current, Format, mixed);

        var node = ui.Node(UiWidgetContext.WithClass(ui.Element.Classes, "focused", field.Buffer.IsFocused),
            disabled: !ui.IsEnabled);
        var next = current;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            if (gui.Pass == Pass.Pass2Render && ui.IsEnabled && gui.HasFocus())
            {
                ui.ClaimCancel();
            }

            var size = ui.FontSize();
            next = field.Update(gui, gui.GetInteractable(), current, low, high, Format, size, ui.IsEnabled);
            ui.RegisterNavigation(claimsArrowKeys: true);
            UiTextInputs.Paint(ui, field.Buffer, new UiTextOptions(mixed ? MixedDash : string.Empty), size);
        }

        if (ui.SetValue("value", next, current))
        {
            ui.SetValue("mixed", false);
            ui.Raise("value-changed");
        }
    }
}
