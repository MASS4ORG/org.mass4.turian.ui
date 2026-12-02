namespace Turian.Engine.UI;

/// <summary>
/// A header strip of <c>Tab</c> elements over the active tab's children. The selected header carries a
/// <c>selected</c> class, so a sheet styles the two states with <c>Tab</c> and <c>Tab.selected</c>. Raises
/// <c>changed</c> when the shown tab changes.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Layout", Description = "Shows one of several tabs under a header strip.")]
[UiEvent("changed")]
public sealed class TabsWidget : UiWidget
{
    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var active = ui.GetState("tab", 0);

        var tabs = ui.Element.Children.Where(static child => child.Tag == "Tab").ToList();
        if (tabs.Count == 0)
        {
            return;
        }

        active = Math.Clamp(ui.ActiveTabOverride ?? active, 0, tabs.Count - 1);
        int next;

        var node = ui.Node();

        using (node.Enter())
        {
            ui.ReportBounds(node);
            ui.DrawBackground();
            gui.RegisterFocusable(canReceiveFocus: false, isInteractable: false);

            next = RenderStrip(ui, tabs, active);

            foreach (var child in tabs[active].Children)
            {
                ui.RenderChild(child);
            }
        }

        if (next != active)
        {
            ui.Raise("changed");
        }

        ui.SetState("tab", next);
    }

    static int RenderStrip(UiWidgetContext ui, List<UiElement> tabs, int active)
    {
        var gui = ui.Gui;
        var next = active;
        using (gui.StyledNode("TabStrip", ui.Element.Classes).Direction(Axis.Horizontal).Enter())
        {
            gui.RegisterFocusable(canReceiveFocus: false, isInteractable: false);
            for (var t = 0; t < tabs.Count; t++)
            {
                if (RenderHeader(ui, tabs[t], t, t == active))
                {
                    next = t;
                }
            }
        }

        if (gui.Pass == Pass.Pass2Render && gui.HasFocusWithin())
        {
            if (gui.IsSemanticActionPressed(SemanticAction.PreviousTab))
            {
                next = (active + tabs.Count - 1) % tabs.Count;
            }
            else if (gui.IsSemanticActionPressed(SemanticAction.NextTab))
            {
                next = (active + 1) % tabs.Count;
            }
        }

        return next;
    }

    static bool RenderHeader(UiWidgetContext ui, UiElement tab, int index, bool selected)
    {
        var node = ui.NodeFor(tab, UiWidgetContext.WithClass(tab.Classes, "selected", selected));

        using (node.Enter())
        {
            ui.ReportBounds(tab, node, tracksPointer: true);
            var clicked = ui.Activate(tab);
            ui.DrawLabel(tab, ui.TextOf(tab, "header") ?? $"Tab {index + 1}");
            return clicked;
        }
    }
}
