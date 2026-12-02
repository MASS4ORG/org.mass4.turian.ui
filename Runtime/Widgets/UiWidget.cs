namespace Turian.Engine.UI;

/// <summary>
/// An element type of a <c>.ui</c> document. A subclass with a public parameterless constructor in any assembly that
/// references this one is found by <see cref="UiWidgetCatalog"/> and rendered for every element with its tag.
/// </summary>
/// <remarks>
/// The renderer keeps one instance per element occurrence and assigns every public read-write property from the
/// element's attributes before each <see cref="Render"/>. State that must survive a reload or a window rebuild belongs
/// in <see cref="UiWidgetContext.SetState"/>, not in fields.
/// </remarks>
[PublicAPI]
public abstract class UiWidget
{
    /// <summary>Whether the pointer targets the widget itself, so a screen-space UI blocks clicks over it.</summary>
    protected internal virtual bool TracksPointer => false;

    /// <summary>
    /// Whether the widget draws something of its own: true or false decides, null leaves it to the element's background
    /// and border style. Painted elements are reported to <c>UiRenderer.PaintedBoundsSink</c> and block the pointer.
    /// </summary>
    protected internal virtual bool? Paints => null;

    /// <summary>Draws the widget for one pass of a frame; it runs once for the build pass and once for the render pass.</summary>
    /// <param name="ui">The element being rendered and the renderer services a widget may use.</param>
    protected internal abstract void Render(UiWidgetContext ui);
}
