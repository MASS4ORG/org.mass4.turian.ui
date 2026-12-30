using System.Linq;
using System.Numerics;

namespace Turian.Editor.UI;

/// <summary>
/// The live preview of one UI document, which picks elements, pans and zooms, and shows rulers and guides.
/// </summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public sealed partial class UiCanvasPanel(AssetWorkspace workspace, string documentId)
    : UiDocumentPanel(workspace, documentId), IPanel
{
    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.canvas";

    Rect canvasArea;
    Rect viewport;
    UiNodeId? hovered;
    bool focused;

    // Where and on what the last press landed: only a second press there makes a double-click.
    UiNodeId? pressedElement;
    Vector2 pressedAt;

    // Set while a navigation or guide gesture owns this frame's pointer, so the press does not also pick.
    bool consumed;

    /// <summary>Whether the editor of the preview data is open under the preview.</summary>
    internal bool DataOpen { get; set; }

    static ThemeTokens Theme => UiBuilderStyle.Theme;

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        using (gui.Node().Expand().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap).Padding(UiBuilderStyle.Gap).Enter())
        {
            Banners(gui, tab, open);
            Diagnostics(gui, open);
            Breadcrumbs(gui, open);
            Toolbar(gui, open);
            Canvas(gui, open);
        }
    }

    void Canvas(Gui gui, UiWorkspaceDocument open)
    {
        using (gui.Node(-1, -1, "ui/canvas").Expand().Direction(Axis.Vertical).Gap(Theme.Scale(Theme.Spacing)).Enter())
        {
            using (gui.Node(-1, -1, "ui/canvas/row").Expand().Direction(Axis.Horizontal).Gap(UiBuilderStyle.Gap).Enter())
            {
                Area(gui, open);
                SliceEditor(gui, open);
            }

            if (DataOpen)
            {
                DataEditor(gui, open);
            }
        }
    }

    void Area(Gui gui, UiWorkspaceDocument open)
    {
        var preview = open.Preview;
        using (gui.Node(-1, -1, "ui/canvas/area").Expand().Enter())
        {
            if (gui.Pass == Pass.Pass2Render)
            {
                canvasArea = gui.CurrentNode.Rect;
                consumed = false;
            }

            var inset = Inset(open);
            var size = new Vector2(Math.Max(0, canvasArea.W - inset), Math.Max(0, canvasArea.H - inset));
            viewport = new Rect(canvasArea.X + inset, canvasArea.Y + inset, size.X, size.Y);
            if (preview.Image is { Width: > 0, Height: > 0 } image)
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    PressWhileEditing(gui, open);
                    GuideDrag(gui, open, image);
                    Resize(gui, open, image);
                    Move(gui, open, image);
                }

                using (gui.Node(size.X, size.Y, "ui/canvas/viewport").Absolute(inset, inset).Enter())
                {
                    // The clip keeps the surface inside the viewport, clear of the rulers.
                    gui.ClipContent();
                    if (gui.Pass == Pass.Pass2Render)
                    {
                        Navigate(gui, open, image);
                    }

                    Surface(gui, open, image);
                }

                if (inset > 0)
                {
                    Rulers(gui, open, image, inset);
                }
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

    // The ruler strips take a band along the top and left edges of the canvas area, only while they show.
    float Inset(UiWorkspaceDocument open) => open.Views.View.RulersVisible ? Theme.Scale(RulerThickness) : 0f;

    // The preview's rectangle in viewport coordinates, which the pan, zoom and rulers all read.
    Rect Placed(UiWorkspaceDocument open, SKImage image) => UiCanvasGeometry.Place(image.Width, image.Height,
        new Rect(0, 0, viewport.W, viewport.H), open.Views.View.Zoom, new Vector2(open.Views.View.PanX, open.Views.View.PanY));

    // The same rectangle in screen coordinates, for the rulers and guides that sit outside the viewport.
    Rect ScreenPlaced(UiWorkspaceDocument open, SKImage image)
    {
        var local = Placed(open, image);
        return new Rect(viewport.X + local.X, viewport.Y + local.Y, local.W, local.H);
    }

    void Surface(Gui gui, UiWorkspaceDocument open, SKImage image)
    {
        var local = Placed(open, image);
        var width = Math.Max(local.W, 1);
        var height = Math.Max(local.H, 1);
        var units = open.Preview.LayoutWidth;
        using (gui.Node(width, height, "ui/canvas/surface").Absolute(local.X, local.Y).Enter())
        {
            var interactable = gui.GetInteractable();
            if (gui.Pass == Pass.Pass2Render)
            {
                var pointer = UiCanvasGeometry.ToPreview(gui.CurrentNode.Rect, units, gui.Input.MousePosition);
                hovered = interactable.OnHover() && pointer is { } point
                    ? open.Preview.Pick(point.X, point.Y)
                    : null;
                if (interactable.OnClick(out var clicks) && !consumed)
                {
                    Press(open, clicks, CtrlHeld(gui.Input), gui.Input.MousePosition);
                }
            }

            gui.Image(image, width, height);
            PaletteDrop(gui, open);

            // A later child draws over the image; primitives of the surface itself would sit beneath it.
            using (gui.Node(width, height, "ui/canvas/overlay").Absolute(0, 0).Enter())
            {
                if (gui.Pass == Pass.Pass2Render)
                {
                    gui.DrawRectBorder(gui.CurrentNode.Rect, Theme.Border, Theme.BorderWidth);
                    DrawOutlines(gui, open, gui.CurrentNode.Rect, units);
                    DrawGuides(gui, open, gui.CurrentNode.Rect, units);
                    DrawMove(gui, open, gui.CurrentNode.Rect);
                }

                var surface = new Rect(0, 0, width, height);
                ResizeHandles(gui, open, surface, units);
                SelectionTag(gui, open, surface);
                TextEditor(gui, open, surface);
            }
        }
    }

    void Press(UiWorkspaceDocument open, int clicks, bool additive, Vector2 pointer)
    {
        // The count covers presses anywhere on the surface, so two quick ones on different elements are no
        // double-click.
        var again = clicks > 1 && hovered == pressedElement && (pointer - pressedAt).Length() <= DragThreshold;
        (pressedElement, pressedAt) = (again ? null : hovered, pointer);
        if (!again || hovered is not { } pressed || !OpenOnDoubleClick(open, pressed))
        {
            PressElement(open, hovered, additive, pointer);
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
        // The layout bands come first, so the outlines draw over them.
        if (open.Views.View.LayoutOverlays)
        {
            DrawLayoutOverlays(gui, open, placed, imageWidth);
        }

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
                gui.DrawRectBorder(screen, Theme.Info, Theme.FocusRingWidth);
            }
        }
    }

    static bool CtrlHeld(IInputHandler input) =>
        input.IsKeyDown(KeyboardKey.LeftControl) || input.IsKeyDown(KeyboardKey.RightControl)
        || input.IsKeyDown(KeyboardKey.LeftSuper) || input.IsKeyDown(KeyboardKey.RightSuper);
}
