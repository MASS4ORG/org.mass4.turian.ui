using System.Diagnostics;
using Gaya.Sdk;
using MASS4.Attributes;

namespace Turian.Editor.UI;

/// <summary>
/// Edits a <c>.ui</c> document: hierarchy, a live preview with picking and an inspector. The studio opens documents
/// here and routes Save, Undo and Redo through <see cref="IAssetDocumentSession"/>; the logic lives in
/// <see cref="UiDocumentController"/>, <see cref="UiHierarchyModel"/> and <see cref="UiInspectorModel"/>.
/// </summary>
[Panel("UI Builder", "View/UI Builder")]
public sealed partial class UiBuilderPanel : IPanel, IAssetDocumentEditor, IAssetDocumentSession, IDisposable
{
    static readonly TimeSpan CollapseSyncInterval = TimeSpan.FromMilliseconds(500);

    readonly UiDocumentController documents;
    readonly List<Action> deferred = [];
    readonly Action<UiBuilderSession, Action<bool>> confirm;
    UiHierarchyModel hierarchy = new();
    UiBuilderSession? hierarchyFor;
    AssetImporter? importer;
    SettingsService? settings;
    AssetDocumentHost? host;
    IEditorSaveDialog? saveDialog;
    UiWorkspaceStore? store;
    UiNodeId? revealed;
    long lastCollapseSync = Stopwatch.GetTimestamp();
    bool focused;
    bool wasFocused;

    /// <summary>Creates the panel with no document open.</summary>
    public UiBuilderPanel()
    {
        documents = new UiDocumentController(path => importer?.IsSourceReadOnly(path) ?? true);
        confirm = AskToReplace;
    }

    internal UiBuilderPanel(UiDocumentController documents)
    {
        this.documents = documents;
        confirm = AskToReplace;
    }

    /// <inheritdoc />
    public string? DocumentPath => documents.Session?.Path;

    /// <summary>The open document's controller, which the panel draws and the tests drive.</summary>
    internal UiDocumentController Controller => documents;

    /// <summary>The open document, or null.</summary>
    internal UiBuilderSession? Session => documents.Session;

    /// <inheritdoc />
    public bool IsDirty => documents.Session?.IsDirty ?? false;

    /// <summary>Whether the panel had focus in the last header pass; gaining it triggers an external-change check.</summary>
    internal bool HasFocus => focused;

    /// <inheritdoc />
    public bool CanUndo => documents.Session?.CanUndo ?? false;

    /// <inheritdoc />
    public bool CanRedo => documents.Session?.CanRedo ?? false;

    /// <inheritdoc />
    public bool CanOpen(string sourcePath) => UiDocumentController.CanOpen(sourcePath);

    /// <inheritdoc />
    public void Open(string sourcePath, bool isReadOnly = false) => documents.Open(sourcePath, isReadOnly);

    /// <inheritdoc />
    public bool TrySave(out string? error) => documents.TrySave(out error);

    /// <inheritdoc />
    public void Discard() => documents.Discard();

    /// <inheritdoc />
    public void Undo() => documents.Session?.Undo();

    /// <inheritdoc />
    public void Redo() => documents.Session?.Redo();

    /// <inheritdoc />
    public void RenderHeader(Gui gui, PanelHeaderContext context)
    {
        importer = context.Services.GetService(typeof(AssetImporter)) as AssetImporter;
        settings = context.Services.GetService(typeof(SettingsService)) as SettingsService;
        host = context.Services.GetService(typeof(AssetDocumentHost)) as AssetDocumentHost;
        saveDialog = context.Services.GetService(typeof(IEditorSaveDialog)) as IEditorSaveDialog;
        documents.Database = context.Services.GetService(typeof(AssetDatabase)) as AssetDatabase;
        documents.ConfirmReplace = host?.Prompt is null ? null : confirm;
        documents.Workspace = WorkspaceStore(context.Services.GetService(typeof(IEditorSettings)) as IEditorSettings);
        focused = context.IsFocused;
    }

    // The host asks Save, Don't Save or Cancel; the answer arrives mid-render, so it is applied at the next frame.
    void AskToReplace(UiBuilderSession session, Action<bool> decide) =>
        host!.Prompt!(this,
            choice => Defer(() => decide(choice != UnsavedChanges.Save || host.Save(this))),
            () => Defer(() => decide(false)));

    UiWorkspaceStore? WorkspaceStore(IEditorSettings? editorSettings)
    {
        if (editorSettings is null)
        {
            return store = null;
        }

        var root = settings?.Settings?.ProjectAbsoluteDir;
        return store is { } current && current.Matches(editorSettings, root)
            ? current
            : store = new UiWorkspaceStore(editorSettings, root);
    }

    /// <inheritdoc />
    public void Render(Gui gui)
    {
        if (gui.Pass == Pass.Pass1Build)
        {
            BeginFrame();
        }

        using (gui.Node().Expand().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap).Padding(UiBuilderStyle.Gap).Enter())
        {
            Toolbar(gui);
            Banners(gui);
            if (documents.Session is null)
            {
                UiBuilderStyle.Text(gui, "Open a .ui document from the asset browser, or create a new one.", "empty",
                    UiBuilderStyle.Theme.InkDim);
            }
            else
            {
                Diagnostics(gui);
                using (gui.Node().Expand().Direction(Axis.Horizontal).Gap(UiBuilderStyle.Gap).Enter())
                {
                    Hierarchy(gui);
                    Canvas(gui);
                    Inspector(gui);
                }
            }
        }
    }

    /// <inheritdoc />
    public void Dispose() => documents.Dispose();

    // All edits run here, at the start of a frame, so both Gui passes of a frame see the same document.
    void BeginFrame()
    {
        foreach (var action in deferred)
        {
            action();
        }

        deferred.Clear();
        if (documents.Preview is { } preview)
        {
            preview.Background = UiBuilderStyle.Theme.EditorArea;
            RevealSelection(preview);
        }

        documents.Update(checkNow: focused && !wasFocused);
        wasFocused = focused;
        if (documents.Session is not { } session)
        {
            return;
        }

        if (!ReferenceEquals(hierarchyFor, session))
        {
            hierarchyFor = session;
            hierarchy = new UiHierarchyModel();
            hierarchy.Restore(session.Tree, documents.View.Collapsed);
            lastCollapseSync = Stopwatch.GetTimestamp();
            revealed = null;
        }

        hierarchy.Refresh(session, UiBuilderStyle.Theme.InkFaint, documents.Preview);
        if (Stopwatch.GetElapsedTime(lastCollapseSync) >= CollapseSyncInterval)
        {
            lastCollapseSync = Stopwatch.GetTimestamp();
            documents.SetCollapsed(hierarchy.CollapsedPaths(session.Tree));
        }
    }

    // Selecting an element the preview does not draw shows its tab or window in the preview, never in the source.
    void RevealSelection(UiPreviewSession preview)
    {
        var primary = documents.Session?.PrimarySelection;
        if (primary != revealed)
        {
            revealed = primary;
            if (primary is { } id)
            {
                preview.Reveal(id);
            }
        }
    }

    void Defer(Action action) => deferred.Add(action);
}
