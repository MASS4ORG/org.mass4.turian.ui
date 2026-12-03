namespace Turian.Engine.UI;

/// <summary>Which part of an open color picker the pointer is dragging.</summary>
enum UiColorDrag
{
    None,
    Area,
    Hue,
    Alpha,
}

/// <summary>
/// What one color picker remembers between frames: its popup, the color in hue-saturation-value form so a gray keeps
/// its hue, the drag in progress and the text of its fields. Open and close requests made while rendering apply at the
/// next build pass, so both passes of a frame build the same tree.
/// </summary>
sealed class UiColorPickerState
{
    bool? requested;

    /// <summary>The popup's open and dismiss rules; Cancel is handled by the picker.</summary>
    public PopupBehavior Popup { get; } = new() { CloseOnCancel = false };

    /// <summary>The color being edited.</summary>
    public Hsva Color { get; set; }

    /// <summary>The swatch's screen rect as last laid out.</summary>
    public Rect SwatchRect { get; set; }

    /// <summary>The swatch rect both passes of this frame place the popup from.</summary>
    public Rect Anchor { get; private set; }

    /// <summary>The part the pointer is dragging.</summary>
    public UiColorDrag Drag { get; set; }

    /// <summary>The popup just opened by key or gamepad and its area takes focus.</summary>
    public bool FocusArea { get; set; }

    /// <summary>The popup just closed by key or gamepad and the swatch takes focus back.</summary>
    public bool FocusSwatch { get; set; }

    /// <summary>The hex field's text.</summary>
    public TextEditState Hex { get; } = new();

    /// <summary>The number fields of the channels and of alpha.</summary>
    public NumberFieldBehavior[] Fields { get; } = [new(), new(), new(), new()];

    /// <summary>Asks for the popup to open or close at the next build pass.</summary>
    public void Request(bool open) => requested = open;

    /// <summary>Applies the previous frame's request and fixes the anchor, in the build pass.</summary>
    public void Begin(Gui gui)
    {
        if (gui.Pass != Pass.Pass1Build)
        {
            return;
        }

        var wasOpen = Popup.IsOpen;
        Popup.Sync(requested ?? Popup.IsOpen);
        requested = null;
        Anchor = SwatchRect;
        if (Popup.IsOpen && !wasOpen)
        {
            FocusArea = gui.IsKeyboardDriven;
        }
    }
}
