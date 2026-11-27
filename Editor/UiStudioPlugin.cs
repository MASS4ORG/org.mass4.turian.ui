using Gaya.Sdk;
using Microsoft.Extensions.DependencyInjection;

namespace Turian.Editor.UI;

/// <summary>
/// Contributes what the UI builder needs from Studio besides its panel: the hidden settings page holding its workspace
/// state, and the asset browser's Create entries for UI sources.
/// </summary>
[Plugin("turian.ui.studio", "UI Builder")]
[PluginDependsOn("gaya.turian")]
public sealed class UiStudioPlugin : IPlugin
{
    /// <inheritdoc />
    public void Configure(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Settings.Register(new UiBuilderStateSettings());
        context.Services.AddSingleton<IAssetCreationProvider, UiAssetCreation>();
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
