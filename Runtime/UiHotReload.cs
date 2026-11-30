using System.Runtime.CompilerServices;
using System.Threading;

namespace Turian.Engine.UI;

/// <summary>
/// Keeps parsed documents, style sheets and fonts current when their source is saved and imported again, and makes
/// panels decode their images again when a texture is. The asset caches are process-wide, so one subscription per
/// database serves every <see cref="UiManager"/>, whether it draws the edited scene or a Play Mode copy of it.
/// </summary>
static class UiHotReload
{
    static readonly ConditionalWeakTable<AssetDatabase, object> Watched = new();
    static int revision;

    /// <summary>Changes whenever a cached document, style sheet or font was replaced, or a texture was imported again.</summary>
    public static int Revision => Volatile.Read(ref revision);

    /// <summary>Starts following <paramref name="database"/>'s reimports; later calls for the same database do nothing.</summary>
    /// <param name="database">The database whose assets the caches were filled from.</param>
    public static void Watch(AssetDatabase database)
    {
        if (Watched.TryGetValue(database, out _))
        {
            return;
        }

        lock (Watched)
        {
            if (Watched.TryGetValue(database, out _))
            {
                return;
            }

            Watched.Add(database, new object());
            database.AssetReimported += id => Reload(database, id);
        }
    }

    // Runs on the importer's thread: only the concurrent caches and the revision counter are touched.
    static void Reload(AssetDatabase database, Guid id)
    {
        if (!database.TryGetAsset(id, out var record) || record is null)
        {
            return;
        }

        var path = record.SourceRelativePath;
        var reloaded = record.AssetTypeName switch
        {
            var type when type == typeof(UiDocumentAsset).FullName =>
                new UiDocumentAsset { Id = id, RelativePath = path }.Reload(database),
            var type when type == typeof(UiStyleSheetAsset).FullName =>
                new UiStyleSheetAsset { Id = id, RelativePath = path }.Reload(database),
            var type when type == typeof(UiFontAsset).FullName =>
                new UiFontAsset { Id = id, RelativePath = path }.Reload(database),
            var type when type == typeof(TextureAsset).FullName => true,
            _ => false,
        };
        if (reloaded)
        {
            Interlocked.Increment(ref revision);
        }
    }
}
