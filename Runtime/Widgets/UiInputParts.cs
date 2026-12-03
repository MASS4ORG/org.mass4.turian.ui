namespace Turian.Engine.UI;

/// <summary>
/// What the input widgets share when they draw a part of their own: the part's rule decides its size and look, and the
/// code supplies a size and an outline only while no rule styles it.
/// </summary>
static class UiInputParts
{
    /// <summary>Whether a rule gives a part a visible box: a fill, an image or a border.</summary>
    public static bool HasBox(ResolvedStyle style) => style.Has("background-color") || style.Has("background")
        || style.Has("background-image") || style.Has("border-color") || style.Has("border-width");

    /// <summary>The text color of a part: its own rule, else the element's, else white.</summary>
    public static GuiColor Ink(UiWidgetContext ui, ResolvedStyle part) =>
        part.GetColor("color") ?? (UiValue.TryColor(ui.Style("color"), out var color) ? color : GuiColor.White);

    /// <summary>
    /// A styled node of a part, with <paramref name="width"/> and <paramref name="height"/> applied only when its
    /// rule sets no size.
    /// </summary>
    public static LayoutNode Node(Gui gui, string type, Size width, Size height, out ResolvedStyle style,
        IReadOnlyList<string>? modifiers = null, bool disabled = false)
    {
        style = gui.ResolvePart(type, disabled ? StyleState.Disabled : StyleState.None, modifiers);
        var node = gui.StyledNode(type, modifiers: modifiers, disabled: disabled);
        if (!style.Has("width"))
        {
            node.Width(width);
        }

        if (!style.Has("height"))
        {
            node.Height(height);
        }

        return node;
    }

    /// <summary>Lays a node out as a row of an indicator and a label; the style's own gap and direction win.</summary>
    public static void Row(UiWidgetContext ui, UiElement element, LayoutNode node, float gap)
    {
        node.Direction(Axis.Horizontal).AlignContentY(0.5f);
        if (ui.Style(element, "gap").Length == 0)
        {
            node.Gap(gap);
        }
    }

    /// <summary>Sizes the element's own node when neither its attributes nor its style give it a size.</summary>
    public static void SizeFallback(UiWidgetContext ui, LayoutNode node, float width, float height)
    {
        var attributes = ui.Element.Attributes;
        if (ui.Style("width").Length == 0 && !attributes.ContainsKey("width"))
        {
            node.Width(width);
        }

        if (ui.Style("height").Length == 0 && !attributes.ContainsKey("height"))
        {
            node.Height(height);
        }
    }

    /// <summary>
    /// A drawn part laid out as a node of the current node, sized by its rule's <c>width</c> and <c>height</c> or else
    /// <paramref name="fallback"/>. Enter it to draw with <see cref="DrawBox"/>.
    /// </summary>
    public static LayoutNode Box(Gui gui, string part, IReadOnlyList<string>? modifiers, bool enabled, float fallback,
        out ResolvedStyle style)
    {
        style = gui.ResolvePart(part, enabled ? StyleState.None : StyleState.Disabled, modifiers);
        var width = UiModifiers.PartLength(style, "width", fallback);
        var height = UiModifiers.PartLength(style, "height", fallback);
        return gui.Node(width, height, part);
    }

    /// <summary>
    /// Draws the current node as the part's styled box, or as an outline in <paramref name="ink"/> when no rule styles
    /// it. Render pass only.
    /// </summary>
    public static void DrawBox(Gui gui, ResolvedStyle style, GuiColor ink, float radius)
    {
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        var rect = gui.CurrentNode.Rect;
        if (HasBox(style))
        {
            gui.DrawStyledBox(style, rect);
        }
        else
        {
            gui.DrawRectBorder(rect, style.GetColor("border-color") ?? ink, 1f, radius);
        }
    }

    /// <summary>The values of a comma-separated attribute, trimmed and without empty entries.</summary>
    public static List<string> ParseList(string? text) => text is null
        ? []
        : [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Writes values as the comma-separated text <see cref="ParseList"/> reads.</summary>
    public static string JoinList(IEnumerable<string> values) => string.Join(',', values);
}
