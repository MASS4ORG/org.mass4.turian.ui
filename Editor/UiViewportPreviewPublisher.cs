using System.Linq;
using System.Xml;

namespace Turian.Editor.UI;

/// <summary>
/// Publishes the open <c>.ui</c> tabs to <see cref="UiViewportPreview"/>, so the Scene and Game views draw the unsaved
/// source of every dirty tab and outline the selection of the document last active or last picked. It follows the
/// workspace's tabs and each document's changes, parses a document only when its source changed, records no undo history
/// and withdraws what a closed, saved or reverted tab contributed.
/// </summary>
public sealed class UiViewportPreviewPublisher : IDisposable
{
    static readonly UiViewportPreviewState Nothing = new(new Dictionary<Guid, UiPreviewDocument>());

    readonly AssetWorkspace workspace;
    readonly Dictionary<UiWorkspaceDocument, Parsed> parsed = [];
    List<Signature> last = [];
    List<Signature> now = [];
    UiWorkspaceDocument? owner;
    UiWorkspaceDocument? lastActive;
    UiWorkspaceDocument? publishedOwner;
    UiViewportPreviewState? state;
    bool disposed;

    readonly record struct Signature(UiWorkspaceDocument Document, int Version, bool Dirty, object? Data);

    sealed class Parsed
    {
        public UiSourceTree? Tree;
        public UiDocument? Document;
        public int Version;
    }

    /// <summary>Starts following the workspace and publishes its open UI tabs at once.</summary>
    /// <param name="workspace">The open tabs.</param>
    public UiViewportPreviewPublisher(AssetWorkspace workspace)
    {
        this.workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        workspace.Opened += OnTabEvent;
        workspace.Closed += OnTabEvent;
        workspace.Activated += OnTabEvent;
        workspace.Changed += Update;
        Update();
    }

    /// <summary>Makes a document the one whose selection the viewports outline, until another is active or picked.</summary>
    /// <param name="document">The document an element was picked in.</param>
    public void Own(UiWorkspaceDocument document)
    {
        owner = document;
        Update();
    }

    /// <summary>Brings the published state up to date with the open tabs; it does nothing when nothing changed.</summary>
    public void Update()
    {
        if (disposed)
        {
            return;
        }

        var open = OpenDocuments();
        Sync(open);
        TrackOwner(open);
        now.Clear();
        foreach (var document in open)
        {
            now.Add(new Signature(document, document.Session.Version, document.Session.IsDirty,
                document.Preview.Data));
        }

        if (state is not null && ReferenceEquals(owner, publishedOwner) && last.SequenceEqual(now))
        {
            return;
        }

        (last, now) = (now, last);
        publishedOwner = owner;
        Publish(open);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        workspace.Opened -= OnTabEvent;
        workspace.Closed -= OnTabEvent;
        workspace.Activated -= OnTabEvent;
        workspace.Changed -= Update;
        foreach (var document in parsed.Keys)
        {
            Unwatch(document);
        }

        parsed.Clear();
        Withdraw();
        state = null;
    }

    void OnTabEvent(AssetWrapper? tab) => Update();

    List<UiWorkspaceDocument> OpenDocuments() =>
    [
        .. workspace.Documents.Select(static tab => tab.Document).OfType<UiWorkspaceDocument>()
            .Where(static document => !document.IsDisposed),
    ];

    void Sync(List<UiWorkspaceDocument> open)
    {
        foreach (var gone in parsed.Keys.Where(document => !open.Contains(document)).ToList())
        {
            Unwatch(gone);
            parsed.Remove(gone);
        }

        foreach (var document in open.Where(document => !parsed.ContainsKey(document)))
        {
            parsed[document] = new Parsed();
            document.Changed += Update;
            document.FrameCompleted += Update;
        }
    }

    void Unwatch(UiWorkspaceDocument document)
    {
        document.Changed -= Update;
        document.FrameCompleted -= Update;
    }

    // The document last active or last picked owns the outline; one that closed gives it up.
    void TrackOwner(List<UiWorkspaceDocument> open)
    {
        var active = workspace.Active?.Document as UiWorkspaceDocument;
        if (!ReferenceEquals(active, lastActive))
        {
            lastActive = active;
            owner = active ?? owner;
        }

        if (owner is not null && !open.Contains(owner))
        {
            owner = null;
        }
    }

    void Publish(List<UiWorkspaceDocument> open)
    {
        var documents = new Dictionary<Guid, UiPreviewDocument>();
        foreach (var document in open.Where(static document => document.Session.IsDirty))
        {
            if (Guid.TryParse(document.Id, out var id) && Parse(document) is { } unsaved)
            {
                documents[id] = unsaved;
            }
        }

        var selection = OwnerSelection();
        if (documents.Count == 0 && selection is null)
        {
            Withdraw();
            state = Nothing;
            return;
        }

        state = new UiViewportPreviewState(documents, selection);
        UiViewportPreview.Set(state);
    }

    void Withdraw()
    {
        if (state is { } mine && ReferenceEquals(UiViewportPreview.Current, mine))
        {
            UiViewportPreview.Clear();
        }
    }

    UiSelectionOwner? OwnerSelection()
    {
        if (owner is null || !Guid.TryParse(owner.Id, out var id))
        {
            return null;
        }

        var session = owner.Session;
        var theme = UiBuilderStyle.Theme;
        return new UiSelectionOwner(id, UiSourcePositions.PositionsOf(session.Tree, [.. session.Selection]),
            theme.Accent, theme.FocusRingWidth);
    }

    // Source that does not parse keeps the document's last good one, or the saved asset when it never had one.
    UiPreviewDocument? Parse(UiWorkspaceDocument document)
    {
        var entry = parsed[document];
        var session = document.Session;
        if (!ReferenceEquals(entry.Tree, session.Tree))
        {
            entry.Tree = session.Tree;
            try
            {
                entry.Document = UiXmlParser.Parse(session.Tree.Source, session.Path);
                entry.Version++;
            }
            catch (Exception exception) when (exception is UiParseException or ArgumentException or XmlException)
            {
                // Keeps the last good document, which is already the current one.
            }
        }

        return entry.Document is { } good ? new UiPreviewDocument(good, entry.Version, document.Preview.Data) : null;
    }
}
