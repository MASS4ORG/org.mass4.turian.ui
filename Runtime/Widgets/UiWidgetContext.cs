namespace Turian.Engine.UI;

/// <summary>
/// The only door a <see cref="UiWidget"/> has to the renderer: the element being drawn, styled nodes, text and images
/// resolved with its style, navigation, state that survives reloads, bindings and events.
/// </summary>
[PublicAPI]
public sealed partial class UiWidgetContext
{
    readonly UiRenderer renderer;
    readonly UiWidgetInfo info;
    readonly UiWidget widget;
    readonly Dictionary<string, object?> reads = new(StringComparer.Ordinal);

    internal UiWidgetContext(UiRenderer renderer, UiWidgetInfo info, UiWidget widget)
    {
        this.renderer = renderer;
        this.info = info;
        this.widget = widget;
    }

    /// <summary>The Guinevere context of the current pass.</summary>
    public Gui Gui { get; private set; } = null!;

    /// <summary>The element being rendered.</summary>
    public UiElement Element { get; private set; } = null!;

    /// <summary>The element's tag, which is the key of its styles.</summary>
    public string Tag => Element.Tag;

    /// <summary>
    /// Names this occurrence of the element: stable across frames and reloads, and different for each time a repeat,
    /// template or list row draws the same element. Use it to key state the host keeps outside the renderer.
    /// </summary>
    public string Identity => renderer.IdentityOf(Element);

    /// <summary>Whether the element is enabled: its <c>enabled</c> attribute and a bound button component allow it.</summary>
    public bool IsEnabled => renderer.IsEnabled(Element);

    internal void Begin(Gui gui, UiElement element)
    {
        Gui = gui;
        Element = element;
        reads.Clear();
    }

    /// <summary>
    /// Creates the element's styled node: its tag, classes and name select the stylesheet rules, then the size
    /// attributes and the inline style apply. Enter it to lay out content.
    /// </summary>
    /// <param name="classes">The style classes, or null for the element's own.</param>
    /// <param name="modifiers">State classes such as <c>open</c> that rules can target as pseudo states.</param>
    /// <param name="disabled">Whether rules match the <c>:disabled</c> state.</param>
    /// <param name="attributeSize">Whether the <c>width</c> and <c>height</c> attributes size the node.</param>
    /// <param name="configure">Sets layout on the node before the size attributes and the inline style, which win over it.</param>
    /// <returns>The node.</returns>
    public LayoutNode Node(IReadOnlyList<string>? classes = null, IReadOnlyList<string>? modifiers = null,
        bool disabled = false, bool attributeSize = true, Action<LayoutNode>? configure = null) =>
        NodeFor(Element, classes, modifiers, disabled, attributeSize, configure);

    /// <summary>Reports where a node of this element was laid out to the tools and the pointer tracking of the renderer.</summary>
    /// <param name="node">The node the element drew.</param>
    public void ReportBounds(LayoutNode node) => renderer.ReportBounds(Gui, Element, node, widget);

    /// <summary>Paints the element's <c>background-color</c> style, literal or bound, inside the current node.</summary>
    public void DrawBackground() => renderer.DrawBackground(Gui, Element);

    /// <summary>Draws text with the element's font size, color and text effects.</summary>
    /// <param name="text">The text; empty draws nothing.</param>
    public void DrawLabel(string text) => renderer.DrawLabel(Gui, Element, text);

    /// <summary>The element's effective value of a style property: inline first, then the stylesheets.</summary>
    /// <param name="property">The property name, e.g. <c>color</c>.</param>
    /// <returns>The value, or an empty string when nothing sets it.</returns>
    public string Style(string property) => renderer.Style(Gui, Element, property);

    /// <summary>The element's effective value of a numeric style property.</summary>
    /// <param name="property">The property name, e.g. <c>item-height</c>.</param>
    /// <param name="fallback">What to return when the property is unset or not a number.</param>
    /// <returns>The number, or <paramref name="fallback"/>.</returns>
    public float StyleFloat(string property, float fallback) =>
        renderer.StyleFloat(Gui, Element, property, fallback);

