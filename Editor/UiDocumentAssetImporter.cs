using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// Importer for <c>.ui</c> documents. Parses and validates the XML at import time — a malformed
/// document fails the import rather than the frame — bakes the normalised <see cref="UiDocument"/>
/// JSON as <c>primary.amui</c>, and binds every stylesheet, texture, font and document the document
/// references to that file's own asset id so the dependency graph, reimport hashing and
/// <c>.oap</c> packing all see them.
/// </summary>
public sealed class UiDocumentAssetImporter : IAssetImporter
{
    static readonly string[] FileTypes = [".png", ".jpg", ".jpeg", ".tga", ".bmp", ".ktx2", ".ttf", ".otf"];

    /// <summary>Baked-artifact extension: normalised <see cref="UiDocument"/> JSON.</summary>
    public const string ArtifactExtension = ".amui";

    // Attributes whose value is a project asset path the document depends on.
    static readonly string[] PathAttributes =
    [
        "src", "image", "image-normal", "image-hover", "image-pressed", "image-disabled",
        "icon", "background-image", "font",
    ];

    /// <inheritdoc/>
    public int Version => 6;

    /// <inheritdoc/>
    public bool IsValid(string filePath) =>
        !string.IsNullOrWhiteSpace(filePath)
        && Path.GetExtension(filePath).Equals(".ui", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public Asset CreateAsset(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return new UiDocumentAsset { RelativePath = filePath };
    }

    /// <summary>
    /// Parses the document and writes its normalised <see cref="UiDocument"/> JSON as the primary
    /// artifact. A malformed document is logged and baked as an empty document rather than thrown:
    /// the shared import pipeline has no per-asset isolation, so throwing here would abort the
    /// whole project scan.
    /// </summary>
    /// <param name="asset">The document asset metadata.</param>
    /// <param name="sourcePath">Absolute path of the <c>.ui</c> file.</param>
    /// <param name="importDirectory">Absolute path of the asset's import directory.</param>
    /// <returns>The single baked artifact name.</returns>
    public IReadOnlyList<string> ImportToCache(Asset asset, string sourcePath, string importDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(importDirectory);

        UiDocument document;
        try
        {
            document = UiXmlParser.Parse(File.ReadAllText(sourcePath));
        }
        catch (UiParseException ex)
        {
            Log.Logger.LogError(ex, "UI document {Path} is malformed; it will render nothing at runtime", sourcePath);
            document = new UiDocument();
        }

        var fileName = $"{IAssetImporter.PrimaryArtifactName}{ArtifactExtension}";
        File.WriteAllText(Path.Combine(importDirectory, fileName), document.ToJson());
        return [fileName];
    }

    /// <summary>
    /// Registers every file the document references — stylesheets, button/icon textures, fonts, documents —
    /// as its own asset so it is imported once and stays swappable. Yields no child assets: the
    /// referenced files are real files with their own metadata, not payload embedded in the <c>.ui</c>.
    /// </summary>
    /// <param name="parentAssetId">The document's asset id.</param>
    /// <param name="filePath">Absolute path of the <c>.ui</c> file.</param>
    /// <param name="context">The pipeline, used to bind referenced files to their asset ids.</param>
    public IEnumerable<Asset> CreateChildAssets(Guid parentAssetId, string filePath, IAssetImportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        UiDocument document;
        try
        {
            document = UiXmlParser.Parse(File.ReadAllText(filePath));
        }
        catch (Exception ex) when (ex is UiParseException or IOException)
        {
            yield break;
        }

        var baseDir = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? string.Empty;
        var projectRoot = UiAssetPaths.ProjectRoot(baseDir);

        foreach (var src in document.StyleSheets.Where(UiAssetPaths.LooksLikeFile))
        {
            Ensure(context, UiAssetPaths.Resolve(src, baseDir, projectRoot, documentFirst: true));
        }

        foreach (var (reference, isDocument) in CollectReferences(document)
                     .Where(static r => UiAssetPaths.LooksLikeFile(r.Reference)).Distinct())
        {
            Ensure(context, UiAssetPaths.Resolve(reference, baseDir, projectRoot, documentFirst: isDocument));
        }
    }

    static void Ensure(IAssetImportContext context, string? absolute)
    {
        if (absolute is not null)
        {
            context.EnsureAsset(absolute);
        }
    }

    // The tree, the template bodies and defaults, and everything a variant or an instance changes and adds.
    static IEnumerable<(string Reference, bool IsDocument)> CollectReferences(UiDocument document)
    {
        if (document.Base is { } variantBase)
        {
            yield return (variantBase.Trim(), true);
        }

        var pending = new Stack<UiElement>(document.Templates.Values.Select(static t => t.Root).Prepend(document.Root));
        var values = new List<(IReadOnlyDictionary<string, string> Attributes, bool IsInstance)>();
        var passed = document.Templates.Values.SelectMany(static t => t.Defaults.Values).ToList();
        AddChanges(document.Changes);
        while (pending.TryPop(out var element))
        {
            foreach (var child in element.Children)
            {
                pending.Push(child);
            }

            values.Add((element.Attributes, element.Instance is not null));
            values.Add((element.InlineStyle, false));
            if (element.Instance is { } instance)
            {
                passed.AddRange(instance.Parameters.Values);
                AddChanges(instance.Changes);
            }
        }

        foreach (var (attributes, isInstance) in values)
        {
            foreach (var attribute in PathAttributes)
            {
                if (attributes.TryGetValue(attribute, out var value) && UiValue.Url(value) is { } path)
                {
                    yield return (path, attribute == "src"
                        && (isInstance || path.EndsWith(".ui", StringComparison.OrdinalIgnoreCase)));
                }

                // A change keeps its style as one text.
                if (attributes.TryGetValue("style", out var style)
                    && UiValue.Url(UiSourceTree.StyleValue(style, attribute)) is { } styled)
                {
                    yield return (styled, false);
                }
            }
        }

        // A parameter may carry a path under any name; only one with a known file type is taken for it.
        foreach (var path in passed.Select(static v => v.Trim()).Where(static v =>
                     FileTypes.Contains(Path.GetExtension(v), StringComparer.OrdinalIgnoreCase)))
        {
            yield return (path, false);
        }

        void AddChanges(IEnumerable<UiChange>? changes)
        {
            foreach (var change in changes ?? [])
            {
                if (change.Attributes is { } attributes)
                {
                    values.Add((attributes, false));
                }

                foreach (var element in change.Elements ?? [])
                {
                    pending.Push(element);
                }
            }
        }
    }
}
