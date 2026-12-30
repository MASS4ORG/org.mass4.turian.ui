namespace Turian.Engine.UI;

/// <summary>A document another one refers to, with what identifies it for further references.</summary>
/// <param name="Document">The parsed document. Callers must not mutate it.</param>
/// <param name="AssetId">The document's asset id, or <see cref="Guid.Empty"/> when it is only known as a file.</param>
/// <param name="Path">The absolute source file, or null in a built game.</param>
public sealed record UiDocumentReference(UiDocument Document, Guid AssetId, string? Path)
{
    // Turns a path written in this document into one the image and font resolvers find, or null to keep it.
    internal Func<string, string?>? Beside { get; init; }

    /// <summary>What tells this document apart from others, for cycle detection.</summary>
    internal string Key => AssetId != Guid.Empty ? AssetId.ToString("N") : Path ?? string.Empty;
}

/// <summary>
/// Loads the document a <c>src</c> or <c>base</c> attribute names: an <c>asset://&lt;guid&gt;</c> or a path beside the
/// referring document or from the project root. <paramref name="from"/> is null for the document being drawn.
/// </summary>
/// <returns>The document, or null when there is none or it does not parse.</returns>
public delegate UiDocumentReference? UiDocumentResolver(string reference, UiDocumentReference? from);

/// <summary>The resolvers of the runtime, which reads imported assets, and of tools, which read source files.</summary>
public static class UiDocumentResolvers
{
    const string assetScheme = "asset://";

    /// <summary>Resolves against the asset database, as a running game does.</summary>
    /// <param name="database">The database holding the documents.</param>
    /// <param name="documentId">The asset id of the document being drawn.</param>
    public static UiDocumentResolver ForAssets(AssetDatabase database, Guid documentId)
    {
        ArgumentNullException.ThrowIfNull(database);
        return (reference, from) =>
        {
            AssetRecord? record;
            if (AssetId(reference) is { } id)
            {
                database.TryGetAsset(id, out record);
            }
            else
            {
                var path = reference.Trim().Replace('\\', '/');
                record = database.FindBeside(from?.AssetId ?? documentId, path) ?? database.FindByPath(path);
            }

            if (record is null)
            {
                return null;
            }

            var asset = new UiDocumentAsset { Id = record.AssetId, RelativePath = record.SourceRelativePath };
            return asset.GetContent(database) is { } document
                ? new UiDocumentReference(document, record.AssetId,
                    database.Content is null ? Path.Combine(record.ProjectRootPath, record.SourceRelativePath) : null)
                {
                    Beside = path => database.FindBeside(record.AssetId, path.Replace('\\', '/'))?.SourceRelativePath,
                }
                : null;
        };
    }

    /// <summary>
    /// Resolves against source files, read again on every call. An <c>asset://</c> id is looked up in
    /// <paramref name="database"/>, else in the <c>.meta</c> files under the project.
    /// </summary>
    /// <param name="documentDirectory">Absolute folder of the document being drawn.</param>
    /// <param name="projectRoot">Absolute project folder.</param>
    /// <param name="database">The project's asset database, or null without one.</param>
    public static UiDocumentResolver ForFiles(string documentDirectory, string projectRoot,
        AssetDatabase? database = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        // A tool retries a broken document while waiting for it to be fixed, so it is logged once.
        var reported = new HashSet<string>(StringComparer.Ordinal);
        return (reference, from) =>
        {
            var id = AssetId(reference);
            var path = id is { } asset
                ? FileOf(database, projectRoot, asset)
                : UiAssetPaths.Resolve(reference, Path.GetDirectoryName(from?.Path) ?? documentDirectory,
                    projectRoot, documentFirst: true);
            if (path is null)
            {
                return null;
            }

            try
            {
                return new UiDocumentReference(UiDocumentAsset.LoadContent(path), id ?? Guid.Empty, path)
                {
                    Beside = relative => FileBeside(path, relative),
                };
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or UiParseException or JsonException or ArgumentException)
            {
                if (reported.Add(path))
                {
                    Log.Logger.LogError(exception, "Referenced UI document {Path} cannot be read", path);
                }

                return null;
            }
        };
    }

    static string? FileBeside(string document, string reference)
    {
        if (reference.Contains("://", StringComparison.Ordinal) || Path.IsPathRooted(reference))
        {
            return null;
        }

        var file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(document)!, reference.Replace('\\', '/')));
        return File.Exists(file) ? file : null;
    }

    static Guid? AssetId(string reference) =>
        reference.StartsWith(assetScheme, StringComparison.OrdinalIgnoreCase)
        && Guid.TryParse(reference.AsSpan(assetScheme.Length), out var id)
            ? id
            : null;

    static string? FileOf(AssetDatabase? database, string projectRoot, Guid id)
    {
        if (database is not null && database.TryGetAsset(id, out var record) && record is not null)
        {
            var path = Path.Combine(record.ProjectRootPath, record.SourceRelativePath);
            return File.Exists(path) ? path : null;
        }

        // shortcut: scans every document's meta file per lookup, index them when a project has thousands.
        return DocumentsUnder(projectRoot).FirstOrDefault(document => document.Id == id).Path;
    }

    /// <summary>
    /// The documents under a project's <c>Assets</c> folder with the asset id their metadata gives them.
    /// </summary>
    /// <param name="projectRoot">Absolute project folder.</param>
    public static IEnumerable<(Guid Id, string Path)> DocumentsUnder(string projectRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectRoot);
        var assets = Path.Combine(projectRoot, "Assets");
        var root = Directory.Exists(assets) ? assets : projectRoot;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var meta in Directory.EnumerateFiles(root, "*.ui.meta", options))
        {
            var source = meta[..^".meta".Length];
            if (MetaId(meta) is { } id && File.Exists(source))
            {
                yield return (id, source);
            }
        }
    }

    static Guid? MetaId(string meta)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(meta));
            return document.RootElement.TryGetProperty("Id", out var value) && value.TryGetGuid(out var id) ? id : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
                                              or InvalidOperationException)
        {
            return null;
        }
    }
}