    /// <summary>The element's font size, or the default size when its style names none.</summary>
    public float FontSize() => renderer.FontSize(Gui, Element);

    /// <summary>The font the element's <c>font</c> attribute or font style names, resized to <paramref name="size"/>.</summary>
    /// <param name="size">The size in points; zero keeps the font's own.</param>
    /// <returns>The font, or null when the style names none or no resolver is set.</returns>
    public Font? Font(float size) => renderer.ResolveFont(Gui, Element, size);

    /// <summary>The image an attribute names: its value, else the inline style declaration of the same name.</summary>
    /// <param name="attribute">The attribute name, e.g. <c>src</c>.</param>
    /// <returns>The image, or null when none is named or the resolver finds none.</returns>
    public SKImage? Image(string attribute) => renderer.ResolveImage(Element, attribute);

    /// <summary>Registers the current node as a focus target and reports a click or an accept key press on it.</summary>
    /// <returns>True when the control was activated this frame; always false in the build pass.</returns>
    public bool Activate() => renderer.Activate(Gui, Element);

    /// <summary>Registers the current node for keyboard and gamepad navigation, honouring <c>focusable</c> and <c>focus-*</c>.</summary>
    /// <param name="defaultFocusable">Whether the node takes focus unless <c>focusable</c> says otherwise.</param>
    /// <param name="claimsArrowKeys">Whether the control uses the arrow keys itself, so focus does not move with them.</param>
    public void RegisterNavigation(bool defaultFocusable = true, bool claimsArrowKeys = false) =>
        renderer.RegisterNavigation(Gui, Element, defaultFocusable, claimsArrowKeys);

    /// <summary>Clips what children report as visible to a node's rect until the result is disposed.</summary>
    /// <param name="node">The clipping node.</param>
    /// <returns>The scope to dispose when the children are done.</returns>
    public IDisposable Clip(LayoutNode node) => new ClipScope(renderer, renderer.EnterClip(Gui, node));

    /// <summary>Renders every child element of the element in the current node.</summary>
    public void RenderChildren()
    {
        foreach (var child in Element.Children)
        {
            renderer.RenderElement(Gui, child);
        }
    }

    /// <summary>Renders one element, such as a child chosen by the widget, in the current node.</summary>
    /// <param name="child">The element.</param>
    public void RenderChild(UiElement child) => renderer.RenderElement(Gui, child);

    /// <summary>The classes plus a state class, so a stylesheet can target the state.</summary>
    /// <param name="classes">The base classes.</param>
    /// <param name="name">The state class.</param>
    /// <param name="present">Whether the state holds.</param>
    /// <returns>The classes with <paramref name="name"/> added when <paramref name="present"/>.</returns>
    public static IReadOnlyList<string> WithClass(IReadOnlyList<string> classes, string name, bool present)
    {
        ArgumentNullException.ThrowIfNull(classes);
        if (!present)
        {
            return classes;
        }

        var combined = new List<string>(classes.Count + 1);
        combined.AddRange(classes);
        combined.Add(name);
        return combined;
    }

    /// <summary>Marks Cancel as taken by this control this frame, so a window or the document does not also close on it.</summary>
    public void ClaimCancel() => renderer.ClaimCancel();

    /// <summary>Moves focus out of the control in a direction once every control of the frame has registered.</summary>
    /// <param name="direction">The direction focus leaves in.</param>
    public void LeaveFocus(FocusDirection direction) => renderer.LeaveFocus(direction);

    /// <summary>Reports a problem with the element once per renderer: it is logged and listed in the renderer's diagnostics.</summary>
    /// <param name="message">The message.</param>
    public void Diagnostic(string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(message);
        renderer.ReportDiagnostic(message);
    }

    sealed class ClipScope(UiRenderer renderer, Rect? outer) : IDisposable
    {
        public void Dispose() => renderer.RestoreClip(outer);
    }
}
