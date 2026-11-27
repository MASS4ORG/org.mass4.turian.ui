namespace Turian.Engine.UI;

/// <summary>
/// Asset metadata for a UI font (<c>.ttf</c> / <c>.otf</c>). <see cref="GetContent"/> reads the
/// imported file and loads it as a Guinevere <see cref="Font"/> at a default size; callers set the
/// point size with <see cref="Font.WithSize"/>. Loaded faces are cached per asset id.
/// </summary>
[TypeId("8fb85601-cb69-5917-9351-91dea84247b0")]
public sealed class UiFontAsset : Asset
{
    static readonly ConcurrentDictionary<Guid, Font> Cache = new();

    /// <summary>Reads this font's artifact and returns a base <see cref="Font"/>, or <c>null</c>.</summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    public Font? GetContent(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        UiHotReload.Watch(database);
        if (Cache.TryGetValue(Id, out var cached))
        {
            return cached;
        }

        var font = Read(database);
        if (font is not null)
        {
            Cache[Id] = font;
        }

        return font;
    }

    /// <summary>
    /// Reads the artifact again and replaces the cached face with it. A file that is not a font leaves the cached
    /// face in place.
    /// </summary>
    /// <param name="database">The asset database the asset is registered in.</param>
    /// <returns><c>true</c> when the cache now holds the fresh face.</returns>
    internal bool Reload(AssetDatabase database)
    {
        var font = Read(database);
        if (font is null)
        {
            return false;
        }

        Cache[Id] = font;
        return true;
    }

    Font? Read(AssetDatabase database)
    {
        if (!database.TryGetAssetProvider(Id, out var provider) || provider is null)
        {
            return null;
        }

        try
        {
            using var stream = provider.GetAssetStream();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            buffer.Position = 0;
            return Font.FromStream(buffer);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            Log.Logger.LogError(ex, "Failed to load UI font asset {AssetId} ({RelativePath})", Id, RelativePath);
            return null;
        }
    }

    /// <summary>Drops the cached font for <paramref name="assetId"/>.</summary>
    /// <param name="assetId">The font asset id.</param>
    public static void InvalidateCacheEntry(Guid assetId) => Cache.TryRemove(assetId, out _);

    /// <summary>Clears every cached font. Call on project unload.</summary>
    public static void ClearCache() => Cache.Clear();

    /// <summary>Loads a font file directly from disk. Used by tooling and tests.</summary>
    /// <param name="absolutePath">Absolute path of the <c>.ttf</c> / <c>.otf</c> file.</param>
    public static Font LoadContent(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        return Font.FromFile(absolutePath);
    }
}
