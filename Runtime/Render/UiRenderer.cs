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
    readonly UiDocument document;
    readonly Dictionary<string, object> state = new(StringComparer.Ordinal);
    readonly Dictionary<string, UiElement> expandedTemplates = new(StringComparer.Ordinal);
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
    public UiRenderer(UiDocument document) => this.document = document ?? throw new ArgumentNullException(nameof(document));

    /// <summary>Event handlers by method name, invoked when a matching element event fires.</summary>
    public IDictionary<string, Action> Handlers { get; } = new Dictionary<string, Action>(StringComparer.Ordinal);

    /// <summary>Resolves an image <c>src</c> (path or <c>asset://</c>) to an image, or <c>null</c>.</summary>
    public Func<string, SKImage?>? ImageResolver { get; set; }

    /// <summary>Resolves a font reference (path, <c>asset://</c> or family name) to a base font, or <c>null</c>.</summary>
    public Func<string, Font?>? FontResolver { get; set; }

    /// <summary>
    /// Receives each element, the screen rect it was laid out in and the rect its clipping ancestors leave visible
    /// (null when nothing clips it), during the render pass. An element drawn several times (a
    /// <c>Repeat</c> body, a list row, a template used twice) is reported once per drawing; an <c>Instance</c> is
    /// reported with the rect of the template root it expands to. Null by default.
    /// </summary>
    public Action<UiElement, Rect, Rect?>? ElementBoundsSink { get; set; }

    /// <summary>
    /// Chooses the shown page of a <c>Tabs</c> element instead of its own state, or null to keep it: a tool shows
    /// content the running document would hide. Null by default.
    /// </summary>
    public Func<UiElement, int?>? ActiveTabOverride { get; set; }

    /// <summary>Opens a <c>Window</c> that is closed, whatever its <c>open</c> says, or null to keep it. Null by default.</summary>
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

    /// <summary>Forgets prepared text after the text source changes.</summary>
    public void InvalidateText() => preparedText.Clear();

    /// <summary>Prepares the document's current text before the rendering passes.</summary>
    public void PrepareText() => PrepareElement(document.Root);

    void PrepareElement(UiElement element)
    {
        if (element.Instance is { } instance)
        {
            if (ExpandInstance(instance) is { } expanded)
            {
                PrepareElement(expanded);
            }
            return;
        }

        if (element.Repeat is { } repeat)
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
                    foreach (var child in element.Children) { PrepareElement(child); }
                }
                finally { repeatScope.Pop(); }
            }
            return;
        }

        var bound = element.AttributeBindings.FirstOrDefault(static b => b.TargetAttribute is "text");
        var source = bound is not null
            ? ResolveBinding(bound.Expression)?.ToString() ?? string.Empty
            : Attr(element, "text") ?? element.Text;
        PrepareValue(Attr(element, "text-key"), source);
        foreach (var attribute in new[] { "label", "placeholder", "header" })
        {
            PrepareValue(Attr(element, $"{attribute}-key"), Attr(element, attribute));
        }
        foreach (var child in element.Children) { PrepareElement(child); }
    }

    void PrepareValue(string? key, string? source)
    {
        if (textResolver is null || (string.IsNullOrEmpty(key) && source is null)) { return; }
        key = string.IsNullOrEmpty(key) ? null : key;
        if (!preparedText.ContainsKey((key, source)))
        {
            preparedText.Add((key, source), textResolver(key, source));
        }
    }

    string? PreparedValue(string? key, string? source) =>
        preparedText.GetValueOrDefault((string.IsNullOrEmpty(key) ? null : key, source)) ?? source;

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
        // The overlay reads the layout pass's nodes before invoking any renderer in the second pass.
        PaintedNodes.Clear();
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
        foreach (var sheet in StyleSheets)
        {
            gui.StyleSheets.Add(sheet);
        }

        RenderElement(gui, document.Root);
        FinishNavigation(gui);
        if (gui.Pass == Pass.Pass2Render && focusExit is { } direction)
        {
            focusExit = null;
            gui.Focus.Navigate(direction);
        }
    }

    /// <summary>
    /// A direction focus leaves a list or grid in, applied once the whole document has registered its controls so the
    /// neighbour can be any of them.
    /// </summary>
    FocusDirection? focusExit;

    void RenderElement(Gui gui, UiElement el)
    {
        if (el.Tag == tooltipTag || (buttons.TryGetValue(el, out var button) && !button.IsVisible)) { return; }
        Visit(el);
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

        RenderWithTooltip(gui, el);
    }

    void RenderWidget(Gui gui, UiElement el)
    {
        switch (el.Tag)
        {
            case "Label": RenderLabel(gui, el); break;
            case "Button": RenderButton(gui, el); break;
            case "Image": RenderImage(gui, el); break;
            default: RenderInput(gui, el); break;
        }
    }

    void RenderInput(Gui gui, UiElement el)
    {
        switch (el.Tag)
        {
            case "ImageButton": RenderImageButton(gui, el); break;
            case "TextField": RenderTextField(gui, el); break;
            case "Toggle": RenderToggle(gui, el); break;
            case "Slider": RenderSlider(gui, el); break;
            case "Dropdown": RenderDropdown(gui, el); break;
            case "EnumDropdown": RenderEnumDropdown(gui, el); break;
            default: RenderLayout(gui, el); break;
        }
    }

    void RenderLayout(Gui gui, UiElement el)
    {
        switch (el.Tag)
        {
            case "ScrollView": RenderScrollView(gui, el); break;
            case "Tabs": RenderTabs(gui, el); break;
            case "ProgressBar": RenderProgressBar(gui, el); break;
            case "List": RenderList(gui, el); break;
            case "Grid": RenderGrid(gui, el); break;
            case "Window": RenderWindow(gui, el); break;
            default: RenderContainer(gui, el); break;
        }
    }

    // ── containers ────────────────────────────────────────────────────────────

    void RenderContainer(Gui gui, UiElement el)
    {
        var node = gui.StyledNode(el.Tag, el.Classes, el.Name);
        UiStyleApplier.Apply(node, el.InlineStyle);
        using (node.Enter())
        {
            ReportBounds(gui, el, node);
            DrawBackground(gui, el);
            RegisterNavigation(gui, el, defaultFocusable: false);
            foreach (var child in el.Children)
            {
                RenderElement(gui, child);
            }
        }
    }

    // Diagnostic: TURIAN_UI_LAYOUT=1 logs each container's computed rect in the render pass, so a
    // "UI zoomed then vanished" report can be traced to the actual coordinates.
    static bool LayoutDiag => Environment.GetEnvironmentVariable("TURIAN_UI_LAYOUT") == "1";

    /// <summary>
    /// Tells <see cref="ElementBoundsSink"/> where an element was laid out and, when enabled, logs the rect. Only the
    /// render pass has final rects.
    /// </summary>
    void ReportBounds(Gui gui, UiElement el, LayoutNode node)
    {
        if (gui.Pass == Pass.Pass1Build)
        {
            if (TrackPointerBounds
                && (el.Tag is "Tab" or "ScrollView" or "List" or "Grid" || IsPainted(gui, el)))
            {
                PaintedNodes.Add(node);
            }
            return;
        }

        ElementBoundsSink?.Invoke(el, node.Rect, clip);
        var painted = PaintedBoundsSink is not null && IsPainted(gui, el);
        if (painted)
        {
            PaintedBoundsSink!(el, node.Rect, clip);
        }

        if (instanceHost is var (host, expanded) && ReferenceEquals(el, expanded))
        {
            ElementBoundsSink?.Invoke(host, node.Rect, clip);
            if (painted)
            {
                PaintedBoundsSink!(host, node.Rect, clip);
            }
        }

        if (!LayoutDiag)
        {
            return;
        }

        var r = node.Rect;
        var id = el.Name is { Length: > 0 } n ? $"#{n}" : el.Tag;
        var cls = el.Classes.Count > 0 ? "." + string.Join('.', el.Classes) : string.Empty;
        Log.Logger.LogInformation(
            "UiLayout: {Id}{Cls} rect=({X:0},{Y:0} {W:0}x{H:0}) screen={SW:0}x{SH:0}",
            id, cls, r.X, r.Y, r.W, r.H, gui.ScreenRect.W, gui.ScreenRect.H);
    }

    void RenderScrollView(Gui gui, UiElement el)
    {
        var node = gui.StyledNode(el.Tag, el.Classes, el.Name);
        UiStyleApplier.Apply(node, el.InlineStyle);
        using (node.Enter())
        {
            ReportBounds(gui, el, node);
            gui.ScrollY();
            gui.ClipContent();
            DrawBackground(gui, el);
            var outer = EnterClip(gui, node);
            foreach (var child in el.Children)
            {
                RenderElement(gui, child);
            }

            clip = outer;
        }
    }

    /// <summary>The rect the clipping containers around the element being rendered leave visible, or null.</summary>
    Rect? clip;

    /// <summary>Limits what a clipping container's children show to its rect; pass the result to restore it.</summary>
    Rect? EnterClip(Gui gui, LayoutNode node)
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
    /// A header strip of <c>Tab</c> elements over the active tab's children. The selected header
    /// carries a <c>selected</c> class, so a sheet styles the two states with
    /// <c>Tab</c> and <c>Tab.selected</c>.
    /// </summary>
    void RenderTabs(Gui gui, UiElement el)
    {
        var key = StateKey(el, "tab");
        var active = state.TryGetValue(key, out var v) && v is int i ? i : 0;

        var tabs = el.Children.Where(static child => child.Tag == "Tab").ToList();
        if (tabs.Count == 0)
        {
            return;
        }

        active = Math.Clamp(ActiveTabOverride?.Invoke(el) ?? active, 0, tabs.Count - 1);
        int next;

        var node = gui.StyledNode(el.Tag, el.Classes, el.Name);
        ApplyAttributeSize(node, el);
        UiStyleApplier.Apply(node, el.InlineStyle);

        using (node.Enter())
        {
            ReportBounds(gui, el, node);
            DrawBackground(gui, el);
            gui.RegisterFocusable(canReceiveFocus: false, isInteractable: false);

            next = RenderTabStrip(gui, el, tabs, active);

            foreach (var child in tabs[active].Children)
            {
                RenderElement(gui, child);
            }
        }

        if (next != active)
        {
            Fire(el, "changed");
        }

        state[key] = next;
    }

    int RenderTabStrip(Gui gui, UiElement el, List<UiElement> tabs, int active)
    {
        var next = active;
        using (gui.StyledNode("TabStrip", el.Classes).Direction(Axis.Horizontal).Enter())
        {
            gui.RegisterFocusable(canReceiveFocus: false, isInteractable: false);
            for (var t = 0; t < tabs.Count; t++)
            {
                if (RenderTabHeader(gui, tabs[t], t, t == active))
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

    bool RenderTabHeader(Gui gui, UiElement tab, int index, bool selected)
    {
        var classes = WithClass(tab.Classes, "selected", selected);
        var node = gui.StyledNode(tab.Tag, classes, tab.Name);
        ApplyAttributeSize(node, tab);
        UiStyleApplier.Apply(node, tab.InlineStyle);

        using (node.Enter())
        {
            ReportBounds(gui, tab, node);
            var clicked = Activate(gui, tab);
            DrawLabel(gui, tab, ResolveTextAttribute(tab, "header") ?? $"Tab {index + 1}");
            return clicked;
        }
    }

    /// <summary>
    /// Honours <c>width</c> / <c>height</c> written as attributes rather than as style declarations,
    /// which is how a control tag in a <c>.ui</c> document is normally sized. An inline style still
    /// wins, because <see cref="UiStyleApplier"/> runs after this.
    /// </summary>
    static void ApplyAttributeSize(LayoutNode node, UiElement el)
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

    /// <summary>The element's classes plus a state class, so a sheet can target the state.</summary>
    static IReadOnlyList<string> WithClass(IReadOnlyList<string> classes, string name, bool present)
    {
        if (!present)
        {
            return classes;
        }

        var combined = new List<string>(classes.Count + 1);
        combined.AddRange(classes);
        combined.Add(name);
        return combined;
    }

    // ── leaves ───────────────────────────────────────────────────────────────

}
