using System.Linq;
using System.Text.Json;

namespace Turian.Editor.UI;

/// <summary>
/// What the builder remembers about one document between sessions: the preview size and zoom, which hierarchy rows are
/// collapsed, the selection (by <see cref="UiNodePath"/>, since node ids belong to one session) and the preview data.
/// It lives in the project's per-user workspace state, never in the document or a committed project file.
/// </summary>
public sealed class UiDocumentView
{
    /// <summary>Preview width in pixels.</summary>
    public int Width { get; set; } = UiViewSizes.Presets[UiViewSizes.DefaultPreset].Width;

    /// <summary>Preview height in pixels.</summary>
    public int Height { get; set; } = UiViewSizes.Presets[UiViewSizes.DefaultPreset].Height;

    /// <summary>Canvas scale: 0 fits the preview into the canvas, anything else is a fixed factor.</summary>
    public float Zoom { get; set; }

    /// <summary>Horizontal offset of the preview from its centered place, in screen pixels; zero while fitting.</summary>
    public float PanX { get; set; }

    /// <summary>Vertical offset of the preview from its centered place, in screen pixels; zero while fitting.</summary>
    public float PanY { get; set; }

    /// <summary>Whether the canvas shows rulers along its top and left edges.</summary>
    public bool RulersVisible { get; set; } = true;

    /// <summary>Whether the canvas draws padding, margin and gap bands of the selected and hovered elements.</summary>
    public bool LayoutOverlays { get; set; } = true;

    /// <summary>The guides placed on the canvas, in preview pixels.</summary>
    public List<UiGuide> Guides { get; set; } = [];

    /// <summary>Paths of the hierarchy rows the user collapsed; every other row is open.</summary>
    public List<string> Collapsed { get; set; } = [];

    /// <summary>Paths of the selected elements, the active one last.</summary>
    public List<string> Selected { get; set; } = [];

    /// <summary>The preview data as JSON text.</summary>
    public string Data { get; set; } = string.Empty;
}

/// <summary>Makes a stored view safe to apply, since the file can be edited by hand or by another version.</summary>
static class UiDocumentViews
{
    public static float CleanZoom(float zoom) =>
        float.IsFinite(zoom) && zoom > 0.001f ? Math.Clamp(zoom, UiViewSizes.MinZoom, UiViewSizes.MaxZoom) : 0f;

    public static UiDocumentView Clean(UiDocumentView view)
    {
        var zoom = CleanZoom(view.Zoom);
        return new()
        {
            Width = view.Width,
            Height = view.Height,
            Zoom = zoom,
            PanX = zoom > 0f ? Finite(view.PanX) : 0f,
            PanY = zoom > 0f ? Finite(view.PanY) : 0f,
            RulersVisible = view.RulersVisible,
            LayoutOverlays = view.LayoutOverlays,
            Guides = [.. (view.Guides ?? []).Where(static guide => float.IsFinite(guide.Position))],
            Collapsed = [.. (view.Collapsed ?? []).Where(static path => path is not null)],
            Selected = [.. (view.Selected ?? []).Where(static path => path is not null)],
            Data = view.Data ?? string.Empty,
        };
    }

    static float Finite(float value) => float.IsFinite(value) ? value : 0f;
}

/// <summary>The preview size presets and canvas zoom steps the toolbar cycles through.</summary>
public static class UiViewSizes
{
    /// <summary>Index of the preset a new document opens with.</summary>
    public const int DefaultPreset = 1;

    /// <summary>The preview sizes: desktop, laptop, small window, and a phone in both orientations.</summary>
    public static readonly (int Width, int Height)[] Presets =
        [(1920, 1080), (1280, 720), (800, 600), (390, 844), (844, 390)];

    /// <summary>The canvas scales: fit to the canvas, then fixed factors.</summary>
    public static readonly float[] ZoomSteps = [0f, 0.5f, 1f, 2f];

    /// <summary>The smallest fixed canvas scale.</summary>
    public const float MinZoom = 0.1f;

    /// <summary>The largest fixed canvas scale.</summary>
    public const float MaxZoom = 8f;

    /// <summary>A canvas scale multiplied by a factor and kept within <see cref="MinZoom"/> and <see cref="MaxZoom"/>.</summary>
    /// <param name="scale">The current scale in screen pixels per preview pixel.</param>
    /// <param name="factor">The multiplier, above one to zoom in.</param>
    public static float Scaled(float scale, float factor) => Math.Clamp(scale * factor, MinZoom, MaxZoom);

