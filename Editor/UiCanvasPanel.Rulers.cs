namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    const float RulerThickness = 26f;
    const float MinTickSpacing = 64f;
    const float TickLength = 6f;

    // The ticks of each strip, decided in the build pass so both passes lay out the same label nodes.
    readonly List<float> topTicks = [];
    readonly List<float> leftTicks = [];

    // Rulers along the top and left of the canvas: ticks in preview pixels, a marker at the pointer, and a press that
    // starts a guide. The top ruler makes horizontal guides, the left one vertical guides.
    void Rulers(Gui gui, UiWorkspaceDocument open, SKImage image, float inset)
    {
        using (gui.Node(viewport.W, inset, "ui/canvas/ruler/top").Absolute(inset, 0).Enter())
        {
            RulerStrip(gui, open, image, top: true, inset);
        }

        using (gui.Node(inset, viewport.H, "ui/canvas/ruler/left").Absolute(0, inset).Enter())
        {
            RulerStrip(gui, open, image, top: false, inset);
        }
    }

    void RulerStrip(Gui gui, UiWorkspaceDocument open, SKImage image, bool top, float inset)
    {
        var interactable = gui.GetInteractable();
        var ticks = top ? topTicks : leftTicks;
        if (gui.Pass == Pass.Pass1Build)
        {
            ticks.Clear();
            ticks.AddRange(RulerTicks(open, image, top));
        }

        if (gui.Pass == Pass.Pass2Render)
        {
            if (guideDrag < 0 && interactable.OnHover() && gui.Input.IsMouseButtonPressed(MouseButton.Left))
            {
                CreateGuide(open, image, top ? UiGuideAxis.Horizontal : UiGuideAxis.Vertical, gui.Input.MousePosition);
            }

            DrawRuler(gui, open, image, top, ticks, inset);
        }

        var placed = ScreenPlaced(open, image);
        var scale = placed.W / open.Preview.LayoutWidth;
        for (var i = 0; i < ticks.Count; i++)
        {
            var along = ((top ? placed.X : placed.Y) + (ticks[i] * scale)) - (top ? viewport.X : viewport.Y);
            var label = top ? new Rect(along + 2, 0, Theme.Scale(40f), inset) : new Rect(0, along + 2, inset, Theme.Scale(14f));
            using (gui.Node(label.W, label.H, $"ui/canvas/ruler/{(top ? "x" : "y")}/{i}").Absolute(label.X, label.Y)
                       .Enter())
            {
                // Text is laid out in the build pass, so both passes must reach it.
                gui.DrawText(UiRulerScale.Label(ticks[i]), Theme.Text(Theme.FontSizeSmall), Theme.InkDim,
                    centerInRect: false);
            }
        }
    }

    // The preview values with a tick, from the zoom and the visible part of the preview.
    List<float> RulerTicks(UiWorkspaceDocument open, SKImage image, bool top)
    {
        var placed = ScreenPlaced(open, image);
        var scale = placed.W / open.Preview.LayoutWidth;
        if (scale <= 0f)
        {
            return [];
        }

        var origin = top ? placed.X : placed.Y;
        var start = top ? viewport.X : viewport.Y;
        var length = top ? viewport.W : viewport.H;
        var step = UiRulerScale.Step(scale, Theme.Scale(MinTickSpacing));
        return [.. UiRulerScale.Ticks((start - origin) / scale, (start + length - origin) / scale, step)];
    }

    void DrawRuler(Gui gui, UiWorkspaceDocument open, SKImage image, bool top, List<float> ticks, float inset)
    {
        var strip = gui.CurrentNode.Rect;
        gui.DrawBackgroundRect(Theme.Chrome);
        var placed = ScreenPlaced(open, image);
        var scale = placed.W / open.Preview.LayoutWidth;
        var tick = Theme.Scale(TickLength);
        foreach (var value in ticks)
        {
            var at = (top ? placed.X : placed.Y) + (value * scale);
            gui.DrawRectFilled(top
                ? new Rect(at, strip.Y + strip.H - tick, 1, tick)
                : new Rect(strip.X + strip.W - tick, at, tick, 1), Theme.InkDim);
        }

        // The marker shows where the pointer is along this ruler, while it is over the canvas.
        var pointer = gui.Input.MousePosition;
        if (top && pointer.X >= viewport.X && pointer.X <= viewport.X + viewport.W)
        {
            gui.DrawRectFilled(new Rect(pointer.X, strip.Y, 1, strip.H), Theme.Info);
        }
        else if (!top && pointer.Y >= viewport.Y && pointer.Y <= viewport.Y + viewport.H)
        {
            gui.DrawRectFilled(new Rect(strip.X, pointer.Y, strip.W, 1), Theme.Info);
        }
    }
}
