namespace Turian.Editor.UI;

/// <summary>
/// The outline icon of each widget in the Palette and the Hierarchy, and of the Canvas tools. The icons are drawn from
/// path data on a 24 by 24 grid and take the color they are drawn with, so they follow the active theme.
/// </summary>
public static class UiWidgetIcons
{
    const float Grid = 24f;
    const float Stroke = 1.75f;

    /// <summary>The icon of an element the catalog has no icon for.</summary>
    public const string Fallback = "Element";

    /// <summary>The icon of a template and of its instances.</summary>
    public const string Instance = "Instance";

    // Path data in SVG syntax; a key is a widget tag, a structural tag or a canvas tool.
    static readonly Dictionary<string, string> Outlines = new(StringComparer.Ordinal)
    {
        [Fallback] = "M5 5h14v14h-14z",
        [Instance] = "M12 3l8 4.5v9l-8 4.5l-8 -4.5v-9zM12 12l8 -4.5M12 12v9M12 12l-8 -4.5",
        ["UI"] = "M4 5h16v14h-16zM4 9h16",
        ["Style"] = "M5 19c0 -3 1 -4 3 -4s3 1 3 2s-1 3 -6 2zM10 14l8 -10l2 2l-8 10",
        ["Template"] = "M4 4h7v7h-7zM13 4h7v7h-7zM4 13h7v7h-7zM16.5 13v7M13 16.5h7",
        ["Bindings"] = "M9 15l6 -6M11 6l1 -1a4 4 0 0 1 6 6l-1 1M13 18l-1 1a4 4 0 0 1 -6 -6l1 -1",
        ["Binding"] = "M9 15l6 -6M11 6l1 -1a4 4 0 0 1 6 6l-1 1M13 18l-1 1a4 4 0 0 1 -6 -6l1 -1",
        ["Slot"] = "M4 8v-4h4M16 4h4v4M20 16v4h-4M8 20h-4v-4M12 9v6M9 12h6",
        ["Repeat"] = "M4 12v-3a3 3 0 0 1 3 -3h13M17 3l3 3l-3 3M20 12v3a3 3 0 0 1 -3 3h-13M7 21l-3 -3l3 -3",
        ["Override"] = "M4 20h4l10.5 -10.5a2.8 2.8 0 0 0 -4 -4l-10.5 10.5zM13.5 6.5l4 4",
        ["VisualElement"] = "M4 4h16v16h-16zM8 8h8v8h-8z",
        ["ScrollView"] = "M4 4h16v16h-16zM16 4v16M18 8v5",
        ["List"] = "M4 6h16M4 12h16M4 18h16",
        ["Grid"] = "M4 4h6v6h-6zM14 4h6v6h-6zM4 14h6v6h-6zM14 14h6v6h-6z",
        ["Tabs"] = "M4 9h16v11h-16zM4 9v-4h6v4M10 9v-4h6v4",
        ["Tab"] = "M4 9h16v11h-16zM4 9v-4h6v4",
        ["Window"] = "M4 5h16v14h-16zM4 9h16M16.5 7h1",
        ["Label"] = "M6 6v-1h12v1M12 5v14M9 19h6",
        ["Image"] = "M4 5h16v14h-16zM4 16l5 -5l4 4l3 -3l4 4M15.5 8.5h.01",
        ["ProgressBar"] = "M3 9h18v6h-18zM3 12h10",
        ["Button"] = "M4 7h16v10h-16zM8.5 12h7",
        ["ImageButton"] = "M4 6h16v12h-16zM7 15l3.5 -3.5l2.5 2.5l2 -2l2 2",
        ["ButtonGroup"] = "M3 8h18v8h-18zM9 8v8M15 8v8",
        ["DialogButton"] = "M4 7h16v10h-16zM9 12l2 2l4 -4",
        ["Checkbox"] = "M5 5h14v14h-14zM9 12l2 2l4 -4",
        ["Toggle"] = "M8 7h8a5 5 0 0 1 0 10h-8a5 5 0 0 1 0 -10zM16 10a2 2 0 1 0 .01 0z",
        ["RadioGroup"] = "M6 5a2 2 0 1 0 .01 0zM6 15a2 2 0 1 0 .01 0zM11 7h9M11 17h9",
        ["Slider"] = "M3 12h8M17 12h4M14 9a3 3 0 1 0 .01 0z",
        ["TextField"] = "M3 7h18v10h-18zM7 10v4",
        ["TextArea"] = "M4 4h16v16h-16zM8 9h8M8 13h5",
        ["PasswordInput"] = "M3 7h18v10h-18zM8 12h.01M12 12h.01M16 12h.01",
        ["NumberField"] = "M3 7h18v10h-18zM15 11l2 -2l2 2M15 13l2 2l2 -2M8 10v4",
        ["SearchField"] = "M10 4a6 6 0 1 0 .01 0zM14.5 14.5l5.5 5.5",
        ["Dropdown"] = "M3 7h18v10h-18zM14 11l2 2l2 -2",
        ["EnumDropdown"] = "M3 7h18v10h-18zM14 11l2 2l2 -2M7 12h4",
        ["MultiDropdown"] = "M3 7h18v10h-18zM14 11l2 2l2 -2M6 12l1.5 1.5l3 -3",
        ["ColorPicker"] = "M12 3l5 6.5a6.3 6.3 0 1 1 -10 0z",
        ["Menu"] = "M4 4h9v4h-9zM4 10h14v10h-14z",
        ["MenuBar"] = "M3 5h18v5h-18zM6 7.5h2M11 7.5h2M16 7.5h2",
        ["MenuItem"] = "M4 8h16v8h-16zM7 12h7M17 11l1 1l-1 1",
        ["MenuSeparator"] = "M4 12h16M6 6h12M6 18h12",
        ["ContextMenu"] = "M8 8h12v12h-12zM11 12h6M11 16h6M3 3l5 2l-3 3z",
        ["Popup"] = "M4 4h16v11h-6l-2 4l-2 -4h-6z",
        ["ModalPopup"] = "M3 4h18v16h-18zM7 8h10v8h-10z",
        ["Dialog"] = "M4 5h16v14h-16zM4 9h16M11 16h2M15 16h2",
        ["Flyout"] = "M9 5h11v14h-11zM9 9l-4 3l4 3",
        ["Toast"] = "M3 13h18v6h-18zM7 16h7M12 9v-5",
        ["tool.select"] = "M5 3l14 8l-6 1.5l-3 6z",
        ["tool.hand"] = "M8 13v-7.5a1.5 1.5 0 0 1 3 0v6.5M11 5.5v-2a1.5 1.5 0 0 1 3 0v8.5M14 5.5a1.5 1.5 0 0 1 3 0v6.5"
                        + "M17 7.5a1.5 1.5 0 0 1 3 0v8.5a6 6 0 0 1 -6 6h-2c-3 0 -4 -1 -6 -4l-3 -5a1.5 1.5 0 0 1 2.5 -1.7l2.5 2.7",
        ["tool.zoom-in"] = "M5 12h14M12 5v14",
        ["tool.zoom-out"] = "M5 12h14",
        ["tool.fit"] = "M4 8v-4h4M16 4h4v4M20 16v4h-4M8 20h-4v-4M9 9h6v6h-6z",
        ["tool.rotate"] = "M4 13h9v7h-9zM15 4a6 6 0 0 1 5 6v2M17 9l3 3l3 -3",
        ["tool.rulers"] = "M4 4h16v5h-11v11h-5zM9 4v2M14 4v2M4 14h2",
        ["tool.overlays"] = "M3 3h18v18h-18zM7 7h10v10h-10zM3 3l4 4M21 3l-4 4M3 21l4 -4M21 21l-4 -4",
        ["tool.data"] = "M8 4c-3 0 -2 3 -2 5s-2 3 -2 3s2 1 2 3s-1 5 2 5M16 4c3 0 2 3 2 5s2 3 2 3s-2 1 -2 3s1 5 -2 5",
        ["layout.row"] = "M4 12h15M15 8l4 4l-4 4",
        ["layout.column"] = "M12 4v15M8 15l4 4l4 -4",
        ["layout.start"] = "M4 4v16M8 8h12M8 15h7",
        ["layout.center"] = "M12 4v16M6 8h12M8 15h8",
        ["layout.end"] = "M20 4v16M4 8h12M9 15h7",
        ["layout.v.start"] = "M4 4h16M8 8v12M15 8v7",
        ["layout.v.center"] = "M4 12h16M8 6v12M15 8v8",
        ["layout.v.end"] = "M4 20h16M8 4v12M15 9v7",
        ["layout.slices"] = "M4 4h16v16h-16zM9 4v16M15 4v16M4 9h16M4 15h16",
        ["layout.pin"] = "M4 4h16v16h-16zM4 9h16M9 9v11",
        ["layout.pinned"] = "M4 4h16v16h-16zM8 8h.01M8 8l7 7M15 11v4h-4",
    };

    static readonly Dictionary<string, Icon> Built = new(StringComparer.Ordinal);

    /// <summary>The icon of a widget tag, a structural tag or a canvas tool; unknown names share one icon.</summary>
    /// <param name="name">The tag, such as <c>Button</c>, or the tool's key.</param>
    public static Icon For(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var key = Outlines.ContainsKey(name) ? name : Fallback;
        if (!Built.TryGetValue(key, out var icon))
        {
            Built[key] = icon = Build(Outlines[key]);
        }

        return icon;
    }

    /// <summary>Whether a name has an icon of its own.</summary>
    /// <param name="name">The tag or the tool's key.</param>
    public static bool Has(string name) => Outlines.ContainsKey(name);

    static Icon Build(string outline)
    {
        using var path = SKPath.ParseSvgPathData(outline);
        using var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Stroke,
            IsAntialias = true,
            Color = SKColors.White,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
        };
        using var recorder = new SKPictureRecorder();
        recorder.BeginRecording(new SKRect(0, 0, Grid, Grid)).DrawPath(path, paint);
        return Icon.FromPicture(recorder.EndRecording(), tintable: true);
    }
}
