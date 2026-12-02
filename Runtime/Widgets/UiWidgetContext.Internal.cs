namespace Turian.Engine.UI;

// Renderer services the built-in widgets that manage collections, popups and windows reach for. They stay internal
// because they expose how the renderer keeps focus, scopes and window stacking, which a widget author should not rely on.
public sealed partial class UiWidgetContext
{
    /// <summary>Chooses the shown page of a tabs element, or null to keep it (<c>UiRenderer.ActiveTabOverride</c>).</summary>
    internal int? ActiveTabOverride => renderer.ActiveTabOverride?.Invoke(Element);

    /// <summary>Whether a tool forces the window open (<c>UiRenderer.WindowOpenOverride</c>).</summary>
    internal bool WindowOpenForced => renderer.WindowOpenOverride?.Invoke(Element) == true;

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
        var node = Gui.StyledNode(el.Tag, classes ?? el.Classes, el.Name, modifiers: modifiers, disabled: disabled);
        configure?.Invoke(node);
        if (attributeSize)
        {
            UiRenderer.ApplyAttributeSize(node, el);
        }

        UiStyleApplier.Apply(node, el.InlineStyle);
        return node;
    }

    /// <summary>Reports a node of another element (a tab header) drawn on behalf of this widget.</summary>
    internal void ReportBounds(UiElement el, LayoutNode node, bool tracksPointer) =>
        renderer.ReportBounds(Gui, el, node, null, tracksPointer);

    internal bool Activate(UiElement el) => renderer.Activate(Gui, el);

    /// <summary>Draws text with the style of another element, such as an option or a window title.</summary>
    internal void DrawLabel(UiElement styleSource, string text) => renderer.DrawLabel(Gui, styleSource, text);

    /// <summary>The localized text of an element's own text, or null.</summary>
    internal string? TextOf(UiElement el) => renderer.ResolveText(el);

    /// <summary>The localized text of another element's text attribute such as <c>header</c>, or null when it has none.</summary>
    internal string? TextOf(UiElement el, string attribute) => renderer.ResolveTextAttribute(el, attribute);
}
