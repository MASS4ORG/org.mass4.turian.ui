namespace Turian.Engine.UI;

public sealed partial class UiManager
{
    readonly Dictionary<Guid, CachedRenderer> previewRenderers = [];
    readonly object hitLock = new();
    List<BoundsHit> recording = [];
    List<BoundsHit> published = [];
    UiScale publishedScale;
    UiViewportPreviewState? frameState;
    int outlineCount;

    readonly record struct BoundsHit(Rect Visible, (int Line, int Column) Key, Guid Document, UiDocumentComponent Panel);

    sealed record PreviewKey(UiDocument Document, int Version, object? Data);

    /// <summary>
    /// Finds the painted element drawn at a point of the last overlay frame: the last one in paint order whose visible
    /// part contains it. Elements that only lay out their children are not hit. Screen-space panels are recorded while
    /// this manager is not playing.
    /// </summary>
    /// <param name="viewportLocal">The point in pixels, relative to the viewport's top-left corner.</param>
    /// <param name="viewportSize">The viewport's render target size in pixels.</param>
    /// <param name="documentId">Receives the asset id of the document that was hit.</param>
    /// <param name="key">Receives the <c>(Line, Column)</c> source position of the hit element.</param>
    /// <param name="panelNode">Receives the scene node of the panel that drew the element.</param>
    /// <returns>True when an element was hit.</returns>
    public bool TryHitTest(Vector2 viewportLocal, Vector2 viewportSize, out Guid documentId,
        out (int Line, int Column) key, out Node? panelNode)
    {
        documentId = default;
        key = default;
        panelNode = null;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
        {
            return false;
        }

        lock (hitLock)
        {
            if (published.Count == 0 || !(publishedScale.CanvasScale > 0f))
            {
                return false;
            }

            var x = viewportLocal.X / viewportSize.X * publishedScale.PixelWidth / publishedScale.CanvasScale;
            var y = viewportLocal.Y / viewportSize.Y * publishedScale.PixelHeight / publishedScale.CanvasScale;
            for (var i = published.Count - 1; i >= 0; i--)
            {
                var hit = published[i];
                var r = hit.Visible;
                if (x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H)
                {
                    documentId = hit.Document;
                    key = hit.Key;
                    panelNode = hit.Panel.Node;
                    return true;
                }
            }
        }

        return false;
    }

    // The unsaved document this manager draws instead of the saved asset, null while playing or when there is none.
    UiPreviewDocument? PreviewFor(UiDocumentComponent panel) =>
        !IsPlaying && UiViewportPreview.Current is { } state
        && state.Documents.TryGetValue(panel.Document.AssetId, out var document)
            ? document
            : null;

    // Unsaved source of an edited document: no controller, no event, button or data asset wiring, no ticking.
    CachedRenderer? ResolvePreviewBuilder(UiDocumentComponent panel, AssetDatabase db, UiPreviewDocument unsaved)
    {
        var document = unsaved.Document;
        var preview = new PreviewKey(document, unsaved.Version, unsaved.Data);
        var key = BuildKeyFor(document);
        if (previewRenderers.TryGetValue(panel.Id, out var cached)
            && ReferenceEquals(cached.Panel, panel)
            && cached.Preview == preview
            && cached.BuildKey == key)
        {
            return cached;
        }

        if (panel.Document.Resolve(db) is not { } docAsset)
        {
            return null;
        }

        var renderer = NewRenderer(db, document, docAsset.Id);
        if (unsaved.Data is not null)
        {
            renderer.Bind(unsaved.Data);
        }

        var built = new CachedRenderer(panel, panel.Document.AssetId, key, renderer,
            DocumentSheetsOf(db, renderer.Composition, docAsset.Id), Preview: preview, Sink: SinkFor(panel));
        SyncStyleSheets(built, db);
        return previewRenderers[panel.Id] = built;
    }

    UiRenderer NewRenderer(AssetDatabase db, UiDocument document, Guid documentId)
    {
        var renderer = new UiRenderer(document)
        {
            DocumentResolver = UiDocumentResolvers.ForAssets(db, documentId),
            ImageResolver = new UiImageResolver(db).Resolve,
            FontResolver = new UiFontResolver(db).Resolve,
            TextResolver = Localize,
        };
        foreach (var reference in renderer.Composition.StyleSheets.Where(static s => s.TemplatesOnly))
        {
            if (ResolveSheet(db, reference, documentId) is { } sheet)
            {
                renderer.AddStyleSheet(reference, sheet);
            }
        }

        return renderer;
    }

    void BeginHitFrame()
    {
        frameState = IsPlaying ? null : UiViewportPreview.Current;
        recording.Clear();
    }

    Action<UiElement, Rect, Rect?> SinkFor(UiDocumentComponent panel) =>
        (element, rect, clip) => RecordBounds(panel, element, rect, clip);

    void RecordBounds(UiDocumentComponent panel, UiElement element, Rect rect, Rect? clip)
    {
        var source = element.SourceElement;
        var document = panel.Document.AssetId;
        if (source.Line <= 0 || document == Guid.Empty || panel.Node is null || rect.W <= 0f || rect.H <= 0f)
        {
            return;
        }

        var visible = rect;
        if (clip is { } c)
        {
            var x = Math.Max(rect.X, c.X);
            var y = Math.Max(rect.Y, c.Y);
            var right = Math.Min(rect.X + rect.W, c.X + c.W);
            var bottom = Math.Min(rect.Y + rect.H, c.Y + c.H);
            if (right <= x || bottom <= y)
            {
                return;
            }

            visible = new Rect(x, y, right - x, bottom - y);
        }

        recording.Add(new BoundsHit(visible, (source.Line, source.Column), document, panel));
    }

    void PublishHits(UiScale scale)
    {
        lock (hitLock)
        {
            (published, recording) = (recording, published);
            publishedScale = scale;
        }

        recording.Clear();
    }

    void ClearHits()
    {
        ClearPointerAreas();
        recording.Clear();
        lock (hitLock)
        {
            published.Clear();
        }
    }

    // Decided before a frame's two passes, so both build the same nodes.
    void PrepareOutlines()
    {
        outlineCount = 0;
        if (frameState?.Owner is not { SelectedKeys.Count: > 0 } owner)
        {
            return;
        }

        foreach (var hit in published)
        {
            if (hit.Document == owner.DocumentId && owner.SelectedKeys.Contains(hit.Key))
            {
                outlineCount++;
            }
        }
    }

    void DrawOutlines(Gui gui, UiScale scale, int zIndex)
    {
        if (outlineCount == 0 || frameState?.Owner is not { } owner)
        {
            return;
        }

        var size = new Vector2(scale.PixelWidth, scale.PixelHeight) / scale.CanvasScale;
        using (gui.Node(size.X, size.Y, "ui/selection-outline").Absolute(0, 0).Enter())
        {
            gui.SetZIndex(zIndex);
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            var color = owner.Outline ?? GuiColor.White;
            foreach (var hit in published)
            {
                if (hit.Document == owner.DocumentId && owner.SelectedKeys.Contains(hit.Key))
                {
                    gui.DrawRectBorder(hit.Visible, color, owner.OutlineWidth);
                }
            }
        }
    }
}
