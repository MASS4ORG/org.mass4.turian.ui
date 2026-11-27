namespace Turian.Editor.UI;

public sealed partial class UiBuilderPanel
{
    void Hierarchy(Gui gui)
    {
        using (gui.Node(UiBuilderStyle.Theme.Scale(240f), -1, "ui/hierarchy").Direction(Axis.Vertical)
                   .Gap(UiBuilderStyle.Theme.Scale(UiBuilderStyle.Theme.Spacing)).Enter())
        {
            UiBuilderStyle.Header(gui, "Hierarchy", "hierarchy/title");
            using (gui.Node().Expand().Enter())
            {
                gui.TreeView(hierarchy.State, hierarchy.Rows);
            }

            if (gui.Pass == Pass.Pass2Render && hierarchy.PullSelection() is { } selected
                                             && documents.Session is { } session)
            {
                Defer(() => session.Select(selected));
            }
        }
    }
}
