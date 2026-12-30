using Microsoft.Extensions.DependencyInjection;

namespace Turian.Editor.UI;

/// <summary>
/// The structure commands and their shortcuts. Each command acts on the document of the Hierarchy panel, and is bound in
/// both the Hierarchy and the Canvas, so the keys work while either is focused.
/// </summary>
static class UiStructureShortcuts
{
    /// <summary>Cuts the selected elements.</summary>
    public const string CutId = "gaya.turian.ui.cut";

    /// <summary>Copies the selected elements.</summary>
    public const string CopyId = "gaya.turian.ui.copy";

    /// <summary>Pastes after the selection, as its last children.</summary>
    public const string PasteId = "gaya.turian.ui.paste";

    /// <summary>Pastes after the selection, as its siblings.</summary>
    public const string PasteSiblingId = "gaya.turian.ui.pasteSibling";

    /// <summary>Duplicates the selected elements.</summary>
    public const string DuplicateId = "gaya.turian.ui.duplicate";

    /// <summary>Deletes the selected elements.</summary>
    public const string DeleteId = "gaya.turian.ui.delete";

    /// <summary>Renames the primary selected element.</summary>
    public const string RenameId = "gaya.turian.ui.rename";

    /// <summary>Moves the keyboard to the hierarchy search field.</summary>
    public const string SearchId = "gaya.turian.ui.search";

    /// <summary>Moves the selected element into a template.</summary>
    public const string ExtractId = "gaya.turian.ui.extractTemplate";

    /// <summary>Opens the template of the selected instance.</summary>
    public const string OpenTemplateId = "gaya.turian.ui.openTemplate";

    static readonly IReadOnlyList<StructureCommand> Commands =
    [
        new(CutId, "Cut", new KeyStroke(KeyboardKey.X, KeyModifiers.Ctrl),
            static p => p.CutSelection(), static p => p.CanCut),
        new(CopyId, "Copy", new KeyStroke(KeyboardKey.C, KeyModifiers.Ctrl),
            static p => p.CopySelection(), static p => p.CanCopy),
        new(PasteId, "Paste", new KeyStroke(KeyboardKey.V, KeyModifiers.Ctrl),
            static p => p.PasteSelection(false), static p => p.CanPaste),
        new(PasteSiblingId, "Paste as Sibling", new KeyStroke(KeyboardKey.V, KeyModifiers.Ctrl | KeyModifiers.Shift),
            static p => p.PasteSelection(true), static p => p.CanPaste),
        new(DuplicateId, "Duplicate", new KeyStroke(KeyboardKey.D, KeyModifiers.Ctrl),
            static p => p.DuplicateSelection(), static p => p.CanCut),
        new(DeleteId, "Delete", new KeyStroke(KeyboardKey.Delete),
            static p => p.DeleteSelection(), static p => p.CanDelete),
        new(RenameId, "Rename", new KeyStroke(KeyboardKey.F2),
            static p => p.BeginRename(), static p => p.CanRename),
        new(SearchId, "Search", new KeyStroke(KeyboardKey.F, KeyModifiers.Ctrl),
            static p => p.FocusSearch(), static _ => true),
        new(ExtractId, "Extract to Template", new KeyStroke(KeyboardKey.T, KeyModifiers.Ctrl | KeyModifiers.Shift),
            static p => p.ExtractSelection(), static p => p.CanExtract),
        new(OpenTemplateId, "Open Template", new KeyStroke(KeyboardKey.Enter, KeyModifiers.Ctrl),
            static p => p.OpenSelectedTemplate(), static p => p.CanOpenTemplate),
    ];

    /// <summary>Registers the commands and binds them in the Hierarchy and Canvas panels.</summary>
    /// <param name="context">The plugin's registries and services.</param>
    /// <returns>The action that withdraws what was registered.</returns>
    public static Action Register(LivePluginContext context)
    {
        var shortcuts = context.Services.GetService<IShortcutService>();
        foreach (var command in Commands)
        {
            context.Commands.Register(new CommandDescriptor(command.Id, "UI: " + command.Label,
                services =>
                {
                    if (Hierarchy(services) is { } panel)
                    {
                        command.Run(panel);
                    }
                },
                services => Hierarchy(services) is { } panel && command.Enabled(panel))
            { MenuLabel = command.Label });
            foreach (var panelId in new[] { UiHierarchyPanel.PanelId, UiCanvasPanel.PanelId })
            {
                shortcuts?.Add(new KeyBinding(command.Id, command.Stroke, Context: panelId));
            }
        }

        return () =>
        {
            foreach (var command in Commands)
            {
                shortcuts?.Remove(command.Id);
                context.Commands.Remove(command.Id);
            }
        };
    }

    // The hierarchy panel of the active document, or null before the workbench has created it.
    static UiHierarchyPanel? Hierarchy(IServiceProvider services) =>
        services.GetService<IPanelAccessor>()?.Panel(UiHierarchyPanel.PanelId) as UiHierarchyPanel;

    sealed record StructureCommand(string Id, string Label, KeyStroke Stroke, Action<UiHierarchyPanel> Run,
        Func<UiHierarchyPanel, bool> Enabled);
}
