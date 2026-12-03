namespace Turian.Engine.UI;

/// <summary>
/// A button drawn from images for its normal, hovered, pressed and disabled states, optionally nine-sliced. Without a
/// normal image it is a plain container.
/// </summary>
/// <remarks>
/// The image properties declare the attributes to tools; the widget reads them through
/// <see cref="UiWidgetContext.Image"/>, so a same-named inline style declaration also names an image.
/// </remarks>
[PublicAPI]
[UiWidget(Category = "Input", Description = "A button drawn from state images.")]
[UiEvent("click")]
public sealed class ImageButtonWidget : UiWidget
{
    /// <summary>The image of the resting state; the button needs it to draw.</summary>
    public string ImageNormal { get; set; } = string.Empty;

    /// <summary>The image while the pointer is over the button; the normal image when empty.</summary>
    public string ImageHover { get; set; } = string.Empty;

    /// <summary>The image while pressed; the normal image when empty.</summary>
    public string ImagePressed { get; set; } = string.Empty;

    /// <summary>The image while disabled; the normal image when empty.</summary>
    public string ImageDisabled { get; set; } = string.Empty;

    /// <summary>Slice insets as one, two or four numbers (<c>all</c>, <c>x,y</c>, <c>left,top,right,bottom</c>); empty draws stretched.</summary>
    public string NineSlice { get; set; } = string.Empty;

    /// <summary>The localized label drawn over the image; the element's inner text when the attribute is absent.</summary>
    [UiText]
    public string Text { get; set; } = string.Empty;

    /// <summary>The width in pixels; unset leaves it to the stylesheet, else to the content.</summary>
    public float? Width { get; set; }

    /// <summary>The height in pixels; unset leaves it to the stylesheet, else to the content.</summary>
    public float? Height { get; set; }

    /// <inheritdoc/>
    protected internal override bool? Paints => true;

    /// <inheritdoc/>
    protected internal override void Render(UiWidgetContext ui)
    {
        if (ui.Image("image-normal") is not { } normal)
        {
            VisualElementWidget.Draw(ui);
            return;
        }

        var hover = ui.Image("image-hover") ?? normal;
        var pressed = ui.Image("image-pressed") ?? normal;
        var disabled = ui.Image("image-disabled") ?? normal;
        var enabled = ui.IsEnabled;

        var node = ui.Node();
        using (node.Enter())
        {
            ui.ReportBounds(node);

            var clicked = ui.Activate();

            if (ui.Gui.Pass != Pass.Pass2Render)
            {
                ui.DrawLabel(Text);
                return;
            }

            DrawImage(ui, node.Rect, enabled, (normal, hover, pressed, disabled));
            ui.DrawLabel(Text);

            if (clicked)
            {
                ui.Raise("click");
            }
        }
    }

    void DrawImage(UiWidgetContext ui, Rect rect, bool enabled,
        (SKImage Normal, SKImage Hover, SKImage Pressed, SKImage Disabled) images)
    {
        var gui = ui.Gui;
        var interactable = gui.GetInteractable();
        var image = !enabled ? images.Disabled
            : interactable.OnHold() ? images.Pressed
            : interactable.OnHover() ? images.Hover
            : images.Normal;

        if (ParseInsets(NineSlice) is { } insets)
        {
            gui.DrawImageNineSlice(image, rect, insets);
        }
        else
        {
            gui.DrawImage(image, rect);
        }
    }

    static Insets? ParseInsets(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var n = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static p => UiValue.TryFloat(p, out var f) ? f : 0f)
            .ToArray();

        return n.Length switch
        {
            1 => new Insets(n[0]),
            2 => new Insets(n[0], n[1]),
            4 => new Insets(n[0], n[1], n[2], n[3]),
            _ => null,
        };
    }
}
