namespace Turian.Engine.UI;

/// <summary>
/// A dropdown whose options come from <c>&lt;Option&gt;</c> children (<c>text</c> or inner text, optional <c>value</c>)
/// or a bound <c>items</c> collection (labelled by <c>display-member</c> or <c>ToString</c>). The choice is two-way
/// bindable as <c>selected-index</c> and as <c>value</c>, raising <c>value-changed</c>; <c>placeholder</c> shows while
/// nothing is chosen. The button is the element's rule (<c>:open</c>, <c>:empty</c>, <c>:disabled</c>) with an
/// <c>arrow</c> part sized by its rule at the end; the list is a <c>Listbox</c> (carrying the dropdown's classes) of
/// <c>Option</c> rows (<c>:selected</c>, <c>:highlighted</c>), below the button or above it when there is no room.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Picks one of several options from a list.")]
[UiEvent("value-changed")]
public class DropdownWidget : UiWidget
{
    /// <summary>Stacking order of open option lists when their style names no <c>z-index</c>; below tooltips.</summary>
    const int defaultListLayer = 5_000;

    /// <summary>The index of the chosen option; unset leaves it to <see cref="Value"/>.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>The value of the chosen option as text, used when no index is given.</summary>
    public string? Value { get; set; }

    /// <summary>The localized hint shown while nothing is chosen.</summary>
    [UiText]
    public string Placeholder { get; set; } = string.Empty;

    /// <summary>The member of each bound item shown as its label; the item's own text when unset.</summary>
    public string? DisplayMember { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var options = Options(ui);
        var enabled = ui.IsEnabled;
        var dropdown = ui.GetOrAddState<DropdownBehavior>("dropdown");
        var selected = Selected(ui, options);
        if (dropdown.Begin(gui, enabled) is { } chosen && chosen != selected && chosen < options.Count)
        {
            selected = chosen;
            ui.WriteBinding("selected-index", chosen);
            ui.WriteBinding("value", options[chosen].Value);
            ui.Raise("value-changed");
        }

        ui.SetState("selected", selected);
        DrawButton(ui, options, selected, dropdown, enabled);
        if (dropdown.IsOpen)
        {
            ui.ClaimCancel();
            DrawList(ui, options, i => i == selected, dropdown);
        }

        if (gui.Pass == Pass.Pass2Render)
        {
            dropdown.Dismiss(gui);
        }
    }

    /// <summary>The choices the dropdown offers this frame.</summary>
    private protected virtual IReadOnlyList<DropdownOption> Options(UiWidgetContext ui) =>
        ui.TryGetBound("items", out var items) ? ItemOptions(items, DisplayMember) : ChildOptions(ui);

    internal static List<DropdownOption> ItemOptions(object? items, string? displayMember)
    {
        var options = new List<DropdownOption>();
        if (items is not IEnumerable list || items is string)
        {
            return options;
        }

        foreach (var item in list)
        {
            var label = displayMember is null ? item : MemberPath.Read(item, displayMember);
            options.Add(new DropdownOption(label?.ToString() ?? string.Empty, item, DropdownOption.ItemStyle));
        }

        return options;
    }

    internal static List<DropdownOption> ChildOptions(UiWidgetContext ui)
    {
        var options = new List<DropdownOption>();
        foreach (var child in ui.Element.Children)
        {
            if (child.Tag == DropdownOption.Tag)
            {
                var label = ui.TextOf(child) ?? string.Empty;
                options.Add(new DropdownOption(label, child.Attributes.GetValueOrDefault("value") ?? label, child));
            }
        }

        return options;
    }

    /// <summary>
    /// The chosen option: a bound <c>selected-index</c>, else the option equal to a bound <c>value</c>, else the last
    /// choice, else the literal <c>selected-index</c> or <c>value</c>; -1 when none matches.
    /// </summary>
    int Selected(UiWidgetContext ui, IReadOnlyList<DropdownOption> options)
    {
        if (ui.IsBound("selected-index"))
        {
            return SelectedIndex ?? -1;
        }

        if (ui.IsBound("value"))
        {
            ui.TryGetBound("value", out var bound);
            return IndexOfValue(options, bound);
        }

        if (ui.GetState<int?>("selected", null) is { } stored)
        {
            return stored;
        }

        return SelectedIndex ?? IndexOfValue(options, Value);
    }

