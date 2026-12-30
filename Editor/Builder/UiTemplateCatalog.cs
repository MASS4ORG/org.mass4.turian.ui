using System.Diagnostics;
using System.Linq;

namespace Turian.Editor.UI;

/// <summary>A template another document can instance.</summary>
/// <param name="Name">The template's name.</param>
/// <param name="DocumentId">The asset id of the document that declares it.</param>
/// <param name="Path">The document's absolute path.</param>
/// <param name="Title">The document's file name without extension.</param>
public sealed record UiSharedTemplate(string Name, Guid DocumentId, string Path, string Title);

/// <summary>The templates that the project's saved <c>.ui</c> documents declare.</summary>
/// <param name="database">Lists the project's documents; their metadata files are read when null.</param>
public sealed class UiTemplateCatalog(AssetDatabase? database = null)
{
    readonly Dictionary<string, (DateTime Stamp, long Length, string[] Names)> read = new(StringComparer.Ordinal);
    IReadOnlyList<UiSharedTemplate> templates = [];
    string? scanned;
    long lastScan;

    /// <summary>Minimum time between looks at the project's documents.</summary>
    public TimeSpan ScanInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The templates of a project, by document and name. The list is a new one only when they changed.</summary>
    /// <param name="projectRoot">Absolute project folder.</param>
    public IReadOnlyList<UiSharedTemplate> In(string projectRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        if (scanned == projectRoot && Stopwatch.GetElapsedTime(lastScan) < ScanInterval)
        {
            return templates;
        }

        scanned = projectRoot;
        lastScan = Stopwatch.GetTimestamp();
        var found = Documents(projectRoot)
            .SelectMany(document => NamesIn(document.Path).Select(name =>
                new UiSharedTemplate(name, document.Id, document.Path, Path.GetFileNameWithoutExtension(document.Path))))
            .OrderBy(static t => t.Title, StringComparer.OrdinalIgnoreCase).ThenBy(static t => t.Path, StringComparer.Ordinal)
            .ThenBy(static t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (!found.SequenceEqual(templates))
        {
            templates = found;
        }

        return templates;
    }

    IEnumerable<(Guid Id, string Path)> Documents(string projectRoot)
    {
        if (database?.GetAssetsSnapshot() is { Count: > 0 } records)
        {
            return records.Where(static r => r.SourceRelativePath.EndsWith(".ui", StringComparison.OrdinalIgnoreCase))
                .Select(static r => (r.AssetId, Path.GetFullPath(Path.Combine(r.ProjectRootPath, r.SourceRelativePath))));
        }

        return UiDocumentResolvers.DocumentsUnder(projectRoot);
    }

    // A document that does not parse keeps the templates it can still show; one that cannot be read has none.
    string[] NamesIn(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                read.Remove(path);
                return [];
            }

            if (read.TryGetValue(path, out var known) && known.Stamp == info.LastWriteTimeUtc && known.Length == info.Length)
            {
                return known.Names;
            }

            var tree = UiSourceTree.Parse(UiFileText.Decode(File.ReadAllBytes(path)).Text);
            string[] names = [.. (tree.Root?.Elements ?? []).Where(static e => e.LocalName == "Template")
                .Select(static e => e.Attribute("name")?.Value).OfType<string>().Where(static n => n.Length > 0).Distinct()];
            read[path] = (info.LastWriteTimeUtc, info.Length, names);
            return names;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
