namespace Turian.Engine.UI;

/// <summary>
/// A presenter of timed notifications pinned to a screen <c>corner</c>. Each time its bindable <c>text</c> changes to a new
/// non-empty value a toast is queued; it fades in (<c>fade-in-seconds</c>), stays for <c>duration</c> seconds, fades out
/// (<c>fade-out-seconds</c>) and is dismissed early by a press when <c>dismiss-on-click</c>. Toasts stack from the
/// corner, <c>margin</c> from the screen edge, each at most <c>max-width</c> wide and <c>padding</c> larger than its single
/// line of text. The element's rule styles every toast (text color, <c>font-size</c>, <c>z-index</c>) and an
/// <c>Accent</c> part with a <c>width</c> draws a bar at the toast's left edge.
/// </summary>
[PublicAPI]
[UiWidget(Category = "Overlays", Description = "Shows timed notifications whenever its text changes.")]
public sealed class ToastWidget : UiWidget
{
    /// <summary>Gap between stacked toasts.</summary>
    const float spacing = 8f;

    /// <summary>Line height as a multiple of the font size.</summary>
    const float lineHeight = 1.25f;

    /// <summary>The localized text of the next toast; a new non-empty value queues one.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <summary>The corner toasts are pinned to.</summary>
    public UiToastCorner Corner { get; set; } = UiToastCorner.BottomRight;

    /// <summary>How long a toast stays, in seconds.</summary>
    public float Duration { get; set; } = 3f;

    /// <summary>The seconds a toast takes to fade in.</summary>
    public float FadeInSeconds { get; set; } = 0.15f;

    /// <summary>The seconds a toast takes to fade out before it expires.</summary>
    public float FadeOutSeconds { get; set; } = 0.35f;

    /// <summary>The widest a toast gets, in pixels.</summary>
    public float MaxWidth { get; set; } = 320f;

    /// <summary>The space around the text, in pixels.</summary>
    public float Padding { get; set; } = 12f;

    /// <summary>The distance from the screen edge, in pixels.</summary>
    public float Margin { get; set; } = 16f;

    /// <summary>Whether a press on a toast dismisses it.</summary>
    public bool DismissOnClick { get; set; } = true;

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        var state = ui.GetOrAddState<ToastState>("toasts");
        if (gui.Pass == Pass.Pass1Build)
        {
            Update(ui, state);
        }

        var stacked = 0f;
        RenderVisible(ui, state, ref stacked);
        if (state.Queue.Visible.Count == 0 && ui.WindowOpenForced)
        {
            RenderToast(ui, Text.Length > 0 ? Text : "Toast", 1f, ref stacked);
        }
    }

    /// <summary>Queues a toast when the text changed to a new non-empty value, and drops the expired ones.</summary>
    void Update(UiWidgetContext ui, ToastState state)
    {
        var gui = ui.Gui;
        if (Text.Length > 0 && !string.Equals(Text, ui.GetState<string?>("text", null), StringComparison.Ordinal))
        {
            state.Queue.Enqueue(gui, Text, Duration);
        }

        ui.SetState("text", Text);
        state.Queue.Update(gui);
    }

    /// <summary>Draws every visible toast, fading it, and dismisses the ones a press hit.</summary>
    void RenderVisible(UiWidgetContext ui, ToastState state, ref float stacked)
    {
        var gui = ui.Gui;
        foreach (var entry in state.Queue.Visible)
        {
            var now = gui.Clock.Elapsed;
            var opacity = entry.Opacity(now, FadeInSeconds, FadeOutSeconds);
            entry.RequestFrames(gui, now, FadeInSeconds, FadeOutSeconds);
            if (RenderToast(ui, entry.Payload, opacity, ref stacked))
            {
                state.Queue.Dismiss(entry);
            }
        }
    }

    /// <summary>Draws one toast under the ones before it; returns whether a press dismissed it.</summary>
    bool RenderToast(UiWidgetContext ui, string text, float opacity, ref float stacked)
    {
        var gui = ui.Gui;
        var fontSize = ui.FontSize();
        var width = Math.Min(gui.MeasureTextWidth(text, fontSize) + (Padding * 2f), MaxWidth);
        var height = (fontSize * lineHeight) + (Padding * 2f);
        var position = Position(gui.LayoutBounds, width, height, stacked);
        stacked += height + spacing;

        var node = ui.Node(attributeSize: false, configure: n => n.Width(width).Height(height)
            .AbsoluteScreen(position.X, position.Y).AlignContentX(0.5f).AlignContentY(0.5f)
            .HitTestVisible(DismissOnClick));
        using (node.Enter())
        {
            ui.ReportBounds(node);
            gui.SetZIndex((int)ui.StyleFloat("z-index", UiParts.PopupLayer));
            gui.SetEscapesAncestorClips();
            gui.SetOpacity(opacity * gui.CurrentNode.Scope.Get<LayoutNodeScopeOpacity>().Value);
            ui.DrawBackground();
            DrawAccent(gui, position, height);
            ui.DrawLabel(text);
            return gui.Pass == Pass.Pass2Render && DismissOnClick && opacity > 0f
                   && gui.Input.IsMouseButtonPressed(MouseButton.Left) && gui.IsPointerIn(node.Rect);
        }
    }

    /// <summary>Draws the <c>Accent</c> part, a bar the stylesheet gives a <c>width</c> and color.</summary>
    static void DrawAccent(Gui gui, Vector2 position, float height)
    {
        var style = gui.ResolvePart("Accent");
        var width = UiModifiers.PartLength(style, "width", 0f);
        if (width > 0f)
        {
            gui.DrawStyledBox(style, new Rect(position.X, position.Y, width, height));
        }
    }

    /// <summary>The top-left corner of a toast stacked <paramref name="stacked"/> pixels in from its corner.</summary>
    Vector2 Position(Rect screen, float width, float height, float stacked)
    {
        var left = Corner is UiToastCorner.TopLeft or UiToastCorner.BottomLeft;
        var top = Corner is UiToastCorner.TopLeft or UiToastCorner.TopRight;
        return new Vector2(
            left ? screen.X + Margin : screen.X + screen.W - Margin - width,
            top ? screen.Y + Margin + stacked : screen.Y + screen.H - Margin - height - stacked);
    }
}
