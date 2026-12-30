namespace Turian.Engine.UI;

/// <summary>
/// Walks a <see cref="UiDocument"/> each frame and emits the matching Guinevere primitives and
/// controls. Plug <see cref="Render"/> into a <c>UiDocumentComponent.OnBuild</c> or a
/// <c>UiRuntime</c>.
/// </summary>
/// <remarks>
/// Inline <c>style</c> declarations are applied via <see cref="UiStyleApplier"/>. Class-based
/// <c>.pss</c> resolution and the full data-binding engine are separate steps; this renderer uses
/// literal attribute values plus <see cref="DataResolver"/> for any bindings and
/// <see cref="ImageResolver"/> for image sources.
/// </remarks>
public sealed partial class UiRenderer
{
    readonly UiDocument source;
    UiDocument document => Composition.Document;
    readonly Dictionary<string, object> state = new(StringComparer.Ordinal);
    readonly Stack<(string Alias, object? Item)> repeatScope = new();
    (UiElement Host, UiElement Expanded)? instanceHost;
    readonly Dictionary<(string? Key, string? Source), string> preparedText = [];
    Func<string?, string?, string>? textResolver;

    readonly Dictionary<UiElement, string> identities = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<UiElement, string> paths = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<string, int> occurrences = new(StringComparer.Ordinal);
    readonly HashSet<string> touched = new(StringComparer.Ordinal);
    bool rendered;

    /// <summary>Prefix of element state keys; a list item sets it so its template's state is kept per item.</summary>
    string keyScope = string.Empty;

    /// <summary>Creates a renderer for a document.</summary>
    /// <param name="document">The parsed document to render.</param>
    public UiRenderer(UiDocument document) => source = document ?? throw new ArgumentNullException(nameof(document));

    /// <summary>Creates a renderer for a document whose references are already loaded.</summary>
    /// <param name="composition">The composed document.</param>
    public UiRenderer(UiComposition composition)
        : this((composition ?? throw new ArgumentNullException(nameof(composition))).Document)
    {
        this.composition = composition;
        foreach (var message in composition.Diagnostics)
        {
            ReportDiagnostic(message);
        }
    }

    /// <summary>Event handlers by method name, invoked when a matching element event fires.</summary>
    public IDictionary<string, Action> Handlers { get; } = new Dictionary<string, Action>(StringComparer.Ordinal);

    /// <summary>Resolves an image <c>src</c> (path or <c>asset://</c>) to an image, or <c>null</c>.</summary>
    public Func<string, SKImage?>? ImageResolver { get; set; }

    /// <summary>
    /// Resolves a font reference (path, <c>asset://</c> or family name) to a base font, or <c>null</c>.
    /// </summary>
    public Func<string, Font?>? FontResolver { get; set; }

    /// <summary>
    /// Receives each element, the screen rect it was laid out in and the rect its clipping ancestors leave visible
    /// (null when nothing clips it), during the render pass. An element drawn several times (a
    /// <c>Repeat</c> body, a list row, a template used twice) is reported once per drawing; an <c>Instance</c> is
    /// reported with the rect of the template root it expands to. Null by default.
    /// </summary>
    public Action<UiElement, Rect, Rect?>? ElementBoundsSink { get; set; }

    /// <summary>
    /// Receives each element's resolved layout values (padding, margin, gap, direction and size kinds), in the same
    /// order and for the same elements as <see cref="ElementBoundsSink"/>. Null by default, so no values are read.
    /// </summary>
    public Action<UiElement, UiElementLayout>? ElementLayoutSink { get; set; }

    /// <summary>
    /// Receives what the style sheets resolve to for each element <see cref="ElementBoundsSink"/> reports, without its
    /// inline style. Null by default, so nothing is resolved.
    /// </summary>
    public Action<UiElement, ResolvedStyle>? ElementStyleSink { get; set; }

    /// <summary>
    /// Chooses the shown page of a <c>Tabs</c> element instead of its own state, or null to keep it: a tool shows
    /// content the running document would hide. Null by default.
    /// </summary>
    public Func<UiElement, int?>? ActiveTabOverride { get; set; }

    /// <summary>
    /// Opens a window, popup, dialog, menu or toast presenter that is closed, whatever its <c>open</c> says, or null to
    /// keep it. Null by default.
    /// </summary>
    public Func<UiElement, bool>? WindowOpenOverride { get; set; }

    /// <summary>Resolves a binding path to a value. Set directly, or via <see cref="Bind"/>.</summary>
    public Func<string, object?>? DataResolver { get; set; }

