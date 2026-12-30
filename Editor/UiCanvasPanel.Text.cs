using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    TextEdit? editing;

    // The text of an element while it is typed on the canvas.
    sealed class TextEdit(UiNodeId id, string text)
    {
        public UiNodeId Id { get; } = id;
        public string Text { get; set; } = text;
        public Rect Field { get; set; }
        public bool Opened { get; set; }
    }

    // Opens the text of an element that shows some; false when it has none to edit.
    bool BeginTextEdit(UiWorkspaceDocument open, UiNodeId id)
    {
        if (open.SubjectOf(id) is not { IsAlive: true, IsReadOnly: false } subject || !ShowsText(subject))
        {
            return false;
        }

        moving = null;
        editing = new TextEdit(id, subject.Field("text").Value.Trim());
        return true;
    }

    // An instance opens the template it draws, and anything else its text.
    bool OpenOnDoubleClick(UiWorkspaceDocument open, UiNodeId id)
    {
        if (!open.CanOpenTemplate(id))
        {
            return BeginTextEdit(open, id);
        }

        moving = null;
        open.Defer(() => open.OpenTemplate(id));
        return true;
    }

    static bool ShowsText(UiElementSubject subject) => subject.Field("text").Value.Trim().Length > 0
        || UiWidgetCatalog.Find(subject.Tag)?.Properties.Any(static property =>
            property is { Attribute: "text", IsText: true }) == true;

    // The field over the element: Enter or a press outside keeps the text, Escape drops it.
    void TextEditor(Gui gui, UiWorkspaceDocument open, Rect surface)
    {
        if (editing is not { } edit)
        {
            return;
        }

        if (open.Preview.RectOf(edit.Id) is not { } rect)
        {
            editing = null;
            return;
        }

        var shown = UiCanvasGeometry.ToScreen(surface, open.Preview.LayoutWidth, rect);
        var width = Math.Max(shown.W, Theme.FieldWidth * 0.7f);
        using (gui.Node(width, UiBuilderStyle.Field, "ui/canvas/text").BlockInput()
                   .Absolute(shown.X, shown.Y + ((shown.H - UiBuilderStyle.Field) / 2f)).Enter())
        {
            var typed = edit.Text;
            gui.TextInput(ref typed, grabFocus: !edit.Opened, id: "ui/canvas/text/field").Width(Size.Expand());
            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            edit.Text = typed;
            edit.Opened = true;
            edit.Field = gui.CurrentNode.Rect;
        }

        if (gui.Input.IsKeyPressed(KeyboardKey.Escape))
        {
            editing = null;
        }
        else if (gui.Input.IsKeyPressed(KeyboardKey.Enter))
        {
            CommitText(open);
        }
    }

    // A press belongs to the open field: inside it moves the caret, outside it keeps the text.
    void PressWhileEditing(Gui gui, UiWorkspaceDocument open)
    {
        if (editing is not { Opened: true } edit || !gui.Input.IsMouseButtonPressed(MouseButton.Left))
        {
            return;
        }

        if (Within(edit.Field, gui.Input.MousePosition))
        {
            consumed = true;
        }
        else
        {
            CommitText(open);
        }
    }

    void CommitText(UiWorkspaceDocument open)
    {
        if (editing is not { } edit)
        {
            return;
        }

        editing = null;
        open.Defer(() =>
        {
            if (open.SubjectOf(edit.Id) is { IsAlive: true } subject
                && subject.Field("text") is var field && field.Value.Trim() != edit.Text)
            {
                subject.Write(field, edit.Text);
            }
        });
    }
}
