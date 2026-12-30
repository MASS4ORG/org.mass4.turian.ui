namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    // Where the slices of an element are written: the image they cut, and the attribute or style that holds them.
    readonly record struct SliceTarget(UiNodeId Id, SKImage Image, string Property, bool IsStyle)
    {
        internal string? TextIn(UiWorkspaceDocument open) => IsStyle
            ? open.SubjectOf(Id).EffectiveStyle(Property)
            : open.SubjectOf(Id).Field(Property).Value;

        internal Insets InsetsIn(UiWorkspaceDocument open) =>
            (IsStyle ? UiSlices.FromStyle(TextIn(open)) : UiSlices.FromAttribute(TextIn(open))) ?? default;
    }

    // The insets survive from the pass that drags a guide to the pass that reports it.
    (UiNodeId Id, string? Text, Insets Insets) slices;

    /// <summary>Whether the slice editor shows beside the canvas while the selection has an image to slice.</summary>
    internal bool SlicesOpen { get; set; }

    static SliceTarget? SlicesOf(UiWorkspaceDocument open, UiNodeId selected)
    {
        var id = open.Styled(selected);
        if (open.Outline.Find(id) is not { } element || open.SubjectOf(id).IsReadOnly)
        {
            return null;
        }

        var (image, property) = element.Tag switch
        {
            "Image" => ("src", "nine-slice"),
            "ImageButton" => ("image-normal", "nine-slice"),
            _ => ("background-image", "background-slice"),
        };
        return open.Preview.ImageOf(id, image) is { } drawn
            ? new SliceTarget(id, drawn, property, property == "background-slice")
            : null;
    }

    // Guinevere's slice editor in a column of its own, so its guides and the canvas never share a press.
    void SliceEditor(Gui gui, UiWorkspaceDocument open)
    {
        if (!SlicesOpen || open.Session.Selection is not [var selected] || SlicesOf(open, selected) is not { } target)
        {
            return;
        }

        var text = target.TextIn(open);
        if (slices.Id != target.Id || slices.Text != text)
        {
            slices = (target.Id, text, target.InsetsIn(open));
        }

        var width = Theme.FieldWidth * 1.2f;
        using (gui.Node(width, -1, "ui/slices").ExpandHeight().Direction(Axis.Vertical).Gap(UiBuilderStyle.Gap).Enter())
        {
            gui.ScrollY();
            using (gui.Node(-1, UiBuilderStyle.Row, "ui/slices/header").ExpandWidth().Direction(Axis.Horizontal)
                       .Gap(UiBuilderStyle.Gap).Enter())
            {
                UiBuilderStyle.Text(gui, "Slices", "slices/title", Theme.InkDim);
                if (UiBuilderStyle.Button(gui, "Clear", "slices/clear", Theme.HeaderHeight * 2f, !string.IsNullOrEmpty(text)))
                {
                    Write(null);
                }

                if (UiBuilderStyle.Button(gui, "Close", "slices/close", Theme.HeaderHeight * 2f))
                {
                    open.Defer(() => SlicesOpen = false);
                }
            }

            var insets = slices.Insets;
            var changed = gui.NineSliceEditor(target.Image, ref insets, width, Theme.FieldWidth * 0.9f, id: "ui/slices/editor")
                .Changed;
            // Whole pixels, as they are written; a drag counts from where it began, so rounding loses nothing.
            insets = new Insets(MathF.Round(insets.Left), MathF.Round(insets.Top), MathF.Round(insets.Right),
                MathF.Round(insets.Bottom));
            slices = slices with { Insets = insets };
            if (gui.Pass == Pass.Pass2Render && changed)
            {
                Write(insets);
            }

            gui.NineSlicePreview(target.Image, insets, id: "ui/slices/preview").Width(width).Height(Theme.RowHeight * 4f);
        }

        void Write(Insets? insets)
        {
            var value = insets is not { } set ? null : target.IsStyle ? UiSlices.ToStyle(set) : UiSlices.ToAttribute(set);
            slices = (target.Id, value ?? string.Empty, insets ?? default);
            open.Defer(() =>
            {
                var subject = open.SubjectOf(target.Id);
                if (target.IsStyle)
                {
                    subject.SetStyle(target.Property, value);
                }
                else if (value is null)
                {
                    subject.Erase(subject.Field(target.Property));
                }
                else
                {
                    subject.Write(subject.Field(target.Property), value);
                }
            });
        }
    }
}
