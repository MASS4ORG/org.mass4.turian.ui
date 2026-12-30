using System.Diagnostics;

namespace Turian.Editor.UI;

/// <summary>What a banner above the canvas says.</summary>
public enum UiBannerKind
{
    /// <summary>Edits are refused because the document belongs to a read-only package or policy.</summary>
    ReadOnly,
    /// <summary>The file changed or was deleted on disk: reload it or overwrite it.</summary>
    Conflict,
    /// <summary>A refused edit or a failed save.</summary>
    Error,
    /// <summary>A neutral notice, such as an automatic reload.</summary>
    Info,
}

/// <summary>A message shown above the canvas.</summary>
/// <param name="Kind">What the message is about; conflict banners offer actions.</param>
/// <param name="Text">The message.</param>
public readonly record struct UiBanner(UiBannerKind Kind, string Text);

/// <summary>
/// One <c>.ui</c> document open as a workspace tab. It owns the document's builder session, preview, remembered view,
/// hierarchy rows, deferred edits and undo history, which every panel of the document shares.
/// </summary>
public sealed partial class UiWorkspaceDocument : IWorkspaceDocument
{
    readonly UiEditorHost host;
    readonly bool openedReadOnly;
    string? notice;

    /// <summary>Opens a source for the workspace.</summary>
    /// <param name="context">The source, its asset id, read-only flag and undo history.</param>
    /// <param name="host">The studio services the document works with.</param>
    /// <exception cref="IOException">The file cannot be read or is not valid text.</exception>
    public UiWorkspaceDocument(DocumentOpenContext context, UiEditorHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        Id = context.DocumentId;
        openedReadOnly = context.IsReadOnly;
        Session = UiBuilderSession.Open(context.SourcePath, context.History);
        RefreshReadOnly();
        Preview = new UiPreviewSession(Session, host.Database);
        Views = new UiViewKeeper(Session, Preview, host.Store);
        Preview.Resize(Views.View.Width, Views.View.Height);
        Session.Changed += OnSessionChanged;
        if (host.Workspace is { } workspace)
        {
            workspace.Activated += OnActivated;
        }

        if (host.Importer is { } importer)
        {
            importer.AssetsChanged += OnAssetsChanged;
        }
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string Kind => UiDocumentKind.KindId;

    /// <inheritdoc />
    public string Title => Path.GetFileNameWithoutExtension(Session.Path!);

    /// <inheritdoc />
    public string? SourcePath => Session.Path;

    /// <summary>
    /// Whether the file lacks the document's content: unsaved edits, or a writable source that was deleted or replaced
    /// by something unreadable, which only an overwrite puts back.
    /// </summary>
    public bool IsDirty => Session.IsDirty || (Session.HasConflict && !IsReadOnly);

    /// <inheritdoc />
    public bool IsReadOnly => Session.IsReadOnly;

    /// <inheritdoc />
    public string? Conflict => Session.ConflictReason;

    /// <inheritdoc />
    public event Action? Changed;

    /// <summary>The document's source, selection and edits.</summary>
    public UiBuilderSession Session { get; }

    /// <summary>The in-memory render of the document.</summary>
    public UiPreviewSession Preview { get; }

    /// <summary>The remembered view: preview size, zoom, collapsed rows, selection and preview data.</summary>
    public UiViewKeeper Views { get; }

    /// <summary>Whether the tab closed, which releases the preview.</summary>
    public bool IsDisposed { get; private set; }

    /// <summary>Minimum time between reads of the file to detect changes the studio was not told about.</summary>
    public TimeSpan ExternalCheckInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public DocumentSaveResult Save(bool overwrite = false)
    {
        var result = Session.Save(overwrite);
        if (result is UiSaveResult.Saved or UiSaveResult.NoChanges)
        {
            notice = null;
            return DocumentSaveResult.Saved;
        }

        var reason = result == UiSaveResult.Conflict ? Session.ConflictReason : Session.LastError;
        return DocumentSaveResult.Failed(reason ?? "The document could not be written.");
    }

    /// <inheritdoc />
    public void Reload()
    {
        Session.Reload();
        notice = null;
    }

    /// <summary>Shows a neutral message above the canvas until it is dismissed.</summary>
    /// <param name="message">The message.</param>
    internal void Notify(string message) => notice = message;

    /// <summary>Hides the notice about an automatic reload.</summary>
    public void DismissNotice() => notice = null;

    /// <inheritdoc />
    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        Views.Remember();
        IsDisposed = true;
        Session.Changed -= OnSessionChanged;
        if (host.Workspace is { } workspace)
        {
            workspace.Activated -= OnActivated;
        }

        if (host.Importer is { } importer)
        {
            importer.AssetsChanged -= OnAssetsChanged;
        }

        deferred.Clear();
        Preview.Dispose();
    }

    // The project's policy can change while the document is open.
    void RefreshReadOnly() => Session.IsReadOnly = openedReadOnly || host.IsReadOnlyPath(Session.Path!);

    void CheckSource()
    {
        if (!checkRequested && Stopwatch.GetElapsedTime(lastCheck) < ExternalCheckInterval)
        {
            return;
        }

        checkRequested = false;
        lastCheck = Stopwatch.GetTimestamp();
        if (Session.CheckExternalChange() == UiExternalChange.Reloaded)
        {
            notice = "The file changed on disk and was reloaded.";
        }
    }

    List<UiBanner> CollectBanners()
    {
        var banners = new List<UiBanner>();
        if (Session.ConflictReason is { } conflict)
        {
            banners.Add(new UiBanner(UiBannerKind.Conflict, conflict));
        }
        else if (Session.LastError is { } error)
        {
            banners.Add(new UiBanner(UiBannerKind.Error, error));
        }

        if (IsReadOnly)
        {
            banners.Add(new UiBanner(UiBannerKind.ReadOnly, "This document is read-only."));
        }

        if (notice is not null)
        {
            banners.Add(new UiBanner(UiBannerKind.Info, notice));
        }

        return banners;
    }
}
