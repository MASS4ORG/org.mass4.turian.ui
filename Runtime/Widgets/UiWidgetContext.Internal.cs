namespace Turian.Engine.UI;

// Renderer services the built-in widgets that manage collections, popups and windows reach for. They stay internal
// because they expose how the renderer keeps focus, scopes and window stacking, which a widget author should not rely on.
public sealed partial class UiWidgetContext
{
    /// <summary>Chooses the shown page of a tabs element, or null to keep it (<c>UiRenderer.ActiveTabOverride</c>).</summary>
    internal int? ActiveTabOverride => renderer.ActiveTabOverride?.Invoke(Element);

    /// <summary>Whether a tool forces the window open (<c>UiRenderer.WindowOpenOverride</c>).</summary>
    internal bool WindowOpenForced => renderer.WindowOpenOverride?.Invoke(Element) == true;

    /// <summary>Whether a tool forces another element, such as a menu of a bar, open.</summary>
    internal bool IsForcedOpen(UiElement el) => renderer.WindowOpenOverride?.Invoke(el) == true;

    /// <summary>The menu items being collected, or null when no menu host is rendering its children.</summary>
    internal UiMenuCollector? MenuCollector
    {
        get => renderer.MenuCollector;
        set => renderer.MenuCollector = value;
    }

    /// <summary>The dialog whose buttons are rendering, or null.</summary>
    internal UiDialogScope? DialogScope
    {
        get => renderer.DialogScope;
        set => renderer.DialogScope = value;
    }

    /// <summary>Where the element a <c>name</c> or <c>id:guid</c> reference names was last laid out, or null while unknown.</summary>
    internal Rect? AnchorRect(string? reference) => renderer.AnchorRect(reference);

    /// <summary>Whether a <c>name</c> or <c>id:guid</c> reference names an element of the document.</summary>
    internal bool AnchorResolves(string? reference) => renderer.AnchorResolves(reference);

    /// <summary>Lets the host's pointer tracking treat a node as covered.</summary>
    internal void TrackPointer(LayoutNode node) => renderer.TrackPointer(Gui, node);

    /// <summary>The effective value of a style property of another element or part.</summary>
    internal string Style(UiElement el, string property) => renderer.Style(Gui, el, property);

    /// <summary>The effective numeric style property of another element or part.</summary>
    internal float StyleFloat(UiElement el, string property, float fallback) =>
        renderer.StyleFloat(Gui, el, property, fallback);

    /// <summary>The font size of another element or part.</summary>
    internal float FontSize(UiElement el) => renderer.FontSize(Gui, el);

    /// <summary>Windows from bottom to top; a raised window moves to the end.</summary>
    internal List<WindowBehavior> WindowOrder => renderer.WindowOrder;

    /// <summary>How many controls have claimed Cancel so far this pass.</summary>
    internal int CancelClaims => renderer.CancelClaims;

    /// <summary>The state key of a kind for the element, which a collection prefixes its rows' keys with.</summary>
    internal string StateKey(string kind) => renderer.StateKey(Element, kind);

    /// <summary>Records the current node as owning focus for a collection, so Cancel inside it reaches the document.</summary>
    internal void OwnCollectionFocus(LayoutNode node) => renderer.CollectionFocusOwners.Add(node.Id);

    /// <summary>
    /// Opens the scope of one collection row: element state inside it is keyed by the row, the row's item is the
    /// current binding item and navigation links resolve within the row. Dispose it when the row is drawn.
    /// </summary>
    internal IDisposable EnterRow(string rowKey, string alias, object? item) => renderer.EnterRow(rowKey, alias, item);

    internal LayoutNode NodeFor(UiElement el, IReadOnlyList<string>? classes = null,
        IReadOnlyList<string>? modifiers = null, bool disabled = false, bool attributeSize = true,
        Action<LayoutNode>? configure = null)
    {
        var unavailable = disabled || !renderer.IsEnabled(el);
        // Resolved before the node exists, so descendant selectors match from its parent.
        var placement = PlacementStyle(el, classes ?? el.Classes, modifiers, unavailable);
        var node = Gui.StyledNode(el.Tag, classes ?? el.Classes, el.Name, modifiers: modifiers,
            disabled: unavailable);
        configure?.Invoke(node);
        if (attributeSize)
        {
            UiRenderer.ApplyAttributeSize(node, el);
        }

        UiStyleApplier.Apply(node, el.InlineStyle);
        UiStyleApplier.ApplyPlacement(Gui, node, placement);
        return node;
    }

    static readonly string[] boxProperties =
        ["width", "height", "position", "left", "top", "right", "bottom", "aspect-ratio"];

    /// <summary>Whether the element's attributes or style size or place it.</summary>
    internal bool HasBoxStyle()
    {
        if (Element.Attributes.ContainsKey("width") || Element.Attributes.ContainsKey("height"))
        {
            return true;
        }

        var style = PlacementStyle(Element, Element.Classes, null, !renderer.IsEnabled(Element));
        return boxProperties.Any(property => style(property) is not null);
    }

    // Guinevere's own styling ignores the placement properties and does not hand out what it resolved for a node.
    // shortcut: a `#name` rule under an ancestor selector does not place; match through the node's target once
    // Guinevere exposes it.
    Func<string, string?> PlacementStyle(UiElement el, IReadOnlyList<string> classes,
        IReadOnlyList<string>? modifiers, bool disabled)
    {
        if (Gui.StyleSheets.Count == 0)
        {
            return property => el.InlineStyle.GetValueOrDefault(property);
        }

        var state = disabled ? StyleState.Disabled : StyleState.None;
        var matched = Gui.ResolvePart(el.Tag, state, modifiers ?? classes, classes);
        var plain = Gui.ResolveStyle(el.Tag, classes, null, state, modifiers ?? classes);
        var named = el.Name is null ? plain : Gui.ResolveStyle(el.Tag, classes, el.Name, state, modifiers ?? classes);
        return property => el.InlineStyle.GetValueOrDefault(property)
            ?? (named.Get(property) != plain.Get(property) ? named.Get(property) : matched.Get(property));
    }

    /// <summary>Reports a node of another element (a tab header) drawn on behalf of this widget.</summary>
    internal void ReportBounds(UiElement el, LayoutNode node, bool tracksPointer) =>
        renderer.ReportBounds(Gui, el, node, null, tracksPointer);

    internal bool Activate(UiElement el) => renderer.Activate(Gui, el);

    /// <summary>Whether another element, such as a radio of a group, is enabled by its own <c>enabled</c> attribute.</summary>
    internal bool IsElementEnabled(UiElement el) => renderer.IsEnabled(el);

    /// <summary>Draws text with the style of another element, such as an option or a window title.</summary>
    internal void DrawLabel(UiElement styleSource, string text) => renderer.DrawLabel(Gui, styleSource, text);

    /// <summary>The value of a choice element: its <c>value</c>, else its untranslated text.</summary>
    internal string ChoiceValue(UiElement el) =>
        el.Attributes.GetValueOrDefault("value") ?? renderer.SourceText(el) ?? el.Attributes.GetValueOrDefault("text-key")
        ?? string.Empty;

    /// <summary>The localized text of an element's own text, or null.</summary>
    internal string? TextOf(UiElement el) => renderer.ResolveText(el);

    /// <summary>The localized text of another element's text attribute such as <c>header</c>, or null when it has none.</summary>
    internal string? TextOf(UiElement el, string attribute) => renderer.ResolveTextAttribute(el, attribute);
}
