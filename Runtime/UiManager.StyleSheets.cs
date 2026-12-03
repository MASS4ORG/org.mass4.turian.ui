namespace Turian.Engine.UI;

public sealed partial class UiManager
{
    // Changes whenever the document's references or controller change, or an asset was reloaded: the panel needs a new
    // renderer. The sheets a component or controller lists are not part of it, see SyncStyleSheets.
    static string BuildKeyFor(UiDocument document) =>
        string.Join(',', document.StyleSheets) + '|' + (document.ControllerType ?? string.Empty)
        + '|' + UiHotReload.Revision;

    static IEnumerable<AssetReference<UiStyleSheetAsset>> ListedSheets(CachedRenderer cached) =>
        cached.Panel.StyleSheets.Concat(cached.Controller?.StyleSheets ?? []).Where(static r => !r.IsEmpty);

    // Swaps the renderer's sheets in place when the panel or its controller lists other ones, so the renderer, the
    // controller binding and the control state, focus and scroll positions all stay.
    static void SyncStyleSheets(CachedRenderer cached, AssetDatabase db)
    {
        var key = string.Join(',', ListedSheets(cached).Select(static r => r.AssetId));
        if (key == cached.SheetKey)
        {
            return;
        }

        cached.SheetKey = key;
        var sheets = cached.Renderer.StyleSheets;
        sheets.Clear();

        // The document's own sheets first, then the component's, then the controller's: the last one wins.
        var listed = ListedSheets(cached).Select(reference => reference.Resolve(db)?.GetContent(db))
            .OfType<StyleSheet>();
        foreach (var sheet in cached.DocumentSheets.Concat(listed))
        {
            sheets.Add(sheet);
        }
    }

    // The <Style src="…"> entries, resolved relative to the document's own project path.
    static List<StyleSheet> DocumentSheetsOf(AssetDatabase db, UiDocument document, string documentPath)
    {
        var baseDir = Path.GetDirectoryName(documentPath)?.Replace('\\', '/') ?? string.Empty;
        return [.. document.StyleSheets.Select(src => ResolveSheetByPath(db, baseDir, src)).OfType<StyleSheet>()];
    }

    static StyleSheet? ResolveSheetByPath(AssetDatabase db, string baseDir, string src)
    {
        if (string.IsNullOrWhiteSpace(src) || src.StartsWith('{'))
        {
            return null;
        }

        // <Style src> is accepted both relative to the .ui file and relative to the project root.
        var candidates = new[]
        {
            (baseDir.Length == 0 ? src : $"{baseDir}/{src}").Replace('\\', '/'),
            src.Replace('\\', '/'),
        };

        var snapshot = db.GetAssetsSnapshot();
        foreach (var relative in candidates)
        {
            var record = snapshot.FirstOrDefault(r =>
                string.Equals(r.SourceRelativePath.Replace('\\', '/'), relative, StringComparison.OrdinalIgnoreCase));
            if (record is null)
            {
                continue;
            }

            var asset = new UiStyleSheetAsset { Id = record.AssetId, RelativePath = record.SourceRelativePath };
            return asset.GetContent(db);
        }

        return null;
    }
}
