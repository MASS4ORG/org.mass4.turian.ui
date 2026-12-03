namespace Turian.Engine.UI;

/// <summary>
/// Attached buttons from <c>&lt;ButtonGroupItem&gt;</c> children (<c>text</c> or inner text, optional <c>value</c> and
/// <c>enabled</c>). <c>selection</c> is <c>none</c> (actions), <c>single</c> or <c>multiple</c>; the selection is
/// two-way bindable as <c>selected-values</c> (comma-separated item values) and, for a single selection, as
/// <c>selected-index</c>. Every activation raises <c>click</c>, and a changed selection raises <c>value-changed</c>.
/// The group has one tab stop with arrows along <c>orientation</c>; selected items match <c>:checked</c>.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Attached buttons that act on click or select one or several items.")]
[UiEvent("click")]
[UiEvent("value-changed")]
public sealed class ButtonGroupWidget : UiWidget
{
    /// <summary>What activating an item leaves selected.</summary>
    public UiSelectionMode Selection { get; set; }

    /// <summary>The selected item of a single selection; unset leaves it to <see cref="SelectedValues"/>.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>The values of the selected items, separated by commas.</summary>
    public string? SelectedValues { get; set; }

    /// <summary>Whether the items sit side by side or stacked.</summary>
    public UiOrientation Orientation { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var enabled = ui.IsEnabled;
        var vertical = Orientation == UiOrientation.Vertical;
        var items = Items(ui, enabled);
        var selected = Selected(ui, items);
        var state = ui.GetOrAddState<UiRovingState>("roving");

        var node = ui.Node(modifiers: [], disabled: !enabled,
            configure: n => n.Direction(vertical ? Axis.Vertical : Axis.Horizontal));
        UiRovingGroup.Begin(state, items.ConvertAll(static i => i.Enabled),
            Selection == UiSelectionMode.Single && selected.Count > 0 ? selected[0] : -1,
            ui.Gui.HasFocusWithin(node.Id));

        var activated = -1;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            for (var i = 0; i < items.Count; i++)
            {
                if (DrawItem(ui, items[i], selected.Contains(i), i, state, vertical))
                {
                    activated = i;
                }
            }
        }

        if (activated >= 0)
        {
            Activate(ui, items, selected, activated);
        }
    }

    static List<Item> Items(UiWidgetContext ui, bool groupEnabled)
    {
        var items = new List<Item>();
        foreach (var child in ui.Element.Children)
        {
            if (child.Tag == "ButtonGroupItem")
            {
                var label = ui.TextOf(child) ?? string.Empty;
                items.Add(new Item(child, label, child.Attributes.GetValueOrDefault("value") ?? label,
                    groupEnabled && ui.IsElementEnabled(child)));
            }
        }

        return items;
    }

    /// <summary>
    /// The selected items: a bound <c>selected-index</c> when <c>selected-values</c> is not bound, else the values
    /// listed in <c>selected-values</c>, else the literal <c>selected-index</c>.
    /// </summary>
    List<int> Selected(UiWidgetContext ui, List<Item> items)
    {
        if (Selection == UiSelectionMode.None)
        {
            return [];
        }

        var text = ui.Value("selected-values", SelectedValues);
        if (text is null || (ui.IsBound("selected-index") && !ui.IsBound("selected-values")))
        {
            return AtIndex(items.Count);
        }

        var selected = Listed(items, UiInputParts.ParseList(text));
        return Selection == UiSelectionMode.Single && selected.Count > 1 ? [selected[0]] : selected;
    }

    List<int> AtIndex(int count) => SelectedIndex is { } index && index >= 0 && index < count ? [index] : [];

    static List<int> Listed(List<Item> items, IReadOnlyCollection<string> wanted)
    {
        var selected = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            if (wanted.Contains(items[i].Value))
            {
                selected.Add(i);
            }
        }

        return selected;
    }

    /// <summary>Raises <c>click</c>; an activation that moves the selection writes it and raises the change.</summary>
    void Activate(UiWidgetContext ui, List<Item> items, List<int> selected, int index)
    {
        ui.Raise("click");
        if (Selection == UiSelectionMode.None)
        {
            return;
        }

        var next = new List<int>(selected);
        if (Selection == UiSelectionMode.Single)
        {
            next = [index];
        }
        else if (!next.Remove(index))
        {
            next.Add(index);
        }

        next.Sort();
        var previous = UiInputParts.JoinList(selected.Select(i => items[i].Value));
        var joined = UiInputParts.JoinList(next.Select(i => items[i].Value));
        if (ui.SetValue("selected-values", joined, previous))
        {
            ui.WriteBinding("selected-index", next.Count > 0 ? next[0] : -1);
            ui.Raise("value-changed");
        }
    }

    static bool DrawItem(UiWidgetContext ui, Item item, bool on, int index, UiRovingState state, bool vertical)
    {
        var gui = ui.Gui;
        var modifiers = UiModifiers.Choice(on, false);
        var node = ui.NodeFor(item.Element, modifiers: modifiers, disabled: !item.Enabled,
            configure: static n => n.Direction(Axis.Horizontal).AlignContent(0.5f));
        using (node.Enter())
        {
            ui.ReportBounds(item.Element, node, tracksPointer: true);
            var activated = UiRovingGroup.Item(ui, state, index, vertical);
            if (gui.Pass == Pass.Pass2Render)
            {
                DrawFallbackBox(ui, item.Element, modifiers, on);
            }

            ui.DrawLabel(item.Element, item.Label);
            return activated;
        }
    }

    /// <summary>An outline, filled while selected, for an item no rule gives a box to.</summary>
    static void DrawFallbackBox(UiWidgetContext ui, UiElement element, string[] modifiers, bool on)
    {
        var gui = ui.Gui;
        var style = gui.ResolveStyle(element.Tag, element.Classes, null, modifiers: modifiers);
        if (UiInputParts.HasBox(style))
        {
            return;
        }

        var ink = UiValue.TryColor(ui.Style(element, "color"), out var color) ? color : GuiColor.White;
        var rect = gui.CurrentNode.Rect;
        if (on)
        {
            gui.DrawRect(rect, GuiColor.FromArgb(70, ink), 2f);
        }

        gui.DrawRectBorder(rect, ink, 1f, 2f);
    }

    readonly record struct Item(UiElement Element, string Label, string Value, bool Enabled);
}
