namespace Turian.Engine.UI;

/// <summary>
/// The editor a color picker opens: a saturation and value area, a hue strip, an alpha strip, number fields for the
/// channels of the picker's mode and a hex field. Each part is a PSS part (<c>ColorArea</c>, <c>HueStrip</c>,
/// <c>AlphaStrip</c>, <c>ColorField</c>, <c>ColorHex</c>) with a drawn fallback while no rule styles it.
/// </summary>
static class UiColorPickerPopup
{
    /// <summary>Stacking order of the popup when its style names no <c>z-index</c>; below tooltips.</summary>
    const int defaultLayer = 5_000;

    const float panelWidth = 216f;
    const float panelGap = 8f;
    const float areaHeight = 140f;
    const float stripHeight = 16f;
    const float fieldWidth = 44f;
    const float labelWidth = 14f;
    const float keyStep = 0.01f;

    /// <summary>Draws the popup as an overlay and returns the color the player has edited it to.</summary>
    public static GuiColor Draw(UiWidgetContext ui, UiColorPickerState state, GuiColor current, bool alpha,
        UiColorMode mode)
    {
        var gui = ui.Gui;
        var classes = ui.Element.Classes;
        var size = ui.FontSize();
        var panelStyle = gui.ResolveStyle("ColorPopup", classes);
        var position = DropdownBehavior.ListPosition(state.Anchor,
            new Vector2(state.Popup.Size.X, state.Popup.Size.Y), gui.LayoutBounds);
        var panel = gui.StyledNode("ColorPopup", classes, null)
            .AbsoluteScreen(position.X, position.Y).Direction(Axis.Vertical).BlockInput();
        ApplyFallbacks(panel, panelStyle);

        var color = state.Color;
        using (panel.Enter())
        {
            gui.SetZIndex(UiValue.TryFloat(panelStyle.Get("z-index"), out var z) ? (int)z : defaultLayer);
            gui.SetEscapesAncestorClips();
            PaintFallbackPanel(gui, panelStyle);
            var enabled = ui.IsEnabled;
            color = DrawArea(ui, state, color, enabled);
            color = DrawStrip(ui, state, color, HsvChannel.Hue, enabled);
            color = alpha ? DrawStrip(ui, state, color, HsvChannel.Alpha, enabled) : color with { A = 1f };
            color = DrawFields(ui, state, color, alpha, ModeOf(mode), size, enabled);
            color = DrawHex(ui, state, color, alpha, size, enabled);
            HandleCancel(ui, state);
        }

        if (gui.Pass == Pass.Pass2Render)
        {
            state.Popup.RecordSize(new Vector2(panel.Rect.W, panel.Rect.H));
            if (!state.SwatchRect.Contains(gui.Input.MousePosition))
            {
                state.Popup.DismissOutside(gui, panel.LocalToScreen(panel.Rect));
            }
        }

        state.Color = color;
        return color.ToColor();
    }

    static IColorPickerMode ModeOf(UiColorMode mode) => mode switch
    {
        UiColorMode.Hsv => ColorPickerModes.Hsv,
        UiColorMode.Hsl => ColorPickerModes.Hsl,
        _ => ColorPickerModes.Rgb,
    };

    static void ApplyFallbacks(LayoutNode panel, ResolvedStyle style)
    {
        if (!style.Has("width"))
        {
            panel.Width(panelWidth);
        }

        if (!style.Has("gap"))
        {
            panel.Gap(panelGap);
        }

        if (!style.Has("padding") && !style.Has("padding-left") && !style.Has("padding-top"))
        {
            panel.Padding(panelGap);
        }
    }

    static void PaintFallbackPanel(Gui gui, ResolvedStyle style)
    {
        if (gui.Pass != Pass.Pass2Render || UiInputParts.HasBox(style))
        {
            return;
        }

        var rect = gui.CurrentNode.Rect;
        gui.DrawRect(rect, GuiColor.FromArgb(245, 38, 38, 42), 4f);
        gui.DrawRectBorder(rect, GuiColor.FromArgb(255, 90, 90, 98), 1f, 4f);
    }

