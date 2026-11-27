namespace Turian.Editor.UI;

public sealed partial class UiBuilderPanel
{
    string newAttribute = string.Empty;
    (UiNodeId Element, string Field, string Value)? lastAttempt;

    void Inspector(Gui gui)
    {
        var theme = UiBuilderStyle.Theme;
        var spacing = theme.Scale(theme.Spacing);
        using (gui.Node(theme.Scale(280f), -1, "ui/inspector").Direction(Axis.Vertical).Gap(spacing).Enter())
        {
            UiBuilderStyle.Header(gui, "Inspector", "inspector/title");
            if (documents.Session is not { } session)
            {
                return;
            }

            if (session.Selection.Count > 1)
            {
                var many = $"{session.Selection.Count} elements selected";
                UiBuilderStyle.Text(gui, many, "inspector/many", theme.InkDim);
            }

            if (session.PrimarySelection is not { } id || session.Tree.Find(id) is not { } element)
            {
                UiBuilderStyle.Text(gui, "Select an element.", "inspector/none", theme.InkDim);
                return;
            }

            using (gui.Node().Expand().Direction(Axis.Vertical).Gap(spacing).Enter())
            {
                gui.ScrollY();
                UiBuilderStyle.Text(gui, element.Name, "inspector/element", theme.InkDim);
                foreach (var field in UiInspectorModel.Fields(session.Tree, element))
                {
                    Field(gui, session, id, field);
                }

                if (!session.IsReadOnly)
                {
                    AddAttributeRow(gui, session, id);
                }
            }
        }
    }

    void Field(Gui gui, UiBuilderSession session, UiNodeId id, UiInspectorField field)
    {
        var theme = UiBuilderStyle.Theme;
        var key = $"inspector/{id.Value}/{field.Name}";
        UiBuilderStyle.Text(gui, field.Name, key + "/label", theme.InkDim, theme.Text(theme.FontSizeSmall));
        using (gui.Node(-1, UiBuilderStyle.Field).ExpandWidth().Direction(Axis.Horizontal)
                   .Gap(theme.Scale(theme.Spacing)).Enter())
        {
            using (gui.Node(-1, UiBuilderStyle.Field).Expand().Enter())
            {
                var edited = field.Value;
                gui.TextInput(ref edited, enabled: !session.IsReadOnly, id: "ui/" + key).Expand();
                if (gui.Pass == Pass.Pass2Render && edited != field.Value && lastAttempt != (id, field.Name, edited))
                {
                    lastAttempt = (id, field.Name, edited);
                    Defer(() => UiInspectorModel.Commit(session, id, field, edited));
                }
            }

            if (field.Removable && !session.IsReadOnly
                && UiBuilderStyle.Button(gui, "x", key + "/remove", UiBuilderStyle.Field, tooltip: "Remove the attribute"))
            {
                Defer(() => UiInspectorModel.Remove(session, id, field));
            }
        }
    }

    void AddAttributeRow(Gui gui, UiBuilderSession session, UiNodeId id)
    {
        var theme = UiBuilderStyle.Theme;
        UiBuilderStyle.Text(gui, "new attribute", "inspector/add/label", theme.InkDim, theme.Text(theme.FontSizeSmall));
        using (gui.Node(-1, UiBuilderStyle.Field).ExpandWidth().Direction(Axis.Horizontal)
                   .Gap(theme.Scale(theme.Spacing)).Enter())
        {
            using (gui.Node(-1, UiBuilderStyle.Field).Expand().Enter())
            {
                var typed = newAttribute;
                gui.TextInput(ref typed, "name", id: "ui/inspector/add").Expand();
                if (gui.Pass == Pass.Pass2Render && typed != newAttribute)
                {
                    Defer(() => newAttribute = typed);
                }
            }

            var valid = UiInspectorModel.IsValidAttributeName(newAttribute.Trim());
            if (UiBuilderStyle.Button(gui, "Add", "inspector/add/button", theme.Scale(44f), valid))
            {
                Defer(() =>
                {
                    if (UiInspectorModel.Add(session, id, newAttribute))
                    {
                        newAttribute = string.Empty;
                    }
                });
            }
        }
    }
}
