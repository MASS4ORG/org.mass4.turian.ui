using Microsoft.Extensions.DependencyInjection;

namespace Turian.Editor.UI;

/// <summary>
/// Contributes the UI builder to the running studio while the brick's editor code is loaded: the <c>.ui</c> document
/// kind with its Hierarchy, Palette and Canvas panels and their shortcuts, the Inspector source of elements, the colors
/// of
/// <c>.pss</c> text and the asset browser's Create entries.
/// </summary>
public sealed class UiLivePlugin : ILivePlugin
{
    /// <inheritdoc />
    public IDisposable Activate(LivePluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var host = UiEditorHost.From(context.Services);
        var workspace = context.Services.GetRequiredService<AssetWorkspace>();
        var contributions = new Contributions();
        try
        {
            Contribute(context, host, workspace, contributions);
        }
        catch
        {
            contributions.Dispose();
            throw;
        }

        return contributions;
    }

    // The dock kind comes before its panels, and both before the workspace kind, whose documents may open at once.
    static void Contribute(LivePluginContext context, UiEditorHost host, AssetWorkspace workspace,
        Contributions contributions)
    {
        var services = context.Services;
        string[] kinds = [UiDocumentKind.KindId];
        context.DocumentKinds.Register(new DocumentKind(UiDocumentKind.KindId, UiDocumentKind.KindTitle));
        contributions.Add(() => context.DocumentKinds.Remove(UiDocumentKind.KindId));

        var shortcuts = services.GetService<IShortcutService>();
        context.Panels.Register(PanelDescriptor.ForDocuments(UiHierarchyPanel.PanelId, "Hierarchy",
            PanelPlacement.Left, kinds, (_, document) => new UiHierarchyPanel(workspace, document.Id, shortcuts)));
        contributions.Add(() => context.Panels.Remove(UiHierarchyPanel.PanelId));
        context.Panels.Register(PanelDescriptor.ForDocuments(UiPalettePanel.PanelId, "Palette",
            PanelPlacement.Left, kinds, (_, document) => new UiPalettePanel(workspace, document.Id)));
        contributions.Add(() => context.Panels.Remove(UiPalettePanel.PanelId));
        context.Panels.Register(PanelDescriptor.ForDocuments(UiCanvasPanel.PanelId, "Canvas",
            PanelPlacement.Center, kinds, (_, document) => new UiCanvasPanel(workspace, document.Id)));
        contributions.Add(() => context.Panels.Remove(UiCanvasPanel.PanelId));
        contributions.Add(UiStructureShortcuts.Register(context));
        contributions.Add(UiPssSyntax.Register());

        contributions.Add(services.GetRequiredService<InspectorSourceCatalog>().Add(new UiInspectorModel()).Dispose);
        contributions.Add(services.GetRequiredService<AssetCreationCatalog>().Add(new UiAssetCreation()).Dispose);
        contributions.Add(services.GetRequiredService<WorkspaceDocumentKindRegistry>()
            .Add(new UiDocumentKind(host)).Dispose);
        var publisher = new UiViewportPreviewPublisher(workspace);
        contributions.Add(publisher.Dispose);
        if (services.GetService<ViewportPickerCatalog>() is { } pickers)
        {
            contributions.Add(pickers.Add(new UiViewportPicker(workspace, host.Selection, publisher)).Dispose);
        }
    }

    // Withdraws the newest contribution first.
    sealed class Contributions : IDisposable
    {
        readonly Stack<Action> withdrawals = new();

        public void Add(Action withdraw) => withdrawals.Push(withdraw);

        public void Dispose()
        {
            while (withdrawals.TryPop(out var withdraw))
            {
                withdraw();
            }
        }
    }
}

/// <summary>The asset browser's Create menu entries for a UI document and a UI style sheet.</summary>
public sealed class UiAssetCreation : IAssetCreationProvider
{
    /// <inheritdoc />
    public IReadOnlyList<AssetCreationKind> Kinds { get; } =
    [
        new("UI Document", "NewUI.ui") { Creator = static directory =>
            UiNewDocuments.Write(directory, "NewUI.ui", UiNewDocuments.DocumentSource) },
        new("UI Style Sheet", "NewStyle.pss") { Creator = static directory =>
            UiNewDocuments.Write(directory, "NewStyle.pss", UiNewDocuments.StyleSheetSource) },
    ];
}
