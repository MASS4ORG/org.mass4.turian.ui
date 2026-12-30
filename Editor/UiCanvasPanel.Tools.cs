using System.Linq;

namespace Turian.Editor.UI;

/// <summary>What a left press on the canvas does.</summary>
public enum UiCanvasTool
{
    /// <summary>Selects the element under the pointer and drags it.</summary>
    Select,
    /// <summary>Drags the view.</summary>
    Hand,
}

public sealed partial class UiCanvasPanel
{
    const float FitZoom = 0f;

    static readonly Content[] ZoomOptions = [.. UiViewSizes.ZoomSteps.Select(static step => (Content)UiViewSizes.ZoomLabel(step))];
    static readonly Content[] ScalingOptions = [.. Enum.GetValues<UiPreviewScaling>().Select(static mode => (Content)UiPreviewScale.Label(mode))];

    static readonly Content[] DeviceOptions =
        [.. UiViewSizes.Presets.Select(static preset => (Content)$"{preset.Name} ({preset.Width}x{preset.Height})")];

    /// <summary>What a left press on the canvas does.</summary>
    public UiCanvasTool Tool { get; set; }

    // The tools, the zoom, the device the preview stands for, how the UI scales to it, and what the canvas shows. The
    // row wraps, so a narrow canvas keeps every control.
    void Toolbar(Gui gui, UiWorkspaceDocument open)
    {
        var view = open.Views.View;
        var gap = Theme.Scale(Theme.Spacing);
        using (gui.Node(-1, -1, "ui/canvas/toolbar").ExpandWidth().Direction(Axis.Horizontal).Gap(gap).Wrap(0)
                   .AlignContentY(0.5f).Enter())
        {
            Tooled(gui, "tool.select", "tool/select", "Select and move elements (V)", () => Tool = UiCanvasTool.Select,
                engaged: Tool == UiCanvasTool.Select);
            Tooled(gui, "tool.hand", "tool/hand", "Pan the view (H, middle drag, or hold Space)",
                () => Tool = UiCanvasTool.Hand, engaged: Tool == UiCanvasTool.Hand);
            Separator(gui, "a");

            Tooled(gui, "tool.zoom-out", "zoom/out", "Zoom out (-)", () => open.Defer(() => ZoomCenter(open, 1f / KeyZoomFactor)));
            Pick(gui, "zoom", ZoomOptions, Array.FindIndex(UiViewSizes.ZoomSteps, step => Math.Abs(step - view.Zoom) < 0.001f),
                74f, UiViewSizes.ZoomLabel(view.Zoom), index => open.Defer(() => ZoomTo(open, UiViewSizes.ZoomSteps[index])));
            Tooled(gui, "tool.zoom-in", "zoom/in", "Zoom in (+)", () => open.Defer(() => ZoomCenter(open, KeyZoomFactor)));
            Tooled(gui, "tool.fit", "zoom/fit", "Fit the preview (0)", () => open.Views.SetZoom(FitZoom),
                engaged: view.Zoom <= FitZoom);
            Separator(gui, "b");

            DeviceTools(gui, open, view);
            Separator(gui, "c");

            Tooled(gui, "tool.rulers", "rulers", "Rulers and guides", () => open.Views.SetRulers(!view.RulersVisible),
                engaged: view.RulersVisible);
            Tooled(gui, "tool.overlays", "overlays", "Padding, margin and gap of the selection",
                () => open.Views.SetLayoutOverlays(!view.LayoutOverlays), engaged: view.LayoutOverlays);
            Tooled(gui, "tool.data", "data", "Preview data (Ctrl+Shift+D)", () => open.Defer(ToggleData), engaged: DataOpen);
        }
    }

