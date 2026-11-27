using System.Linq;
using Gaya.Sdk;

namespace Turian.Editor.UI;

/// <summary>The live preview of one UI document, which picks elements and sizes the preview.</summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public sealed partial class UiCanvasPanel(AssetWorkspace workspace, string documentId)
    : UiDocumentPanel(workspace, documentId)
{
    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.canvas";

    Rect canvasArea;
    UiNodeId? hovered;

    /// <summary>Whether the editor of the preview data is open under the preview.</summary>
    internal bool DataOpen { get; set; }

    static ThemeTokens Theme => UiBuilderStyle.Theme;

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        using (gui.Node().Expand().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap).Padding(UiBuilderStyle.Gap).Enter())
        {
            Toolbar(gui, open);
            Banners(gui, tab, open);
            Diagnostics(gui, open);
            Canvas(gui, open);
        }
    }

    void Canvas(Gui gui, UiWorkspaceDocument open)
    {
        using (gui.Node(-1, -1, "ui/canvas").Expand().Direction(Axis.Vertical).Gap(Theme.Scale(Theme.Spacing)).Enter())
        {
            var preview = open.Preview;
            var stale = preview.IsStale ? " (last valid render)" : string.Empty;
            UiBuilderStyle.Header(gui, $"Preview {preview.Width}x{preview.Height}{stale}", "canvas/title");
            using (gui.Node(-1, -1, "ui/canvas/area").Expand().AlignContentX(0.5f).AlignContentY(0.5f).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    canvasArea = gui.CurrentNode.Rect;
                }

                if (open.Views.View.Zoom > 0)
                {
                    gui.Scroll();
                }

                if (preview.Image is { } image)
                {
                    Surface(gui, open, image);
                }
            }

            if (DataOpen)
            {
                DataEditor(gui, open);
            }
        }
    }

    // The sample data is workspace state: edits go to the view, which keeps them out of the document.
    void DataEditor(Gui gui, UiWorkspaceDocument open)
    {
        var preview = open.Preview;
        var gap = Theme.Scale(Theme.Spacing);
        using (gui.Node(-1, -1, "ui/data").ExpandWidth().Direction(Axis.Vertical).Gap(gap).Enter())
        {
            using (gui.Node(-1, UiBuilderStyle.Row, "ui/data/header").ExpandWidth().Direction(Axis.Horizontal)
                       .Gap(UiBuilderStyle.Gap).Enter())
            {
                var title = preview.DataError is { } error ? "Invalid JSON: " + error : "Preview data (JSON)";
                UiBuilderStyle.Text(gui, title, "data/title", preview.DataError is null ? Theme.InkDim : Theme.Error);
                if (UiBuilderStyle.Button(gui, "Seed", "data/seed", Theme.Scale(48f),
                        tooltip: "Fill in a sample for every binding path the document uses"))
                {
                    open.Defer(() => open.Views.SetData(UiPreviewData.Seed(open.Session.Tree)));
                }

                if (UiBuilderStyle.Button(gui, "Clear", "data/clear", Theme.Scale(48f), preview.DataJson.Length > 0))
                {
                    open.Defer(() => open.Views.SetData(string.Empty));
                }
            }

            using (gui.Node(-1, Theme.Scale(140f), "ui/data/body").ExpandWidth().Enter())
            {
                var typed = preview.DataJson;
                gui.TextArea(ref typed, "{ \"Title\": \"Sample\", \"Items\": [ { \"Name\": \"One\" } ] }",
                    id: "ui/data/text").Expand();
                if (gui.Pass == Pass.Pass2Render && !string.Equals(typed, preview.DataJson, StringComparison.Ordinal))
                {
                    open.Defer(() => open.Views.SetData(typed));
                }
            }
        }
    }

    void Surface(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        var fit = UiCanvasGeometry.Place(image.Width, image.Height, new Rect(0, 0, canvasArea.W, canvasArea.H),
            open.Views.View.Zoom);
        var width = Math.Max(fit.W, 1);
        var height = Math.Max(fit.H, 1);
        using (gui.Node(width, height, "ui/canvas/surface").Enter())
        {
            var interactable = gui.GetInteractable();
            if (gui.Pass == Pass.Pass2Render)
            {
                var pointer = UiCanvasGeometry.ToPreview(gui.CurrentNode.Rect, image.Width, gui.Input.MousePosition);
                hovered = interactable.OnHover() && pointer is { } point
                    ? open.Preview.HitTest(point.X, point.Y)
                    : null;
                if (interactable.OnClick())
                {
                    Pick(open, hovered, CtrlHeld(gui));
                }
            }

            gui.Image(image, width, height);

            // A later child draws over the image; primitives of the surface itself would sit beneath it.
            using (gui.Node(width, height, "ui/canvas/overlay").Absolute(0, 0).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    DrawOutlines(gui, open, gui.CurrentNode.Rect, image.Width);
                }
            }
        }
    }

    static void Pick(UiWorkspaceDocument open, UiNodeId? id, bool additive)
    {
        if (id is not { } picked)
        {
            if (!additive)
            {
                open.Defer(() => open.Select([]));
            }

            return;
        }

        open.Defer(() =>
        {
            if (additive)
            {
                open.Session.ToggleSelection(picked);
            }
            else
            {
                open.Select([picked]);
            }
        });
    }

    void DrawOutlines(Gui gui, UiWorkspaceDocument open, Rect placed, float imageWidth)
    {
        if (hovered is { } hover && !open.Session.Selection.Contains(hover))
        {
            foreach (var rect in open.Preview.RectsOf(hover))
            {
                gui.DrawRectBorder(UiCanvasGeometry.ToScreen(placed, imageWidth, rect), Theme.Info, Theme.BorderWidth);
            }
        }

        foreach (var id in open.Session.Selection)
        {
            foreach (var rect in open.Preview.RectsOf(id))
            {
                var screen = UiCanvasGeometry.ToScreen(placed, imageWidth, rect);
                gui.DrawRectBorder(screen, Theme.Accent, Theme.FocusRingWidth);
            }
        }
    }

    static bool CtrlHeld(Gui gui) =>
        gui.Input.IsKeyDown(KeyboardKey.LeftControl) || gui.Input.IsKeyDown(KeyboardKey.RightControl)
        || gui.Input.IsKeyDown(KeyboardKey.LeftSuper) || gui.Input.IsKeyDown(KeyboardKey.RightSuper);
}
