using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>
    /// Writes atomically. Refuses with <see cref="UiSaveResult.Conflict"/> when the file changed on disk unless
    /// <paramref name="overwriteExternal"/> is set; a failed write keeps the document dirty and an unchanged document
    /// writes nothing.
    /// </summary>
    public UiSaveResult Save(bool overwriteExternal = false)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return UiSaveResult.ReadOnly; }
        if (Path is null) { LastError = "No document path is set."; return UiSaveResult.Failed; }
        try
        {
            var result = SaveCore(Path, overwriteExternal);
            if (result != UiSaveResult.Saved) { return result; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LastError = exception.Message;
            return UiSaveResult.Failed;
        }
        HasConflict = false;
        LastError = null;
        lastKey = null;
        Touch();
        return UiSaveResult.Saved;
    }

    /// <summary>
    /// Compares the file with what the session last read or wrote: a clean document is reloaded, a dirty one
    /// reports a conflict and keeps its edits. Reads the file, so call it on focus or at a low rate.
    /// </summary>
    public UiExternalChange CheckExternalChange()
    {
        if (Path is null || !TryReadDisk(Path, out var existing) || !Differs(existing)) { return UiExternalChange.None; }
        if (existing is null)
        {
            HasConflict = true;
            LastError = "The file was deleted on disk.";
            return UiExternalChange.Deleted;
        }
        if (!IsDirty && TryAdopt(existing)) { return UiExternalChange.Reloaded; }
        HasConflict = true;
        LastError ??= "The file changed on disk.";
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
        if (!overwriteExternal && Differs(existing))
        {
            HasConflict = true;
            LastError = "The file changed on disk. Reload it or overwrite it.";
            return UiSaveResult.Conflict;
        }
        if (!IsDirty && existing is not null) { return UiSaveResult.NoChanges; }
        var bytes = format.Encode(tree.Source);
        WriteAtomically(path, bytes);
        savedBytes = bytes;
        savedSource = tree.Source;
        return UiSaveResult.Saved;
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
        undo.Clear();
        redo.Clear();
        lastKey = null;
        selection = [.. selection.Where(id => tree.Find(id) is not null)];
        HasConflict = false;
        LastError = null;
        Touch();
    }
}
