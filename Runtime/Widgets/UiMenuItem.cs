namespace Turian.Engine.UI;

/// <summary>
/// One row of a menu as the element model describes it: a <c>MenuItem</c>, a <c>MenuSeparator</c> or a menu bar's
/// <c>Menu</c>, adapted for <see cref="MenuBehavior"/>. Its key is the element's identity, so navigation state and
/// submenus survive a rebuilt tree.
/// </summary>
sealed class UiMenuItem : IMenuItem
{
    readonly UiWidgetContext context;
    readonly List<UiMenuItem> submenu = [];

    UiMenuItem(string key, UiWidgetContext context)
    {
        Key = key;
        this.context = context;
    }

    /// <summary>The row's id within its menu: the identity of its element.</summary>
    public string Key { get; }

    /// <summary>The localized text of the row.</summary>
    public string Text { get; private init; } = string.Empty;

    /// <summary>The shortcut text shown at the end of the row.</summary>
    public string Shortcut { get; private init; } = string.Empty;

    /// <summary>Whether the row can be selected and activated.</summary>
    public bool IsEnabled { get; private init; } = true;

    /// <summary>Whether the row is a divider.</summary>
    public bool IsSeparator { get; private init; }

    /// <summary>The check state of a checkable row, or null when the row is not checkable.</summary>
    public bool? Checked { get; private init; }

    /// <summary>The element that styles the row.</summary>
    public UiElement Element => context.Element;

    /// <summary>The rows of the row's submenu.</summary>
    public IReadOnlyList<UiMenuItem> Submenu => submenu;

    /// <summary>Whether the row opens a submenu.</summary>
    public bool HasSubmenu => submenu.Count > 0;

    IReadOnlyList<IMenuItem>? IMenuItem.Children => submenu.Count > 0 ? submenu : null;

    /// <summary>A selectable row of <paramref name="ui"/>'s element.</summary>
    public static UiMenuItem Entry(UiWidgetContext ui, string text, string shortcut, bool enabled, bool? isChecked) =>
        new(ui.Identity, ui)
        {
            Text = text,
            Shortcut = shortcut,
            IsEnabled = enabled,
            Checked = isChecked,
        };

    /// <summary>A divider row of <paramref name="ui"/>'s element.</summary>
    public static UiMenuItem Separator(UiWidgetContext ui) => new(ui.Identity, ui) { IsSeparator = true };

    /// <summary>Toggles a checkable row and raises its <c>click</c> event.</summary>
    public void Run()
    {
        if (Checked is { } isChecked)
        {
            context.SetValue<bool?>("checked", !isChecked, isChecked);
        }

        context.Raise("click");
    }

    /// <summary>Adds a row to this row's submenu.</summary>
    public void Add(UiMenuItem item) => submenu.Add(item);
}

/// <summary>
/// Gathers the rows the <c>MenuItem</c>, <c>MenuSeparator</c> and <c>Menu</c> widgets describe while a menu host renders
/// its children, so the host can drive them as one tree.
/// </summary>
sealed class UiMenuCollector
{
    readonly List<UiMenuItem> root = [];
    readonly Stack<UiMenuItem> parents = new();

    /// <summary>The top-level rows collected so far.</summary>
    public List<UiMenuItem> Items => root;

    /// <summary>Adds a row to the row being filled, or to the top level.</summary>
    public void Add(UiMenuItem item)
    {
        if (parents.TryPeek(out var parent))
        {
            parent.Add(item);
        }
        else
        {
            root.Add(item);
        }
    }

    /// <summary>Makes <paramref name="item"/> the row that rows added next belong to.</summary>
    public void Push(UiMenuItem item) => parents.Push(item);

    /// <summary>Ends the row begun by <see cref="Push"/>.</summary>
    public void Pop() => parents.Pop();
}
