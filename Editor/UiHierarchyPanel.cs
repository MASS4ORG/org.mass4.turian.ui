using System.Linq;

namespace Turian.Editor.UI;

/// <summary>The element tree of one UI document, which selects elements in the document.</summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
public sealed class UiHierarchyPanel(AssetWorkspace workspace, string documentId)
    : UiDocumentPanel(workspace, documentId)
{
    sealed record ElementDrag(UiWorkspaceDocument Document, UiNodeId Id);

    bool menuOpen;
    bool adding;
    (UiNodeId Origin, string Direction, string Attribute)? focusPick;
    UiNodeId? menuTarget;
    string elementName = string.Empty;
    float dropOffset;

    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.hierarchy";

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        using (gui.Node(-1, -1, "ui/hierarchy").Expand().Direction(Axis.Vertical).Padding(UiBuilderStyle.Gap).Enter())
        {
            if (focusPick is { } selectedFocus)
            {
                UiBuilderStyle.Text(gui, $"Pick the {selectedFocus.Direction.ToLowerInvariant()} focus target",
                    "ui/hierarchy/focus-prompt", UiBuilderStyle.Theme.Ink);
                if (UiBuilderStyle.Button(gui, "Cancel", "ui/hierarchy/cancel-focus", 74f)
                    || (gui.Pass == Pass.Pass2Render && gui.Input.IsKeyPressed(KeyboardKey.Escape)))
                {
                    open.Defer(() => focusPick = null);
                }
            }

            if (adding)
            {
                gui.TextInput(ref elementName, placeholder: "Element tag", grabFocus: true, id: "ui/hierarchy/add-name")
                    .Width(Size.Expand());
                if (gui.Pass == Pass.Pass2Render && gui.Input.IsKeyPressed(KeyboardKey.Enter))
                {
                    if (UiXmlText.IsName(elementName) && !open.Session.IsReadOnly)
                    {
                        AddTag(open, elementName);
                    }
                    adding = false;
                }
                else if (gui.Pass == Pass.Pass2Render && gui.Input.IsKeyPressed(KeyboardKey.Escape))
                {
                    adding = false;
                }
            }

            gui.TreeView(open.Hierarchy.State, open.Hierarchy.Rows,
                onClick: e =>
                {
                    if (e.Item.Tag is not UiNodeId id)
                    {
                        return;
                    }
                    if (e.Button == MouseButton.Right)
                    {
                        menuTarget = id;
                        menuOpen = true;
                    }
                    else if (e.Button == MouseButton.Left && focusPick is { } pick && pick.Origin != id)
                    {
                        open.Defer(() =>
                        {
                            if (open.Session.SetFocusTarget(pick.Origin, pick.Attribute, id))
                            {
                                focusPick = null;
                            }
                        });
                    }
                },
                onEmptyClick: button =>
                {
                    if (button == MouseButton.Right)
                    {
                        menuTarget = null;
                        menuOpen = true;
                    }
                },
                dragPayload: item => !open.Session.IsReadOnly && item.Tag is UiNodeId id
                    && open.Session.Tree.Find(id)?.Parent is not null ? new ElementDrag(open, id) : null,
                dropAccept: payload =>
                {
                    var node = gui.CurrentNode;
                    var row = node.Rect;
                    dropOffset = (node.ScreenToLocal(gui.Input.MousePosition).Y - row.Y) / Math.Max(1f, row.H);
                    return !open.Session.IsReadOnly && payload is ElementDrag drag
                        && ReferenceEquals(drag.Document, open);
                },
                onDrop: (item, payload) =>
                {
                    if (item.Tag is UiNodeId target && payload is ElementDrag drag)
                    {
                        var y = dropOffset;
                        open.Defer(() => Drop(open.Session, drag.Id, target, y));
                    }
                }, id: "ui/hierarchy/tree");
            if (gui.Pass == Pass.Pass2Render && open.Hierarchy.PullSelection() is { } selected)
            {
                open.Defer(() => open.Select(selected));
            }

            gui.ContextMenu(ref menuOpen, menu =>
            {
                menu.Submenu(Content.Text(() => "Add child"), tags =>
                {
                    foreach (var (category, names) in UiHierarchyModel.AddChildGroups())
                    {
                        tags.Submenu(Content.Text(() => category), group =>
                        {
                            foreach (var tag in names)
                            {
                                group.Item(Content.Text(() => tag), () => AddTag(open, tag));
                            }
                        });
                    }

                    tags.Separator();
                    tags.Item(Content.Text(() => "Other tag…"), () =>
                    {
                        focusPick = null;
                        adding = true;
                        elementName = string.Empty;
                    });
                }, enabled: !open.Session.IsReadOnly);
                menu.Submenu(Content.Text(() => "Set focus"), directions =>
                {
                    FocusOption(directions, "Left", "focus-left");
                    FocusOption(directions, "Right", "focus-right");
                    FocusOption(directions, "Up", "focus-up");
                    FocusOption(directions, "Down", "focus-down");
                }, enabled: !open.Session.IsReadOnly && menuTarget is { } focusSource
                    && open.Session.Tree.Find(focusSource)?.Parent is not null);
                menu.Separator();
                menu.Item(Content.Text(() => "Remove"), () =>
                {
                    if (menuTarget is { } id) { open.Defer(() => open.Session.DeleteElement(id)); }
                }, enabled: !open.Session.IsReadOnly && menuTarget is { } target
                    && CanRemove(open.Session.Tree, target));
            }, id: "ui/hierarchy/menu");
        }
    }

    void FocusOption(ContextMenuBuilder menu, string direction, string attribute)
    {
        menu.Item(Content.Text(() => direction), () =>
        {
            if (menuTarget is { } origin)
            {
                adding = false;
                focusPick = (origin, direction, attribute);
            }
        });
    }

    static bool IsVisual(UiSourceElement element) => element.LocalName is not ("Style" or "Template" or "Bindings");

    static bool CanRemove(UiSourceTree tree, UiNodeId id) => tree.Find(id) is { Parent: UiSourceElement parent } element
        && (parent != tree.Root || !IsVisual(element) || parent.Elements.Any(other => other != element && IsVisual(other)));

    // Adds to the right-clicked element, or else to the first visual top-level element.
    void AddTag(UiWorkspaceDocument open, string tag)
    {
        var root = open.Session.Tree.Root;
        if ((menuTarget ?? root?.Elements.FirstOrDefault(IsVisual)?.Id ?? root?.Id) is { } parent)
        {
            open.Defer(() => UiHierarchyModel.AddChild(open.Session, parent, tag));
        }
    }

    static void Drop(UiBuilderSession session, UiNodeId source, UiNodeId target, float offset)
    {
        if (source == target || session.Tree.Find(source)?.Parent is null || session.Tree.Find(target) is not { } row)
        {
            return;
        }

        var asChild = (offset >= 0.25f && offset <= 0.75f) || row.Parent is null;
        if ((asChild ? row : row.Parent as UiSourceElement) is not { } parent)
        {
            return;
        }

        if (session.Tree.Find(source)?.Parent == session.Tree.Root && parent != session.Tree.Root
            && !CanRemove(session.Tree, source))
        {
            return;
        }

        var siblings = parent.Elements.Where(child => child.Id != source);
        var index = asChild ? siblings.Count() : siblings.TakeWhile(child => child.Id != target).Count();
        session.MoveElement(source, parent.Id, index + (!asChild && offset > 0.75f ? 1 : 0));
    }
}
