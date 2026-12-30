using System.Diagnostics;
using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiWorkspaceDocument
{
    static readonly TimeSpan CollapseSyncInterval = TimeSpan.FromMilliseconds(500);

    readonly List<Action> deferred = [];
    readonly Dictionary<UiNodeId, UiElementSubject> subjects = [];
    UiNodeId[] published = [];
    UiNodeId? revealed;
    long lastCheck = Stopwatch.GetTimestamp();
    long lastCollapseSync = Stopwatch.GetTimestamp();
    bool hierarchyRestored;
    bool republish;

    // Set by the asset importer's thread and read by the frame.
    volatile bool checkRequested;

    /// <summary>The element rows the hierarchy panel draws.</summary>
    public UiHierarchyModel Hierarchy { get; } = new();

    /// <summary>The palette groups the user folded, which stay folded while the document is open.</summary>
    internal HashSet<string> FoldedPaletteGroups { get; } = new(StringComparer.Ordinal);

    /// <summary>The messages to show above the canvas, most important first, as of the last frame.</summary>
    public IReadOnlyList<UiBanner> Banners { get; private set; } = [];

    /// <summary>The source and preview problems as of the last frame.</summary>
    public IReadOnlyList<UiDiagnosticLine> Diagnostics { get; private set; } = [];

    /// <summary>Whether the document is the workspace's active one, whose selection the Inspector shows.</summary>
    public bool IsActive => ReferenceEquals(host.Workspace?.Active?.Document, this);

    /// <summary>Runs an action at the start of the next frame, so both passes of a frame draw one state.</summary>
    /// <param name="action">What to do.</param>
    public void Defer(Action action) => deferred.Add(action);

    /// <summary>
    /// Brings the document up to date before a panel draws it: deferred edits, read-only policy, outside changes,
    /// preview, remembered view, hierarchy rows and the selection the Inspector shows. Every panel calls it, and a
    /// second call in a frame finds nothing left to do.
    /// </summary>
    public void BeginFrame()
    {
        var pending = deferred.ToArray();
        deferred.Clear();
        foreach (var action in pending)
        {
            // An action can close the tab, which drops the ones queued after it.
            if (IsDisposed)
            {
                break;
            }

            action();
        }

        if (IsDisposed)
        {
            return;
        }

        RefreshReadOnly();
        CheckSource();
        FollowTemplates();
        RevealSelection();
        Preview.Update();
        Views.Sync();
        RefreshHierarchy();
        if (republish && IsActive)
        {
            PublishSelection();
        }

        Banners = CollectBanners();
        Diagnostics = UiDiagnosticsList.Collect(Session, Preview);
        FrameCompleted?.Invoke();
    }

    /// <summary>Raised at the end of <see cref="BeginFrame"/>, once the preview data and view are up to date.</summary>
    public event Action? FrameCompleted;

    /// <summary>Selects elements, and shows them in the Inspector even when they were selected already.</summary>
    /// <param name="ids">The elements, the active one last.</param>
    public void Select(IEnumerable<UiNodeId> ids)
    {
        var version = Session.Version;
        Session.Select(ids);
        if (version == Session.Version)
        {
            PublishSelection();
        }
    }

    /// <summary>The selectable object for an element, the same one for as long as the document is open.</summary>
    /// <param name="id">The element.</param>
    public UiElementSubject SubjectOf(UiNodeId id)
    {
        if (!subjects.TryGetValue(id, out var subject))
        {
            subjects[id] = subject = new UiElementSubject(this, id);
        }

        return subject;
    }

    /// <summary>
    /// Makes the document's selection the studio's while the document is active; otherwise it waits for activation.
    /// </summary>
    public void PublishSelection()
    {
        published = [.. Session.Selection];
        republish = !IsActive;
        if (!republish)
        {
            Push();
        }
    }

    /// <summary>
    /// Makes the document's selection the studio's now, even though another tab is active, as when an element is picked
    /// in a viewport. Activating the document later shows it again.
    /// </summary>
    public void ShowSelection()
    {
        published = [.. Session.Selection];
        republish = !IsActive;
        Push();
    }

    void Push()
    {
        if (host.Selection is not { } selection)
        {
            return;
        }

        // An empty selection only takes back what the document put there, never another panel's selection.
        if (published.Length == 0 && !selection.Selection.Objects.Any(Owns))
        {
            return;
        }

        var targets = published.Select(SubjectOf).ToList<object>();
        selection.SelectMany(targets, targets.LastOrDefault());
    }

    bool Owns(object selected) => selected is UiElementSubject subject && ReferenceEquals(subject.Document, this);

    void OnSessionChanged()
    {
        foreach (var subject in subjects.Values.ToArray())
        {
            subject.Refresh();
        }

        if (!published.SequenceEqual(Session.Selection))
        {
            PublishSelection();
        }

        Changed?.Invoke();
    }

    // Leaving a tab deselects its elements, so coming back shows them again.
    void OnActivated(AssetWrapper? tab) => republish = true;

    void OnAssetsChanged() => checkRequested = true;

    // Selecting an element the preview does not draw shows its tab or window in the preview, never in the source, and
    // leaving it for another element or for none puts the preview back.
    void RevealSelection()
    {
        if (Session.PrimarySelection != revealed)
        {
            revealed = Session.PrimarySelection;
            Preview.Reveal(revealed);
        }
    }

    void RefreshHierarchy()
    {
        if (!hierarchyRestored && Views.IsRestored)
        {
            hierarchyRestored = true;
            Hierarchy.Restore(Session.Tree, Views.View.Collapsed);
            lastCollapseSync = Stopwatch.GetTimestamp();
        }

        Hierarchy.Refresh(Session, UiBuilderStyle.Theme.InkFaint, Preview);
        if (Stopwatch.GetElapsedTime(lastCollapseSync) >= CollapseSyncInterval)
        {
            lastCollapseSync = Stopwatch.GetTimestamp();
            Views.SetCollapsed(Hierarchy.CollapsedPaths(Session.Tree));
        }
    }
}
