using System.Linq;
using Gaya.Sdk;

namespace Turian.Editor.UI;

/// <summary>The element tree of one UI document, which selects elements in the document and edits its structure.</summary>
/// <param name="workspace">The open tabs.</param>
/// <param name="documentId">The id of the panel's document.</param>
/// <param name="shortcuts">The shortcut bindings the menu shows beside each command; null shows none.</param>
public sealed partial class UiHierarchyPanel(AssetWorkspace workspace, string documentId, IShortcutService? shortcuts = null)
    : UiDocumentPanel(workspace, documentId)
{
    bool menuOpen;
    bool adding;
    bool focusSearch;
    (UiNodeId Origin, string Direction, string Attribute)? focusPick;
    UiNodeId? menuTarget;
    UiNodeId? renaming;
    string elementName = string.Empty;
    string renameText = string.Empty;
    float dropOffset;

    /// <summary>The panel's id in the dock layout.</summary>
    public const string PanelId = "turian.ui.hierarchy";

    /// <inheritdoc />
    protected override void Draw(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        if (clipboard is null && gui.Platform.TryGet<IClipboard>(out var system))
        {
            clipboard = system;
        }

        using (gui.Node(-1, -1, "ui/hierarchy").Expand().Direction(Axis.Vertical).Padding(UiBuilderStyle.Gap).Enter())
        {
            Search(gui, open);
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

            RenameField(gui, open);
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
                        if (!open.Session.Selection.Contains(id))
                        {
                            open.Defer(() => open.Select([id]));
                        }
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
                    && open.Session.Tree.Find(id)?.Parent is not null ? new UiElementDrag(open, Dragged(open.Session, id)) : null,
                dropAccept: payload =>
                {
                    var node = gui.CurrentNode;
                    var row = node.Rect;
                    dropOffset = (node.ScreenToLocal(gui.Input.MousePosition).Y - row.Y) / Math.Max(1f, row.H);
                    return !open.Session.IsReadOnly && payload switch
                    {
                        UiElementDrag drag => ReferenceEquals(drag.Document, open),
                        UiPaletteDrag palette => ReferenceEquals(palette.Document, open),
                        _ => false,
                    };
                },
                onDrop: (item, payload) =>
                {
                    if (item.Tag is not UiNodeId target)
                    {
                        return;
                    }

                    var y = dropOffset;
                    switch (payload)
                    {
                        case UiElementDrag drag:
                            open.Defer(() => MoveDropped(open.Session, drag.Ids, target, y));
                            break;
                        case UiPaletteDrag palette:
                            open.Defer(() => InsertDropped(open.Session, palette.Entry, target, y));
                            break;
                    }
                }, id: "ui/hierarchy/tree");
            if (gui.Pass == Pass.Pass2Render && open.Hierarchy.PullSelection() is { } selected)
            {
                open.Defer(() => open.Select(selected));
            }

            Menu(gui, open);
        }
    }

    // The search field narrows the rows by label; typing reaches the model on the next frame.
    void Search(Gui gui, UiWorkspaceDocument open)
    {
        var typed = open.Hierarchy.Filter;
        gui.TextInput(ref typed, placeholder: "Search name or type", grabFocus: focusSearch, id: "ui/hierarchy/search")
            .Width(Size.Expand());
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        focusSearch = false;
        if (!string.Equals(typed, open.Hierarchy.Filter, StringComparison.Ordinal))
        {
            open.Defer(() => open.Hierarchy.Filter = typed);
        }
    }

    // The elements a drag from this row moves: the whole selection when the row is part of it, else only the row.
    static IReadOnlyList<UiNodeId> Dragged(UiBuilderSession session, UiNodeId id) =>
        session.Selection.Contains(id) ? [.. session.Selection] : [id];

    /// <summary>
    /// The parent and index a drop at a row lands at: the middle of the row makes the dropped elements its last
    /// children, the top or bottom edge puts them before or after it. Null when that would move an element into itself.
    /// </summary>
    static (UiSourceElement Parent, int Index)? DropSlot(UiBuilderSession session, UiNodeId target, float offset,
        IReadOnlyList<UiNodeId> moving)
    {
        if (session.Tree.Find(target) is not { } row || moving.Contains(target))
        {
            return null;
        }

        var asChild = (offset >= 0.25f && offset <= 0.75f) || row.Parent is null;
        if ((asChild ? row : row.Parent as UiSourceElement) is not { } parent || IsInside(parent, moving))
        {
            return null;
        }

        var siblings = parent.Elements.Where(child => !moving.Contains(child.Id)).ToList();
        var index = asChild ? siblings.Count : siblings.TakeWhile(child => child.Id != target).Count();
        return (parent, index + (!asChild && offset > 0.75f ? 1 : 0));
    }

    // Whether the element or one of its ancestors is one of the ids.
    static bool IsInside(UiSourceElement element, IReadOnlyList<UiNodeId> ids)
    {
        for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
        {
            if (ids.Contains(current.Id))
            {
                return true;
            }
        }

        return false;
    }

    static void MoveDropped(UiBuilderSession session, IReadOnlyList<UiNodeId> ids, UiNodeId target, float offset)
    {
        var moving = ids.Where(id => session.Tree.Find(id)?.Parent is not null).ToList();
        if (moving.Count == 0 || DropSlot(session, target, offset, moving) is not { } slot)
        {
            return;
        }

        if (slot.Parent != session.Tree.Root && !UiStructure.KeepsVisual(session.Tree, moving))
        {
            return;
        }

        session.MoveElements(moving, slot.Parent.Id, slot.Index);
    }

    static void InsertDropped(UiBuilderSession session, UiPaletteEntry entry, UiNodeId target, float offset)
    {
        if (DropSlot(session, target, offset, []) is { } slot)
        {
            UiPaletteModel.Insert(session, entry, slot.Parent.Id, slot.Index);
        }
    }
}
