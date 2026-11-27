using System.Diagnostics;
using System.Linq;

namespace Turian.Editor.UI;

/// <summary>What a banner above the canvas says.</summary>
public enum UiBannerKind
{
    /// <summary>Edits are refused because the document belongs to a read-only package or policy.</summary>
    ReadOnly,
    /// <summary>The file changed on disk while the document has unsaved edits: reload or overwrite.</summary>
    Conflict,
    /// <summary>A refused edit, a failed save or a failed open.</summary>
    Error,
    /// <summary>A neutral notice, such as an automatic reload.</summary>
    Info,
}

/// <summary>A message shown above the canvas.</summary>
/// <param name="Kind">What the message is about; conflict banners offer Reload and Overwrite.</param>
/// <param name="Text">The message.</param>
public readonly record struct UiBanner(UiBannerKind Kind, string Text);

/// <summary>
/// The open document of the builder panel without any drawing: opening and creating, read-only policy, save, discard,
/// conflict resolution, the periodic external-change check and the preview. The panel and the host's document contract
/// forward to it.
/// </summary>
public sealed class UiDocumentController : IDisposable
{
    readonly Func<string, bool> isReadOnlyPath;
    bool hostReadOnly;
    long lastExternalCheck = Stopwatch.GetTimestamp();
    Func<bool>? pendingSwitch;
    bool awaitingConfirmation;
    bool viewPending;
    bool viewDirty;
    int viewVersion = -1;
    UiWorkspaceStore? workspace;

    /// <summary>Creates a controller with no open document.</summary>
    /// <param name="isReadOnlyPath">Whether the project forbids writing a path; true while that is unknown.</param>
    public UiDocumentController(Func<string, bool> isReadOnlyPath)
        => this.isReadOnlyPath = isReadOnlyPath ?? throw new ArgumentNullException(nameof(isReadOnlyPath));

    /// <summary>Asset database for the preview's asset lookups, or null for plain files; read at open.</summary>
    public AssetDatabase? Database { get; set; }

    /// <summary>
    /// Asks the host what to do with a document's unsaved edits before another document replaces it: it calls the
    /// second argument with true once the edits are saved or dropped, and with false when the user cancels or a save
    /// fails, which keeps the current document. Without it, a dirty document is never replaced.
    /// </summary>
    public Action<UiBuilderSession, Action<bool>>? ConfirmReplace { get; set; }

    /// <summary>
    /// Where the view of each document (preview size, zoom, collapsed rows, selection, preview data) is remembered
    /// between sessions; null remembers nothing. A document restores its view the first time it updates with a store.
    /// </summary>
    public UiWorkspaceStore? Workspace
    {
        get => workspace;
        set
        {
            if (ReferenceEquals(workspace, value))
            {
                return;
            }

            workspace = value;
            viewPending = Session is not null;
        }
    }

    /// <summary>The view of the open document: what the panel shows and what is remembered for next time.</summary>
    public UiDocumentView View { get; private set; } = new();

    /// <summary>The open document, or null.</summary>
    public UiBuilderSession? Session { get; private set; }

    /// <summary>The preview of <see cref="Session"/>, or null.</summary>
    public UiPreviewSession? Preview { get; private set; }

    /// <summary>The latest refused open, failed save or notice; cleared by the next successful action.</summary>
    public string? Notice { get; private set; }

    /// <summary>Whether <see cref="Notice"/> reports a failure rather than information.</summary>
    public bool NoticeIsError { get; private set; }

    /// <summary>Minimum time between reads of the open file to detect outside changes.</summary>
    public TimeSpan ExternalCheckInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Whether the open document refuses edits.</summary>
    public bool IsReadOnly => Session?.IsReadOnly ?? false;

