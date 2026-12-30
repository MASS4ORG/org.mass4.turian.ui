using Microsoft.Extensions.DependencyInjection;

namespace Turian.Editor.UI;

/// <summary>
/// The studio services UI documents and their panels work with. Each is optional, so a document also opens where only
/// some exist, such as in tests and tools.
/// </summary>
public sealed record UiEditorHost
{
    UiTemplateCatalog? templates;

    /// <summary>The open tabs, which say which document is active.</summary>
    public AssetWorkspace? Workspace { get; init; }

    /// <summary>The selection the Inspector shows.</summary>
    public NodeInspectorController? Selection { get; init; }

    /// <summary>Resolves the assets a preview references; plain files when null.</summary>
    public AssetDatabase? Database { get; init; }

    /// <summary>Reports files changed on disk, so open documents look at theirs without waiting.</summary>
    public AssetImporter? Importer { get; init; }

    /// <summary>The templates documents can take from each other.</summary>
    public UiTemplateCatalog Templates => templates ??= new UiTemplateCatalog(Database);

    /// <summary>The project's one store of document views; it gives none while views cannot be remembered.</summary>
    public Func<UiWorkspaceStore?> Store { get; init; } = static () => null;

    /// <summary>Whether the project forbids writing a path; writing is forbidden while nothing can say.</summary>
    public Func<string, bool> IsReadOnlyPath { get; init; } = static _ => true;

    /// <summary>The host over the running studio's services.</summary>
    /// <param name="services">The studio's service provider.</param>
    public static UiEditorHost From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var importer = services.GetService<AssetImporter>();
        var settings = services.GetService<IEditorSettings>();
        var project = services.GetService<SettingsService>();
        UiWorkspaceStore? store = null;
        return new UiEditorHost
        {
            Workspace = services.GetService<AssetWorkspace>(),
            Selection = services.GetService<NodeInspectorController>(),
            Database = services.GetService<AssetDatabase>(),
            Importer = importer,
            IsReadOnlyPath = path => importer?.IsSourceReadOnly(path) ?? true,
            Store = () =>
            {
                var root = project?.Settings?.ProjectAbsoluteDir;
                if (settings is null)
                {
                    return null;
                }

                return store is { } current && current.Matches(settings, root)
                    ? current
                    : store = new UiWorkspaceStore(settings, root);
            },
        };
    }
}
