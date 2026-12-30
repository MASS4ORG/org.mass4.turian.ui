[assembly: UiPresenterFactory(typeof(Turian.Engine.UI.UiManagerFactory))]

namespace Turian.Engine.UI;

/// <summary>
/// Gives hosts a <see cref="UiManager"/> without naming it, and renders single documents for previews.
/// </summary>
public sealed class UiManagerFactory : IUiPresenterFactory
{
    /// <inheritdoc/>
    public IUiPresenter Create(Vulkan vulkan, IInputSource? input, IServiceProvider? services) =>
        new UiManager(vulkan, input, services);

    /// <summary>Renders a UI document to a PNG without a scene or graphics device.</summary>
    /// <param name="documentPath">The document file.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <param name="dataJson">Optional JSON object bound as the document's data.</param>
    /// <param name="projectRoot">
    /// The project folder that project-relative references start from, or <c>null</c> to use the parent of the
    /// document's nearest <c>Assets</c> folder.
    /// </param>
    /// <returns>The PNG bytes.</returns>
    public byte[] RenderPng(string documentPath, int width, int height, string? dataJson, string? projectRoot = null)
    {
        var path = Path.GetFullPath(documentPath);
        var document = UiXmlParser.Parse(File.ReadAllText(path));
        var baseDir = Path.GetDirectoryName(path)!;
        var root = projectRoot is null ? UiAssetPaths.ProjectRoot(baseDir) : Path.GetFullPath(projectRoot);

        var renderer = new UiRenderer(document)
        {
            ImageResolver = new UiImageResolver(null, root, baseDir).Resolve,
            FontResolver = new UiFontResolver(null, root, baseDir).Resolve,
            DocumentResolver = UiDocumentResolvers.ForFiles(baseDir, root),
        };
        foreach (var reference in renderer.Composition.StyleSheets)
        {
            var (owner, source) = reference;
            var directory = Path.GetDirectoryName(owner?.Path) ?? baseDir;
            if (UiAssetPaths.Resolve(source, directory, root, documentFirst: true) is { } stylesheet)
            {
                renderer.AddStyleSheet(reference, UiStyleSheetAsset.LoadContent(stylesheet));
            }
            else
            {
                Log.Logger.LogWarning("Stylesheet not found: {Path}", source);
            }
        }

        if (!string.IsNullOrEmpty(dataJson))
        {
            renderer.Bind(ToDictionary(dataJson));
        }

        return UiImageRenderer.RenderPng(
            gui => DrawFullSize(renderer, gui, width, height), width, height, background: new SKColor(12, 14, 20));
    }

    // The runtime draws a panel in a node of exactly the surface's size, out of flow; a bare Gui root is not that size.
    static void DrawFullSize(UiRenderer renderer, Gui gui, int width, int height) =>
        UiManager.DrawLayer(gui, Guid.Empty, renderer.Render, new Vector2(width, height), 0);

    /// <summary>Parses a JSON object into nested dictionaries and lists for binding.</summary>
    static Dictionary<string, object?> ToDictionary(string json)
    {
        using var document = JsonDocument.Parse(json);
        return (Dictionary<string, object?>)Convert(document.RootElement)!;

        static object? Convert(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(static p => p.Name, static p => Convert(p.Value)),
            JsonValueKind.Array => element.EnumerateArray().Select(Convert).ToList(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out var integer) ? integer : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }
}