    /// <summary>The preset after the one matching a size; a size that is no preset moves to the first.</summary>
    /// <param name="width">Current width.</param>
    /// <param name="height">Current height.</param>
    public static (int Width, int Height) NextPreset(int width, int height)
    {
        var index = Array.IndexOf(Presets, (width, height));
        return Presets[(index + 1) % Presets.Length];
    }

    /// <summary>The zoom step after a scale; a scale that is no step moves to fit.</summary>
    /// <param name="zoom">Current scale, 0 for fit.</param>
    public static float NextZoom(float zoom)
    {
        var index = Array.FindIndex(ZoomSteps, step => Math.Abs(step - zoom) < 0.001f);
        return ZoomSteps[(index + 1) % ZoomSteps.Length];
    }

    /// <summary>The label of a zoom scale.</summary>
    /// <param name="zoom">Scale, 0 for fit.</param>
    public static string ZoomLabel(float zoom) => zoom < 0.001f ? "Fit" : $"{zoom * 100f:0}%";
}

/// <summary>
/// A stable address of an element: the tag and the position among same-named siblings at each level, such as
/// <c>/UI[0]/VisualElement[0]/Button[1]</c>. Unlike <see cref="UiNodeId"/> it survives closing the document.
/// </summary>
public static class UiNodePath
{
    /// <summary>The path of an element.</summary>
    /// <param name="element">The element.</param>
    public static string Of(UiSourceElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var segments = new Stack<string>();
        for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
        {
            var siblings = (current.Parent?.Children ?? []).OfType<UiSourceElement>()
                .Where(sibling => sibling.LocalName == current.LocalName).ToList();
            segments.Push($"{current.LocalName}[{siblings.IndexOf(current)}]");
        }

        return "/" + string.Join('/', segments);
    }

    /// <summary>Finds the element a path names in a tree.</summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="path">A path from <see cref="Of"/>.</param>
    /// <returns>The element, or null when the document no longer has one at that address.</returns>
    public static UiSourceElement? Find(UiSourceTree tree, string path)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (string.IsNullOrEmpty(path) || path[0] != '/')
        {
            return null;
        }

        var level = tree.Document.Children.OfType<UiSourceElement>();
        UiSourceElement? found = null;
        foreach (var segment in path[1..].Split('/'))
        {
            var open = segment.LastIndexOf('[');
            if (open <= 0 || segment[^1] != ']'
                || !int.TryParse(segment.AsSpan(open + 1, segment.Length - open - 2), out var index) || index < 0)
            {
                return null;
            }

            var name = segment[..open];
            found = level.Where(candidate => candidate.LocalName == name).Skip(index).FirstOrDefault();
            if (found is null)
            {
                return null;
            }

            level = found.Elements;
        }

        return found;
    }
}

/// <summary>The views of the documents the user opened in a project, as stored in its workspace state.</summary>
public sealed class UiWorkspaceState
{
    const int MaxDocuments = 64;
    static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    readonly Dictionary<string, UiDocumentView> documents = new(StringComparer.Ordinal);
    readonly List<string> recent = [];

    /// <summary>Reads stored text; empty, invalid or wrongly shaped text gives an empty state.</summary>
    /// <param name="json">The stored text.</param>
    public static UiWorkspaceState Parse(string? json)
    {
        var state = new UiWorkspaceState();
        if (string.IsNullOrWhiteSpace(json))
        {
            return state;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, UiDocumentView?>>(json, Options);
            foreach (var (key, view) in stored ?? [])
            {
                if (view is not null)
                {
                    state.Set(key, view);
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            // A damaged file loses the remembered views, never the document.
        }

        return state;
    }

    /// <summary>The view stored for a document, or null.</summary>
    /// <param name="key">The document's key, its project-relative path.</param>
    public UiDocumentView? Get(string key) => documents.GetValueOrDefault(key);

    /// <summary>Stores a document's view; the oldest views beyond a limit are dropped.</summary>
    /// <param name="key">The document's key.</param>
    /// <param name="view">What to remember.</param>
    public void Set(string key, UiDocumentView view)
    {
        documents[key] = view;
        recent.Remove(key);
        recent.Add(key);
        while (recent.Count > MaxDocuments)
        {
            documents.Remove(recent[0]);
            recent.RemoveAt(0);
        }
    }

    /// <summary>The state as stored text, oldest document first.</summary>
    public string ToJson() => JsonSerializer.Serialize(recent.ToDictionary(key => key, key => documents[key]), Options);
}
