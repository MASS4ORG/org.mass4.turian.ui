namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    /// <summary>A widget instance of one element occurrence with the context it renders through and its parsed attributes.</summary>
    sealed class WidgetEntry(UiWidgetInfo info, string tag, UiWidget widget, UiWidgetContext context)
    {
        public UiWidgetInfo Info { get; } = info;
        public string Tag { get; } = tag;
        public UiWidget Widget { get; } = widget;
        public UiWidgetContext Context { get; } = context;

        /// <summary>The last parsed authored value per property with the text it was parsed from.</summary>
        public (string? Raw, object? Value)[] Parsed { get; } = new (string?, object?)[info.Properties.Count];

        /// <summary>The frame in which the instance last rendered.</summary>
        public int Frame { get; set; }
    }

    /// <summary>Widget instances by element identity; an instance is replaced when its tag resolves to another type.</summary>
    readonly Dictionary<string, WidgetEntry> widgets = new(StringComparer.Ordinal);
    readonly HashSet<string> reportedDiagnostics = new(StringComparer.Ordinal);
    readonly List<string> diagnostics = [];
    readonly HashSet<string> collectionFocusOwners = new(StringComparer.Ordinal);

    /// <summary>Windows from bottom to top; a raised window moves to the end.</summary>
    readonly List<WindowBehavior> windowOrder = [];

    /// <summary>
    /// How many controls own Cancel this pass (an open dropdown list, a focused text field), so a window closes on
    /// Cancel only when no control inside it consumed it.
    /// </summary>
    int cancelClaims;

    /// <summary>The widgets the catalog offered when the frame began, or null between frames.</summary>
    UiWidgetSet? catalog;
    int catalogRevision = -1;

    /// <summary>The tag whose widget renders elements no widget claims.</summary>
    const string FallbackTag = "VisualElement";

    int widgetFrame;
    int widgetsRendered;

    /// <summary>
    /// What the renderer reported about the document, each message once: tags no widget claims (rendered as plain
    /// containers), attribute values that do not parse and anything a widget reported. The document is never changed.
    /// </summary>
    public IReadOnlyList<string> Diagnostics => diagnostics;

    /// <summary>Raised the first time a diagnostic message is reported.</summary>
    public event Action<string>? DiagnosticReported;

    /// <summary>How many widget instances the renderer holds after the last frame.</summary>
    internal int WidgetInstanceCount => widgets.Count;

    internal List<WindowBehavior> WindowOrder => windowOrder;

    internal int CancelClaims => cancelClaims;

    internal HashSet<string> CollectionFocusOwners => collectionFocusOwners;

    internal void ReportDiagnostic(string message)
    {
        if (!reportedDiagnostics.Add(message))
        {
            return;
        }

        diagnostics.Add(message);
        Log.Logger.LogWarning("UI: {Message}", message);
        DiagnosticReported?.Invoke(message);
    }

    /// <summary>
    /// Takes the frame's widget set once, and drops instances whose type another assembly version has replaced or
    /// removed, so a reloaded assembly can unload.
    /// </summary>
    void BeginWidgets()
    {
        catalog = UiWidgetCatalog.Acquire();
        widgetFrame++;
        widgetsRendered = 0;
        if (catalog.Revision == catalogRevision)
        {
            return;
        }

        catalogRevision = catalog.Revision;
        foreach (var (key, entry) in widgets.ToList())
        {
            if (ResolveWidget(entry.Tag, report: false) is not { } current || current.Type != entry.Info.Type)
            {
                widgets.Remove(key);
            }
        }
    }

    /// <summary>
    /// Ends the frame's widget pass and drops the instances that did not render in it (rows of a changed collection,
    /// elements that left the document); an instance keeps no state of its own, so it is simply created again.
    /// </summary>
    void EndWidgets()
    {
        catalog = null;
        if (widgets.Count == widgetsRendered)
        {
            return;
        }

        foreach (var (key, entry) in widgets.ToList())
        {
            if (entry.Frame != widgetFrame)
            {
                widgets.Remove(key);
            }
        }
    }

    /// <summary>The widget of a tag; an unclaimed tag falls back to the plain container.</summary>
    UiWidgetInfo? ResolveWidget(string tag, bool report)
    {
        if (catalog!.Find(tag) is { } info)
        {
            return info;
        }

        if (report && !UiWidgetCatalog.IsStructural(tag))
        {
            ReportDiagnostic($"Unknown element <{tag}>: no widget claims the tag, so it renders as a container");
        }

        return catalog.Find(FallbackTag);
    }

    void RenderWidget(Gui gui, UiElement el)
    {
        if (ResolveWidget(el.Tag, report: true) is not { } info)
        {
            return;
        }

        var entry = EntryFor(el, info);
        AssignProperties(entry, el);
        entry.Context.Begin(gui, el);
        entry.Widget.Render(entry.Context);
    }

    WidgetEntry EntryFor(UiElement el, UiWidgetInfo info)
    {
        var identity = identities[el];
        if (!widgets.TryGetValue(identity, out var entry) || entry.Info.Type != info.Type)
        {
            var widget = info.Create();
            entry = new WidgetEntry(info, el.Tag, widget, new UiWidgetContext(this, info, widget));
            widgets[identity] = entry;
        }

        if (entry.Frame != widgetFrame)
        {
            entry.Frame = widgetFrame;
            widgetsRendered++;
        }

        return entry;
    }

    /// <summary>
    /// Assigns every property of the widget: the bound value, else the authored attribute, else the default. Authored
    /// values are parsed once per text; bound values convert every frame.
    /// </summary>
    void AssignProperties(WidgetEntry entry, UiElement el)
    {
        var properties = entry.Info.Properties;
        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            var value = property.IsText ? LocalizedText(el, property.Attribute) ?? property.Default
                : IsBound(el, property.Attribute) ? BoundProperty(el, property)
                : AuthoredProperty(entry, i, el, property);
            property.Property.SetValue(entry.Widget, value);
        }
    }

    static bool IsBound(UiElement el, string attribute)
    {
        foreach (var binding in el.AttributeBindings)
        {
            if (binding.TargetAttribute == attribute)
            {
                return true;
            }
        }

        return false;
    }

    object? BoundProperty(UiElement el, UiWidgetProperty property)
    {
        var raw = BoundValue(el, property.Attribute).Value;
        if (UiAttributeValue.TryConvert(raw, property.ValueType, out var converted))
        {
            return converted;
        }

        if (raw is not null)
        {
            ReportDiagnostic(Mismatch(el, property, raw.ToString()));
        }

        return property.Default;
    }

    object? AuthoredProperty(WidgetEntry entry, int index, UiElement el, UiWidgetProperty property)
    {
        if (Attr(el, property.Attribute) is not { } raw)
        {
            return property.Default;
        }

        ref var parsed = ref entry.Parsed[index];
        if (parsed.Raw is not null && string.Equals(parsed.Raw, raw, StringComparison.Ordinal))
        {
            return parsed.Value;
        }

        if (!UiAttributeValue.TryParse(raw, property.ValueType, out var value))
        {
            ReportDiagnostic(Mismatch(el, property, raw));
            value = property.Default;
        }

        parsed = (raw, value);
        return value;
    }

    static string Mismatch(UiElement el, UiWidgetProperty property, string? raw) =>
        $"<{el.Tag} {property.Attribute}=\"{raw}\">: not a valid {property.ValueType.Name}, using the default";

    internal string IdentityOf(UiElement el) => identities.TryGetValue(el, out var identity) ? identity : Visit(el);

    internal bool TryGetState(UiElement el, string kind, out object? value) =>
        state.TryGetValue(StateKey(el, kind), out value);

    internal void SetState(UiElement el, string kind, object value) => state[StateKey(el, kind)] = value;

    /// <summary>
    /// Scopes one collection row: element state inside it is keyed by the row, the row's item is the current item of
    /// bindings and navigation links resolve within the row.
    /// </summary>
    internal IDisposable EnterRow(string rowKey, string alias, object? item)
    {
        var scope = new RowScope(this, keyScope, navigationScope);
        keyScope = rowKey;
        repeatScope.Push((alias, item));
        EnterNavigationScope();
        return scope;
    }

    sealed class RowScope(UiRenderer renderer, string outerKeyScope, string outerNavigationScope) : IDisposable
    {
        public void Dispose()
        {
            renderer.repeatScope.Pop();
            renderer.navigationScope = outerNavigationScope;
            renderer.keyScope = outerKeyScope;
        }
    }
}
