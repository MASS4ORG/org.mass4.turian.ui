using System.Linq;

namespace Turian.Editor.UI;

/// <summary>Where a <c>&lt;Style src&gt;</c> reference resolved to, and the file state identifying its content.</summary>
/// <param name="Source">The <c>src</c> as written.</param>
/// <param name="Path">Absolute file, or null when no candidate exists.</param>
/// <param name="CaseDiffers">Whether the file was found only by ignoring case.</param>
/// <param name="Stamp">Last write time of the file, or the default value when it was not found.</param>
/// <param name="Length">Size of the file in bytes, or zero when it was not found.</param>
public readonly record struct UiSheetLocation(
    string Source, string? Path, bool CaseDiffers, DateTime Stamp, long Length)
{
    /// <summary>Whether a file was found.</summary>
    public bool Found => Path is not null;
}

/// <summary>
/// Resolves <c>&lt;Style src&gt;</c> the way the runtime's asset lookup does: first relative to the document's own
/// project path, then relative to the project root, comparing paths case-insensitively and without normalizing
/// <c>.</c> or <c>..</c> segments.
/// </summary>
public static class UiSheetLocator
{
    /// <summary>Resolves one reference.</summary>
    /// <param name="projectRoot">Absolute project folder.</param>
    /// <param name="documentDirectory">Absolute folder of the <c>.ui</c> file.</param>
    /// <param name="source">The <c>src</c> attribute value.</param>
    public static UiSheetLocation Locate(string projectRoot, string documentDirectory, string source)
    {
        var baseDirectory = Path.GetRelativePath(projectRoot, documentDirectory).Replace('\\', '/');
        var normalized = source.Trim().Replace('\\', '/');
        var candidates = new[]
        {
            baseDirectory is "." or "" ? normalized : $"{baseDirectory}/{normalized}",
            normalized,
        };
        foreach (var candidate in candidates)
        {
            if (Find(projectRoot, candidate, out var differs) is { } path)
            {
                var info = new FileInfo(path);
                return new UiSheetLocation(source, path, differs, info.LastWriteTimeUtc, info.Length);
            }
        }

        return new UiSheetLocation(source, null, false, default, 0);
    }

    static string? Find(string root, string relative, out bool differs)
    {
        differs = false;
        var current = root;
        var segments = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            var isFile = i == segments.Length - 1;
            if (segments[i] is "." or "..")
            {
                return null;
            }

            var match = FindEntry(current, segments[i], isFile, out var caseDiffers);
            if (match is null)
            {
                return null;
            }

            differs |= caseDiffers;
            current = match;
        }

        return segments.Length > 0 && File.Exists(current) ? current : null;
    }

    static string? FindEntry(string directory, string name, bool file, out bool caseDiffers)
    {
        caseDiffers = false;
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var entries = file ? Directory.EnumerateFiles(directory) : Directory.EnumerateDirectories(directory);
        var match = entries.FirstOrDefault(entry => string.Equals(Path.GetFileName(entry), name,
            StringComparison.Ordinal));
        if (match is not null)
        {
            return match;
        }

        match = entries.FirstOrDefault(entry => string.Equals(Path.GetFileName(entry), name,
            StringComparison.OrdinalIgnoreCase));
        caseDiffers = match is not null;
        return match;
    }
}
