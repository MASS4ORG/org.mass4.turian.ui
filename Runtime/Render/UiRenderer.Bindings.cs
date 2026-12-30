namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    // The inline background only: the element's node draws what the style sheets set.
    internal void DrawBackground(Gui gui, UiElement el)
    {
        if (UiValue.TryColor(BackgroundValue(el), out var color))
        {
            var radius = 0f;
            if (el.InlineStyle.TryGetValue("border-radius", out var r))
            {
                UiValue.TryFloat(r, out radius);
            }

            gui.DrawBackgroundRect(color, radius);
        }

        if (gui.Pass == Pass.Pass2Render && ResolveImage(el, "background-image") is { } image)
        {
            UiSlices.Draw(gui, image, gui.CurrentNode.Rect, UiSlices.FromStyle(Style(gui, el, "background-slice")));
        }
    }

    string? BackgroundValue(UiElement el)
    {
        var (bgBound, bgValue) = BoundValue(el, "background-color");
        string bg;
        if (bgBound)
        {
            bg = bgValue?.ToString() ?? string.Empty;
        }
        else if (!el.InlineStyle.TryGetValue("background-color", out bg!))
        {
            return null;
        }
        else if (BindingExpression.IsBinding(bg))
        {
            bg = ResolveBinding(BindingExpression.Parse(bg))?.ToString() ?? string.Empty;
        }

        return bg;
    }

    internal string? ResolveText(UiElement el) => PreparedValue(Attr(el, "text-key"), TextSource(el, "text"));

    /// <summary>
    /// The untranslated <c>text</c> of an element, which an option without a <c>value</c> stands for.
    /// </summary>
    internal string? SourceText(UiElement el) => TextSource(el, "text");

    /// <summary>
    /// The text an attribute holds before localization: its bound value, else its literal; the <c>text</c> attribute
    /// falls back to the element's inner text.
    /// </summary>
    string? TextSource(UiElement el, string attribute)
    {
        var bound = el.AttributeBindings.FirstOrDefault(b => b.TargetAttribute == attribute);
        return bound is not null
            ? ResolveBinding(bound.Expression)?.ToString() ?? string.Empty
            : Attr(el, attribute) ?? (attribute == "text" ? el.Text : null);
    }

    /// <summary>
    /// The localized value of a <c>[UiText]</c> attribute, or null when the element has none: the text is looked up by
    /// the <c>&lt;attribute&gt;-key</c> attribute, else by itself. The <c>text</c> attribute may be key-only.
    /// </summary>
    internal string? LocalizedText(UiElement el, string attribute)
    {
        var source = TextSource(el, attribute);
        return source is null && attribute != "text"
            ? null
            : PreparedValue(Attr(el, $"{attribute}-key"), source);
    }

    /// <summary>
    /// The localized value of a text attribute such as <c>label</c>, <c>placeholder</c> or
    /// <c>header</c>: an explicit <c>&lt;attribute&gt;-key</c> when one is named, otherwise the
    /// attribute's own text as its key.
    /// </summary>
    internal string? ResolveTextAttribute(UiElement el, string attribute)
    {
        var source = Attr(el, attribute);
        if (source is null)
        {
            return null;
        }

        var key = Attr(el, $"{attribute}-key");
        return PreparedValue(key, source);
    }

    /// <summary>
    /// The bound value for <paramref name="attribute"/> on <paramref name="el"/>, or <c>null</c> if unbound.
    /// </summary>
    internal (bool Bound, object? Value) BoundValue(UiElement el, string attribute)
    {
        var b = el.AttributeBindings.FirstOrDefault(x => x.TargetAttribute == attribute);
        return b is null ? (false, null) : (true, ResolveBinding(b.Expression));
    }

    object? ResolveBinding(BindingExpression expr)
    {
        var value = ResolvePath(expr.Path);
        var converter = ValueConverters.Get(expr.Converter);
        return converter is null ? value : converter.Convert(value);
    }

    internal void WriteBinding(UiElement el, string attribute, object? value)
    {
        var b = el.AttributeBindings.FirstOrDefault(x => x.TargetAttribute == attribute);
        if (b is null || b.Expression.Mode is BindingMode.OneWay or BindingMode.OneTime || TryWrite(b.Expression, value))
        {
            return;
        }

        var name = el.Name is { Length: > 0 } n ? $" name=\"{n}\"" : string.Empty;
        ReportDiagnostic($"<{el.Tag}{name}> (line {el.Line}) {attribute}: the value could not be written back to " +
                         $"'{b.Expression.Path}' (missing or read-only, or the converter only converts one way). " +
                         "Use mode=OneWay when it is display-only.");
    }

    bool TryWrite(BindingExpression expr, object? value)
    {
        var converter = ValueConverters.Get(expr.Converter);
        if (converter is { CanConvertBack: false })
        {
            return false;
        }

        var converted = converter is null ? value : converter.ConvertBack(value);
        var path = expr.Path;
        if (path.StartsWith("asset://", StringComparison.Ordinal))
        {
            return WriteDataAsset(path, converted);
        }

        foreach (var (alias, item) in repeatScope)
        {
            if (path == alias)
            {
                return false;
            }

            if (path.StartsWith(alias + ".", StringComparison.Ordinal))
            {
                return MemberPath.TryWrite(item, path[(alias.Length + 1)..], converted);
            }
        }

        return bindingContext?.TrySet(path, converted) == true;
    }

    object? ResolvePath(string path)
    {
        if (ReadDataAsset(path, out var assetValue)) { return assetValue; }

        foreach (var (alias, item) in repeatScope)
        {
            if (path == alias)
            {
                return item;
            }

            if (path.StartsWith(alias + ".", StringComparison.Ordinal) && item is not null)
            {
                return MemberPath.Read(item, path[(alias.Length + 1)..]);
            }
        }

        return DataResolver?.Invoke(path);
    }

    /// <summary>The image an attribute or an inline style declaration of an element names, or null.</summary>
    /// <param name="element">The element.</param>
    /// <param name="attribute">The attribute, such as <c>src</c>, or the style property.</param>
    public SKImage? ImageOf(UiElement element, string attribute)
    {
        ArgumentNullException.ThrowIfNull(element);
        return ResolveImage(element, attribute);
    }

    internal SKImage? ResolveImage(UiElement el, string attribute)
    {
        var src = UiValue.Url(Attr(el, attribute)
                              ?? (el.InlineStyle.TryGetValue(attribute, out var s) ? s : null));
        return string.IsNullOrEmpty(src) ? null : ImageResolver?.Invoke(Beside(el, attribute, src));
    }

    readonly Dictionary<(UiDocumentReference Writer, string Path), string> besidePaths = [];

    // A relative path means a file next to the document that wrote it, when there is one.
    string Beside(UiElement el, string attribute, string path)
    {
        var writer = el.Writers is { } writers && writers.TryGetValue(attribute, out var other) ? other : el.WrittenIn;
        if (writer is null)
        {
            return path;
        }

        if (!besidePaths.TryGetValue((writer, path), out var found))
        {
            besidePaths[(writer, path)] = found = writer.Beside?.Invoke(path) ?? path;
        }

        return found;
    }

    /// <summary>
    /// Runs the handler wired to an event. An event the widget declares that the parser does not read as an event
    /// attribute stays a plain attribute, so <paramref name="declared"/> looks the handler up there.
    /// </summary>
    internal void Fire(UiElement el, string eventName, bool declared = false)
    {
        if (eventName == "click" && buttons.TryGetValue(el, out var button)) { button.Click(); return; }
        var target = el.Events.GetValueOrDefault(eventName) ?? (declared ? Attr(el, eventName) : null);
        if (target is null) { return; }
        if (AssetId(target, out var id))
        {
            if (dataAssets.GetValueOrDefault(id) is DataAssetEvent channel) { channel.Raise(); }
            return;
        }
        if (Handlers.TryGetValue(target, out var action))
        {
            action();
        }
    }

    /// <summary>A number a binding produced (numbers or numeric text), or null when it is not one.</summary>
    internal static float? ToNumber(object? value) =>
        UiAttributeValue.TryConvert(value, typeof(float?), out var number) ? (float?)number : null;

    static string? Attr(UiElement el, string name) =>
        el.Attributes.TryGetValue(name, out var v) ? v : null;

    /// <summary>
    /// The effective value of style property <paramref name="name"/> for a leaf element: the inline
    /// <c>style="…"</c> declaration if present, otherwise the value the active <c>.pss</c> sheets
    /// resolve for the element's type / classes / id. Containers get this through
    /// <c>gui.StyledNode</c>; leaves (text, buttons, fields) have no node and read it here.
    /// </summary>
    internal string Style(Gui gui, UiElement el, string name)
    {
        if (el.InlineStyle.TryGetValue(name, out var inline))
        {
            return inline;
        }

        if (gui.StyleSheets.Count == 0)
        {
            return string.Empty;
        }

        return SheetStyle(gui, el).Get(name) ?? string.Empty;
    }

    ResolvedStyle SheetStyle(Gui gui, UiElement el)
    {
        var visualState = gui.HasFocus() ? StyleState.Focus : StyleState.None;
        if (!IsEnabled(el))
        {
            visualState |= StyleState.Disabled;
        }

        return gui.ResolveStyle(el.Tag, el.Classes, el.Name, state: visualState);
    }

    internal string StateKey(UiElement el, string kind)
    {
        if (!identities.TryGetValue(el, out var identity))
        {
            identity = Visit(el);
        }

        var key = $"{identity}|{el.Tag}:{kind}";
        touched.Add(key);
        return key;
    }
}
