using System.Diagnostics;
using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// What surrounds a template that is shown alone, so that it looks as in the instance it was opened from.
/// </summary>
/// <param name="Parameters">The values the instance gives its parameters.</param>
/// <param name="StyleSheets">The files of the style sheets around the instance, lowest priority first.</param>
public sealed record UiTemplateContext(IReadOnlyDictionary<string, string> Parameters,
    IReadOnlyList<string> StyleSheets);

/// <summary>
/// Renders the current, unsaved source of a <see cref="UiBuilderSession"/> in memory with the runtime parser, renderer,
/// style sheets and image and font resolvers, and records where each source element was laid out. Nothing is bound or
/// executed, so a preview has no gameplay side effects. It renders again only when the session's tree, the size, the
/// background or a referenced style sheet or document changes.
/// </summary>
public sealed partial class UiPreviewSession : IDisposable
{
    /// <summary>The smallest preview width and height in pixels.</summary>
    public const int MinimumSize = 16;

    /// <summary>The largest preview width and height in pixels.</summary>
    public const int MaximumSize = 8192;

    readonly UiBuilderSession session;
    readonly AssetDatabase? database;
    readonly List<UiPreviewDiagnostic> diagnostics = [];
    readonly List<UiElementBounds> bounds = [];
    readonly Dictionary<UiNodeId, List<Rect>> byId = [];
    readonly Dictionary<UiNodeId, List<UiElementLayout>> layoutsById = [];
    UiRenderer? renderer;
    readonly Dictionary<UiElement, ResolvedStyle> sheetStyles = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<string, UiNodeId> inheritedIds = new(StringComparer.Ordinal);
    UiOutline? outline;
    UiSourceTree? outlineTree;
    List<(string Directory, UiSheetLocation Location)> sheets = [];
    UiSourceTree? renderedTree;
    List<(string Path, DateTime Stamp, long Length)> referencedFiles = [];
    UiDocumentResolver? documentResolver;
    SKImage? image;
    SKColor renderedBackground;
    UiNodeId? renderedIsolated;
    UiTemplateContext? renderedContext;
    int renderedWidth;
    int renderedHeight;
    float renderedScale;
    float scale = 1f;
    UiPreviewScaling scaling;
    int referenceWidth = 1920;
    int referenceHeight = 1080;
    object? renderedData;
    long lastPoll = Stopwatch.GetTimestamp();
    bool renderedOnce;

