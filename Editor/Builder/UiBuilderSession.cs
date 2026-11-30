using System.Linq;

namespace Turian.Editor.UI;

/// <summary>Outcome of <see cref="UiBuilderSession.Save"/>.</summary>
public enum UiSaveResult
{
    /// <summary>The file was written.</summary>
    Saved,
    /// <summary>The document matches the file, so nothing was written.</summary>
    NoChanges,
    /// <summary>The file changed on disk since it was opened or saved; nothing was written.</summary>
    Conflict,
    /// <summary>Writing failed; the document stays dirty.</summary>
    Failed,
    /// <summary>The session is read-only.</summary>
    ReadOnly,
}

/// <summary>Outcome of <see cref="UiBuilderSession.CheckExternalChange"/>.</summary>
public enum UiExternalChange
{
    /// <summary>The file on disk is what the session last read or wrote.</summary>
    None,
    /// <summary>The document was clean, so it was reloaded from disk.</summary>
    Reloaded,
    /// <summary>The document has unsaved edits and the file changed on disk.</summary>
    Conflict,
    /// <summary>The file was deleted.</summary>
    Deleted,
}

/// <summary>
/// Headless state of one open UI document: source tree, selection, edits recorded in an undo history, dirty state,
/// atomic save and external change handling. The workspace document and its panels sit on top of it.
/// </summary>
public sealed partial class UiBuilderSession
{
    const string ReadOnlyMessage = "The document is read-only.";

    UiSourceTree tree;
    List<UiNodeId> selection = [];
    string? lastKey;
    Guid? lastStepId;
    Change? current;
    bool isReadOnly;
    UiFileText format;
    byte[]? savedBytes;
    string savedSource;

    UiBuilderSession(string? path, UiSourceTree tree, UiFileText format, byte[]? savedBytes, string savedSource,
        IDocumentHistory? history)
    {
        Path = path;
        this.tree = tree;
        this.format = format;
        this.savedBytes = savedBytes;
        this.savedSource = savedSource;
        History = history ?? new DocumentHistory();
    }

    /// <summary>Raised after any change of source, selection, undo history, read-only policy or save state.</summary>
    public event Action? Changed;

    /// <summary>Absolute file path of the document.</summary>
    public string? Path { get; }

    /// <summary>Where each edit is recorded, so that the host's Undo and Redo reach it.</summary>
    public IDocumentHistory History { get; }

    /// <summary>Whether edits and saves are refused (read-only package or project policy).</summary>
    public bool IsReadOnly
    {
        get => isReadOnly;
        set
        {
            if (isReadOnly != value)
            {
                isReadOnly = value;
                Touch();
            }
        }
    }

    /// <summary>Whether the file changed on disk while the document had unsaved edits, or was deleted.</summary>
    public bool HasConflict => ConflictReason is not null;

    /// <summary>Why the file and the document disagree, or null when they do not.</summary>
    public string? ConflictReason { get; private set; }

    /// <summary>Whether the file the document was read from is gone, so only the document holds its content.</summary>
    public bool IsSourceMissing { get; private set; }

    /// <summary>Message of the last refused edit, failed save or unreadable external change.</summary>
    public string? LastError { get; private set; }

    /// <summary>Increases on every change, so panels can cache work per source version.</summary>
    public int Version { get; private set; }

    /// <summary>Current syntax tree.</summary>
    public UiSourceTree Tree => tree;

    /// <summary>Current source text.</summary>
    public string Source => tree.Source;

    /// <summary>Diagnostics of the current source.</summary>
    public IReadOnlyList<UiDiagnostic> Diagnostics => tree.Diagnostics;

    /// <summary>Whether the source differs from the last successful open or save.</summary>
    public bool IsDirty => tree.Source != savedSource;

    /// <summary>Whether an earlier state can be restored.</summary>
    public bool CanUndo => History.CanUndo;

    /// <summary>Whether an undone state can be restored.</summary>
    public bool CanRedo => History.CanRedo;

