namespace Turian.Engine.UI;

/// <summary>
/// A movable window at screen position <c>x</c>, <c>y</c> (two-way bindable) with a <c>TitleBar</c> holding its
/// <c>Title</c> (the literal or bound <c>title</c>) and, when <c>closable</c>, a <c>CloseButton</c> (its
/// <c>close-text</c>, × by default), above its children. Dragging the title bar moves it within the screen; a press or
/// focus inside raises it above other windows. Closing (the button, or Cancel while focus is inside and no control
/// there consumed it) sets a two-way bindable <c>open</c> to false and raises <c>close</c>. The element's rule styles the
/// window (<c>:dragging</c>, <c>:focus-within</c>) and <c>z-index</c> sets the lowest window's layer.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "A movable window with a title bar.")]
[UiEvent("close")]
public sealed class WindowWidget : UiWidget
{
    static readonly string[] focusWithinModifiers = ["focus-within"];
    static readonly string[] draggingFocusWithinModifiers = ["dragging", "focus-within"];

    /// <summary>Stacking order of the lowest window when its style names no <c>z-index</c>; below popups.</summary>
    const int defaultWindowLayer = 1_000;

    /// <summary>Style sources of the title text and the close button, which have no element of their own.</summary>
    static readonly UiElement titleStyle = new() { Tag = "Title" };
    static readonly UiElement closeStyle = new() { Tag = "CloseButton" };

    /// <summary>The localized title; a bound value is shown as it is.</summary>
    [UiText]
    public string Title { get; set; } = string.Empty;

    /// <summary>Whether the window shows; open when unset.</summary>
    public bool? Open { get; set; }

    /// <summary>The screen x of the window's left edge; the window keeps its last position when unset.</summary>
    public float? X { get; set; }

    /// <summary>The screen y of the window's top edge; the window keeps its last position when unset.</summary>
    public float? Y { get; set; }

    /// <summary>Whether the title bar has a close button.</summary>
    public bool Closable { get; set; }

    /// <summary>The close button's text.</summary>
    public string CloseText { get; set; } = "×";

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var window = ui.GetState<WindowBehavior?>("window", null);
        if (window is null)
        {
            window = new WindowBehavior();
            ui.SetState("window", window);
            ui.WindowOrder.Add(window);
        }

        var open = IsOpen(ui);
        if (open && window.TakeClose(gui))
        {
            open = false;
            ui.WriteBinding("open", false);
            ui.Raise("close");
        }

        ui.SetState("open", open);
        if (!open)
        {
            window.Closed();
            return;
        }

        Place(ui, window);
        if (window.TakeRaise(gui))
        {
            ui.WindowOrder.Remove(window);
            ui.WindowOrder.Add(window);
        }

        var node = ui.Node(modifiers: Modifiers(window), configure: n => n
            .AbsoluteScreen(window.Position.X, window.Position.Y)
            .BlockInput());

        var moved = window.Position;
        using (node.Enter())
        {
            ui.ReportBounds(node);
            gui.SetZIndex((int)ui.StyleFloat("z-index", defaultWindowLayer) + ui.WindowOrder.IndexOf(window));
            ui.DrawBackground();
            RenderTitleBar(ui, window);

            var claims = ui.CancelClaims;
            ui.RenderChildren();

            UpdateInput(ui, window, ui.CancelClaims > claims);
        }

        if (window.Position != moved)
        {
            ui.WriteBinding("x", window.Position.X);
            ui.WriteBinding("y", window.Position.Y);
        }
    }

    void UpdateInput(UiWidgetContext ui, WindowBehavior window, bool childClaimedCancel)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        window.Update(gui, Closable, childClaimedCancel);
        if (Closable && gui.HasFocusWithin() && gui.IsCancelPressed)
        {
            ui.ClaimCancel();
        }
    }

    /// <summary>Whether it shows: a bound <c>open</c>, else its last state, else the literal, else open.</summary>
    bool IsOpen(UiWidgetContext ui)
    {
        if (ui.WindowOpenForced)
        {
            return true;
        }

        if (ui.IsBound("open"))
        {
            return Open == true;
        }

        return ui.GetState<bool?>("open", null) ?? Open ?? true;
    }

    /// <summary>
    /// Takes the position from bound <c>x</c>/<c>y</c> every frame and from literal ones once, except while dragging,
    /// and keeps it within the screen.
    /// </summary>
    void Place(UiWidgetContext ui, WindowBehavior window)
    {
        var gui = ui.Gui;
        if (gui.Pass != Pass.Pass1Build || window.Dragging)
        {
            return;
        }

        var position = new Vector2(Coordinate(ui, "x", X, window.Position.X, window.Placed),
            Coordinate(ui, "y", Y, window.Position.Y, window.Placed));
        window.Placed = true;
        window.Position = WindowBehavior.Clamp(position, window.Size, gui.LayoutBounds);
    }

    /// <summary>A bound coordinate, else a literal one until first placed, else <paramref name="current"/>.</summary>
    static float Coordinate(UiWidgetContext ui, string attribute, float? authored, float current, bool placed) =>
        ui.IsBound(attribute) || !placed ? authored ?? current : current;

    static string[] Modifiers(WindowBehavior window) => (window.Dragging, window.FocusWithin) switch
    {
        (true, true) => draggingFocusWithinModifiers,
        (true, false) => UiModifiers.Dragging,
        (false, true) => focusWithinModifiers,
        _ => [],
    };

    void RenderTitleBar(UiWidgetContext ui, WindowBehavior window)
    {
        var gui = ui.Gui;
        using (gui.StyledNode("TitleBar").Direction(Axis.Horizontal).Enter())
        {
            using (gui.StyledNode(titleStyle.Tag).ExpandWidth().Enter())
            {
                ui.DrawLabel(titleStyle, Title);
            }

            var closeHovered = Closable && RenderCloseButton(ui, window);
            if (gui.Pass == Pass.Pass2Render)
            {
                window.TitleBar(gui, closeHovered, gui.LayoutBounds);
            }
        }
    }

    /// <summary>The close button; returns whether the pointer is over it.</summary>
    bool RenderCloseButton(UiWidgetContext ui, WindowBehavior window)
    {
        var gui = ui.Gui;
        using (gui.StyledNode(closeStyle.Tag).Enter())
        {
            ui.DrawLabel(closeStyle, CloseText);
            if (gui.Pass != Pass.Pass2Render)
            {
                return false;
            }

            var interactable = gui.GetInteractable();
            if (interactable.OnClick())
            {
                window.Close();
            }

            return interactable.OnHover();
        }
    }
}
