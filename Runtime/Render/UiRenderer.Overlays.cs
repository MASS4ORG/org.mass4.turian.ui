namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    readonly HashSet<UiElement> anchorsWanted = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<UiElement, Rect> anchorRects = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<string, UiElement?> anchorLookups = new(StringComparer.Ordinal);

    /// <summary>The menu items being collected while a menu host renders its children, or null outside one.</summary>
    internal UiMenuCollector? MenuCollector { get; set; }

    /// <summary>The dialog whose buttons are rendering, or null outside one.</summary>
    internal UiDialogScope? DialogScope { get; set; }

    /// <summary>
    /// Where the element a reference names (<c>name</c>, <c>#name</c> or <c>id:guid</c>) was last laid out. The first
    /// call for a reference starts recording the element, so its rect is known from the next frame.
    /// </summary>
    internal Rect? AnchorRect(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || FindReference(reference) is not { } element)
        {
            return null;
        }

        anchorsWanted.Add(element);
        return anchorRects.TryGetValue(element, out var rect) ? rect : null;
    }

    /// <summary>Whether a reference names an element of the document.</summary>
    internal bool AnchorResolves(string? reference) =>
        !string.IsNullOrWhiteSpace(reference) && FindReference(reference) is not null;

    /// <summary>Records the rect of an element some popup anchors to; called in the render pass.</summary>
    void RecordAnchor(UiElement el, LayoutNode node)
    {
        if (anchorsWanted.Contains(el))
        {
            anchorRects[el] = node.LocalToScreen(node.Rect);
        }
    }

    /// <summary>Lets the host's pointer tracking treat a node as covered, such as the dimmed overlay behind a modal.</summary>
    internal void TrackPointer(Gui gui, LayoutNode node)
    {
        if (gui.Pass == Pass.Pass1Build && TrackPointerBounds)
        {
            PaintedNodes.Add(node);
        }
    }

    UiElement? FindReference(string reference)
    {
        if (anchorLookups.TryGetValue(reference, out var known))
        {
            return known;
        }

        var key = reference.Trim().TrimStart('#');
        var isId = key.StartsWith("id:", StringComparison.Ordinal);
        var all = document.Root.DescendantsAndSelf();
        var found = isId ? null : all.FirstOrDefault(element => element.Name == key);
        if (found is null && Guid.TryParse(isId ? key[3..] : key, out var id))
        {
            found = all.FirstOrDefault(element => element.AuthoredId == id);
        }

        anchorLookups[reference] = found;
        return found;
    }
}
