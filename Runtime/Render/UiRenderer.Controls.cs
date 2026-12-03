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

        var reference = Attr(el, "font")
                        ?? NonEmpty(Style(gui, el, "font-family"))
                        ?? NonEmpty(Style(gui, el, "font"));
        if (reference is null)
        {
            return null;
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

    // ── templates & lists ────────────────────────────────────────────────────

    void RenderInstance(Gui gui, UiElement host, UiInstanceRef instance)
    {
        if (ExpandInstance(instance) is { } expanded)
        {
            RegisterPaths(expanded, $"{identities[host]}/{instance.TemplateName}");
            var outer = instanceHost;
            var outerNavigationScope = EnterNavigationScope();
            instanceHost = (host, expanded);
            try
            {
                RenderElement(gui, expanded);
            }
            finally
            {
                instanceHost = outer;
                navigationScope = outerNavigationScope;
            }
        }
        else
        {
            gui.DrawText($"<missing template '{instance.TemplateName}'>", 12, GuiColor.Red);
        }
    }

    UiElement? ExpandInstance(UiInstanceRef instance)
    {
        if (!document.Templates.TryGetValue(instance.TemplateName, out var template))
        {
            return null;
        }

        var cacheKey = instance.TemplateName + "|" +
                       string.Join(";", instance.Parameters.OrderBy(static p => p.Key).Select(static p => $"{p.Key}={p.Value}"));

        if (!expandedTemplates.TryGetValue(cacheKey, out var expanded))
        {
            var raw = template.RawXml;
            foreach (var (name, value) in instance.Parameters)
            {
                raw = raw.Replace("$" + name, value, StringComparison.Ordinal);
            }

            expanded = UiXmlParser.ParseFragment(raw);
            LinkOrigins(expanded, template.Root);
            expandedTemplates[cacheKey] = expanded;
        }

        return expanded;
    }

    /// <summary>Points each expanded element at the template element in the same position, which has the line.</summary>
    static void LinkOrigins(UiElement expanded, UiElement template)
    {
        expanded.Origin = template;
        for (var i = 0; i < expanded.Children.Count && i < template.Children.Count; i++)
        {
            LinkOrigins(expanded.Children[i], template.Children[i]);
        }
    }

    void RenderRepeat(Gui gui, UiElement el, UiRepeat repeat)
    {
        if (DataResolver?.Invoke(repeat.ItemsPath) is not IEnumerable items || items is string)
        {
            return;
        }

        foreach (var item in items)
        {
            repeatScope.Push((repeat.ItemAlias, item));
            var outerNavigationScope = EnterNavigationScope();
            try
            {
                foreach (var child in el.Children)
                {
                    RenderElement(gui, child);
                }
            }
            finally
            {
                repeatScope.Pop();
                navigationScope = outerNavigationScope;
            }
        }
    }
}
