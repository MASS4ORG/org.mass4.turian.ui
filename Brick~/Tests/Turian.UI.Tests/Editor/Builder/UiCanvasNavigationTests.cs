
namespace Turian.Tests;

/// <summary>Pan, zoom, rulers and guides: their geometry, what the view remembers, and the Canvas's keys and pointer.</summary>
public sealed class UiCanvasNavigationTests : IDisposable
{
    const string Source = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Label name="title" text="Hello" />
          </VisualElement>
        </UI>
        """;

    readonly BuilderTempDirectory directory = new();
    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    AssetWorkspace Workspace => project.Workspace;

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
        directory.Dispose();
    }

    /// <summary>Settings that keep the one hidden page's value in memory, as the personal scope does.</summary>
    static (IEditorSettings Settings, Func<string?> Stored, Action<string> Seed) MemorySettings()
    {
        string? stored = null;
        var settings = Substitute.For<IEditorSettings>();
        settings.TryRead(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, out Arg.Any<object?>())
            .Returns(call =>
            {
                call[3] = stored;
                return stored is not null;
            });
        settings.Write(UiWorkspaceStore.PageId, "Documents", SettingsScope.Personal, Arg.Any<object?>())
            .Returns(call =>
            {
                stored = (string?)call[3];
                return new SettingsChange(true, SettingsScope.Personal);
            });
        return (settings, () => stored, value => stored = value);
    }

    /// <summary>A zoomed preview places its pixel under the pointer as the zoom changes.</summary>
    [Fact]
    public void ZoomAboutThePointerKeepsThePixelUnderIt()
    {
        var area = new Rect(0, 0, 400, 300);
        var placed = UiCanvasGeometry.Place(1000, 500, area, 0.5f, Vector2.Zero);
        var anchor = new Vector2(123, 77);
        var before = UiCanvasGeometry.ToPreviewUnclamped(placed, 1000, anchor);

        var pan = UiCanvasGeometry.PanForZoom(area, 1000, 500, placed, anchor, 2f);
        var after = UiCanvasGeometry.Place(1000, 500, area, 2f, pan);
        var moved = UiCanvasGeometry.ToPreviewUnclamped(after, 1000, anchor);

        Assert.Equal(before.X, moved.X, 0.01f);
        Assert.Equal(before.Y, moved.Y, 0.01f);
    }

    /// <summary>A pan stops once only the minimum visible part of the preview is left, and small previews stay whole.</summary>
    [Fact]
    public void PanIsClampedSoThePreviewStaysPartlyInside()
    {
        var area = new Rect(0, 0, 400, 300);
        var far = UiCanvasGeometry.ClampPan(area, new Vector2(800, 600), new Vector2(1e6f, -1e6f));
        Assert.Equal((568f, -418f), (far.X, far.Y));

        var small = UiCanvasGeometry.ClampPan(area, new Vector2(20, 20), new Vector2(1000, 0));
        Assert.Equal(190f, small.X, 0.01f);
    }

    /// <summary>Pointer and preview pixels convert both ways through the pan and the viewport's place.</summary>
    [Fact]
    public void PointerAndPreviewConvertThroughThePan()
    {
        var area = new Rect(100, 50, 400, 300);
        var placed = UiCanvasGeometry.Place(800, 600, area, 1f, new Vector2(60, -40));
        Assert.Equal((-40f, -140f), (placed.X, placed.Y));

        Assert.Equal(new Vector2(100, 50), UiCanvasGeometry.ToPreview(placed, 800, new Vector2(60, -90)));
        Assert.Null(UiCanvasGeometry.ToPreview(placed, 800, new Vector2(-41, -90)));
        Assert.Equal(new Vector2(-100, 0), UiCanvasGeometry.ToPreviewUnclamped(placed, 800, new Vector2(-140, -140)));
    }

    /// <summary>Ticks step in 1, 2 or 5 powers of ten, never crowd the ruler, and start at a multiple of their step.</summary>
    [Fact]
    public void RulerTicksAdaptToZoomAndNeverCrowd()
    {
        Assert.Equal(100f, UiRulerScale.Step(1f, 64f), 0.001f);
        Assert.Equal(200f, UiRulerScale.Step(0.5f, 64f), 0.001f);
        Assert.Equal(20f, UiRulerScale.Step(4f, 64f), 0.001f);
        Assert.Equal(50f, UiRulerScale.Step(1f, 40f), 0.001f);
        foreach (var scale in new[] { 0.1f, 0.37f, 1f, 2.5f, 8f })
        {
            var spacing = UiRulerScale.Step(scale, 64f) * scale;
            Assert.True(spacing >= 64f && spacing < 640f, $"spacing {spacing} at scale {scale}");
        }

        Assert.Equal(new[] { 0f, 5f, 10f }, UiRulerScale.Ticks(-3f, 12f, 5f).ToArray());
        Assert.Equal("2.5", UiRulerScale.Label(2.5f));
        Assert.Equal("10", UiRulerScale.Label(10f));
    }

    /// <summary>A value snaps to the nearest position within reach, and stays put when none is.</summary>
    [Fact]
    public void GuidesSnapToTheNearestEdgeWithinReach()
    {
        Assert.Equal(10f, UiGuideSnap.Snap(9.5f, [0f, 10f, 40f], 1f));
        Assert.Equal(5f, UiGuideSnap.Snap(5f, [0f, 10f], 1f));
        Assert.Equal(6.5f, UiGuideSnap.Snap(5.9f, [4f, 6.5f], 2f));
        Assert.Equal(7f, UiGuideSnap.Snap(7f, [], 3f));
    }

    /// <summary>Pan, rulers and guides round-trip through the stored text.</summary>
    [Fact]
    public void ViewStateRoundTripsThroughJson()
    {
        var state = new UiWorkspaceState();
        state.Set("a.ui", new UiDocumentView
        {
            Width = 390,
            Height = 844,
            Zoom = 2f,
            PanX = 12f,
            PanY = -8f,
            RulersVisible = false,
            Guides = [new UiGuide(UiGuideAxis.Horizontal, 40f), new UiGuide(UiGuideAxis.Vertical, 7.5f)],
        });

        var json = state.ToJson();
        var view = UiWorkspaceState.Parse(json).Get("a.ui")!;

        Assert.Contains("Horizontal", json, StringComparison.Ordinal);
        Assert.Equal((12f, -8f), (view.PanX, view.PanY));
        Assert.False(view.RulersVisible);
        Assert.Equal([new UiGuide(UiGuideAxis.Horizontal, 40f), new UiGuide(UiGuideAxis.Vertical, 7.5f)], view.Guides);
    }

    /// <summary>Views stored before pan, rulers and guides existed load with their defaults.</summary>
    [Fact]
    public void FilesWrittenBeforeTheNavigationStillLoad()
    {
        var (settings, _, seed) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        seed("""{"a.ui":{"Width":390,"Height":844,"Zoom":2,"Collapsed":[],"Selected":[],"Data":"{}"}}""");
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, () => store);

        views.Sync();

        Assert.Equal(2f, views.View.Zoom, 0.001f);
        Assert.Equal((0f, 0f), (views.View.PanX, views.View.PanY));
        Assert.True(views.View.RulersVisible);
        Assert.Empty(views.View.Guides);
    }

    /// <summary>Stored pan without a fixed zoom is dropped, since fit ignores it.</summary>
    [Fact]
    public void StoredPanOfAFitViewIsCleared()
    {
        var (settings, _, seed) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        seed("""{"a.ui":{"Zoom":0,"PanX":50,"PanY":9}}""");
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, () => store);

        views.Sync();

        Assert.Equal((0f, 0f), (views.View.PanX, views.View.PanY));
    }

    /// <summary>Pan, guides and rulers are remembered in the workspace and never touch the document.</summary>
    [Fact]
    public void ViewSettersRememberTheViewAndLeaveTheDocumentAlone()
    {
        var (settings, stored, _) = MemorySettings();
        var store = new UiWorkspaceStore(settings, directory.FilePath(string.Empty));
        var path = directory.Write("a.ui", Source);
        var session = UiBuilderSession.Open(path);
        using var preview = new UiPreviewSession(session);
        var views = new UiViewKeeper(session, preview, () => store);
        views.Sync();

        views.SetZoom(2f);
        views.SetPan(30f, -10f);
        views.SetGuides([new UiGuide(UiGuideAxis.Vertical, 64f)]);
        views.SetRulers(false);
        views.Sync();

        var saved = UiWorkspaceState.Parse(stored()).Get(store.KeyOf(path))!;
        Assert.Equal((30f, -10f), (saved.PanX, saved.PanY));
        Assert.Equal([new UiGuide(UiGuideAxis.Vertical, 64f)], saved.Guides);
        Assert.False(saved.RulersVisible);
        Assert.False(session.IsDirty);
        Assert.Equal(Source, File.ReadAllText(path));

        views.SetZoom(0f);
        Assert.Equal((0f, 0f), (views.View.PanX, views.View.PanY));
    }

    /// <summary>The view of a tab comes back as it was when the tab is opened again.</summary>
    [Fact]
    public void TheCanvasViewComesBackWhenTheDocumentIsOpenedAgain()
    {
        var (tab, document, path) = project.Open("a.ui", Source);
        document.Views.SetZoom(2f);
        document.Views.SetPan(40f, -30f);
        document.Views.SetGuides([new UiGuide(UiGuideAxis.Horizontal, 120f)]);
        document.Views.SetRulers(false);
        document.BeginFrame();
        Workspace.Close(tab);

        var reopened = (UiWorkspaceDocument)Workspace.Open(path)!.Document!;
        reopened.BeginFrame();

        Assert.Equal(2f, reopened.Views.View.Zoom, 0.001f);
        Assert.Equal((40f, -30f), (reopened.Views.View.PanX, reopened.Views.View.PanY));
        Assert.Equal([new UiGuide(UiGuideAxis.Horizontal, 120f)], reopened.Views.View.Guides);
        Assert.False(reopened.Views.View.RulersVisible);
        Assert.False(reopened.Session.IsDirty);
        Assert.Equal(Source, File.ReadAllText(path));
    }

    /// <summary>The keys zoom the canvas, and 0 fits it again, with the Canvas focused.</summary>
    [Fact]
    public void KeysZoomAndFitTheCanvas()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        driver.Draw(panel);

        Press(panel, GKey.Equal);
        var zoomed = document.Views.View.Zoom;
        Assert.True(zoomed > 0f);

        Press(panel, GKey.D1);
        Assert.Equal(1f, document.Views.View.Zoom, 0.001f);

        Press(panel, GKey.Minus);
        Assert.Equal(0.8f, document.Views.View.Zoom, 0.001f);

        Press(panel, GKey.D0);
        Assert.Equal(0f, document.Views.View.Zoom);
    }

    /// <summary>The wheel pans vertically, Shift+wheel pans horizontally, and Ctrl+wheel zooms about the pointer.</summary>
    [Fact]
    public void TheWheelPansAndCtrlWheelZoomsAboutThePointer()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        Press(panel, GKey.D1);
        var viewport = driver.Node("ui/canvas/viewport").Rect;
        var pointer = new Vector2(viewport.X + (viewport.W / 2), viewport.Y + (viewport.H / 2));
        driver.Input.MousePosition.Returns(pointer);

        Wheel(panel, -2f);
        Assert.Equal(0f, document.Views.View.PanX, 0.01f);
        Assert.Equal(-100f, document.Views.View.PanY, 0.01f);

        driver.Input.IsKeyDown(GKey.LeftShift).Returns(true);
        Wheel(panel, -2f);
        driver.Input.IsKeyDown(GKey.LeftShift).Returns(false);
        Assert.Equal(-100f, document.Views.View.PanX, 0.01f);

        var anchor = new Vector2(viewport.X + 100, viewport.Y + 80);
        driver.Input.MousePosition.Returns(anchor);
        var surfaceBefore = driver.Node("ui/canvas/surface").Rect;
        var before = UiCanvasGeometry.ToPreviewUnclamped(surfaceBefore, document.Preview.Width, anchor);
        driver.Input.IsKeyDown(GKey.LeftControl).Returns(true);
        Wheel(panel, 1f);
        driver.Input.IsKeyDown(GKey.LeftControl).Returns(false);

        var surfaceAfter = driver.Node("ui/canvas/surface").Rect;
        var after = UiCanvasGeometry.ToPreviewUnclamped(surfaceAfter, document.Preview.Width, anchor);
        Assert.Equal(1.1f, document.Views.View.Zoom, 0.001f);
        Assert.Equal(before.X, after.X, 1f);
        Assert.Equal(before.Y, after.Y, 1f);
    }

    /// <summary>A wheel over a fitted canvas pans it from the size it is shown at, and Fit takes it back.</summary>
    [Fact]
    public void TheWheelPansFromTheFittedView()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        var viewport = driver.Node("ui/canvas/viewport").Rect;
        driver.Input.MousePosition.Returns(new Vector2(viewport.X + 10, viewport.Y + 10));

        driver.Draw(panel);
        var fitted = driver.Node("ui/canvas/surface").Rect;

        Wheel(panel, -3f);
        driver.Draw(panel);

        var panned = driver.Node("ui/canvas/surface").Rect;
        Assert.Equal((fitted.X, fitted.Y - 150f), (panned.X, panned.Y));
        Assert.Equal(fitted.W, panned.W, 0.5f);

        driver.Click(panel, "ui/canvas/zoom/fit");
        Assert.Equal(fitted, driver.Node("ui/canvas/surface").Rect);
    }

    /// <summary>A middle-button drag moves the preview with the pointer, and Ctrl+arrows nudge it by 40 pixels.</summary>
    [Fact]
    public void MiddleDragAndCtrlArrowsPanTheCanvas()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        Press(panel, GKey.D1);
        var viewport = driver.Node("ui/canvas/viewport").Rect;
        var start = new Vector2(viewport.X + (viewport.W / 2), viewport.Y + (viewport.H / 2));
        driver.Input.MousePosition.Returns(start);
        driver.Input.IsMouseButtonPressed(GMouseButton.Middle).Returns(true);
        driver.Input.IsMouseButtonDown(GMouseButton.Middle).Returns(true);
        driver.Draw(panel);
        driver.Input.IsMouseButtonPressed(GMouseButton.Middle).Returns(false);
        driver.Input.MousePosition.Returns(start + new Vector2(30, 10));
        driver.Draw(panel);
        driver.Input.IsMouseButtonDown(GMouseButton.Middle).Returns(false);
        driver.Draw(panel);

        Assert.Equal((30f, 10f), (document.Views.View.PanX, document.Views.View.PanY));

        Press(panel, GKey.Right, ctrl: true);
        Assert.Equal(70f, document.Views.View.PanX, 0.01f);
    }

    /// <summary>Space with a press pans the canvas and selects nothing.</summary>
    [Fact]
    public void SpaceWithAPressPansInsteadOfPicking()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        Press(panel, GKey.D1);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var center = new Vector2(surface.X + (surface.W / 2), surface.Y + (surface.H / 2));

        driver.Input.IsKeyDown(GKey.Space).Returns(true);
        driver.Click(panel, center);
        driver.Input.IsKeyDown(GKey.Space).Returns(false);

        Assert.Empty(document.Session.Selection);
    }

    /// <summary>Shift+H and Shift+V guide the primary selection's edges, and Ctrl+Shift+G clears every guide.</summary>
    [Fact]
    public void ShiftHAndVGuideTheSelectionAndCtrlShiftGClearsThem()
    {
        var (_, document, path) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        document.Session.Select(document.Session.Tree.Named("title"));
        driver.Draw(panel);
        var title = document.Preview.RectsOf(document.Session.Tree.Named("title"))[0];

        Press(panel, GKey.H, shift: true);
        Press(panel, GKey.V, shift: true);
        Assert.Equal([new UiGuide(UiGuideAxis.Horizontal, title.Y), new UiGuide(UiGuideAxis.Vertical, title.X)],
            document.Views.View.Guides);

        Press(panel, GKey.G, ctrl: true, shift: true);
        Assert.Empty(document.Views.View.Guides);
        Assert.False(document.Session.IsDirty);
        Assert.Equal(Source, File.ReadAllText(path));
    }

    /// <summary>A guide dragged from the top ruler is moved along the preview, then removed when dropped on a ruler.</summary>
    [Fact]
    public void DraggingGuidesFromTheRulerMovesAndRemovesThem()
    {
        var (_, document, path) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        driver.Draw(panel);
        Press(panel, GKey.D1);
        var ruler = driver.Node("ui/canvas/ruler/top").Rect;
        var surface = driver.Node("ui/canvas/surface").Rect;
        var viewport = driver.Node("ui/canvas/viewport").Rect;
        var inside = viewport.X + 200;

        driver.Drag(panel, new Vector2(ruler.X + (ruler.W / 2), ruler.Y + (ruler.H / 2)),
            new Vector2(inside, surface.Y + 300));
        var guide = Assert.Single(document.Views.View.Guides);
        Assert.Equal(UiGuideAxis.Horizontal, guide.Axis);
        Assert.Equal(300f, guide.Position, 1f);

        driver.Drag(panel, new Vector2(inside, surface.Y + 300), new Vector2(inside, surface.Y + 400));
        Assert.Equal(400f, Assert.Single(document.Views.View.Guides).Position, 1f);

        driver.Drag(panel, new Vector2(inside, surface.Y + 400), new Vector2(ruler.X + 10, ruler.Y + 5));
        Assert.Empty(document.Views.View.Guides);
        Assert.False(document.Session.IsDirty);
        Assert.Equal(Source, File.ReadAllText(path));
    }

    // Presses a key once, with the modifiers held, and draws the panel for it.
    void Press(UiCanvasPanel panel, GKey key, bool ctrl = false, bool shift = false)
    {
        driver.Input.IsKeyPressed(key).Returns(true);
        driver.Input.IsKeyDown(GKey.LeftControl).Returns(ctrl);
        driver.Input.IsKeyDown(GKey.LeftShift).Returns(shift);
        driver.Draw(panel);
        driver.Input.IsKeyPressed(key).Returns(false);
        driver.Input.IsKeyDown(GKey.LeftControl).Returns(false);
        driver.Input.IsKeyDown(GKey.LeftShift).Returns(false);
        driver.Draw(panel);
    }

    // Turns the wheel by one frame's delta and draws the panel for it, then draws once more with no wheel.
    void Wheel(UiCanvasPanel panel, float delta)
    {
        driver.Input.MouseWheelDelta.Returns(delta);
        driver.Draw(panel);
        driver.Input.MouseWheelDelta.Returns(0f);
        driver.Draw(panel);
    }
}
