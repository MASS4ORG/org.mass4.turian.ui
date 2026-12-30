namespace Turian.Tests;

/// <summary>The canvas toolbar, moving elements with the pointer and the keyboard, and typing text in place.</summary>
public sealed class UiCanvasToolTests : IDisposable
{
    const string Source = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <VisualElement name="one" style="width: 300px; height: 100px" />
            <VisualElement name="two" style="width: 300px; height: 100px" />
            <VisualElement name="box" style="width: 300px; height: 200px" />
            <Button name="go" text="Go" style="width: 300px; height: 60px" />
            <VisualElement name="hud" style="position: absolute; right: 20px; top: 10%; width: 200px; height: 100px" />
          </VisualElement>
        </UI>
        """;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    (AssetWrapper Tab, UiWorkspaceDocument Document, UiCanvasPanel Panel) Open(string source = Source)
    {
        var (tab, document, _) = project.Open("a.ui", source);
        var panel = new UiCanvasPanel(project.Workspace, document.Id);
        driver.Draw(panel);
        driver.Draw(panel);
        return (tab, document, panel);
    }

    // The screen point at a fraction of an element's rectangle.
    Vector2 At(UiWorkspaceDocument document, string name, float x = 0.5f, float y = 0.5f)
    {
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / document.Preview.LayoutWidth;
        var rect = document.Preview.RectsOf(document.Session.Tree.Named(name))[0];
        return new Vector2(surface.X + ((rect.X + (rect.W * x)) * scale), surface.Y + ((rect.Y + (rect.H * y)) * scale));
    }

    static string Children(UiWorkspaceDocument document, string name) => string.Join(',',
        document.Session.Tree.Find(document.Session.Tree.Named(name))!.Elements
            .Select(static child => child.Attribute("name")?.Value));

    static string? Style(UiWorkspaceDocument document, string name, string property) =>
        UiSourceTree.StyleValue(document.Session.Tree.Find(document.Session.Tree.Named(name))!, property);

    void Press(UiCanvasPanel panel, GKey key)
    {
        driver.Input.IsKeyPressed(key).Returns(true);
        driver.Draw(panel);
        driver.Input.IsKeyPressed(key).Returns(false);
        driver.Draw(panel);
    }

    /// <summary>
    /// The slice editor writes where the image of the selection keeps its slices, one undo step per gesture.
    /// </summary>
    [Theory]
    [InlineData("""<Image name="pic" src="a.png" />""", "nine-slice=\"0,", null)]
    [InlineData("""<VisualElement name="pic" style="background-image: a.png; width: 200px; height: 200px" />""",
        "background-slice: ", null)]
    [InlineData("""<VisualElement name="pic" style="background-color: red; width: 200px; height: 200px" />""", null, "none")]
    public void SlicesAreDraggedOverTheImage(string element, string? written, string? none)
    {
        using (var surface = SKSurface.Create(new SKImageInfo(32, 32)))
        {
            surface.Canvas.Clear(SKColors.Red);
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(project.Root, "Assets", "a.png"), data.ToArray());
        }

        var (_, document, panel) = Open($"<UI><VisualElement style=\"flex-grow: 1\">{element}</VisualElement></UI>");
        document.Select([document.Session.Tree.Named("pic")]);
        driver.Draw(panel);
        driver.Draw(panel);
        if (none is not null)
        {
            Assert.False(driver.Shows("ui/canvas/tag/slices"));
            return;
        }

        var before = document.Session.Tree.Source;
        driver.Click(panel, "ui/canvas/tag/slices");
        driver.Draw(panel);
        var editor = driver.Node("ui/slices/editor").Rect;
        var top = new Vector2(editor.X + (editor.W / 2), editor.Y + 12);
        driver.Drag(panel, top, top + new Vector2(0, 40));
        Assert.Contains(written!, document.Session.Tree.Source, StringComparison.Ordinal);
        Assert.True(document.Session.Undo());
        Assert.Equal(before, document.Session.Tree.Source);
    }

    /// <summary>The toolbar is on the canvas itself and changes only the view.</summary>
    [Fact]
    public void ToolbarChangesTheView()
    {
        var (tab, document, panel) = Open();
        var view = document.Views.View;

        driver.Click(panel, "ui/canvas/size/rotate");
        Assert.Equal((720, 1280), (view.Width, view.Height));

        driver.Click(panel, "ui/canvas/size/button");
        driver.Click(panel, "ui/canvas/size/list/0");
        Assert.Equal((1920, 1080), (view.Width, view.Height));

        var fitted = driver.Node("ui/canvas/surface").Rect.W;
        driver.Click(panel, "ui/canvas/zoom/in");
        Assert.Equal(fitted * 1.25f, driver.Node("ui/canvas/surface").Rect.W, 1f);
        driver.Click(panel, "ui/canvas/zoom/fit");
        Assert.Equal(0f, view.Zoom, 0.001f);
        driver.Click(panel, "ui/canvas/zoom/button");
        driver.Click(panel, "ui/canvas/zoom/list/2");
        Assert.Equal(0.5f, view.Zoom, 0.001f);

        driver.Click(panel, "ui/canvas/rulers");
        Assert.False(view.RulersVisible);
        driver.Click(panel, "ui/canvas/overlays");
        Assert.False(view.LayoutOverlays);
        Assert.False(tab.IsDirty);
    }

    /// <summary>Panning works from the fitted view, which every document opens with.</summary>
    [Fact]
    public void PanningLeavesTheFittedView()
    {
        var (_, document, panel) = Open();
        var before = driver.Node("ui/canvas/surface").Rect;

        driver.Click(panel, "ui/canvas/tool/hand");
        Assert.Equal(UiCanvasTool.Hand, panel.Tool);
        var from = At(document, "one");
        driver.Drag(panel, from, from + new Vector2(60, 30));

        var after = driver.Node("ui/canvas/surface").Rect;
        Assert.Equal((before.X + 60, before.Y + 30), (after.X, after.Y));
        Assert.Equal(before.W, after.W, 0.5f);
        Assert.Empty(document.Session.Selection);
        Press(panel, GKey.V);
        Assert.Equal(UiCanvasTool.Select, panel.Tool);
    }

    /// <summary>
    /// Dragging an element past a sibling reorders it, and into a container moves it there, one step each.
    /// </summary>
    [Fact]
    public void DraggingAnElementMovesItInTheTree()
    {
        var (tab, document, panel) = Open();

        driver.Drag(panel, At(document, "one"), At(document, "two", y: 0.9f));
        Assert.Equal("two,one,box,go,hud", Children(document, "root"));
        Assert.Equal([document.Session.Tree.Named("one")], document.Session.Selection);

        driver.Drag(panel, At(document, "one"), At(document, "box"));
        Assert.Equal("one", Children(document, "box"));

        tab.History.Undo();
        tab.History.Undo();
        Assert.Equal(Source, document.Session.Source);
        Assert.False(tab.History.CanUndo);
    }

    /// <summary>A leaf takes no children: a drop on it goes beside it.</summary>
    [Fact]
    public void DroppingOnALeafGoesBesideIt()
    {
        var (_, document, panel) = Open();

        driver.Drag(panel, At(document, "one"), At(document, "go", y: 0.6f));

        Assert.Equal("two,box,go,one,hud", Children(document, "root"));
    }

    /// <summary>A press that does not travel is a click, and Escape drops a move.</summary>
    [Fact]
    public void ShortDragsAndEscapeChangeNothing()
    {
        var (_, document, panel) = Open();
        var from = At(document, "one");

        driver.Drag(panel, from, from + new Vector2(2, 2));
        Assert.Equal([document.Session.Tree.Named("one")], document.Session.Selection);

        driver.Input.MousePosition.Returns(from);
        driver.Input.IsMouseButtonPressed(GMouseButton.Left).Returns(true);
        driver.Input.IsMouseButtonDown(GMouseButton.Left).Returns(true);
        driver.Draw(panel);
        driver.Input.IsMouseButtonPressed(GMouseButton.Left).Returns(false);
        driver.Input.MousePosition.Returns(At(document, "box"));
        driver.Draw(panel);
        Press(panel, GKey.Escape);
        driver.Input.IsMouseButtonDown(GMouseButton.Left).Returns(false);
        driver.Draw(panel);

        Assert.Equal(Source, document.Session.Source);
    }

    /// <summary>A pinned element follows the pointer, keeping the edges it is pinned to and their units.</summary>
    [Fact]
    public void DraggingAPinnedElementWritesItsOffsets()
    {
        var (tab, document, panel) = Open();
        driver.Input.IsKeyDown(GKey.LeftAlt).Returns(true);
        var scale = driver.Node("ui/canvas/surface").Rect.W / document.Preview.LayoutWidth;
        var from = At(document, "hud");

        driver.Drag(panel, from, from + (new Vector2(-100, 72) * scale));

        Assert.Equal("120px", Style(document, "hud", "right"));
        Assert.Equal("20%", Style(document, "hud", "top"));
        Assert.Null(Style(document, "hud", "left"));
        Assert.Equal("one,two,box,go,hud", Children(document, "root"));
        tab.History.Undo();
        Assert.Equal(Source, document.Session.Source);
    }

    /// <summary>
    /// Inside a selected pinned element a drag moves that element, whatever it started on, and a click selects the
    /// inner
    /// one.
    /// </summary>
    [Fact]
    public void DraggingInsideASelectedPinnedElementMovesIt()
    {
        var (_, document, panel) = Open("""
            <UI>
              <VisualElement name="root" style="flex-grow: 1">
                <VisualElement name="card" style="position: absolute; left: 100px; top: 100px; width: 300px; height: 200px">
                  <Button name="inner" text="Go" style="width: 200px; height: 100px" />
                </VisualElement>
              </VisualElement>
            </UI>
            """);
        var card = document.Session.Tree.Named("card");
        document.Select([card]);

        driver.Drag(panel, At(document, "inner"), At(document, "inner") + new Vector2(60, 40));
        Assert.Equal([card], document.Session.Selection);
        Assert.NotEqual("100px", Style(document, "card", "left"));
        Assert.Equal("inner", Children(document, "card"));

        driver.Click(panel, At(document, "inner"));
        Assert.Equal([document.Session.Tree.Named("inner")], document.Session.Selection);
    }

    /// <summary>
    /// The arrow keys move a pinned element by one unit, by ten with Shift, and leave the others alone.
    /// </summary>
    [Fact]
    public void ArrowKeysNudgePinnedElements()
    {
        var (_, document, panel) = Open();
        document.Select([document.Session.Tree.Named("one")]);
        Press(panel, GKey.Right);
        Assert.Equal(Source, document.Session.Source);

        document.Select([document.Session.Tree.Named("hud")]);
        Press(panel, GKey.Left);
        Assert.Equal("21px", Style(document, "hud", "right"));
        driver.Input.IsKeyDown(GKey.LeftShift).Returns(true);
        Press(panel, GKey.Left);
        Assert.Equal("31px", Style(document, "hud", "right"));
    }

    /// <summary>The switches on the selection change its layout, and pinning keeps the element where it was.</summary>
    [Fact]
    public void TheSelectionTagChangesTheLayout()
    {
        var (tab, document, panel) = Open();
        document.Select([document.Session.Tree.Named("box")]);
        driver.Draw(panel);
        var before = document.Preview.RectsOf(document.Session.Tree.Named("box"))[0];

        driver.Click(panel, "ui/canvas/tag/direction");
        Assert.Equal("row", Style(document, "box", "flex-direction"));
        driver.Click(panel, "ui/canvas/tag/align-items");
        Assert.Equal("center", Style(document, "box", "align-items"));
        driver.Click(panel, "ui/canvas/tag/justify-content");
        driver.Click(panel, "ui/canvas/tag/justify-content");
        Assert.Equal("flex-end", Style(document, "box", "justify-content"));

        driver.Click(panel, "ui/canvas/tag/pin");
        Assert.Equal("absolute", Style(document, "box", "position"));
        Assert.Equal(before, document.Preview.RectsOf(document.Session.Tree.Named("box"))[0]);
        Assert.Equal([document.Session.Tree.Named("box")], document.Session.Selection);
        driver.Click(panel, "ui/canvas/tag/pin");
        Assert.Null(Style(document, "box", "position"));
        Assert.Null(Style(document, "box", "left"));

        while (tab.History.CanUndo)
        {
            tab.History.Undo();
        }

        Assert.Equal(Source, document.Session.Source);
    }

    /// <summary>A double click types over an element's text: Enter keeps it and Escape does not.</summary>
    [Fact]
    public void DoubleClickEditsTheTextInPlace()
    {
        var (_, document, panel) = Open();

        void Type(string text, GKey end)
        {
            var over = At(document, "go");
            driver.Click(panel, over);
            driver.Click(panel, over);
            Assert.True(driver.Shows("ui/canvas/text"));
            driver.Input.GetTypedCharacters().Returns(text);
            driver.Draw(panel);
            driver.Input.GetTypedCharacters().Returns(string.Empty);
            Press(panel, end);
            driver.Draw(panel);
        }

        Type("Start", GKey.Enter);
        Assert.Equal("Start", document.Session.Tree.Find(document.Session.Tree.Named("go"))!.Attribute("text")!.Value);

        Type("Never", GKey.Escape);
        Assert.Equal("Start", document.Session.Tree.Find(document.Session.Tree.Named("go"))!.Attribute("text")!.Value);
        Assert.False(driver.Shows("ui/canvas/text"));
    }

    /// <summary>Read-only documents can be looked at and selected, never moved.</summary>
    [Fact]
    public void ReadOnlyDocumentsDoNotMove()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (_, document, _) = locked.Open("a.ui", Source);
        var panel = new UiCanvasPanel(locked.Workspace, document.Id);
        driver.Draw(panel);
        driver.Draw(panel);

        driver.Drag(panel, At(document, "hud"), At(document, "one"));

        Assert.Equal(Source, document.Session.Source);
        Assert.Equal([document.Session.Tree.Named("hud")], document.Session.Selection);
    }

    /// <summary>
    /// A scaled preview lays the document out in its reference units, whatever screen it is shown on.
    /// </summary>
    [Theory]
    [InlineData(UiPreviewScaling.FixedPixels, 960, 1080, 960f, 1080f)]
    [InlineData(UiPreviewScaling.MatchWidth, 960, 1080, 1920f, 2160f)]
    [InlineData(UiPreviewScaling.MatchHeight, 960, 1080, 960f, 1080f)]
    [InlineData(UiPreviewScaling.Expand, 960, 1080, 1920f, 2160f)]
    [InlineData(UiPreviewScaling.Shrink, 960, 1080, 960f, 1080f)]
    public void ScalingChangesTheRoomTheDocumentHas(UiPreviewScaling scaling, int width, int height, float roomX, float roomY)
    {
        var (_, document, panel) = Open();
        document.Views.SetSize(width, height);
        document.Views.SetScaling(scaling, 1920, 1080);
        driver.Draw(panel);

        Assert.Equal((width, height), (document.Preview.Image!.Width, document.Preview.Image.Height));
        Assert.Equal((roomX, roomY), (document.Preview.LayoutWidth, document.Preview.LayoutHeight));
        var root = document.Preview.RectsOf(document.Session.Tree.Named("root"))[0];
        Assert.Equal((roomX, roomY), (root.W, root.H));

        driver.Draw(panel);
        driver.Click(panel, At(document, "hud"));
        Assert.Equal([document.Session.Tree.Named("hud")], document.Session.Selection);
    }

    /// <summary>The scaling is part of the remembered view, and a damaged one falls back to fixed pixels.</summary>
    [Fact]
    public void ScalingIsRememberedAndCleaned()
    {
        var state = new UiWorkspaceState();
        state.Set("a", new UiDocumentView { Scaling = UiPreviewScaling.Expand, ReferenceWidth = 800, ReferenceHeight = 600 });

        var stored = UiWorkspaceState.Parse(state.ToJson()).Get("a")!;
        Assert.Equal((UiPreviewScaling.Expand, 800, 600), (stored.Scaling, stored.ReferenceWidth, stored.ReferenceHeight));

        var clean = UiDocumentViews.Clean(new UiDocumentView { Scaling = (UiPreviewScaling)99, ReferenceWidth = -5 });
        Assert.Equal((UiPreviewScaling.FixedPixels, UiPreviewSession.MinimumSize), (clean.Scaling, clean.ReferenceWidth));
    }
}
