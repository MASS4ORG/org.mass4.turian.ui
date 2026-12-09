using System.Diagnostics;
using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// Renders the current, unsaved source of a <see cref="UiBuilderSession"/> in memory with the runtime parser, renderer,
/// style sheets and image and font resolvers, and records where each source element was laid out. Nothing is bound or
/// executed, so a preview has no gameplay side effects. It renders again only when the session's tree, the size, the
/// background or a referenced style sheet changes.
/// </summary>
public sealed partial class UiPreviewSession : IDisposable
{
    const int MinimumSize = 16;
    const int MaximumSize = 8192;

    readonly UiBuilderSession session;
    readonly AssetDatabase? database;
    readonly List<UiPreviewDiagnostic> diagnostics = [];
    readonly List<UiElementBounds> bounds = [];
    readonly Dictionary<UiNodeId, List<Rect>> byId = [];
    readonly Dictionary<UiNodeId, List<UiElementLayout>> layoutsById = [];
    List<UiSheetLocation> sheets = [];
    UiSourceTree? renderedTree;
    SKImage? image;
    SKColor renderedBackground;
    int renderedWidth;
    int renderedHeight;
    object? renderedData;
    long lastPoll = Stopwatch.GetTimestamp();
    bool renderedOnce;

    /// <summary>Creates a preview of a session; it renders on the first <see cref="Update"/>.</summary>
    /// <param name="session">The document to preview.</param>
    /// <param name="database">Asset database resolving <c>asset://</c> and project paths, or null for plain files.</param>
    public UiPreviewSession(UiBuilderSession session, AssetDatabase? database = null)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        this.database = database;
    }

    /// <summary>Preview width in pixels.</summary>
    public int Width { get; private set; } = 1280;

    /// <summary>Preview height in pixels.</summary>
    public int Height { get; private set; } = 720;

    /// <summary>Color the preview is cleared with before drawing.</summary>
    public SKColor Background { get; set; } = new(12, 14, 20);


    /// <summary>Minimum time between checks of the referenced style sheets for changes on disk.</summary>
    public TimeSpan SheetPollInterval { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The last successful render, or null before one; kept while the source does not parse.</summary>
    public SKImage? Image => image;

    /// <summary>Whether the current source failed to render, so <see cref="Image"/> shows an earlier state.</summary>
    public bool IsStale { get; private set; }

    /// <summary>Number of renders performed, for callers that cache work per render.</summary>
    public int RenderCount { get; private set; }

    /// <summary>Problems of the latest render: parse failures, missing style sheets, images and fonts.</summary>
    public IReadOnlyList<UiPreviewDiagnostic> Diagnostics => diagnostics;

    /// <summary>One entry per drawing of a source element, parents before their children (paint order).</summary>
    public IReadOnlyList<UiElementBounds> Bounds => bounds;

    /// <summary>Changes the preview size, clamped to a sane range; the next <see cref="Update"/> renders.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    public void Resize(int width, int height)
    {
        Width = Math.Clamp(width, MinimumSize, MaximumSize);
        Height = Math.Clamp(height, MinimumSize, MaximumSize);
    }

    /// <summary>Renders when something the preview depends on changed.</summary>
    /// <returns>True when a render happened.</returns>
    public bool Update()
    {
        if (!renderedOnce || !ReferenceEquals(renderedTree, session.Tree) || NeedsSize()
            || Background != renderedBackground || !ReferenceEquals(renderedData, Data) || renderedRevision != revision
            || SheetsChanged())
        {
            Render(session.Tree);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The topmost element drawn at a point: the last of the paint order whose visible part contains it, so content
    /// scrolled or clipped out of a container cannot be picked outside it.
    /// </summary>
    /// <param name="x">Preview-space x in pixels.</param>
    /// <param name="y">Preview-space y in pixels.</param>
    /// <returns>The element, or null when the point is on nothing the document draws.</returns>
    public UiNodeId? HitTest(float x, float y)
    {
        for (var i = bounds.Count - 1; i >= 0; i--)
        {
            if (bounds[i].Visible is { } r && x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H)
            {
                return bounds[i].Id;
            }
        }

        return null;
    }

    /// <summary>Every visible rectangle an element was drawn in; empty when it produced no visible output.</summary>
    /// <param name="id">The element.</param>
    public IReadOnlyList<Rect> RectsOf(UiNodeId id) => byId.TryGetValue(id, out var rects) ? rects : [];

    /// <summary>The resolved layout values of each rectangle in <see cref="RectsOf"/>, in the same order.</summary>
    /// <param name="id">The element.</param>
    public IReadOnlyList<UiElementLayout> LayoutsOf(UiNodeId id) =>
        layoutsById.TryGetValue(id, out var layouts) ? layouts : [];

    /// <inheritdoc />
    public void Dispose()
    {
        image?.Dispose();
        image = null;
    }

    bool NeedsSize() => renderedWidth != Width || renderedHeight != Height;

    bool SheetsChanged()
    {
        if (Stopwatch.GetElapsedTime(lastPoll) < SheetPollInterval)
        {
            return false;
        }

        lastPoll = Stopwatch.GetTimestamp();
        var directory = Path.GetDirectoryName(session.Path ?? string.Empty);
        if (directory is null || directory.Length == 0)
        {
            return false;
        }

        var root = UiProjectPaths.ProjectRoot(directory);
        return sheets.Any(sheet => UiSheetLocator.Locate(root, directory, sheet.Source) != sheet);
    }

    void Render(UiSourceTree tree)
    {
        renderedOnce = true;
        renderedTree = tree;
        renderedWidth = Width;
        renderedHeight = Height;
        renderedBackground = Background;
        renderedData = Data;
        renderedRevision = revision;
        diagnostics.Clear();
        AddDataDiagnostic();
        bounds.Clear();
        byId.Clear();
        layoutsById.Clear();
        RenderCount++;

        UiDocument document;
        try
        {
            document = UiXmlParser.Parse(tree.Source, session.Path);
        }
        catch (UiParseException exception)
        {
            var cut = exception.Message.LastIndexOf(" (line ", StringComparison.Ordinal);
            Fail(cut > 0 ? exception.Message[..cut] : exception.Message, exception.Line, exception.Column);
            return;
        }
        catch (ArgumentException)
        {
            Fail("The document is empty.", 1, 1);
            return;
        }

        var captured = new List<(UiElement Element, Rect Rect, Rect? Clip)>();
        var layouts = new List<UiElementLayout>();
        try
        {
            var renderer = CreateRenderer(document, captured, layouts, tree);
            var png = UiImageRenderer.RenderPng(gui =>
            {
                if (gui.Pass == Pass.Pass1Build)
                {
                    captured.Clear();
                    layouts.Clear();
                }

                renderer.Render(gui);
            }, Width, Height, background: Background);
            var next = SKImage.FromEncodedData(png);
            image?.Dispose();
            image = next;
            IsStale = false;
        }
        catch (Exception exception)
        {
            Fail("Rendering failed: " + exception.Message, 0, 0);
            return;
        }

        MapBounds(tree, captured, layouts);
    }

    void Fail(string message, int line, int column)
    {
        IsStale = image is not null;
        diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Error, message, line, column));
    }

    UiRenderer CreateRenderer(UiDocument document, List<(UiElement, Rect, Rect?)> captured,
        List<UiElementLayout> layouts, UiSourceTree tree)
    {
        var directory = Path.GetDirectoryName(session.Path ?? string.Empty);
        var baseDirectory = string.IsNullOrEmpty(directory) ? Environment.CurrentDirectory : directory;
        var root = UiProjectPaths.ProjectRoot(baseDirectory);
        var images = new UiImageResolver(database, baseDirectory, root);
        var fonts = new UiFontResolver(database, baseDirectory, root);
        var missing = new HashSet<string>(StringComparer.Ordinal);
        var renderer = new UiRenderer(document)
        {
            ImageResolver = src => Track(images.Resolve(src), src, "Image", missing),
            FontResolver = reference => Track(fonts.Resolve(reference), reference, "Font", missing),
            ElementBoundsSink = (element, rect, clip) => captured.Add((element, rect, clip)),
            ElementLayoutSink = (_, layout) => layouts.Add(layout),
        };
        AddOverrides(renderer, UiSourcePositions.Index(tree));
        AddSheets(renderer, document, root, baseDirectory);
        if (Data is not null)
        {
            renderer.Bind(Data);
        }

        return renderer;
    }

    T? Track<T>(T? value, string reference, string kind, HashSet<string> missing)
        where T : class
    {
        if (value is null && missing.Add(kind + "|" + reference))
        {
            diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Warning,
                $"{kind} not found: {reference}"));
        }

        return value;
    }

    void AddSheets(UiRenderer renderer, UiDocument document, string root, string baseDirectory)
    {
        sheets = [];
        foreach (var source in document.StyleSheets)
        {
            if (string.IsNullOrWhiteSpace(source) || source.StartsWith('{'))
            {
                continue;
            }

            var location = UiSheetLocator.Locate(root, baseDirectory, source);
            sheets.Add(location);
            if (!location.Found)
            {
                diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Warning, $"Stylesheet not found: {source}"));
                continue;
            }

            if (location.CaseDiffers)
            {
                diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Warning,
                    $"Stylesheet '{source}' matches '{Path.GetRelativePath(root, location.Path!)}' only by case"));
            }

            try
            {
                renderer.StyleSheets.Add(UiStyleSheetAsset.LoadContent(location.Path!));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or FormatException or InvalidDataException or ArgumentException)
            {
                diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Error,
                    $"Stylesheet '{source}' is invalid: {exception.Message}"));
            }
        }
    }

    void MapBounds(UiSourceTree tree, List<(UiElement Element, Rect Rect, Rect? Clip)> captured,
        List<UiElementLayout> layouts)
    {
        // The bounds and layout sinks fire once per drawing, in the same order, so entries pair by index.
        Debug.Assert(captured.Count == layouts.Count);
        var index = UiSourcePositions.Index(tree);
        for (var i = 0; i < captured.Count; i++)
        {
            var (element, rect, clip) = captured[i];
            var origin = element.SourceElement;
            if (rect.W <= 0 || rect.H <= 0 || !index.TryGetValue((origin.Line, origin.Column), out var source))
            {
                continue;
            }

            var placed = new UiElementBounds(source.Id, rect, clip);
            bounds.Add(placed);
            if (placed.Visible is not { } visible)
            {
                continue;
            }

            if (!byId.TryGetValue(source.Id, out var rects))
            {
                byId[source.Id] = rects = [];
                layoutsById[source.Id] = [];
            }

            rects.Add(visible);
            layoutsById[source.Id].Add(layouts[i]);
        }
    }
}
