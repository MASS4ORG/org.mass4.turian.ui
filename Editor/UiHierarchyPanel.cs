namespace Turian.Editor.UI;

/// <summary>The element tree of one UI document, which selects elements in the document.</summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public sealed class UiHierarchyPanel(AssetWorkspace workspace, string documentId)
    : UiDocumentPanel(workspace, documentId)
{
    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.hierarchy";

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        using (gui.Node(-1, -1, "ui/hierarchy").Expand().Padding(UiBuilderStyle.Gap).Enter())
        {
            gui.TreeView(open.Hierarchy.State, open.Hierarchy.Rows);
            if (gui.Pass == Pass.Pass2Render && open.Hierarchy.PullSelection() is { } selected)
            {
                open.Defer(() => open.Select(selected));
            }
        }
    }
}
