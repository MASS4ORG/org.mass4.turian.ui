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

    // The <Style src="…"> entries that style the whole panel; NewRenderer keeps the templates' own with the renderer.
    static List<StyleSheet> DocumentSheetsOf(AssetDatabase db, UiComposition composition, Guid documentId) =>
        [.. composition.StyleSheets
            .Where(static sheet => !sheet.TemplatesOnly)
            .Select(sheet => ResolveSheet(db, sheet, documentId))
            .OfType<StyleSheet>()];

    static StyleSheet? ResolveSheet(AssetDatabase db, UiStyleReference sheet, Guid documentId) =>
        ResolveSheetByPath(db, sheet.Owner?.AssetId ?? documentId, sheet.Source);

    static StyleSheet? ResolveSheetByPath(AssetDatabase db, Guid documentId, string src)
    {
        if (string.IsNullOrWhiteSpace(src) || src.StartsWith('{')
            || (db.FindBeside(documentId, src) ?? db.FindByPath(src)) is not { } record)
        {
            return null;
        }

        var asset = new UiStyleSheetAsset { Id = record.AssetId, RelativePath = record.SourceRelativePath };
        return asset.GetContent(db);
    }
}
