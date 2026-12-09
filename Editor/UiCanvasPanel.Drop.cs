namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    // A palette entry dropped on the surface becomes the last child of the element under the pointer.
    void PaletteDrop(Gui gui, UiWorkspaceDocument open, int imageWidth)
    {
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        var pointer = UiCanvasGeometry.ToPreview(gui.CurrentNode.Rect, imageWidth, gui.Input.MousePosition);
        var under = pointer is { } point ? open.Preview.HitTest(point.X, point.Y) : null;
        gui.DropTarget<UiPaletteDrag>(gui.CurrentNode.Rect, "ui/canvas/surface/drop", keyboard: false,
            canAccept: drag => ReferenceEquals(drag.Document, open) && !open.Session.IsReadOnly && under is not null,
            onDrop: drag => open.Defer(() =>
            {
                if (under is { } parent)
                {
                    UiStructure.AppendChild(open.Session, drag.Entry, parent);
                }
            }));
    }
}
