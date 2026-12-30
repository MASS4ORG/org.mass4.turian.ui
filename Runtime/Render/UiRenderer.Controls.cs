namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    /// <summary>The font a text leaf should draw with: the <c>font</c> attribute or the
    /// <c>font-family</c> / <c>font</c> style declaration, resized to <paramref name="size"/>.</summary>
    internal Font? ResolveFont(Gui gui, UiElement el, float size)
    {
        if (FontResolver is null)
        {
            return null;
        }

        var attribute = Attr(el, "font") is not null ? "font"
            : NonEmpty(Style(gui, el, "font-family")) is not null ? "font-family" : "font";
        var reference = Attr(el, "font") ?? NonEmpty(Style(gui, el, attribute));
        if (reference is null)
        {
            return null;
        }

        // A sheet's value is not the element's document's to resolve.
        if (Attr(el, attribute) is not null || el.InlineStyle.ContainsKey(attribute))
        {
            reference = Beside(el, attribute, reference);
        }

        var font = FontResolver(reference);
        return font is not null && size > 0f ? font.WithSize(size) : font;
    }

    static string? NonEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Draws text inside the element's styled node, with its font size and effects.</summary>
    internal void DrawLabel(Gui gui, UiElement el, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        UiValue.TryFloat(Style(gui, el, "font-size"), out var size);
        // Only an inline color overrides: the node's color already follows state classes, ancestors and pseudo states.
        GuiColor? color = el.InlineStyle.TryGetValue("color", out var inline) && UiValue.TryColor(inline, out var parsed)
            ? parsed
            : null;
        gui.DrawText(text, size, color, font: ResolveFont(gui, el, size),
            effects: UiTextEffects.Resolve(name => Style(gui, el, name)));
    }

    internal bool IsEnabled(UiElement el) => (!UiValue.TryBool(Attr(el, "enabled"), out var enabled) || enabled)
        && (!buttons.TryGetValue(el, out var button) || button.IsEnabled);

    internal float FontSize(Gui gui, UiElement el)
    {
        UiValue.TryFloat(Style(gui, el, "font-size"), out var size);
        return size > 0f ? size : defaultFontSize;
    }

    internal float StyleFloat(Gui gui, UiElement el, string name, float fallback) =>
        UiValue.TryFloat(Style(gui, el, name), out var value) ? value : fallback;

    /// <summary>Font size used when a field's style names none.</summary>
    const float defaultFontSize = 14f;
}