    /// <summary>
    /// Localizes an element's text: <c>(key, source)</c> where <c>key</c> is an explicit
    /// <c>text-key</c> attribute or <c>null</c>, and <c>source</c> is the authored text
    /// (or bound value) that doubles as the lookup key when no explicit key names one. Called for
    /// labels, button text, toggles, tab headers and field placeholders.
    /// </summary>
    public Func<string?, string?, string>? TextResolver
    {
        get => textResolver;
        set
        {
            textResolver = value;
            InvalidateText();
        }
    }

    /// <summary>Forgets prepared text before the frame ends, after the text source changes.</summary>
    public void InvalidateText() => preparedText.Clear();

    /// <summary>Prepares the document's current text before the rendering passes.</summary>
    public void PrepareText() => PrepareElement(document.Root, UiWidgetCatalog.Acquire());

    void PrepareElement(UiElement element, UiWidgetSet widgets)
    {
        if (element.Instance is { } instance)
        {
            PrepareInstance(element, instance, widgets);
        }
        else if (element.Repeat is { } repeat)
        {
            PrepareRepeat(element, repeat, widgets);
        }
        else
        {
            PrepareTexts(element, widgets);
            PrepareChildren(element, widgets);
        }
    }

    void PrepareInstance(UiElement host, UiInstanceRef instance, UiWidgetSet widgets)
    {
        if (Expand(host, instance) is { } expanded)
        {
            PrepareElement(expanded, widgets);
        }
    }

    void PrepareRepeat(UiElement element, UiRepeat repeat, UiWidgetSet widgets)
    {
        if (DataResolver?.Invoke(repeat.ItemsPath) is not IEnumerable items || items is string)
        {
            return;
        }

        foreach (var item in items)
        {
            repeatScope.Push((repeat.ItemAlias, item));
            try
            {
                PrepareChildren(element, widgets);
            }
            finally
            {
                repeatScope.Pop();
            }
        }
    }

    void PrepareTexts(UiElement element, UiWidgetSet widgets)
    {
        foreach (var attribute in TextAttributes(element, widgets))
        {
            PrepareValue(Attr(element, $"{attribute}-key"), TextSource(element, attribute));
        }
    }

    void PrepareChildren(UiElement element, UiWidgetSet widgets)
    {
        foreach (var child in element.Children)
        {
            PrepareElement(child, widgets);
        }
    }

    /// <summary>
    /// The attributes of an element that hold player-facing text: every <c>[UiText]</c> property of its widget, the
    /// <c>text</c> of any element (an option has no widget) and the <c>header</c> a <c>Tab</c> shows. A widget whose
    /// <c>text</c> property is not <c>[UiText]</c> holds what the player typed, which is never localized.
    /// </summary>
    static IEnumerable<string> TextAttributes(UiElement element, UiWidgetSet widgets)
    {
        var info = widgets.Find(element.Tag);
        var names = new List<string>();
        if (!HoldsTypedText(info))
        {
            names.Add("text");
        }

        if (element.Tag == "Tab")
        {
            names.Add("header");
        }

        if (info is not null)
        {
            names.AddRange(TextProperties(info));
        }

        return names;
    }

    static bool HoldsTypedText(UiWidgetInfo? info) =>
        info?.Properties.Any(static p => p.Attribute == "text" && !p.IsText) == true;

    static IEnumerable<string> TextProperties(UiWidgetInfo info) =>
        info.Properties.Where(static p => p.IsText && p.Attribute != "text").Select(static p => p.Attribute);

    void PrepareValue(string? key, string? source)
    {
        if (textResolver is null || (string.IsNullOrEmpty(key) && source is null)) { return; }
        key = string.IsNullOrEmpty(key) ? null : key;
        if (!preparedText.ContainsKey((key, source)))
        {
            preparedText.Add((key, source), textResolver(key, source));
        }
    }

    // Text a widget reaches only while drawing (a row of a collection, a tooltip) is resolved on first use.
    string? PreparedValue(string? key, string? source)
    {
        PrepareValue(key, source);
        return preparedText.GetValueOrDefault((string.IsNullOrEmpty(key) ? null : key, source)) ?? source;
    }

    /// <summary>
    /// <c>.pss</c> stylesheets to apply, lowest priority first. Populated from the document's
    /// <c>&lt;Style&gt;</c> references by whoever loads it.
    /// </summary>
    public IList<StyleSheet> StyleSheets { get; } = new List<StyleSheet>();