    /// <summary>Whether the document is a UI source this editor opens.</summary>
    /// <param name="path">The source path.</param>
    public static bool CanOpen(string path)
        => string.Equals(Path.GetExtension(path), ".ui", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Opens a document; opening the document that is already open keeps its edits. When the open document has unsaved
    /// edits, <see cref="ConfirmReplace"/> decides and the document opens once it answers, so the result is false until
    /// then.
    /// </summary>
    /// <param name="path">Absolute source path.</param>
    /// <param name="isReadOnly">Whether the host knows the source belongs to a read-only package.</param>
    /// <returns>True when the document is open afterwards.</returns>
    public bool Open(string path, bool isReadOnly = false)
    {
        var fullPath = Path.GetFullPath(path);
        if (Session is { } current && string.Equals(current.Path, fullPath, StringComparison.Ordinal))
        {
            hostReadOnly = isReadOnly;
            RefreshReadOnly();
            return true;
        }

        return SwitchOrAsk("opening another document", () => OpenFile(fullPath, isReadOnly));
    }

    bool OpenFile(string fullPath, bool isReadOnly)
    {
        try
        {
            Replace(UiBuilderSession.Open(fullPath), isReadOnly);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Fail(exception.Message);
            return false;
        }
    }

    /// <summary>
    /// Writes a new document from the minimal template and opens it, so the importer gives the file its meta at once.
    /// Like <see cref="Open"/>, it waits for <see cref="ConfirmReplace"/> when the open document has unsaved edits.
    /// </summary>
    /// <param name="path">Absolute path of the new <c>.ui</c> file.</param>
    /// <returns>True when the document is open afterwards.</returns>
    public bool Create(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (isReadOnlyPath(fullPath))
        {
            Fail("This location is read-only or project policy is unavailable.");
            return false;
        }

        return SwitchOrAsk("creating another document", () => CreateFile(fullPath));
    }

    bool CreateFile(string fullPath)
    {
        try
        {
            var created = UiBuilderSession.Create(fullPath, UiNewDocuments.DocumentSource);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            if (created.Save() != UiSaveResult.Saved)
            {
                Fail(created.LastError ?? "The document could not be written.");
                return false;
            }

            Replace(created, false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Fail(exception.Message);
            return false;
        }
    }

    /// <summary>Writes the document; on failure it stays dirty.</summary>
    /// <param name="error">Why it was not written, or null.</param>
    /// <returns>True when the file holds the document afterwards.</returns>
    public bool TrySave(out string? error) => Save(overwriteExternal: false, out error);

    /// <summary>Writes the document over a file that changed on disk, resolving a conflict for the editor.</summary>
    /// <returns>True when the file holds the document afterwards.</returns>
    public bool Overwrite() => Save(overwriteExternal: true, out _);

    /// <summary>Discards the edits and reads the file again, resolving a conflict in favour of the file.</summary>
    /// <returns>True when the file was read.</returns>
    public bool Reload()
    {
        if (Session is null)
        {
            return false;
        }

        try
        {
            Session.Reload();
            Notice = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Fail(exception.Message);
            return false;
        }
    }

    /// <summary>Drops the document and its unsaved edits.</summary>
    public void Discard()
    {
        RememberView();
        Preview?.Dispose();
        Preview = null;
        Session = null;
        Notice = null;
    }

    /// <summary>Hides the current notice.</summary>
    public void DismissNotice() => Notice = null;

    /// <summary>Shows a message above the canvas until the next successful action or dismissal.</summary>
    /// <param name="message">The message.</param>
    /// <param name="isError">Whether it reports a failure rather than information.</param>
    public void ShowNotice(string message, bool isError)
    {
        Notice = message;
        NoticeIsError = isError;
    }

    /// <summary>
    /// Applies the project's read-only policy, checks the file for outside changes (on demand or when the interval
    /// elapsed) and renders the preview when anything it depends on changed.
    /// </summary>
    /// <param name="checkNow">Check the file now, for example when the panel just gained focus.</param>
    public void Update(bool checkNow = false)
    {
        if (Session is null)
        {
            return;
        }

        RefreshReadOnly();
        if (checkNow || Stopwatch.GetElapsedTime(lastExternalCheck) >= ExternalCheckInterval)
        {
            lastExternalCheck = Stopwatch.GetTimestamp();
            if (Session.CheckExternalChange() == UiExternalChange.Reloaded)
            {
                Notice = "The file changed on disk and was reloaded.";
                NoticeIsError = false;
            }
        }

        Preview?.Update();
        SyncView();
    }

    /// <summary>Changes the preview size and remembers it for the document.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    public void SetSize(int width, int height)
    {
        if (Preview is null)
        {
            return;
        }

        Preview.Resize(width, height);
        View.Width = Preview.Width;
        View.Height = Preview.Height;
        viewDirty = true;
    }

    /// <summary>Changes the canvas scale and remembers it for the document.</summary>
    /// <param name="zoom">0 to fit the canvas, otherwise a scale factor.</param>
    public void SetZoom(float zoom)
    {
        View.Zoom = UiDocumentViews.CleanZoom(zoom);
        viewDirty = true;
    }

    /// <summary>Remembers which hierarchy rows are collapsed, as <see cref="UiNodePath"/>s.</summary>
    /// <param name="collapsed">The collapsed rows.</param>
    public void SetCollapsed(IReadOnlyList<string> collapsed)
    {
        if (!View.Collapsed.SequenceEqual(collapsed))
        {
            View.Collapsed = [.. collapsed];
            viewDirty = true;
        }
    }

    /// <summary>Sets the preview data text, which the workspace state keeps instead of the document.</summary>
    /// <param name="json">JSON text; invalid text keeps the last good data and shows a diagnostic.</param>
    public void SetData(string json)
    {
        if (Preview is not null)
        {
            Preview.DataJson = json;
            viewDirty = true;
        }
    }

    /// <summary>The messages to show above the canvas, most important first.</summary>
    public IReadOnlyList<UiBanner> Banners()
    {
        var banners = new List<UiBanner>();
        if (Session is { } session)
        {
            if (session.HasConflict)
            {
                banners.Add(new UiBanner(UiBannerKind.Conflict, session.LastError ?? "The file changed on disk."));
            }
            else if (session.LastError is { } error)
            {
                banners.Add(new UiBanner(UiBannerKind.Error, error));
            }

            if (session.IsReadOnly)
            {
                banners.Add(new UiBanner(UiBannerKind.ReadOnly, "This document is read-only."));
            }
        }

        if (Notice is { } notice)
        {
            banners.Add(new UiBanner(NoticeIsError ? UiBannerKind.Error : UiBannerKind.Info, notice));
        }

        return banners;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        RememberView();
        Preview?.Dispose();
    }

    // A clean document is replaced at once; one with unsaved edits waits for the host's Save, Don't Save or Cancel.
    // The last request wins while the question is open.
    bool SwitchOrAsk(string action, Func<bool> perform)
    {
        if (Session is not { IsDirty: true } dirty)
        {
            return perform();
        }

        if (ConfirmReplace is null)
        {
            Fail($"Save or discard the changes before {action}.");
            return false;
        }

        pendingSwitch = perform;
        if (awaitingConfirmation)
        {
            return false;
        }

        awaitingConfirmation = true;
        ConfirmReplace(dirty, replace =>
        {
            awaitingConfirmation = false;
            var run = pendingSwitch;
            pendingSwitch = null;
            if (replace && run is not null && (Session is null || ReferenceEquals(Session, dirty)))
            {
                run();
            }
        });
        return false;
    }

    void Replace(UiBuilderSession next, bool isReadOnly)
    {
        RememberView();
        Preview?.Dispose();
        Session = next;
        hostReadOnly = isReadOnly;
        RefreshReadOnly();
        Preview = new UiPreviewSession(next, Database);
        Notice = null;
        lastExternalCheck = Stopwatch.GetTimestamp();
        View = new UiDocumentView();
        Preview.Resize(View.Width, View.Height);
        viewPending = true;
        viewDirty = false;
        viewVersion = -1;
    }

    // Restores the stored view the first time a document updates with a store, then stores what changed since.
    void SyncView()
    {
        if (Workspace is null || Session is not { Path: { } path } session || Preview is null)
        {
            return;
        }

        if (viewPending)
        {
            viewPending = false;
            if (Workspace.Load(path) is { } stored)
            {
                View = UiDocumentViews.Clean(stored);
                Preview.Resize(View.Width, View.Height);
                View.Width = Preview.Width;
                View.Height = Preview.Height;
                Preview.DataJson = View.Data;
                session.Select(View.Selected.Select(p => UiNodePath.Find(session.Tree, p)?.Id).OfType<UiNodeId>());
            }

            viewVersion = session.Version;
            return;
        }

        var dataChanged = !string.Equals(Preview.DataJson, View.Data, StringComparison.Ordinal);
        if (viewDirty || dataChanged || session.Version != viewVersion)
        {
            RememberView();
        }
    }

    void RememberView()
    {
        if (Workspace is null || viewPending || Session is not { Path: { } path } session || Preview is null)
        {
            return;
        }

        var selected = session.Selection.Select(session.Tree.Find).OfType<UiSourceElement>();
        View.Selected = [.. selected.Select(UiNodePath.Of)];
        View.Data = Preview.DataJson;
        Workspace.Save(path, View);
        viewDirty = false;
        viewVersion = session.Version;
    }

    void RefreshReadOnly()
    {
        if (Session is { Path: { } path } session)
        {
            session.IsReadOnly = hostReadOnly || isReadOnlyPath(path);
        }
    }

    bool Save(bool overwriteExternal, out string? error)
    {
        error = null;
        if (Session is null)
        {
            error = "No document is open.";
            return false;
        }

        var result = Session.Save(overwriteExternal);
        if (result is UiSaveResult.Saved or UiSaveResult.NoChanges)
        {
            Notice = null;
            return true;
        }

        error = Session.LastError ?? result.ToString();
        return false;
    }

    void Fail(string message)
    {
        Notice = message;
        NoticeIsError = true;
    }
}
