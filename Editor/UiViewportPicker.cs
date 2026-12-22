using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// Turns a click in the Scene or Game view on a painted element of a UI panel into a selection: the element in its
/// document when that document is open in a tab, whether or not the tab is active, otherwise the panel's scene node.
/// A click on nothing painted is left to the view.
/// </summary>
public sealed class UiViewportPicker : IViewportPicker
{
    /// <summary>Finds the painted element of a UI panel drawn at a pick's position.</summary>
    internal delegate bool HitTester(ViewportPick pick, out Guid documentId, out (int Line, int Column) key,
        out Node? panelNode);

    readonly AssetWorkspace workspace;
    readonly NodeInspectorController? selection;
    readonly UiViewportPreviewPublisher? publisher;
    readonly HitTester hitTest;

    /// <summary>Creates a picker over the studio's tabs and selection.</summary>
    /// <param name="workspace">The open tabs, which hold the documents elements are selected in.</param>
    /// <param name="selection">The studio's selection, where a panel's scene node is selected; null selects none.</param>
    /// <param name="publisher">Told which document owns the selection outline; null tells none.</param>
    public UiViewportPicker(AssetWorkspace workspace, NodeInspectorController? selection = null,
        UiViewportPreviewPublisher? publisher = null)
        : this(workspace, selection, publisher, HitUiManager)
    {
    }

    internal UiViewportPicker(AssetWorkspace workspace, NodeInspectorController? selection,
        UiViewportPreviewPublisher? publisher, HitTester hitTest)
    {
        this.workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        this.selection = selection;
        this.publisher = publisher;
        this.hitTest = hitTest ?? throw new ArgumentNullException(nameof(hitTest));
    }

    /// <inheritdoc />
    public bool TryPick(ViewportPick pick)
    {
        if (!hitTest(pick, out var documentId, out var key, out var panelNode))
        {
            return false;
        }

        if (panelNode is not null && pick.CanSelectNode?.Invoke(panelNode) == false)
        {
            return false;
        }

        if (OpenDocument(documentId) is { } document
            && UiSourcePositions.Index(document.Session.Tree).TryGetValue(key, out var element))
        {
            Select(document, element.Id, pick.Additive, pick.Toggle);
            return true;
        }

        if (panelNode is null || selection is null)
        {
            return false;
        }

        selection.SelectNode(panelNode, pick.Additive, pick.Toggle);
        return true;
    }

    static bool HitUiManager(ViewportPick pick, out Guid documentId, out (int Line, int Column) key,
        out Node? panelNode)
    {
        if (pick.Presenter is UiManager manager)
        {
            return manager.TryHitTest(pick.Position, pick.ViewportSize, out documentId, out key, out panelNode);
        }

        documentId = default;
        key = default;
        panelNode = null;
        return false;
    }

    UiWorkspaceDocument? OpenDocument(Guid id) =>
        workspace.Documents.Select(static tab => tab.Document).OfType<UiWorkspaceDocument>()
            .FirstOrDefault(document => !document.IsDisposed && Guid.TryParse(document.Id, out var open) && open == id);

    // Toggle flips the element, additive only adds it, and a plain pick replaces the selection, as in the Canvas. The
    // tab is not activated, so the selection is shown in the Inspector from here.
    void Select(UiWorkspaceDocument document, UiNodeId picked, bool additive, bool toggle)
    {
        var session = document.Session;
        if (toggle)
        {
            session.ToggleSelection(picked);
        }
        else if (additive)
        {
            session.Select(session.Selection.Contains(picked) ? session.Selection : session.Selection.Append(picked));
        }
        else
        {
            session.Select(picked);
        }

        document.ShowSelection();
        publisher?.Own(document);
    }
}