    // The screen the preview stands for: a preset, a size of one's own, either way up, and how the UI scales to it.
    void DeviceTools(Gui gui, UiWorkspaceDocument open, UiDocumentView view)
    {
        Pick(gui, "size", DeviceOptions,
            Array.FindIndex(UiViewSizes.Presets, preset => (preset.Width, preset.Height) == (view.Width, view.Height)),
            170f, "Custom size", index => open.Defer(() =>
                open.Views.SetSize(UiViewSizes.Presets[index].Width, UiViewSizes.Presets[index].Height)));
        SizeField(gui, "size/width", view.Width, "Preview width in pixels", width => open.Views.SetSize(width, view.Height));
        SizeField(gui, "size/height", view.Height, "Preview height in pixels", height => open.Views.SetSize(view.Width, height));
        Tooled(gui, "tool.rotate", "size/rotate", "Turn the screen between landscape and portrait",
            () => open.Defer(() => open.Views.SetSize(open.Views.View.Height, open.Views.View.Width)));
        Pick(gui, "scaling", ScalingOptions, (int)view.Scaling, 150f, string.Empty, index => open.Defer(() =>
            open.Views.SetScaling((UiPreviewScaling)index, view.ReferenceWidth, view.ReferenceHeight)));
        if (view.Scaling != UiPreviewScaling.FixedPixels)
        {
            SizeField(gui, "scaling/width", view.ReferenceWidth, "Reference width the UI is designed for",
                width => open.Views.SetScaling(view.Scaling, width, view.ReferenceHeight));
            SizeField(gui, "scaling/height", view.ReferenceHeight, "Reference height the UI is designed for",
                height => open.Views.SetScaling(view.Scaling, view.ReferenceWidth, height));
        }
    }

    static void Tooled(Gui gui, string icon, string id, string tooltip, Action action, bool engaged = false)
    {
        if (UiBuilderStyle.IconButton(gui, icon, "canvas/" + id, tooltip, engaged: engaged))
        {
            action();
        }
    }

    static void Pick(Gui gui, string id, IReadOnlyList<Content> options, int selected, float width, string placeholder,
        Action<int> chosen)
    {
        var index = selected;
        gui.Dropdown(options, ref index, placeholder, maxVisibleItems: 12, id: "ui/canvas/" + id)
            .Width(Theme.Scale(width)).Height(UiBuilderStyle.Field);
        if (index != selected && index >= 0)
        {
            chosen(index);
        }
    }

    static void SizeField(Gui gui, string id, int value, string tooltip, Action<int> changed)
    {
        double typed = value;
        var node = gui.NumberField(ref typed, min: UiPreviewSession.MinimumSize, max: UiPreviewSession.MaximumSize,
            format: "0", id: "ui/canvas/" + id);
        node.Width(Theme.Scale(54f)).Height(UiBuilderStyle.Field);
        gui.Tooltip(node, tooltip);
        if (gui.Pass == Pass.Pass2Render && (int)typed != value)
        {
            changed((int)typed);
        }
    }

    static void Separator(Gui gui, string id)
    {
        using (gui.Node(1, UiBuilderStyle.Row, "ui/canvas/separator/" + id).Enter())
        {
            gui.DrawBackgroundRect(Theme.Divider);
        }
    }

    // The way into the template that is open: each step goes back to it, and the last one is what the canvas shows.
    static void Breadcrumbs(Gui gui, UiWorkspaceDocument open)
    {
        if (open.Trail.Count == 0)
        {
            return;
        }

        using (gui.Node(-1, UiBuilderStyle.Row, "ui/canvas/trail").ExpandWidth().Direction(Axis.Horizontal)
                   .Gap(Theme.Scale(Theme.Spacing)).AlignContentY(0.5f).Enter())
        {
            gui.ClipContent();
            for (var i = 0; i < open.Trail.Count; i++)
            {
                var step = i;
                if (Crumb(gui, open.Trail[i].Title, "canvas/trail/" + i, Theme.InkDim))
                {
                    open.Defer(() => open.GoBack(step));
                }

                gui.Icon(gui.ResolveIcon(Icons.CaretRight), Theme.Text(9f), Theme.InkFaint);
            }

            gui.DrawText(open.ShownTitle, UiBuilderStyle.FontSize, Theme.Ink);
        }
    }

