using System.Linq;
using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>Where something dropped on the canvas lands.</summary>
/// <param name="Slot">The place among the children of the element that receives it.</param>
/// <param name="Indicator">What to draw for it, in preview units: a thin line between siblings or the parent's
/// area.</param>
/// <param name="IsLine">Whether the indicator is a line between siblings rather than the parent's area.</param>
public readonly record struct UiDropSlot(UiOutlineSlot Slot, Rect Indicator, bool IsLine);

/// <summary>
/// Finds where a drop on the canvas goes, from the drawn rectangles and the flow direction of each container.
/// </summary>
public static class UiCanvasDrop
{
    const float EdgeZone = 0.25f;
    const float LineThickness = 2f;

    static readonly HashSet<string> ContainerTags = new(StringComparer.Ordinal)
    {
        "VisualElement", "ScrollView", "List", "Grid", "Window", "Popup", "ModalPopup", "Dialog", "Flyout", "Tab",
    };

    /// <summary>
    /// The slot under a point. A container takes the drop between its children, by the nearest boundary along its flow;
    /// the outer quarter of an element, and all of one that holds no children, puts the drop before or after it.
    /// </summary>
    /// <param name="preview">The document's render.</param>
    /// <param name="point">The pointer in preview units.</param>
    /// <param name="moving">The dragged elements, which are looked through; empty for something new.</param>
    /// <returns>The slot, or null when the point is on nothing that can take the drop.</returns>
    public static UiDropSlot? Find(UiPreviewSession preview, Vector2 point, IReadOnlyList<UiNodeId> moving)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(moving);
        var outline = preview.Outline;

        // An instance is one box for what is dragged in, and its content is only for elements of the same instance.
        var inside = moving.Count > 0 ? outline.Find(moving[0])?.Owner : null;
        if (preview.HitTest(point.X, point.Y, id => outline.Find(id) is not { } node || node.IsInside(moving)
                || (node.Owner is not null && node.Owner != inside)) is not { } hit
            || outline.Find(hit) is not { } element)
        {
            return null;
        }

        var rect = RectAt(preview, hit, point);
        var container = IsContainer(outline, element);
        if (element.Parent is { } parent && !element.IsTemplateRoot && !(container && IsAbsolute(preview, hit)))
        {
            var horizontal = DirectionOf(preview, parent) == Axis.Horizontal;
            var along = horizontal ? (point.X - rect.X) / rect.W : (point.Y - rect.Y) / rect.H;

            // The only visual top-level element is the document's canvas: a drop at its edge goes into it.
            var beside = !container || along < EdgeZone || along > 1f - EdgeZone;
            if (beside && !(container && parent.Parent is null))
            {
                return Beside(parent, element, rect, horizontal, after: along >= 0.5f, moving);
            }
        }

        return container ? Inside(preview, element, rect, point, moving) : null;
    }

    /// <summary>
    /// Whether an element accepts children: a container widget, an instance whose template has a slot, or anything else
    /// that has children already.
    /// </summary>
    /// <param name="outline">The document's elements.</param>
    /// <param name="node">The element.</param>
    public static bool IsContainer(UiOutline outline, UiOutlineNode node)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(node);
        return node.Tag == "Instance"
            ? UiStructure.TakesChildren(outline, node)
            : ContainerTags.Contains(node.Tag) || node.Children.Count > 0;
    }

    /// <summary>Whether an element is drawn out of its parent's flow, so that offsets place it.</summary>
    /// <param name="preview">The document's render.</param>
    /// <param name="id">The element.</param>
    public static bool IsAbsolute(UiPreviewSession preview, UiNodeId id)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return preview.LayoutsOf(id) is [{ IsAbsolute: true }, ..];
    }

    static UiDropSlot Beside(UiOutlineNode parent, UiOutlineNode element, Rect rect, bool horizontal, bool after,
        IReadOnlyList<UiNodeId> moving)
    {
        var index = parent.Children.Where(child => !moving.Contains(child.Id))
            .TakeWhile(child => child != element).Count();
        return new UiDropSlot(new UiOutlineSlot(parent, index + (after ? 1 : 0)), Line(rect, horizontal, after), true);
    }

    // The boundary nearest to the pointer along the container's flow.
    // shortcut: a wrapped row is read as one line, compare lines first when flex-wrap layouts need exact drops.
    static UiDropSlot Inside(UiPreviewSession preview, UiOutlineNode container, Rect rect, Vector2 point,
        IReadOnlyList<UiNodeId> moving)
    {
        var horizontal = DirectionOf(preview, container) == Axis.Horizontal;
        var index = 0;
        var slot = new UiDropSlot(new UiOutlineSlot(container, 0), rect, false);
        foreach (var child in container.Children.Where(child => !child.IsTemplateRoot && !moving.Contains(child.Id)))
        {
            if (preview.RectsOf(child.Id) is [var drawn, ..] && !IsAbsolute(preview, child.Id))
            {
                var before = horizontal ? point.X < drawn.X + (drawn.W / 2f) : point.Y < drawn.Y + (drawn.H / 2f);
                if (before)
                {
                    return new UiDropSlot(new UiOutlineSlot(container, index), Line(drawn, horizontal, false), true);
                }

                slot = new UiDropSlot(new UiOutlineSlot(container, index + 1), Line(drawn, horizontal, true), true);
            }
            else
            {
                // An undrawn child, such as a style block or a closed popup, stays before what is dropped after it.
                slot = slot with { Slot = new UiOutlineSlot(container, index + 1) };
            }

            index++;
        }

        return slot;
    }

    static Rect Line(Rect rect, bool horizontal, bool after) => horizontal
        ? new Rect(rect.X + (after ? rect.W : 0f) - (LineThickness / 2f), rect.Y, LineThickness, rect.H)
        : new Rect(rect.X, rect.Y + (after ? rect.H : 0f) - (LineThickness / 2f), rect.W, LineThickness);

    static Axis DirectionOf(UiPreviewSession preview, UiOutlineNode element) =>
        preview.LayoutsOf(element.Id) is [var layout, ..] ? layout.Direction : Axis.Vertical;

    // A repeated element has several rectangles; the drop is about the one under the pointer.
    static Rect RectAt(UiPreviewSession preview, UiNodeId id, Vector2 point)
    {
        var rects = preview.RectsOf(id);
        foreach (var rect in rects)
        {
            if (point.X >= rect.X && point.X < rect.X + rect.W && point.Y >= rect.Y && point.Y < rect.Y + rect.H)
            {
                return rect;
            }
        }

        return rects[0];
    }
}
