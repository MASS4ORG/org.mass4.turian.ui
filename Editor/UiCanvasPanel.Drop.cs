namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    UiDropSlot? paletteSlot;

    // A palette entry dropped on the surface lands where the pointer is: between two siblings or inside a container.
    void PaletteDrop(Gui gui, UiWorkspaceDocument open)
    {
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        var surface = gui.CurrentNode.Rect;
        paletteSlot = null;
        gui.DropTarget<UiPaletteDrag>(surface, "ui/canvas/surface/drop", keyboard: false,
            canAccept: drag =>
            {
                paletteSlot = ReferenceEquals(drag.Document, open) && !open.IsReadOnly
                    ? SlotAt(open, surface, gui.Input.MousePosition, [])
                    : null;
                return paletteSlot is not null;
            },
            onDrop: drag =>
            {
                if (SlotAt(open, surface, gui.Input.MousePosition, []) is { } slot)
                {
                    open.Defer(() => UiPaletteModel.Insert(open.Session, drag.Entry, slot.Slot));
                }
            });
    }
}
