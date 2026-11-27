namespace Turian.Engine.UI;

/// <summary>
/// Asset metadata for a <c>.pss</c> stylesheet. <see cref="GetContent"/> reads the artifact the
/// importer validated and parses it as strict PSS into a Guinevere <see cref="StyleSheet"/>, cached per asset id.
/// </summary>
[TypeId("e33bac6d-8920-535f-9507-bd4c31915c15")]
public sealed class UiStyleSheetAsset : Asset
{
    static readonly ConcurrentDictionary<Guid, StyleSheet> Cache = new();

    /// <summary>
    /// Reads this stylesheet's artifact and returns the parsed <see cref="StyleSheet"/>, or
    /// <c>null</c> when the artifact is missing or unreadable. The result is cached.
    /// </summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    public StyleSheet? GetContent(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        UiHotReload.Watch(database);
        if (Cache.TryGetValue(Id, out var cached))
        {
            return cached;
        }

        var sheet = Read(database);
        if (sheet is not null)
        {
            Cache[Id] = sheet;
        }

        return sheet;
    }

    /// <summary>
    /// Reads the artifact again and replaces the cached stylesheet with it. A sheet that does not parse leaves the
    /// cached one in place.
    /// </summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    /// <returns><c>true</c> when the cache now holds the fresh stylesheet.</returns>
    internal bool Reload(AssetDatabase database)
    {
        var sheet = Read(database);
        if (sheet is null)
        {
            return false;
        }

        Cache[Id] = sheet;
        return true;
    }

    StyleSheet? Read(AssetDatabase database)
    {
        if (!database.TryGetAssetProvider(Id, out var provider) || provider is null)
        {
            return null;
        }

        try
        {
            using var stream = provider.GetAssetStream();
            using var reader = new StreamReader(stream);
            return StyleSheet.Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or FormatException)
        {
            Log.Logger.LogError(ex, "Failed to load stylesheet {AssetId} ({RelativePath})", Id, RelativePath);
            return null;
        }
    }

    /// <summary>Drops the cached stylesheet for <paramref name="assetId"/>.</summary>
    /// <param name="assetId">The stylesheet asset id.</param>
    public static void InvalidateCacheEntry(Guid assetId) => Cache.TryRemove(assetId, out _);

    /// <summary>Clears every cached stylesheet. Call on project unload.</summary>
    public static void ClearCache() => Cache.Clear();

    /// <summary>Loads and parses a <c>.pss</c> file directly from disk. Used by tooling and tests.</summary>
    /// <param name="absolutePath">Absolute path of the <c>.pss</c> file.</param>
    public static StyleSheet LoadContent(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        return StyleSheet.Parse(File.ReadAllText(absolutePath));
    }
}