    BindingContext? bindingContext;
    bool bindingsFolded;

    /// <summary>
    /// Wires a data context and/or a <see cref="UiController"/>: bindings resolve against
    /// <paramref name="dataContext"/> (defaults to <paramref name="controller"/>), events call the
    /// controller's public parameterless methods, and any <c>&lt;Bindings&gt;</c> entries are folded
    /// onto their target elements.
    /// </summary>
    /// <param name="dataContext">Object binding paths resolve against, or <c>null</c> to use the controller.</param>
    /// <param name="controller">Code-behind whose public methods become event handlers.</param>
    public void Bind(object? dataContext = null, UiController? controller = null)
    {
        if (controller is not null)
        {
            controller.Attach(document);
            foreach (var (name, action) in controller.DiscoverHandlers())
            {
                Handlers[name] = action;
            }
        }

        bindingContext = new BindingContext(dataContext ?? controller);
        DataResolver = bindingContext.Resolve;

        FoldExplicitBindings();
    }

    void FoldExplicitBindings()
    {
        if (bindingsFolded)
        {
            return;
        }

        bindingsFolded = true;

        foreach (var b in document.Bindings)
        {
            var target = document.Find(b.Element);
            if (target is null)
            {
                continue;
            }

            if (target.AttributeBindings.Any(x => x.TargetAttribute == b.Property))
            {
                continue;
            }

            target.AttributeBindings.Add(
                new UiAttributeBinding(b.Property, new BindingExpression(b.Path, b.Mode, b.Converter)));
        }
    }

    /// <summary>Renders one frame of the document into <paramref name="gui"/>.</summary>
    /// <param name="gui">The Guinevere context for the current pass.</param>
    public void Render(Gui gui)
    {
        ArgumentNullException.ThrowIfNull(gui);
        // Filled in the layout pass; the overlay reads it at the start of the second pass and after the frame.
        if (gui.Pass == Pass.Pass1Build)
        {
            PaintedNodes.Clear();
        }

        occurrences.Clear();
        touched.Clear();
        rendered = true;
        clip = null;
        cancelClaims = 0;
        navigationControls.Clear();
        collectionFocusOwners.Clear();
        navigationNames.Clear();
        navigationIds.Clear();
        navigationScope = string.Empty;
        navigationScopeSequence = 0;

        gui.StyleSheets.Clear();
        (appliedScope, scopedSheets) = ([], 0);
        foreach (var sheet in StyleSheets)
        {
            gui.StyleSheets.Add(sheet);
        }

        BeginWidgets();
        try
        {
            RenderElement(gui, document.Root);
        }
        finally
        {
            EndWidgets();
        }

        FinishNavigation(gui);
        if (gui.Pass == Pass.Pass2Render && focusExit is { } direction)
        {
            focusExit = null;
            gui.Focus.Navigate(direction);
        }

        // Prepared text lasts one frame, so a locale or bound value change shows on the next one.
        if (gui.Pass == Pass.Pass2Render)
        {
            InvalidateText();
        }
    }

    /// <summary>
    /// A direction focus leaves a list or grid in, applied once the whole document has registered its controls so the
    /// neighbour can be any of them.
    /// </summary>
    FocusDirection? focusExit;

    internal void RenderElement(Gui gui, UiElement el)
    {
        if (el.Tag == tooltipTag || (buttons.TryGetValue(el, out var button) && !button.IsVisible)) { return; }
        Visit(el);
        // Content and template are named apart, so a name may occur in both under one parent.
        using var content = slotted.Contains(el) ? gui.ItemKey(identities[el]) : default;
        var outerScope = appliedScope;
        var scope = templateSheets.Count > 0 ? el.Scope?.Sheets ?? [] : outerScope;
        if (!ReferenceEquals(scope, outerScope))
        {
            ApplyScope(gui, scope);
        }

        RenderScoped(gui, el);
        if (!ReferenceEquals(scope, outerScope))
        {
            ApplyScope(gui, outerScope);
        }
    }

    void RenderScoped(Gui gui, UiElement el)
    {
        if (el.Instance is { } instance)
        {
            RenderInstance(gui, el, instance);
            return;
        }

        if (el.Repeat is { } repeat)
        {
            RenderRepeat(gui, el, repeat);
            return;
        }

        // A slot has no box of its own: what fills it lays out in its parent.
        if (el.Tag == UiElement.SlotTag)
        {
            foreach (var child in el.Children)
            {
                RenderElement(gui, child);
            }

            return;
        }

        RenderWithTooltip(gui, el);
    }

