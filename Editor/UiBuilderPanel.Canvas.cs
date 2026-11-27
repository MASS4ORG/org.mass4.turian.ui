using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderPanel
{
    Rect canvasArea;
    UiNodeId? hovered;

    void Canvas(Gui gui)
    {
        var theme = UiBuilderStyle.Theme;
        using (gui.Node(-1, -1, "ui/canvas").Expand().Direction(Axis.Vertical).Gap(theme.Scale(theme.Spacing)).Enter())
        {
            UiBuilderStyle.Header(gui, CanvasTitle(), "canvas/title");
            using (gui.Node(-1, -1, "ui/canvas/area").Expand().AlignContentX(0.5f).AlignContentY(0.5f).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    canvasArea = gui.CurrentNode.Rect;
                }

                if (documents.View.Zoom > 0)
                {
                    gui.Scroll();
                }

                if (documents.Preview is { Image: { } image } preview)
                {
                    Surface(gui, preview, image);
                }
            }

            if (DataOpen && documents.Preview is { } data)
            {
                DataEditor(gui, data);
            }
        }
    }

    string CanvasTitle()
    {
        var preview = documents.Preview;
        return preview is null ? "Preview" : $"Preview {preview.Width}x{preview.Height}"
                                              + (preview.IsStale ? " (last valid render)" : string.Empty);
    }

    // The sample data is workspace state: edits go to the controller, which keeps them out of the document.
    void DataEditor(Gui gui, UiPreviewSession preview)
    {
        var theme = UiBuilderStyle.Theme;
        var gap = theme.Scale(theme.Spacing);
        using (gui.Node(-1, -1, "ui/data").ExpandWidth().Direction(Axis.Vertical).Gap(gap).Enter())
        {
            using (gui.Node(-1, UiBuilderStyle.Row, "ui/data/header").ExpandWidth().Direction(Axis.Horizontal)
                       .Gap(UiBuilderStyle.Gap).Enter())
            {
                var title = preview.DataError is { } error ? "Invalid JSON: " + error : "Preview data (JSON)";
                UiBuilderStyle.Text(gui, title, "data/title", preview.DataError is null ? theme.InkDim : theme.Error);
                var session = documents.Session;
                if (UiBuilderStyle.Button(gui, "Seed", "data/seed", theme.Scale(48f), session is not null,
                        tooltip: "Fill in a sample for every binding path the document uses"))
                {
                    Defer(() => documents.SetData(UiPreviewData.Seed(documents.Session!.Tree)));
                }

                if (UiBuilderStyle.Button(gui, "Clear", "data/clear", theme.Scale(48f), preview.DataJson.Length > 0))
                {
                    Defer(() => documents.SetData(string.Empty));
                }
            }

            using (gui.Node(-1, theme.Scale(140f), "ui/data/body").ExpandWidth().Enter())
            {
                var typed = preview.DataJson;
                gui.TextArea(ref typed, "{ \"Title\": \"Sample\", \"Items\": [ { \"Name\": \"One\" } ] }",
                    id: "ui/data/text").Expand();
                if (gui.Pass == Pass.Pass2Render && !string.Equals(typed, preview.DataJson, StringComparison.Ordinal))
                {
                    Defer(() => documents.SetData(typed));
                }
            }
        }
    }

    void Surface(Gui gui, UiPreviewSession preview, SKImage image)
    {
        var fit = UiCanvasGeometry.Place(image.Width, image.Height, new Rect(0, 0, canvasArea.W, canvasArea.H),
            documents.View.Zoom);
        var width = Math.Max(fit.W, 1);
        var height = Math.Max(fit.H, 1);
        using (gui.Node(width, height, "ui/canvas/surface").Enter())
        {
            var interactable = gui.GetInteractable();
            if (gui.Pass == Pass.Pass2Render)
            {
                var pointer = UiCanvasGeometry.ToPreview(gui.CurrentNode.Rect, image.Width, gui.Input.MousePosition);
                hovered = interactable.OnHover() && pointer is { } point ? preview.HitTest(point.X, point.Y) : null;
                if (interactable.OnClick())
                {
                    Pick(hovered, CtrlHeld(gui));
                }
            }

            gui.Image(image, width, height);

            // A later child draws over the image; primitives of the surface itself would sit beneath it.
            using (gui.Node(width, height, "ui/canvas/overlay").Absolute(0, 0).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    DrawOutlines(gui, preview, gui.CurrentNode.Rect, image.Width);
                }
            }
        }
    }

    void Pick(UiNodeId? id, bool additive)
    {
        if (documents.Session is not { } session)
        {
            return;
        }

        if (id is not { } picked)
        {
            if (!additive)
            {
                Defer(() => session.Select((UiNodeId?)null));
            }

            return;
        }

        Defer(() =>
        {
            if (additive)
            {
                session.ToggleSelection(picked);
            }
            else
            {
                session.Select(picked);
            }
        });
    }

    void DrawOutlines(Gui gui, UiPreviewSession preview, Rect placed, float imageWidth)
    {
        var theme = UiBuilderStyle.Theme;
        if (hovered is { } hover && documents.Session?.Selection.Contains(hover) != true)
        {
            foreach (var rect in preview.RectsOf(hover))
            {
                gui.DrawRectBorder(UiCanvasGeometry.ToScreen(placed, imageWidth, rect), theme.Info, theme.BorderWidth);
            }
        }

        foreach (var id in documents.Session?.Selection ?? [])
        {
            foreach (var rect in preview.RectsOf(id))
            {
                var screen = UiCanvasGeometry.ToScreen(placed, imageWidth, rect);
                gui.DrawRectBorder(screen, theme.Accent, theme.FocusRingWidth);
            }
        }
    }

    static bool CtrlHeld(Gui gui) =>
        gui.Input.IsKeyDown(KeyboardKey.LeftControl) || gui.Input.IsKeyDown(KeyboardKey.RightControl)
        || gui.Input.IsKeyDown(KeyboardKey.LeftSuper) || gui.Input.IsKeyDown(KeyboardKey.RightSuper);
}
