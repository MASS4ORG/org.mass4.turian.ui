using Gaya.Sdk;

namespace Turian.Editor.UI;

/// <summary>
/// The one hidden settings page that holds the builder's workspace state in the open project's per-user scope, which
/// no project file and no document ever carries.
/// </summary>
[Gaya.EditorSetting("UI Builder", Id = UiWorkspaceStore.PageId, Scope = SettingsScope.Personal, Hidden = true)]
public sealed class UiBuilderStateSettings
{
    /// <summary>The views of the project's documents, as <see cref="UiWorkspaceState.ToJson"/> writes them.</summary>
    public string Documents { get; set; } = string.Empty;
}

/// <summary>
/// Reads and writes the <see cref="UiDocumentView"/> of documents through Studio's settings, keyed by project-relative
/// path. Without a bound project identity nothing is stored, and nothing is ever lost to a failed write.
/// </summary>
public sealed class UiWorkspaceStore
{
    /// <summary>The id of the settings page that stores the views.</summary>
    public const string PageId = "turian.ui.builder";

    readonly IEditorSettings settings;
    readonly string? projectRoot;

    /// <summary>Creates a store over Studio's settings.</summary>
    /// <param name="settings">Where the per-user, per-project state lives.</param>
    /// <param name="projectRoot">The open project's folder, which document paths are made relative to.</param>
    public UiWorkspaceStore(IEditorSettings settings, string? projectRoot)
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        this.projectRoot = Normalize(projectRoot);
    }

    /// <summary>Whether this store was made for the same settings and project.</summary>
    /// <param name="other">The settings it would use.</param>
    /// <param name="root">The project folder it would use.</param>
    public bool Matches(IEditorSettings other, string? root) => ReferenceEquals(settings, other)
        && string.Equals(projectRoot, Normalize(root), StringComparison.Ordinal);

    /// <summary>The stored view of a document.</summary>
    /// <param name="documentPath">Absolute path of the document.</param>
    /// <returns>The view, or null when nothing is stored.</returns>
    public UiDocumentView? Load(string documentPath) => Read().Get(KeyOf(documentPath));

    /// <summary>Stores the view of a document when it differs from what is stored.</summary>
    /// <param name="documentPath">Absolute path of the document.</param>
    /// <param name="view">What to remember.</param>
    public void Save(string documentPath, UiDocumentView view)
    {
        var state = Read();
        var key = KeyOf(documentPath);
        var before = state.ToJson();
        state.Set(key, view);
        var after = state.ToJson();
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            settings.Write(PageId, nameof(UiBuilderStateSettings.Documents), SettingsScope.Personal, after);
        }
    }

    /// <summary>The key of a document: its path from the project folder, or its full path outside it.</summary>
    /// <param name="documentPath">Absolute path of the document.</param>
    public string KeyOf(string documentPath)
    {
        var full = Path.GetFullPath(documentPath);
        var relative = projectRoot is null ? full : Path.GetRelativePath(projectRoot, full);
        return (UiNewDocuments.LeavesFolder(relative) ? full : relative).Replace('\\', '/');
    }

    static string? Normalize(string? root) => string.IsNullOrEmpty(root) ? null : Path.GetFullPath(root);

    UiWorkspaceState Read() =>
        UiWorkspaceState.Parse(settings.TryRead(PageId, nameof(UiBuilderStateSettings.Documents),
            SettingsScope.Personal, out var stored) ? stored as string : null);
}
