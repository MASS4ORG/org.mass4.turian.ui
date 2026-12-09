using Gaya.Sdk;

namespace Turian.Editor.UI;

/// <summary>
/// A panel of one UI document. It looks the document up in the workspace each frame, so a tab opened again under the
/// same id is picked up, and brings the document up to date before drawing it.
/// </summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public abstract class UiDocumentPanel(AssetWorkspace workspace, string documentId) : IPanel
{
    AssetWrapper? tab;
    UiWorkspaceDocument? document;

    /// <summary>The open tabs, which save, reload and reopen the panel's document.</summary>
    protected AssetWorkspace Workspace => workspace;

    /// <summary>The id of the panel’s document.</summary>
    protected string DocumentId => documentId;

    /// <summary>The panel's document as of the last frame, or null while it is closed.</summary>
    protected UiWorkspaceDocument? Document => document is { IsDisposed: false } open ? open : null;

    /// <inheritdoc />
    public void Render(Gui gui)
    {
        ArgumentNullException.ThrowIfNull(gui);

        // Both passes draw the same document, whatever happens to the tab between them.
        if (gui.Pass == Pass.Pass1Build)
        {
            BeginFrame();
        }

        if (document is { IsDisposed: false } open)
        {
            Draw(gui, tab!, open);
        }
        else if (document is null && tab?.Document is not null)
        {
            DrawOutdated(gui, tab);
        }
    }

    void BeginFrame()
    {
        tab = workspace.Find(documentId);
        document = tab?.Document as UiWorkspaceDocument;
        document?.BeginFrame();
    }

    /// <summary>Draws the panel for its open document.</summary>
    /// <param name="gui">The GUI for this frame.</param>
    /// <param name="tab">The workspace tab of the document.</param>
    /// <param name="open">The document.</param>
    protected abstract void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open);

    /// <summary>
    /// Draws a tab whose document an earlier build of the brick made, which stays only while it has unsaved edits.
    /// </summary>
    /// <param name="gui">The GUI for this frame.</param>
    /// <param name="outdated">The tab.</param>
    protected virtual void DrawOutdated(Gui gui, AssetWrapper outdated) =>
        UiBuilderStyle.Text(gui, "The UI brick was rebuilt after this document opened.", "outdated",
            UiBuilderStyle.Theme.InkDim);
}
