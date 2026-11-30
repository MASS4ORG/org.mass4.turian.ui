using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    const string ChangedMessage = "The file changed on disk. Reload it or overwrite it.";
    const string DeletedMessage = "The file was deleted on disk. Overwrite it to create it again.";

    // The asset metadata beside the source, which keeps its id when a deleted source is written again.
    byte[]? savedMeta;

    /// <summary>
    /// Writes atomically. Refuses with <see cref="UiSaveResult.Conflict"/> when the file changed on disk or was deleted
    /// unless <paramref name="overwriteExternal"/> is set; a failed write keeps the document dirty and an unchanged
    /// document writes nothing.
    /// </summary>
    public UiSaveResult Save(bool overwriteExternal = false)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return UiSaveResult.ReadOnly; }
        if (Path is null) { LastError = "No document path is set."; return UiSaveResult.Failed; }
        UiSaveResult result;
        try
        {
            result = SaveCore(Path, overwriteExternal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LastError = exception.Message;
            return UiSaveResult.Failed;
        }
        if (result == UiSaveResult.NoChanges) { Settle(); }
        if (result != UiSaveResult.Saved) { return result; }
        ConflictReason = null;
        IsSourceMissing = false;
        LastError = null;
        lastKey = null;
        lastStepId = null;
        Touch();
        return UiSaveResult.Saved;
    }

    /// <summary>
    /// Compares the file with what the session last read or wrote: a clean document is reloaded, a dirty one or a
    /// deleted file reports a conflict and keeps the content. Reads the file, so call it at a low rate.
    /// </summary>
    public UiExternalChange CheckExternalChange()
    {
        if (Path is null || !TryReadDisk(Path, out var existing)) { return UiExternalChange.None; }
        if (!Differs(existing))
        {
            Settle();
            return UiExternalChange.None;
        }
        if (existing is null)
        {
            ReportConflict(missing: true);
            return UiExternalChange.Deleted;
        }
        if (!IsDirty && TryAdopt(existing)) { return UiExternalChange.Reloaded; }
        ReportConflict(missing: false);
        return UiExternalChange.Conflict;
    }

    /// <summary>Discards edits and history and reads the file again, for example to resolve a conflict.</summary>
    /// <exception cref="IOException">The file cannot be read or is not valid text.</exception>
    public void Reload()
    {
        var path = Path ?? throw new InvalidOperationException("No document path is set.");
        Adopt(File.ReadAllBytes(path));
    }

    UiSaveResult SaveCore(string path, bool overwriteExternal)
    {
        var existing = File.Exists(path) ? File.ReadAllBytes(path) : null;
        var differs = Differs(existing);
        if (differs && !overwriteExternal)
        {
            ReportConflict(missing: existing is null);
            return UiSaveResult.Conflict;
        }
        if (!differs && !IsDirty && existing is not null) { return UiSaveResult.NoChanges; }
        Write(path, missing: existing is null);
        return UiSaveResult.Saved;
    }

    void Write(string path, bool missing)
    {
        var bytes = format.Encode(tree.Source);
        if (missing && savedBytes is not null) { Recreate(path); }
        WriteAtomically(path, bytes);
        savedBytes = bytes;
        savedSource = tree.Source;
    }

    // A deleted source takes its folder and metadata with it; both come back so references keep resolving.
    void Recreate(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        if (savedMeta is not null && !File.Exists(path + ".meta")) { WriteAtomically(path + ".meta", savedMeta); }
    }

    void RememberMeta()
    {
        if (Path is not null && TryReadDisk(Path + ".meta", out var bytes) && bytes is not null) { savedMeta = bytes; }
    }

    static void WriteAtomically(string path, byte[] bytes)
    {
        var temporary = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!,
            "." + System.IO.Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) { File.Delete(temporary); }
        }
    }

    // A file that is locked or unreadable right now counts as unchanged; the next check retries.
    static bool TryReadDisk(string path, out byte[]? bytes)
    {
        try
        {
            bytes = File.Exists(path) ? File.ReadAllBytes(path) : null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            bytes = null;
            return false;
        }
    }

    bool Differs(byte[]? existing)
        => savedBytes is null ? existing is not null : existing is null || !existing.AsSpan().SequenceEqual(savedBytes);

    // The check repeats, so only a new disagreement is announced.
    void ReportConflict(bool missing)
    {
        var reason = missing ? DeletedMessage : ChangedMessage;
        if (ConflictReason == reason) { return; }
        ConflictReason = reason;
        IsSourceMissing = missing;
        Touch();
    }

    // The file holds what the session knows again, such as after a revert outside the editor.
    void Settle()
    {
        if (ConflictReason is null) { return; }
        ConflictReason = null;
        IsSourceMissing = false;
        Touch();
    }

    bool TryAdopt(byte[] bytes)
    {
        try
        {
            Adopt(bytes);
            return true;
        }
        catch (IOException exception)
        {
            LastError = exception.Message;
            return false;
        }
    }

    void Adopt(byte[] bytes)
    {
        var (newFormat, text) = UiFileText.Decode(bytes);
        format = newFormat;
        tree = tree.WithSource(text);
        savedBytes = bytes;
        savedSource = text;
        History.Clear();
        current = null;
        lastKey = null;
        lastStepId = null;
        selection = [.. selection.Where(id => tree.Find(id) is not null)];
        ConflictReason = null;
        IsSourceMissing = false;
        LastError = null;
        RememberMeta();
        Touch();
    }
}