    /// <summary>Cancel closes the popup and hands focus back to the swatch when keys or the gamepad drove it.</summary>
    static void HandleCancel(UiWidgetContext ui, UiColorPickerState state)
    {
        var gui = ui.Gui;
        ui.ClaimCancel();
        if (gui.Pass == Pass.Pass2Render && gui.IsCancelPressed)
        {
            state.Popup.Close();
            state.FocusSwatch = gui.IsKeyboardDriven;
        }
    }

    // ── saturation / value area ─────────────────────────────────────────────

    static Hsva DrawArea(UiWidgetContext ui, UiColorPickerState state, Hsva color, bool enabled)
    {
        var gui = ui.Gui;
        var node = UiInputParts.Node(gui, "ColorArea", Size.Expand(), areaHeight, out _, disabled: !enabled);
        using (node.Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return color;
            }

            var rect = gui.CurrentNode.Rect;
            ColorPaint.FillGradient(gui, rect, GuiColor.White, (color with { S = 1f, V = 1f, A = 1f }).ToColor());
            ColorPaint.FillGradient(gui, rect, GuiColor.Black, GuiColor.FromArgb(0, 0, 0, 0), vertical: true);
            color = Pointer(gui, state, UiColorDrag.Area, enabled, takeFocus: state.FocusArea,
                color, c => ColorPickerGeometry.PickSaturationValue(rect, gui.LocalMousePosition, c));
            color = StepArea(ui, color);
            DrawMarker(gui, ColorPickerGeometry.SaturationValuePoint(rect, color), color.ToColor());
            return color;
        }
    }

    static Hsva StepArea(UiWidgetContext ui, Hsva color)
    {
        var gui = ui.Gui;
        if (!gui.HasFocus())
        {
            return color;
        }

        LeaveOnTab(ui);
        var s = Direction(gui, FocusDirection.Left, FocusDirection.Right) * keyStep;
        var v = Direction(gui, FocusDirection.Down, FocusDirection.Up) * keyStep;
        return color with { S = Math.Clamp(color.S + s, 0f, 1f), V = Math.Clamp(color.V + v, 0f, 1f) };
    }

    // ── strips ──────────────────────────────────────────────────────────────

    static Hsva DrawStrip(UiWidgetContext ui, UiColorPickerState state, Hsva color, HsvChannel channel,
        bool enabled)
    {
        var gui = ui.Gui;
        var hue = channel == HsvChannel.Hue;
        var node = UiInputParts.Node(gui, hue ? "HueStrip" : "AlphaStrip", Size.Expand(), stripHeight, out _,
            disabled: !enabled);
        using (node.Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return color;
            }

            var rect = gui.CurrentNode.Rect;
            PaintStrip(gui, rect, color, hue);
            var drag = hue ? UiColorDrag.Hue : UiColorDrag.Alpha;
            color = Pointer(gui, state, drag, enabled, takeFocus: false, color, c =>
                ColorPickerGeometry.WithChannel(c, channel,
                    ColorPickerGeometry.StripFraction(rect, gui.LocalMousePosition, vertical: false)));
            color = StepStrip(ui, color, channel);
            var x = rect.X + (ColorPickerGeometry.ChannelFraction(color, channel) * rect.W);
            DrawMarkerLine(gui, x, rect);
            return color;
        }
    }

    static void PaintStrip(Gui gui, Rect rect, Hsva color, bool hue)
    {
        if (hue)
        {
            ColorPaint.FillGradient(gui, rect, ColorPaint.HueStops);
            return;
        }

        ColorPaint.FillChecker(gui, rect, GuiColor.FromArgb(255, 70, 70, 74), GuiColor.FromArgb(255, 110, 110, 116));
        var solid = (color with { A = 1f }).ToColor();
        ColorPaint.FillGradient(gui, rect, GuiColor.FromArgb(0, solid), solid);
    }

    static Hsva StepStrip(UiWidgetContext ui, Hsva color, HsvChannel channel)
    {
        var gui = ui.Gui;
        if (!gui.HasFocus())
        {
            return color;
        }

        LeaveOnTab(ui);
        LeaveVertically(ui);
        var current = ColorPickerGeometry.ChannelFraction(color, channel);
        var target = gui.Input.IsKeyPressed(KeyboardKey.Home) ? 0f
            : gui.Input.IsKeyPressed(KeyboardKey.End) ? 1f
            : current + (Direction(gui, FocusDirection.Left, FocusDirection.Right) * keyStep);
        return Math.Abs(target - current) < float.Epsilon
            ? color
            : ColorPickerGeometry.WithChannel(color, channel, target);
    }

    static void LeaveVertically(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        if (gui.IsNavigationPressed(FocusDirection.Up))
        {
            ui.LeaveFocus(FocusDirection.Up);
        }
        else if (gui.IsNavigationPressed(FocusDirection.Down))
        {
            ui.LeaveFocus(FocusDirection.Down);
        }
    }

    // ── shared pointer and key handling ─────────────────────────────────────

    /// <summary>
    /// Registers the current node as a focus target, starts a drag on a press, follows it until release and returns
    /// the picked color.
    /// </summary>
    static Hsva Pointer(Gui gui, UiColorPickerState state, UiColorDrag drag, bool enabled, bool takeFocus, Hsva color,
        Func<Hsva, Hsva> pick)
    {
        gui.RegisterFocusable(enabled, enabled, claimsArrowKeys: true);
        if (!enabled)
        {
            return color;
        }

        if (takeFocus)
        {
            state.FocusArea = false;
            gui.RequestFocus(FocusReason.Keyboard);
        }

        if (gui.GetInteractable().OnClick())
        {
            gui.RequestFocus(FocusReason.Mouse);
            state.Drag = drag;
        }

        if (!gui.Input.IsMouseButtonDown(MouseButton.Left))
        {
            state.Drag = UiColorDrag.None;
        }

        return state.Drag == drag ? pick(color) : color;
    }

    /// <summary>The gamepad's tab actions move on to the next or previous control of the popup.</summary>
    static void LeaveOnTab(UiWidgetContext ui)
    {
        var gui = ui.Gui;
        if (gui.IsSemanticActionPressed(SemanticAction.NextTab))
        {
            ui.LeaveFocus(FocusDirection.Next);
        }
        else if (gui.IsSemanticActionPressed(SemanticAction.PreviousTab))
        {
            ui.LeaveFocus(FocusDirection.Previous);
        }
    }

    static float Direction(Gui gui, FocusDirection negative, FocusDirection positive) =>
        (gui.IsNavigationPressed(positive) ? 1f : 0f) - (gui.IsNavigationPressed(negative) ? 1f : 0f);

    static void DrawMarker(Gui gui, Vector2 point, GuiColor fill)
    {
        gui.DrawCircle(point, 6f, GuiColor.White);
        gui.DrawCircle(point, 4.5f, fill);
        gui.DrawRectBorder(new Rect(point.X - 6f, point.Y - 6f, 12f, 12f), GuiColor.FromArgb(255, 20, 20, 20), 1f,
            6f);
    }

    static void DrawMarkerLine(Gui gui, float x, Rect rect)
    {
        gui.DrawRect(new Rect(x - 1.5f, rect.Y - 1f, 3f, rect.H + 2f), GuiColor.White);
        gui.DrawRectBorder(new Rect(x - 1.5f, rect.Y - 1f, 3f, rect.H + 2f), GuiColor.FromArgb(255, 20, 20, 20), 1f);
    }

    // ── channel fields and hex ──────────────────────────────────────────────

    static Hsva DrawFields(UiWidgetContext ui, UiColorPickerState state, Hsva color, bool alpha,
        IColorPickerMode mode, float size, bool enabled)
    {
        var gui = ui.Gui;
        var row = gui.Node(-1, -1, "color/channels").Direction(Axis.Horizontal).Gap(4f);
        using (row.Enter())
        {
            var count = mode.Channels.Count;
            Span<float> values = stackalloc float[count];
            mode.Read(color, values);
            var edited = false;
            for (var i = 0; i < count; i++)
            {
                edited |= DrawField(ui, state.Fields[i], mode.Channels[i].Label, mode.Channels[i], size, enabled,
                    ref values[i]);
            }

            if (edited)
            {
                color = mode.Write(color, values);
            }

            if (alpha)
            {
                var a = color.A * 255f;
                var channel = new ColorChannel("A", 0f, 255f);
                if (DrawField(ui, state.Fields[count], channel.Label, channel, size, enabled, ref a))
                {
                    color = color with { A = a / 255f };
                }
            }
        }

        return color;
    }

    /// <summary>One labelled number field; true when the player committed a number into it.</summary>
    static bool DrawField(UiWidgetContext ui, NumberFieldBehavior field, string label, ColorChannel channel,
        float size, bool enabled, ref float value)
    {
        var gui = ui.Gui;
        var height = TextGeometry.LineHeight(size) + 6f;
        using (gui.Node(labelWidth, height, $"color/label/{label}").AlignContent(0.5f).Enter())
        {
            if (gui.Pass == Pass.Pass2Render)
            {
                gui.DrawText(label, size, UiInputParts.Ink(ui, gui.ResolvePart("ColorField")), font: ui.Font(size),
                    centerInRect: true);
            }
        }

        var node = UiInputParts.Node(gui, "ColorField", fieldWidth, height, out var style, disabled: !enabled);
        using (node.AlignContentY(0.5f).Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return false;
            }

            field.BeginFrame(gui);
            field.Sync(value, channel.Format, mixed: false);
            var committed = field.Update(gui, gui.GetInteractable(), value, channel.Min, channel.Max,
                channel.Format, size, enabled);
            gui.RegisterFocusable(enabled, enabled, claimsArrowKeys: true);
            UiInputParts.DrawBox(gui, style, UiInputParts.Ink(ui, style), 2f);
            UiTextInputs.Paint(ui, field.Buffer, new UiTextOptions(string.Empty), size);
            if (!field.Committed)
            {
                return false;
            }

            value = (float)committed;
            return true;
        }
    }

    static Hsva DrawHex(UiWidgetContext ui, UiColorPickerState state, Hsva color, bool alpha, float size, bool enabled)
    {
        var gui = ui.Gui;
        var node = UiInputParts.Node(gui, "ColorHex", Size.Expand(), TextGeometry.LineHeight(size) + 6f,
            out var style, disabled: !enabled);
        using (node.AlignContentY(0.5f).Enter())
        {
            if (gui.Pass != Pass.Pass2Render)
            {
                return color;
            }

            var edit = state.Hex;
            var hex = ColorText.ToHex(color.ToColor(), alpha);
            if (!edit.IsFocused && !string.Equals(edit.Text, hex, StringComparison.Ordinal))
            {
                edit.SetValue(hex);
            }

            var wasFocused = edit.IsFocused;
            gui.RegisterFocusable(enabled, enabled, claimsArrowKeys: true);
            if (enabled)
            {
                TextEditor.Process(gui, edit, gui.GetInteractable(), size);
            }

            UiInputParts.DrawBox(gui, style, UiInputParts.Ink(ui, style), 2f);
            UiTextInputs.Paint(ui, edit, new UiTextOptions(string.Empty), size);
            return Committed(gui, edit, wasFocused) ? CommitHex(edit, color, hex) : color;
        }
    }

    static bool Committed(Gui gui, TextEditState edit, bool wasFocused) =>
        (edit.IsFocused && gui.Input.IsKeyPressed(KeyboardKey.Enter)) || (wasFocused && !edit.IsFocused);

    /// <summary>Takes the typed hex as the color, or restores the shown one when it is not a color.</summary>
    static Hsva CommitHex(TextEditState edit, Hsva color, string shown)
    {
        if (!ColorText.TryParse(edit.Text, out var parsed))
        {
            edit.SetValue(shown);
            return color;
        }

        return Hsva.FromColor(parsed, color.H, color.S);
    }
}
