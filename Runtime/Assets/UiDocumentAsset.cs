namespace Turian.Engine.UI;

/// <summary>
/// Asset metadata for a <c>.ui</c> document. <see cref="GetContent"/> reads the artifact the
/// importer baked — normalised <see cref="UiDocument"/> JSON — and deserialises it, skipping the
/// XML parse at runtime. The parsed document is cached per asset id.
/// </summary>
[TypeId("09f19ed0-d67e-5c23-ae3c-f5aa84f9ac45")]
public sealed class UiDocumentAsset : Asset
{
    static readonly ConcurrentDictionary<Guid, UiDocument> Cache = new();

    /// <summary>
    /// Reads this document's baked artifact and returns the parsed <see cref="UiDocument"/>, or
    /// <c>null</c> when the artifact is missing or unreadable. The result is cached — callers must
    /// not mutate it.
    /// </summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    public UiDocument? GetContent(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        UiHotReload.Watch(database);
        if (Cache.TryGetValue(Id, out var cached))
        {
            return cached;
        }

        var document = Read(database);
        if (document is not null)
        {
            Cache[Id] = document;
        }

        return document;
    }

    /// <summary>
    /// Reads the artifact again and replaces the cached document with it. A document that does not parse leaves the
    /// cached one in place.
    /// </summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    /// <returns><c>true</c> when the cache now holds the fresh document.</returns>
    internal bool Reload(AssetDatabase database)
    {
        var document = Read(database);
        if (document is null)
        {
            return false;
        }

        Cache[Id] = document;
        return true;
    }

    UiDocument? Read(AssetDatabase database)
    {
        if (!database.TryGetAssetProvider(Id, out var provider) || provider is null)
        {
            return null;
        }

        try
        {
            using var stream = provider.GetAssetStream();
            using var reader = new StreamReader(stream);
            return ParseText(reader.ReadToEnd(), RelativePath);
        }
        catch (Exception ex) when (ex is IOException or UiParseException or JsonException)
        {
            Log.Logger.LogError(ex, "Failed to load UI document asset {AssetId} ({RelativePath})", Id, RelativePath);
            return null;
        }
    }

    /// <summary>Drops the cached document for <paramref name="assetId"/>, forcing a reload on next access.</summary>
    /// <param name="assetId">The document asset id.</param>
    public static void InvalidateCacheEntry(Guid assetId) => Cache.TryRemove(assetId, out _);

    /// <summary>Clears every cached document. Call on project unload.</summary>
    public static void ClearCache() => Cache.Clear();

    /// <summary>
    /// Loads and parses a <c>.ui</c> or baked <c>.amui</c> file directly from disk, bypassing the
    /// asset database. Used by tooling and tests.
    /// </summary>
    /// <param name="absolutePath">Absolute path of the <c>.ui</c> / <c>.amui</c> file.</param>
    public static UiDocument LoadContent(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        return ParseText(File.ReadAllText(absolutePath), absolutePath);
    }

    /// <summary>Parses document text as baked JSON when it looks like JSON, otherwise as <c>.ui</c> XML.</summary>
    /// <param name="text">The document text.</param>
    /// <param name="sourcePath">Path recorded for diagnostics, or <c>null</c>.</param>
    public static UiDocument ParseText(string text, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimStart();
        return trimmed.StartsWith('{')
            ? UiDocument.FromJson(text)
            : UiXmlParser.Parse(text, sourcePath);
    }
}