    /// <summary>Selected elements in selection order.</summary>
    public IReadOnlyList<UiNodeId> Selection => selection;

    /// <summary>The most recently selected element, or null.</summary>
    public UiNodeId? PrimarySelection => selection.Count > 0 ? selection[^1] : null;

    /// <summary>Opens a file and keeps its bytes for no-op saves and conflict detection.</summary>
    /// <param name="path">The source file.</param>
    /// <param name="history">Where edits are recorded; a history of its own when null.</param>
    /// <exception cref="IOException">The file cannot be read or is not valid text.</exception>
    public static UiBuilderSession Open(string path, IDocumentHistory? history = null)
    {
        var fullPath = System.IO.Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(fullPath);
        var (format, text) = UiFileText.Decode(bytes);
        var session = new UiBuilderSession(fullPath, UiSourceTree.Parse(text), format, bytes, text, history);
        session.RememberMeta();
        return session;
    }

    /// <summary>Starts a new document at a path without writing it; it is dirty until saved.</summary>
    /// <exception cref="IOException">The file already exists.</exception>
    public static UiBuilderSession Create(string path, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var fullPath = System.IO.Path.GetFullPath(path);
        if (File.Exists(fullPath)) { throw new IOException("The file already exists."); }
        var tree = UiSourceTree.Parse(source);
        return new UiBuilderSession(fullPath, tree, UiFileText.Default(), null, string.Empty, null);
    }

    /// <summary>Creates a clean session without a file, for previews and tests; saving it fails.</summary>
    public static UiBuilderSession CreateInMemory(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new UiBuilderSession(null, UiSourceTree.Parse(source), UiFileText.Default(), null, source, null);
    }

    /// <summary>Replaces the selection with one element, or clears it for null or an unknown id.</summary>
    public void Select(UiNodeId? id) => SetSelection(id is { } one ? [one] : []);

    /// <summary>Replaces the selection; unknown ids are ignored.</summary>
    public void Select(IEnumerable<UiNodeId> ids) => SetSelection([.. ids]);

    /// <summary>Adds an element to the selection or removes it when already selected.</summary>
    public void ToggleSelection(UiNodeId id)
    {
        var next = selection.ToList();
        if (!next.Remove(id)) { next.Add(id); }
        SetSelection(next);
    }

    /// <summary>Restores the previous state and its selection.</summary>
    public bool Undo()
    {
        if (!History.CanUndo) { return false; }
        History.Undo();
        return true;
    }

    /// <summary>Restores the next state and its selection.</summary>
    public bool Redo()
    {
        if (!History.CanRedo) { return false; }
        History.Redo();
        return true;
    }

    void SetSelection(List<UiNodeId> ids)
    {
        var next = ids.Where(id => tree.Find(id) is not null).Distinct().ToList();
        if (next.SequenceEqual(selection)) { return; }
        selection = next;
        lastKey = null;
        lastStepId = null;
        Touch();
    }

    // Edits that share a key, such as keystrokes in one field, stay one step: the step takes the latest state.
    void Record(string label, string? key, Snapshot before)
    {
        var after = new Snapshot(tree, [.. selection]);
        if (key is not null && key == lastKey && current is not null &&
            lastStepId is { } stepId && History.LatestStepId == stepId)
        {
            current.After = after;
        }
        else
        {
            var change = new Change(before, after);
            current = change;
            History.Record(label, () => Restore(change.Before), () => Restore(change.After));
            lastStepId = History.LatestStepId;
        }

        lastKey = key;
    }

    void Restore(Snapshot target)
    {
        tree = target.Tree;
        selection = [.. target.Selection.Where(id => tree.Find(id) is not null)];
        lastKey = null;
        lastStepId = null;
        Touch();
    }

    void Touch()
    {
        Version++;
        Changed?.Invoke();
    }

    sealed record Snapshot(UiSourceTree Tree, UiNodeId[] Selection);

    sealed class Change(Snapshot before, Snapshot after)
    {
        public Snapshot Before { get; } = before;

        public Snapshot After { get; set; } = after;
    }
}
