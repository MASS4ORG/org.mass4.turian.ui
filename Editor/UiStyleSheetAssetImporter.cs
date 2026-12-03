using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// Importer for <c>.pss</c> stylesheets. Parses the sheet as strict PSS at import time so a malformed selector or
/// rule block fails the import, then stores the source text as the primary artifact for the runtime to re-parse
/// (the parse is cheap and keeps tokens and comments intact for hot-reload diffing).
/// </summary>
public sealed class UiStyleSheetAssetImporter : IAssetImporter
{
    /// <inheritdoc/>
    public int Version => 2;

    /// <inheritdoc/>
    public bool IsValid(string filePath) =>
        !string.IsNullOrWhiteSpace(filePath)
        && Path.GetExtension(filePath).Equals(".pss", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public Asset CreateAsset(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return new UiStyleSheetAsset { RelativePath = filePath };
    }

    /// <summary>
    /// Parses the stylesheet to validate it, then copies the source text as the primary artifact.
    /// A parse failure is logged rather than thrown: the shared import pipeline has no per-asset
    /// isolation, so throwing here would abort the whole project scan. The runtime's
    /// <see cref="UiStyleSheetAsset.GetContent"/> returns <c>null</c> for a sheet that still fails
    /// to parse.
    /// </summary>
    /// <param name="asset">The stylesheet asset metadata.</param>
    /// <param name="sourcePath">Absolute path of the <c>.pss</c> file.</param>
    /// <param name="importDirectory">Absolute path of the asset's import directory.</param>
    /// <returns>The single copied artifact name.</returns>
    public IReadOnlyList<string> ImportToCache(Asset asset, string sourcePath, string importDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(importDirectory);

        try
        {
            _ = StyleSheet.Parse(File.ReadAllText(sourcePath));
        }
        catch (FormatException ex)
        {
            Log.Logger.LogError(ex, "Stylesheet {Path} is malformed; it will not apply at runtime", sourcePath);
        }

        return IAssetImporter.CopySourceToCache(sourcePath, importDirectory);
    }

    /// <summary>
    /// Registers every font file the sheet's <c>font-family</c> declarations name as an asset, so the stylesheet
    /// depends on it. Paths are project-relative, as the runtime resolves them.
    /// </summary>
    /// <param name="parentAssetId">The stylesheet's asset id.</param>
    /// <param name="filePath">Absolute path of the <c>.pss</c> file.</param>
    /// <param name="context">The pipeline, used to bind referenced files to their asset ids.</param>
    public IEnumerable<Asset> CreateChildAssets(Guid parentAssetId, string filePath, IAssetImportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        StyleSheet sheet;
        try
        {
            sheet = StyleSheet.Parse(File.ReadAllText(filePath));
        }
        catch (Exception ex) when (ex is FormatException or IOException)
        {
            return [];
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? string.Empty;
        var projectRoot = UiAssetPaths.ProjectRoot(directory);
        var fonts = sheet.Rules
            .Select(static rule => rule.Declarations.GetValueOrDefault("font-family")?.Trim().Trim('"', '\''))
            .Where(static family => !string.IsNullOrEmpty(family) && UiAssetPaths.LooksLikeFile(family))
            .Distinct(StringComparer.Ordinal);
        foreach (var family in fonts)
        {
            if (UiAssetPaths.Resolve(family!, directory, projectRoot, documentFirst: false) is { } absolute)
            {
                context.EnsureAsset(absolute);
            }
        }

        return [];
    }
}
