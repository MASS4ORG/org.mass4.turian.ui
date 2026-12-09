namespace Turian.Tests;

/// <summary>The canvas's resize handles driven through the panel, and the layout overlay's setting.</summary>
public sealed class UiResizeCanvasTests : IDisposable
{
    const string Source = """
        <UI>
          <VisualElement name="root" style="width: 300px; height: 200px; flex-direction: row">
            <VisualElement name="box" style="width: 100px; height: 60px" />
            <VisualElement name="fill" style="flex-grow: 1; height: 60px" />
            <Label name="label" text="Hi" />
          </VisualElement>
        </UI>
        """;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    AssetWorkspace Workspace => project.Workspace;

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    /// <summary>Dragging the corner writes the new width and height into the style, as one undo step, and never picks.</summary>
    [Fact]
    public void CornerDragWritesTheSizeAsOneUndoStep()
    {
        var (_, document, path) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        var box = StartWith(panel, document, "box");
        var corner = Center(driver.Node("handle/corner").Rect);
        var start = document.Preview.RectsOf(box)[0];

        driver.Input.IsKeyDown(GKey.LeftAlt).Returns(true);
        driver.Drag(panel, corner, corner + new Vector2(40, 10));
        driver.Input.IsKeyDown(GKey.LeftAlt).Returns(false);

        Assert.Contains($"width: {start.W + 40:0}px; height: {start.H + 10:0}px", document.Session.Source,
            StringComparison.Ordinal);
        Assert.Equal(box, Assert.Single(document.Session.Selection));
        Assert.Equal(Source, File.ReadAllText(path));

        Assert.True(document.Session.Undo());
        Assert.Equal(Source, document.Session.Source);
        Assert.False(document.Session.Undo());
    }

    /// <summary>A dragged right edge snaps to the right edge of another element when it is near, unless Alt is held.</summary>
    [Fact]
    public void TheDraggedEdgeSnapsToAnotherElementsEdge()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        var box = StartWith(panel, document, "box");
        var root = document.Preview.RectsOf(document.Session.Tree.Named("root"))[0];
        var start = document.Preview.RectsOf(box)[0];
        var rightEdge = root.X + root.W;
        var right = Center(driver.Node("handle/right").Rect);

        driver.Drag(panel, right, right + new Vector2(rightEdge - 3 - (start.X + start.W), 0));

        Assert.Contains($"width: {rightEdge - start.X:0}px", document.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>A handle of an axis the layout derives is disabled: a press on it changes nothing and keeps the selection.</summary>
    [Fact]
    public void PressingADisabledHandleChangesNothing()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        var fill = StartWith(panel, document, "fill");
        var right = Center(driver.Node("handle/right").Rect);

        driver.Drag(panel, right, right + new Vector2(30, 0));

        Assert.Equal(Source, document.Session.Source);
        Assert.Equal(fill, Assert.Single(document.Session.Selection));
    }

    /// <summary>A fitted width takes the right handle, which writes a width into an element that had none.</summary>
    [Fact]
    public void TheRightHandleWritesAFittedWidth()
    {
        var (_, document, _) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        var label = StartWith(panel, document, "label");
        var start = document.Preview.RectsOf(label)[0];
        var right = Center(driver.Node("handle/right").Rect);

        driver.Input.IsKeyDown(GKey.LeftAlt).Returns(true);
        driver.Drag(panel, right, right + new Vector2(30, 0));
        driver.Input.IsKeyDown(GKey.LeftAlt).Returns(false);

        Assert.Contains($"<Label name=\"label\" text=\"Hi\" style=\"width: {MathF.Round(start.W + 30):0}px\" />",
            document.Session.Source, StringComparison.Ordinal);
    }

    /// <summary>The layout overlays are on by default, the setting is remembered per document, and drawing never edits the source.</summary>
    [Fact]
    public void LayoutOverlaysAreRememberedAndNeverEditTheDocument()
    {
        var (tab, document, path) = project.Open("a.ui", Source);
        var panel = new UiCanvasPanel(Workspace, document.Id);
        Assert.True(document.Views.View.LayoutOverlays);
        StartWith(panel, document, "box");
        document.Views.SetLayoutOverlays(false);
        driver.Draw(panel);
        document.Views.SetLayoutOverlays(true);
        driver.Draw(panel);
        document.Views.SetLayoutOverlays(false);
        document.BeginFrame();
        Workspace.Close(tab);

        var reopened = (UiWorkspaceDocument)Workspace.Open(path)!.Document!;
        reopened.BeginFrame();

        Assert.False(reopened.Views.View.LayoutOverlays);
        Assert.False(reopened.Session.IsDirty);
        Assert.Equal(Source, File.ReadAllText(path));
    }

    // Opens the canvas at a 1:1 scale, selects one element and draws it, so the handles sit where the layout put them.
    UiNodeId StartWith(UiCanvasPanel panel, UiWorkspaceDocument document, string name)
    {
        driver.Draw(panel);
        Press(panel, GKey.D1);
        var id = document.Session.Tree.Named(name);
        document.Session.Select([id]);
        driver.Draw(panel);
        driver.Draw(panel);
        return id;
    }

    static Vector2 Center(Rect rect) => new(rect.X + (rect.W / 2f), rect.Y + (rect.H / 2f));

    // Presses a key once and draws the panel for it.
    void Press(UiCanvasPanel panel, GKey key)
    {
        driver.Input.IsKeyPressed(key).Returns(true);
        driver.Draw(panel);
        driver.Input.IsKeyPressed(key).Returns(false);
        driver.Draw(panel);
    }
}
