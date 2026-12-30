using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiHierarchyPanel
{
    IClipboard? clipboard;

    UiBuilderSession? Session => Document?.Session;

    bool Editable => Document is { IsReadOnly: false };

    /// <summary>Whether Copy has an element to copy.</summary>
    public bool CanCopy => Session is { } session && UiStructure.HasElements(session);

    /// <summary>Whether Cut and Duplicate have an element to act on in a document that is not read-only.</summary>
    public bool CanCut => Editable && CanCopy;

    /// <summary>Whether Paste would insert the clipboard's elements.</summary>
    public bool CanPaste => Editable && UiStructure.HoldsElements(clipboard?.GetClipboardText());

    /// <summary>Whether Delete may remove the selection, which must leave a visual top-level element.</summary>
    public bool CanDelete => Document is { } open && UiStructure.CanDelete(open);

    /// <summary>
    /// Whether Rename has a selected element to rename; an inherited one is named where it comes from.
    /// </summary>
    public bool CanRename => Editable && Session is { PrimarySelection: { } id } session && session.Tree.Find(id) is not null;

    /// <summary>Whether the one selected element can become a template.</summary>
    public bool CanExtract => Session is { Selection: [var id] } session && session.CanExtractTemplate(id);

    /// <summary>Whether the primary selection is a template, or an instance whose template can be opened.</summary>
    public bool CanOpenTemplate => Document is { Session.PrimarySelection: { } id } open && open.CanOpenTemplate(id);

    /// <summary>Moves the selected element into a template of the document and puts an instance in its place.</summary>
    public void ExtractSelection() => Act(static open =>
    {
        if (open.Session.Selection is [var id])
        {
            open.Session.ExtractTemplate(id);
        }
    });

    /// <summary>Opens the template of the selected instance for editing.</summary>
    public void OpenSelectedTemplate() => Act(static open =>
    {
        if (open.Session.PrimarySelection is { } id)
        {
            open.OpenTemplate(id);
        }
    });

    /// <summary>
    /// Copies the selected elements to the clipboard; nothing changes without a clipboard to hold them.
    /// </summary>
    public void CopySelection() => Act(open =>
    {
        if (clipboard is not null && open.Session.CopyElements(open.Session.Selection) is { } xml)
        {
            clipboard.SetClipboardText(xml);
        }
    });

    /// <summary>
    /// Cuts the selected elements to the clipboard as one undo step; nothing is removed without a clipboard.
    /// </summary>
    public void CutSelection() => Act(open =>
    {
        if (clipboard is not null && open.Session.CutElements([.. open.Session.Selection], out var xml) && xml is not null)
        {
            clipboard.SetClipboardText(xml);
        }
    });

    /// <summary>Pastes the clipboard's elements after the primary selection, or as its last children.</summary>
    /// <param name="asSibling">Whether the pasted elements become siblings of the selection rather than its
    /// children.</param>
    public void PasteSelection(bool asSibling) => Act(open =>
    {
        if (clipboard?.GetClipboardText() is { } text && UiStructure.HoldsElements(text)
            && open.InsertTarget is { } target && open.Outline.Find(target) is { } node)
        {
            var slot = asSibling && node is { Parent: { } parent, IsTemplateRoot: false }
                ? new UiOutlineSlot(parent, parent.Children.TakeWhile(child => child != node).Count() + 1)
                : UiOutlineSlot.End(node);
            open.Session.InsertAt(slot, text, "Paste");
        }
    });

    /// <summary>Inserts a copy after each selected element as one undo step.</summary>
    public void DuplicateSelection() => Act(static open => open.Session.DuplicateElements([.. open.Session.Selection]));

    /// <summary>
    /// Deletes the selected elements as one undo step, when the layout keeps a visual top-level element.
    /// </summary>
    public void DeleteSelection() => Act(static open =>
    {
        if (UiStructure.CanDelete(open))
        {
            open.Session.Delete(open.SelectedNodes);
        }
    });

    /// <summary>Opens the inline field that renames the primary selected element.</summary>
    public void BeginRename()
    {
        if (Session is { } session && session.PrimarySelection is { } id && CanRename)
        {
            renaming = id;
            renameText = session.Tree.Find(id)?.Attribute("name")?.Value ?? string.Empty;
            adding = false;
            focusPick = null;
        }
    }

    /// <summary>Moves the keyboard to the search field on the next frame.</summary>
    public void FocusSearch() => focusSearch = true;

    // Runs an edit on the panel's document at the start of the next frame, like the panel's own clicks do.
    void Act(Action<UiWorkspaceDocument> action)
    {
        if (Document is { } open)
        {
            open.Defer(() => action(open));
        }
    }

    // The rename field replaces the element's name; a refused name stays in the banner of the document.
    void RenameField(Gui gui, UiWorkspaceDocument open)
    {
        if (renaming is not { } target)
        {
            return;
        }

        gui.TextInput(ref renameText, placeholder: "Element name", grabFocus: true, id: "ui/hierarchy/rename-name")
            .Width(Size.Expand());
        if (gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        if (gui.Input.IsKeyPressed(KeyboardKey.Enter))
        {
            var name = renameText;
            renaming = null;
            if (UiXmlText.IsName(name))
            {
                open.Defer(() => open.Session.RenameName(target, name));
            }
        }
        else if (gui.Input.IsKeyPressed(KeyboardKey.Escape))
        {
            renaming = null;
        }
    }

    void Menu(Gui gui, UiWorkspaceDocument open)
    {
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
            }, enabled: !open.IsReadOnly);
            menu.Submenu(Content.Text(() => "Set focus"), directions =>
            {
                FocusOption(directions, "Left", "focus-left");
                FocusOption(directions, "Right", "focus-right");
                FocusOption(directions, "Up", "focus-up");
                FocusOption(directions, "Down", "focus-down");
            }, enabled: !open.Session.IsReadOnly && menuTarget is { } focusSource
                && open.Session.Tree.Find(focusSource)?.Parent is not null);
            menu.Separator();
            menu.Item(Content.Text(() => Labeled("Cut", UiStructureShortcuts.CutId)), CutSelection, enabled: CanCut);
            menu.Item(Content.Text(() => Labeled("Copy", UiStructureShortcuts.CopyId)), CopySelection, enabled: CanCopy);
            menu.Item(Content.Text(() => Labeled("Paste", UiStructureShortcuts.PasteId)), () => PasteSelection(false),
                enabled: CanPaste);
            menu.Item(Content.Text(() => Labeled("Paste as Sibling", UiStructureShortcuts.PasteSiblingId)),
                () => PasteSelection(true), enabled: CanPaste);
            menu.Item(Content.Text(() => Labeled("Duplicate", UiStructureShortcuts.DuplicateId)), DuplicateSelection,
                enabled: CanCut);
            menu.Item(Content.Text(() => Labeled("Delete", UiStructureShortcuts.DeleteId)), DeleteSelection,
                enabled: CanDelete);
            menu.Item(Content.Text(() => Labeled("Rename…", UiStructureShortcuts.RenameId)), BeginRename,
                enabled: CanRename);
            menu.Separator();
            TemplateItems(menu, open);
        }, id: "ui/hierarchy/menu");
    }

    void TemplateItems(ContextMenuBuilder menu, UiWorkspaceDocument open)
    {
        menu.Item(Content.Text(() => Labeled("Extract to Template", UiStructureShortcuts.ExtractId)), ExtractSelection,
            enabled: CanExtract);
        menu.Item(Content.Text(() => Labeled("Open Template", UiStructureShortcuts.OpenTemplateId)), OpenSelectedTemplate,
            enabled: CanOpenTemplate);
        if (Holder(open) is { } holder)
        {
            menu.Item(Content.Text(() => "Revert to Inherited"), () => Act(static o => o.Session.RevertInherited(Inherited(o))),
                enabled: !open.IsReadOnly && Inherited(open).Any(e => e.ChangesIn(open.Session.Tree).Any()));
            menu.Item(Content.Text(() => "Restore Removed Elements"), () => Act(o => o.Session.RestoreRemoved(holder)),
                enabled: !open.IsReadOnly && open.Session.HasRemoved(holder));
        }

        if (open.IsVariant)
        {
            menu.Item(Content.Text(() => "Open Base Document"), () => Act(static o => o.OpenBase()));
        }

        menu.Item(Content.Text(() => "Create Variant of This Document"), () => Act(static o => o.CreateVariant()),
            enabled: open.CanCreateVariant);
    }

    static IEnumerable<UiInheritedElement> Inherited(UiWorkspaceDocument open) =>
        open.SelectedNodes.Select(static node => node.Inherited).OfType<UiInheritedElement>();

    // The instance or variant whose changes the menu is about: the selected instance, or what holds the selection's.
    static UiNodeId? Holder(UiWorkspaceDocument open) => open.SelectedNodes switch
    {
        [.., { Tag: "Instance", Source: { } instance }] => instance.Id,
        [.., { Container: { } container }] => container,
        _ => open.IsVariant ? open.Session.Tree.Root?.Id : null,
    };

    // The command's label with its shortcut in brackets, as the keybindings in force spell it.
    string Labeled(string label, string commandId) =>
        shortcuts?.DisplayFor(commandId) is { Length: > 0 } key ? $"{label} ({key})" : label;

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

    // Adds to the right-clicked element, or else to where the palette would.
    void AddTag(UiWorkspaceDocument open, string tag)
    {
        if ((menuTarget ?? open.InsertTarget) is { } parent)
        {
            open.Defer(() => UiStructure.Append(open, new UiPaletteEntry(tag, string.Empty, string.Empty), parent));
        }
    }
}