    static int IndexOfValue(IReadOnlyList<DropdownOption> options, object? value)
    {
        for (var i = 0; i < options.Count; i++)
        {
            if (Equals(options[i].Value, value) || (value is string text && options[i].Value?.ToString() == text))
            {
                return i;
            }
        }

        return -1;
    }

    void DrawButton(UiWidgetContext ui, IReadOnlyList<DropdownOption> options, int selected,
        DropdownBehavior dropdown, bool enabled)
    {
        var gui = ui.Gui;
        var chosen = selected >= 0 && selected < options.Count;
        var node = ui.Node(modifiers: Modifiers(dropdown.IsOpen, chosen), disabled: !enabled);

        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            if (gui.Pass == Pass.Pass2Render)
            {
                dropdown.Button(gui, enabled, options.Count, selected);
                DrawArrow(gui);
                if (enabled && !dropdown.IsOpen)
                {
                    ExitFocus(ui);
                }
            }

            ui.RegisterNavigation(claimsArrowKeys: true);

            ui.DrawLabel(chosen ? options[selected].Label : Placeholder);
        }
    }

    internal static string[] Modifiers(bool open, bool chosen) => (open, chosen) switch
    {
        (true, false) => UiModifiers.OpenEmpty,
        (true, true) => UiModifiers.Open,
        (false, false) => UiModifiers.Empty,
        _ => [],
    };

    /// <summary>Left and right arrows leave a closed dropdown for the previous and next control.</summary>
    internal static void ExitFocus(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        if (!gui.HasFocus())
        {
            return;
        }

        if (gui.IsNavigationPressed(FocusDirection.Left))
        {
            ui.LeaveFocus(FocusDirection.Previous);
        }
        else if (gui.IsNavigationPressed(FocusDirection.Right))
        {
            ui.LeaveFocus(FocusDirection.Next);
        }
    }

    /// <summary>The <c>arrow</c> part at the end of the button, drawn only when its rule gives it a size.</summary>
    internal static void DrawArrow(Gui gui)
    {
        var style = gui.ResolvePart("arrow", StyleState.None, null);
        var w = UiModifiers.PartLength(style, "width", 0f);
        var h = UiModifiers.PartLength(style, "height", 0f);
        if (w <= 0f || h <= 0f)
        {
            return;
        }

        var inner = gui.CurrentNode.InnerRect;
        gui.DrawStyledBox(style, new Rect(inner.X + inner.W - w, inner.Y + ((inner.H - h) / 2f), w, h));
    }

    internal static void DrawList(UiWidgetContext ui, IReadOnlyList<DropdownOption> options, Func<int, bool> isSelected,
        DropdownBehavior dropdown)
    {
        var gui = ui.Gui;
        var classes = ui.Element.Classes;
        var position = DropdownBehavior.ListPosition(dropdown.Anchor,
            new Vector2(dropdown.ListRect.W, dropdown.ListRect.H), gui.LayoutBounds);
        var list = gui.StyledNode("Listbox", classes, null)
            .AbsoluteScreen(position.X, position.Y)
            .Width(dropdown.Anchor.W)
            .BlockInput();

        using (list.Enter())
        {
            var layer = gui.ResolveStyle("Listbox", classes, null).Get("z-index");
            gui.SetZIndex(UiValue.TryFloat(layer, out var z) ? (int)z : defaultListLayer);
            gui.SetEscapesAncestorClips();
            gui.ScrollY();
            for (var i = 0; i < options.Count; i++)
            {
                DrawOption(ui, options[i], i, isSelected(i), i == dropdown.Highlight, dropdown);
            }
        }

        if (gui.Pass == Pass.Pass2Render)
        {
            dropdown.ListRect = list.LocalToScreen(list.Rect);
        }
    }

    static void DrawOption(UiWidgetContext ui, DropdownOption option, int index, bool selected, bool highlighted,
        DropdownBehavior dropdown)
    {
        var gui = ui.Gui;
        var modifiers = (selected, highlighted) switch
        {
            (true, true) => UiModifiers.SelectedHighlighted,
            (true, false) => UiModifiers.Selected,
            (false, true) => UiModifiers.Highlighted,
            _ => [],
        };
        var source = option.Style;
        var node = gui.StyledNode(DropdownOption.Tag, source.Classes, null, modifiers: modifiers);
        UiStyleApplier.Apply(node, source.InlineStyle);

        using (node.Enter())
        {
            if (gui.Pass == Pass.Pass2Render)
            {
                dropdown.Option(gui, index);
            }

            ui.DrawLabel(source, option.Label);
        }
    }
}
