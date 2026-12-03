namespace Turian.Engine.UI;

/// <summary>
/// A dropdown that selects several options, from <c>&lt;Option&gt;</c> children or a bound <c>items</c> collection.
/// The selection is two-way bindable as <c>selected-values</c> (comma-separated option values) and raises
/// <c>value-changed</c>; the closed button shows the chosen labels, or the placeholder. The list starts with
/// <c>select-all-text</c> and <c>clear-text</c> rows, and choosing an option leaves it open. The button, arrow and
/// list parts are those of <c>Dropdown</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Picks several options from a list.")]
[UiEvent("value-changed")]
public sealed class MultiDropdownWidget : UiWidget
{
    /// <summary>Rows before the options: select all and clear.</summary>
    const int commandRows = 2;

    /// <summary>The values of the selected options, separated by commas.</summary>
    public string? SelectedValues { get; set; }

    /// <summary>The localized hint shown while nothing is chosen.</summary>
    [UiText]
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>The member of each bound item shown as its label; the item's own text when unset.</summary>
    public string? DisplayMember { get; set; }

    /// <summary>The localized label of the row that selects every option.</summary>
    [UiText]
    public string SelectAllText { get; set; } = "Select all";

    /// <summary>The localized label of the row that clears the selection.</summary>
    [UiText]
    public string ClearText { get; set; } = "Clear";

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var enabled = ui.IsEnabled;
        var options = Options(ui);
        var values = options.ConvertAll(static o => o.Value as string ?? o.Label);
        var selected = UiInputParts.ParseList(ui.Value("selected-values", SelectedValues));
        var dropdown = ui.GetOrAddState<DropdownBehavior>("dropdown");
        dropdown.KeepOpenOnChoose = true;

        if (dropdown.Begin(gui, enabled) is { } row)
        {
            Choose(ui, values, selected, row);
        }

        var rows = Rows(options);
        DrawButton(ui, options, values, selected, dropdown, rows.Count, enabled);
        if (dropdown.IsOpen)
        {
            ui.ClaimCancel();
            DropdownWidget.DrawList(ui, rows, i => i >= commandRows && selected.Contains(values[i - commandRows]),
                dropdown);
        }

        if (gui.Pass == Pass.Pass2Render)
        {
            dropdown.Dismiss(gui);
        }
    }

    List<DropdownOption> Options(UiWidgetContext ui) =>
        ui.TryGetBound("items", out var items)
            ? DropdownWidget.ItemOptions(items, DisplayMember)
            : DropdownWidget.ChildOptions(ui);

    List<DropdownOption> Rows(List<DropdownOption> options) =>
    [
        new(SelectAllText, null, DropdownOption.ItemStyle),
        new(ClearText, null, DropdownOption.ItemStyle),
        .. options,
    ];

    /// <summary>Applies the row the player chose: select all, clear, or toggle one option.</summary>
    static void Choose(UiWidgetContext ui, List<string> values, List<string> selected, int row)
    {
        if (row < 0 || row >= values.Count + commandRows)
        {
            return;
        }

        IReadOnlyList<SelectionChange<string>> changes = row switch
        {
            0 => [.. values.Select(static v => new SelectionChange<string>(v, true))],
            1 => [.. values.Select(static v => new SelectionChange<string>(v, false))],
            _ => [SelectionModel.Toggle(values[row - commandRows], selected.Contains(values[row - commandRows]),
                isMixed: false, multiple: true)],
        };
        var next = SelectionModel.Apply(values, selected, changes, StringComparer.Ordinal);
        var previous = UiInputParts.JoinList(selected);
        if (ui.SetValue("selected-values", UiInputParts.JoinList(next), previous))
        {
            ui.Raise("value-changed");
        }
    }

    void DrawButton(UiWidgetContext ui, List<DropdownOption> options, List<string> values, List<string> selected,
        DropdownBehavior dropdown, int rowCount, bool enabled)
    {
        var gui = ui.Gui;
        var any = selected.Count > 0;
        var node = ui.Node(modifiers: DropdownWidget.Modifiers(dropdown.IsOpen, any), disabled: !enabled);
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            if (gui.Pass == Pass.Pass2Render)
            {
                dropdown.Button(gui, enabled, rowCount, -1);
                DropdownWidget.DrawArrow(gui);
                if (enabled && !dropdown.IsOpen)
                {
                    DropdownWidget.ExitFocus(ui);
                }
            }

            ui.RegisterNavigation(claimsArrowKeys: true);
            ui.DrawLabel(any ? Summary(options, values, selected) : Placeholder);
        }
    }

    /// <summary>The labels of the chosen options, in option order, then any chosen value no option has.</summary>
    static string Summary(List<DropdownOption> options, List<string> values, List<string> selected)
    {
        var labels = new List<string>();
        for (var i = 0; i < options.Count; i++)
        {
            if (selected.Contains(values[i]))
            {
                labels.Add(options[i].Label);
            }
        }

        labels.AddRange(selected.Where(v => !values.Contains(v)));
        return string.Join(", ", labels);
    }
}