    /// <summary>Creates a preview of a session; it renders on the first <see cref="Update"/>.</summary>
    /// <param name="session">The document to preview.</param>
    /// <param name="database">Asset database resolving <c>asset://</c> and project paths, or null for plain
    /// files.</param>
    public UiPreviewSession(UiBuilderSession session, AssetDatabase? database = null)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        this.database = database;
    }

    /// <summary>Preview width in pixels.</summary>
    public int Width { get; private set; } = 1280;

    /// <summary>Preview height in pixels.</summary>
    public int Height { get; private set; } = 720;

    /// <summary>
    /// Width of the last render in the document's own units, which <see cref="Bounds"/> and <see cref="HitTest"/> use.
    /// It
    /// equals the image's width unless the document scales with the screen.
    /// </summary>
    public float LayoutWidth { get; private set; } = 1280;

    /// <summary>Height of the last render in the document's own units.</summary>
    public float LayoutHeight { get; private set; } = 720;

    /// <summary>
    /// Color the preview is cleared with before drawing: by default a gray on which dark and light text can both be
    /// read.
    /// </summary>
    public SKColor Background { get; set; } = new(0x73, 0x73, 0x73);

    /// <summary>A <c>&lt;Template&gt;</c> drawn alone in place of the document, or null for the document.</summary>
    public UiNodeId? Isolated { get; set; }

    /// <summary>What an instance gives the isolated template, or null to show the template's own defaults.</summary>
    public UiTemplateContext? Context { get; set; }

    /// <summary>
    /// The elements of the last render with those the document inherits; only the source's while none succeeded.
    /// </summary>
    public UiOutline Outline
    {
        get
        {
            if (outline is null)
            {
                (outline, outlineTree) = (UiOutline.Of(session.Tree), session.Tree);
            }

            return outline;
        }
    }

    /// <summary>The files of the style sheets the last render used, lowest priority first.</summary>
    public IReadOnlyList<string> StyleSheetPaths => [.. sheets.Select(static s => s.Location.Path).OfType<string>()
        .Concat(Context?.StyleSheets ?? []).Distinct()];

    /// <summary>
    /// The other documents the last render drew from: a variant's bases and the sources of its templates.
    /// </summary>
    public IReadOnlyList<UiDocumentReference> ReferencedDocuments => Composition?.References ?? [];

    /// <summary>The last rendered document with what it refers to, or null before one.</summary>
    public UiComposition? Composition { get; private set; }

    /// <summary>The document a <c>src</c> or <c>base</c> names, read from disk, or null when it is missing.</summary>
    /// <param name="reference">The reference as written in the source.</param>
    public UiDocumentReference? Resolve(string reference) => documentResolver?.Invoke(reference, null);

    /// <summary>Minimum time between checks of the referenced files for changes on disk.</summary>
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
        Width = ClampSize(width);
        Height = ClampSize(height);
        ResolveScale();
    }

    /// <summary>Changes how the document scales to the preview size; the next <see cref="Update"/> renders.</summary>
    /// <param name="mode">How the document scales.</param>
    /// <param name="designWidth">The width the document is designed for.</param>
    /// <param name="designHeight">The height the document is designed for.</param>
    public void SetScaling(UiPreviewScaling mode, int designWidth, int designHeight)
    {
        (scaling, referenceWidth, referenceHeight) = (mode, ClampSize(designWidth), ClampSize(designHeight));
        ResolveScale();
    }

    /// <summary>A width or height kept within what the preview can render.</summary>
    /// <param name="size">The size in pixels.</param>
    public static int ClampSize(int size) => Math.Clamp(size, MinimumSize, MaximumSize);

    void ResolveScale() => scale = UiPreviewScale.Resolve(scaling, Width, Height, referenceWidth, referenceHeight);

    /// <summary>Renders when something the preview depends on changed.</summary>
    /// <returns>True when a render happened.</returns>
    public bool Update()
    {
        if (!renderedOnce || !ReferenceEquals(renderedTree, session.Tree) || NeedsSize()
            || Background != renderedBackground || !ReferenceEquals(renderedData, Data) || renderedRevision != revision
            || Isolated != renderedIsolated || !ReferenceEquals(Context, renderedContext) || SheetsChanged())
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
    /// <param name="x">Preview-space x in the document's units.</param>
    /// <param name="y">Preview-space y in the document's units.</param>
    /// <param name="skip">Elements to look through, or null for none.</param>
    /// <returns>The element, or null when the point is on nothing the document draws.</returns>
    public UiNodeId? HitTest(float x, float y, Func<UiNodeId, bool>? skip = null)
    {
        for (var i = bounds.Count - 1; i >= 0; i--)
        {
            if (bounds[i].Visible is { } r && x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H
                && skip?.Invoke(bounds[i].Id) != true)
            {
                return bounds[i].Id;
            }
        }

        return null;
    }

    /// <summary>
    /// The element a click at a point selects: the instance for what comes from its template, or the inner element once
    /// something inside that instance is selected.
    /// </summary>
    /// <param name="x">Preview-space x in the document's units.</param>
    /// <param name="y">Preview-space y in the document's units.</param>
    /// <returns>The element, or null when the point is on nothing the document draws.</returns>
    public UiNodeId? Pick(float x, float y)
    {
        if (HitTest(x, y) is not { } hit)
        {
            return null;
        }

        var shown = Outline;
        return shown.Find(hit)?.Owner is { } instance
            && !session.Selection.Any(id => shown.Find(id)?.Owner == instance)
                ? instance.Id
                : hit;
    }

    /// <summary>Every visible rectangle an element was drawn in; empty when it produced no visible output.</summary>
    /// <param name="id">The element.</param>
    public IReadOnlyList<Rect> RectsOf(UiNodeId id) => byId.TryGetValue(id, out var rects) ? rects : [];

    /// <summary>
    /// The rectangle an element was first laid out in, including what its containers clip away; null when it was not
    /// drawn.
    /// </summary>
    /// <param name="id">The element.</param>
    public Rect? RectOf(UiNodeId id)
    {
        foreach (var placed in bounds)
        {
            if (placed.Id == id)
            {
                return placed.Rect;
            }
        }

        return null;
    }

    /// <summary>The resolved layout values of each rectangle in <see cref="RectsOf"/>, in the same order.</summary>
    /// <param name="id">The element.</param>
    public IReadOnlyList<UiElementLayout> LayoutsOf(UiNodeId id) =>
        layoutsById.TryGetValue(id, out var layouts) ? layouts : [];

    /// <summary>
    /// What the style sheets set a property of an element to, or null when they do not or it was not drawn.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <param name="property">The property name.</param>
    public string? SheetValueOf(UiNodeId id, string property) =>
        Outline.Find(id)?.Drawn is { } drawn && sheetStyles.TryGetValue(drawn, out var style) ? style.Get(property) : null;

    /// <summary>
    /// The image an attribute or an inline style of an element names, or null when it has none or was not drawn.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <param name="attribute">The attribute or the style property.</param>
    public SKImage? ImageOf(UiNodeId id, string attribute) =>
        Outline.Find(id)?.Drawn is { } drawn ? renderer?.ImageOf(drawn, attribute) : null;

    /// <inheritdoc />
    public void Dispose()
    {
        image?.Dispose();
        image = null;
    }

    bool NeedsSize() => renderedWidth != Width || renderedHeight != Height || Math.Abs(renderedScale - scale) > 1e-6f;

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
        return sheets.Any(sheet => UiSheetLocator.Locate(root, sheet.Directory, sheet.Location.Source) != sheet.Location)
            || referencedFiles.Exists(static file => StampOf(file.Path) != file)
            || (Composition?.Missing.Any(m => documentResolver?.Invoke(m.Reference, m.From) is not null) ?? false);
    }

    static (string Path, DateTime Stamp, long Length) StampOf(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? (path, info.LastWriteTimeUtc, info.Length) : (path, default, 0);
    }

    void Render(UiSourceTree tree)
    {
        renderedOnce = true;
        renderedTree = tree;
        renderedWidth = Width;
        renderedHeight = Height;
        renderedScale = scale;
        renderedBackground = Background;
        renderedData = Data;
        renderedRevision = revision;
        renderedIsolated = Isolated;
        renderedContext = Context;
        diagnostics.Clear();
        AddDataDiagnostic();
        bounds.Clear();
        byId.Clear();
        layoutsById.Clear();
        sheetStyles.Clear();
        RenderCount++;

        UiDocument document;
        try
        {
            document = Shown(UiXmlParser.Parse(tree.Source), tree);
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
            renderer = CreateRenderer(document, captured, layouts, tree);
            Composition = renderer.Composition;
            var png = Draw();
            (outline, outlineTree) = (UiOutline.Of(tree, Composition, renderer.ExpansionOf, inheritedIds), tree);
            if (shownTabs.Keys.Concat(openedWindows).Any(UiInheritedElement.Owns))
            {
                // Which inherited elements a reveal opens is known only once the templates are expanded.
                png = Draw();
            }

            byte[] Draw() => UiImageRenderer.RenderPng(gui =>
            {
                if (gui.Pass == Pass.Pass1Build)
                {
                    captured.Clear();
                    layouts.Clear();
                }

                renderer.Render(gui);
            }, Width, Height, background: Background, canvasScale: scale);

            var next = SKImage.FromEncodedData(png);
            image?.Dispose();
            image = next;
            IsStale = false;
            LayoutWidth = Width / scale;
            LayoutHeight = Height / scale;
            foreach (var message in Composition.Diagnostics.Concat(renderer.TemplateDiagnostics))
            {
                diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Warning, message));
            }
        }
        catch (Exception exception)
        {
            Fail("Rendering failed: " + exception.Message, 0, 0);
            return;
        }

        MapBounds(captured, layouts);
    }

    // The document itself, or one whose content is the isolated template.
    UiDocument Shown(UiDocument document, UiSourceTree tree) =>
        Isolated is { } id && tree.Find(id) is { LocalName: "Template" } element
        && element.Attribute("name")?.Value is { } name
            ? document.ShowTemplate(name, Context?.Parameters) ?? document
            : document;

    void Fail(string message, int line, int column)
    {
        IsStale = image is not null;
        // The rows of a variant come from its base, so they stay as they were until the source parses again.
        if (!UiOutline.IsVariant(session.Tree))
        {
            (outline, outlineTree) = (null, null);
        }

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
        documentResolver = UiDocumentResolvers.ForFiles(baseDirectory, root, database);
        var created = new UiRenderer(document)
        {
            DocumentResolver = documentResolver,
            ImageResolver = src => Track(images.Resolve(src), src, "Image", missing),
            FontResolver = reference => Track(fonts.Resolve(reference), reference, "Font", missing),
            ElementBoundsSink = (element, rect, clip) => captured.Add((element, rect, clip)),
            ElementLayoutSink = (_, layout) => layouts.Add(layout),
            ElementStyleSink = (element, style) => sheetStyles[element] = style,
        };
        AddOverrides(created, UiSourcePositions.Index(tree));
        AddSheets(created, root, baseDirectory);
        referencedFiles = [.. created.Composition.References.Select(static r => r.Path).OfType<string>()
            .Concat(Context?.StyleSheets ?? []).Select(StampOf)];
        if (Data is not null)
        {
            created.Bind(Data);
        }

        return created;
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

    void AddSheets(UiRenderer renderer, string root, string baseDirectory)
    {
        sheets = [];
        foreach (var reference in renderer.Composition.StyleSheets)
        {
            var (owner, source) = reference;
            if (string.IsNullOrWhiteSpace(source) || source.StartsWith('{'))
            {
                continue;
            }

            var directory = Path.GetDirectoryName(owner?.Path) ?? baseDirectory;
            var location = UiSheetLocator.Locate(root, directory, source);
            sheets.Add((directory, location));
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

            Load(location.Path!, source, sheet => renderer.AddStyleSheet(reference, sheet));
        }

        // The document an isolated template was opened from styles it too, above the template's own sheets.
        foreach (var path in Context?.StyleSheets.Where(path => sheets.All(s => s.Location.Path != path)) ?? [])
        {
            Load(path, Path.GetFileName(path), renderer.StyleSheets.Add);
        }

        void Load(string path, string source, Action<StyleSheet> add)
        {
            try
            {
                add(UiStyleSheetAsset.LoadContent(path));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or FormatException or InvalidDataException or ArgumentException)
            {
                diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Error,
                    $"Stylesheet '{source}' is invalid: {exception.Message}"));
            }
        }
    }

    void MapBounds(List<(UiElement Element, Rect Rect, Rect? Clip)> captured, List<UiElementLayout> layouts)
    {
        // The bounds and layout sinks fire once per drawing, in the same order, so entries pair by index.
        Debug.Assert(captured.Count == layouts.Count);
        for (var i = 0; i < captured.Count; i++)
        {
            var (element, rect, clip) = captured[i];
            // The renderer reports some instances and not others, so all of them take the bounds of their content
            // below.
            if (rect.W <= 0 || rect.H <= 0 || element.Instance is not null || outline!.IdOf(element) is not { } id)
            {
                continue;
            }

            var instances = new Stack<UiNodeId>();
            for (var node = outline.Find(id); node is { IsTemplateRoot: true, Parent: { } instance }; node = instance)
            {
                instances.Push(instance.Id);
            }

            foreach (var instance in instances)
            {
                Place(instance, rect, clip, layouts[i]);
            }

            Place(id, rect, clip, layouts[i]);
        }

        void Place(UiNodeId id, Rect rect, Rect? clip, UiElementLayout layout)
        {
            var placed = new UiElementBounds(id, rect, clip);
            bounds.Add(placed);
            if (placed.Visible is not { } visible)
            {
                return;
            }

            if (!byId.TryGetValue(id, out var rects))
            {
                byId[id] = rects = [];
                layoutsById[id] = [];
            }

            rects.Add(visible);
            layoutsById[id].Add(layout);
        }
    }
}