    // Diagnostic: TURIAN_UI_LAYOUT=1 logs each container's computed rect in the render pass, so a
    // "UI zoomed then vanished" report can be traced to the actual coordinates.
    static bool LayoutDiag => Environment.GetEnvironmentVariable("TURIAN_UI_LAYOUT") == "1";

    /// <summary>
    /// Tells <see cref="ElementBoundsSink"/> where an element was laid out and, when enabled, logs the rect. Only the
    /// render pass has final rects.
    /// </summary>
    internal void ReportBounds(Gui gui, UiElement el, LayoutNode node, UiWidget? widget = null,
        bool tracksPointer = false)
    {
        if (gui.Pass == Pass.Pass1Build)
        {
            if (TrackPointerBounds && (tracksPointer || widget?.TracksPointer == true || IsPainted(gui, el, widget)))
            {
                PaintedNodes.Add(node);
            }
            return;
        }

        RecordAnchor(el, node);
        ReportToSinks(gui, el, node, widget);
        if (LayoutDiag)
        {
            LogLayout(gui, el, node);
        }
    }

    /// <summary>Hands the element's rect to the bounds sinks, for its instance host too.</summary>
    void ReportToSinks(Gui gui, UiElement el, LayoutNode node, UiWidget? widget)
    {
        ElementBoundsSink?.Invoke(el, node.Rect, clip);
        ElementLayoutSink?.Invoke(el, UiElementLayout.From(node));
        ElementStyleSink?.Invoke(el, SheetStyle(gui, el));
        var painted = PaintedBoundsSink is not null && IsPainted(gui, el, widget);
        if (painted)
        {
            PaintedBoundsSink!(el, node.Rect, clip);
        }

        // An expanded root of another document is already located at its instance.
        if (instanceHost is var (host, expanded) && ReferenceEquals(el, expanded)
            && !ReferenceEquals(el.SourceElement, host.SourceElement))
        {
            ElementBoundsSink?.Invoke(host, node.Rect, clip);
            ElementLayoutSink?.Invoke(host, UiElementLayout.From(node));
            if (painted)
            {
                PaintedBoundsSink!(host, node.Rect, clip);
            }
        }
    }

    static void LogLayout(Gui gui, UiElement el, LayoutNode node)
    {
        var r = node.Rect;
        var id = el.Name is { Length: > 0 } n ? $"#{n}" : el.Tag;
        var cls = el.Classes.Count > 0 ? "." + string.Join('.', el.Classes) : string.Empty;
        Log.Logger.LogInformation(
            "UiLayout: {Id}{Cls} rect=({X:0},{Y:0} {W:0}x{H:0}) screen={SW:0}x{SH:0}",
            id, cls, r.X, r.Y, r.W, r.H, gui.ScreenRect.W, gui.ScreenRect.H);
    }

    /// <summary>The rect the clipping containers around the element being rendered leave visible, or null.</summary>
    Rect? clip;

    /// <summary>Limits what a clipping container's children show to its rect; pass the result to restore it.</summary>
    internal Rect? EnterClip(Gui gui, LayoutNode node)
    {
        var outer = clip;
        if (gui.Pass == Pass.Pass2Render)
        {
            clip = outer is { } around ? Intersection(around, node.Rect) : node.Rect;
        }

        return outer;
    }

    static Rect Intersection(Rect a, Rect b)
    {
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.X + a.W, b.X + b.W);
        var bottom = Math.Min(a.Y + a.H, b.Y + b.H);
        return new Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }

    /// <summary>
    /// Puts back the clip <see cref="EnterClip"/> returned, once a clipping container's children are drawn.
    /// </summary>
    internal void RestoreClip(Rect? outer) => clip = outer;

    /// <summary>
    /// Honours <c>width</c> / <c>height</c> written as attributes rather than as style declarations,
    /// which is how a control tag in a <c>.ui</c> document is normally sized. An inline style still
    /// wins, because <see cref="UiStyleApplier"/> runs after this.
    /// </summary>
    internal static void ApplyAttributeSize(LayoutNode node, UiElement el)
    {
        if (UiValue.TryLength(Attr(el, "width"), out var w, out _) && w > 0f)
        {
            node.Width(w);
        }

        if (UiValue.TryLength(Attr(el, "height"), out var h, out _) && h > 0f)
        {
            node.Height(h);
        }
    }

}
