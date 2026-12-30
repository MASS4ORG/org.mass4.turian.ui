
namespace Turian.Editor.UI;

/// <summary>The few widgets the builder panels draw themselves; colors and metrics come from the active theme.</summary>
static class UiBuilderStyle
{
    public static ThemeTokens Theme => ThemeTokens.Current;

    public static float Row => Theme.Scale(Theme.RowHeight);

    public static float Gap => Theme.Scale(Theme.Gap);

    /// <summary>Height of a text field: a row plus the field's own padding.</summary>
    public static float Field => Row + Theme.Scale(6f);

    public static float FontSize => Theme.Text(Theme.FontSize);

    /// <summary>One line of text across the available width.</summary>
    public static void Text(Gui gui, string text, string id, Guinevere.Color? color = null, float? size = null)
    {
        using (gui.Node(-1, Row, "ui/" + id).ExpandWidth().AlignContentY(0.5f).Enter())
        {
            gui.ClipContent();
            gui.DrawText(text, size ?? FontSize, color ?? Theme.Ink, centerInRect: false);
        }
    }

    /// <summary>A section title on the chrome fill.</summary>
    public static void Header(Gui gui, string text, string id)
    {
        var inset = Theme.Scale(Theme.Spacing);
        using (gui.Node(-1, Row, "ui/" + id).ExpandWidth().Padding(inset, 0).AlignContentY(0.5f).Enter())
        {
            gui.DrawBackgroundRect(Theme.Chrome, Theme.Scale(Theme.RadiusSmall));
            gui.DrawText(text, FontSize, Theme.InkDim, centerInRect: false);
        }
    }

    /// <summary>A short labelled button; true on the frame it was clicked.</summary>
    public static bool Button(Gui gui, string label, string id, float width, bool enabled = true, bool engaged = false,
        string? tooltip = null)
    {
        using (gui.Node(width, Row, "ui/" + id).BlockInput().AlignContentX(0.5f).AlignContentY(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = enabled && interactable.OnHover();
            if (gui.Pass == Pass.Pass2Render)
            {
                gui.DrawBackgroundRect(engaged ? Theme.AccentFill : hot ? Theme.Hover : Theme.Chrome,
                    Theme.Scale(Theme.RadiusSmall));
            }

            var ink = !enabled ? Theme.InkFaint : hot ? Theme.Ink : Theme.InkDim;
            gui.DrawText(label, Theme.Text(Theme.FontSizeSmall), ink);
            if (tooltip is not null)
            {
                gui.Tooltip(gui.CurrentNode, tooltip, maxWidth: 320);
            }

            return enabled && gui.Pass == Pass.Pass2Render && hot && interactable.OnClick();
        }
    }

    /// <summary>A square button that shows an icon of <see cref="UiWidgetIcons"/>; true on the frame it was clicked.</summary>
    public static bool IconButton(Gui gui, string icon, string id, string tooltip, bool enabled = true, bool engaged = false)
    {
        using (gui.Node(Row, Row, "ui/" + id).BlockInput().AlignContent(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = enabled && interactable.OnHover();
            if (engaged || hot)
            {
                gui.DrawBackgroundRect(engaged ? Theme.SurfaceActive : Theme.Hover, Theme.Scale(Theme.RadiusSmall));
            }

            gui.Icon(UiWidgetIcons.For(icon), Theme.Scale(15f),
                !enabled ? Theme.InkFaint : hot || engaged ? Theme.Ink : Theme.InkDim);
            gui.Tooltip(gui.CurrentNode, tooltip, maxWidth: 320);
            return gui.Pass == Pass.Pass2Render && hot && interactable.OnClick();
        }
    }

    /// <summary>A status-colored message strip with action buttons; returns the clicked action's index, or -1.</summary>
    public static int Banner(Gui gui, StatusKind kind, string text, string id, params string[] actions)
    {
        var colors = Theme.Status(kind);
        var clicked = -1;
        using (gui.Node(-1, Row + Gap, "ui/" + id).ExpandWidth().Direction(Axis.Horizontal).Gap(Gap)
                   .Padding(Gap, 0).AlignContentY(0.5f).Enter())
        {
            gui.DrawBackgroundRect(colors.Background, Theme.Scale(Theme.Radius));
            using (gui.Node(-1, Row, "ui/" + id + "/text").Expand().AlignContentY(0.5f).Enter())
            {
                gui.ClipContent();
                gui.DrawText(text, FontSize, colors.Color, centerInRect: false);
            }

            for (var i = 0; i < actions.Length; i++)
            {
                if (Button(gui, actions[i], id + "/action" + i, Theme.Scale(72f)))
                {
                    clicked = i;
                }
            }
        }

        return clicked;
    }
}