    static bool Crumb(Gui gui, string title, string id, Guinevere.Color ink)
    {
        using (gui.Node(-1, UiBuilderStyle.Row, "ui/" + id).Padding(Theme.Scale(Theme.Spacing), 0).AlignContentY(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = interactable.OnHover();
            if (hot)
            {
                gui.DrawBackgroundRect(Theme.Hover, Theme.Scale(Theme.RadiusSmall));
            }

            gui.DrawText(title, UiBuilderStyle.FontSize, hot ? Theme.Ink : ink);
            return gui.Pass == Pass.Pass2Render && hot && interactable.OnClick();
        }
    }

    // The name of the selected element on its top edge, which drags the selection, and its quick layout switches.
    void SelectionTag(Gui gui, UiWorkspaceDocument open, Rect surface)
    {
        if (editing is not null || TargetOfHandles(open) is not { } target
            || open.Outline.Find(target.Id) is not { } element)
        {
            return;
        }

        var rect = UiCanvasGeometry.ToScreen(surface, open.Preview.LayoutWidth, target.Rect);
        var height = UiBuilderStyle.Row;
        // Above the element, or inside its top edge when it touches the top of the preview.
        var y = rect.Y >= height ? rect.Y - height : rect.Y;
        using (gui.Node(-1, height, "ui/canvas/tag").Absolute(rect.X, y).Direction(Axis.Horizontal)
                   .Padding(Theme.Scale(Theme.Spacing), 0).Gap(Theme.Scale(2f)).AlignContentY(0.5f).BlockInput().Enter())
        {
            var hot = gui.GetInteractable().OnHover();
            gui.DrawBackgroundRect(Theme.AccentFill, Theme.Scale(Theme.RadiusSmall));
            var name = open.SubjectOf(target.Id).Field("name").Value is { Length: > 0 } named ? "#" + named : element.Tag;
            gui.DrawText(name, Theme.Text(Theme.FontSizeSmall), Theme.Ink);
            if (gui.Pass == Pass.Pass2Render && hot && gui.Input.IsMouseButtonPressed(MouseButton.Left))
            {
                consumed = true;
                BeginMove([target.Id], gui.Input.MousePosition);
            }

            if (!open.SubjectOf(open.Styled(target.Id)).IsReadOnly && element.Parent is not null)
            {
                LayoutSwitches(gui, open, element, target);
            }
        }
    }

    void LayoutSwitches(Gui gui, UiWorkspaceDocument open, UiOutlineNode element, HandleTarget target)
    {
        if (element.Tag != "Instance" && UiCanvasDrop.IsContainer(open.Outline, element))
        {
            var row = target.Layout.Direction == Axis.Horizontal;
            Switch(gui, open, target.Id, row ? "layout.row" : "layout.column", "direction",
                row ? "Children flow in a row; click for a column" : "Children flow in a column; click for a row",
                [("flex-direction", row ? "column" : "row")]);
            Alignment(gui, open, element, "align-items", "layout", "horizontal");
            Alignment(gui, open, element, "justify-content", "layout.v", "vertical");
        }

        if (SlicesOf(open, target.Id) is not null)
        {
            Tagged(gui, "layout.slices", "slices", "Nine-slice: the corners the image keeps when it stretches",
                () => open.Defer(() => SlicesOpen = !SlicesOpen));
        }

        var pinned = target.Layout.IsAbsolute;
        if (pinned)
        {
            Switch(gui, open, target.Id, "layout.pinned", "pin", "Placed by its offsets; click to return it to the flow",
                UiPlacementEdit.Unpin);
        }
        else if (ContentOf(open, element) is { } content)
        {
            Switch(gui, open, target.Id, "layout.pin", "pin", "Placed by its parent's flow; click to place it freely",
                UiPlacementEdit.Pin(target.Rect, content));
        }
    }

    // Steps an alignment through start, center and end.
    void Alignment(Gui gui, UiWorkspaceDocument open, UiOutlineNode element, string property, string icons, string axis)
    {
        var (state, next) = UiSourceTree.StyleValue(open.StyleOf(element.Id), property) switch
        {
            "center" => ("center", "flex-end"),
            "flex-end" => ("end", "flex-start"),
            _ => ("start", "center"),
        };
        Switch(gui, open, element.Id, $"{icons}.{state}", property, $"Children align to the {axis} {state}; click to change",
            [(property, next)]);
    }

    void Switch(Gui gui, UiWorkspaceDocument open, UiNodeId id, string icon, string key, string tooltip,
        IReadOnlyList<(string Property, string? Value)> declarations) =>
        Tagged(gui, icon, key, tooltip, () => open.Defer(() => open.SetStyles(id, declarations)));

    void Tagged(Gui gui, string icon, string key, string tooltip, Action action)
    {
        if (UiBuilderStyle.IconButton(gui, icon, "canvas/tag/" + key, tooltip))
        {
            // The press must not also start dragging the tag it sits on.
            moving = null;
            consumed = true;
            action();
        }
    }
}
