using System.Linq;

namespace Turian.Editor.UI;

/// <summary>An element of an open UI document as the studio selects it, for the Inspector to describe and edit.</summary>
public sealed class UiElementSubject : IInspectorSubject
{
    string shape;

    internal UiElementSubject(UiWorkspaceDocument document, UiNodeId id)
    {
        Document = document;
        Id = id;
        shape = Shape();
    }

    /// <summary>The document the element belongs to, whose session takes the edits.</summary>
    public UiWorkspaceDocument Document { get; }

    /// <summary>The element within the document.</summary>
    public UiNodeId Id { get; }

    /// <summary>The name typed for an attribute to add; it is not part of the document until added.</summary>
    public string NewAttribute { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Key => $"{Document.Id}/{Id.Value}";

    /// <inheritdoc />
    public bool IsAlive => !Document.IsDisposed && Document.Session.Tree.Find(Id) is not null;

    /// <inheritdoc />
    public IDocumentHistory? History => Document.Session.History;

    /// <inheritdoc />
    public event Action? Invalidated;

    // Values are read every frame, so only a change of which properties exist or can be written asks for a rebuild.
    internal void Refresh()
    {
        var next = Shape();
        if (next != shape)
        {
            shape = next;
            Invalidated?.Invoke();
        }
    }

    string Shape()
    {
        var session = Document.Session;
        if (session.Tree.Find(Id) is not { } element)
        {
            return string.Empty;
        }

        var names = UiInspectorModel.Fields(session.Tree, element).Select(static field => field.Name);
        return $"{UiHierarchyModel.Label(element)}|{session.IsReadOnly}|{string.Join(' ', names)}";
    }
}
