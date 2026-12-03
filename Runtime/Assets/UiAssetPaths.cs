namespace Turian.Engine.UI;

/// <summary>
/// Finds the project file a <c>.ui</c> or <c>.pss</c> reference names, as the runtime does: a project-relative path,
/// with a path relative to the referencing document still accepted. Stylesheets try the document first, images and
/// fonts the project first.
/// </summary>
public static class UiAssetPaths
{
    /// <summary>
    /// The project folder of a document: the parent of its nearest <c>Assets</c> ancestor, or the document's own
    /// folder when it is not inside one.
    /// </summary>
    /// <param name="documentDirectory">Absolute folder of the <c>.ui</c> file.</param>
    /// <returns>The absolute project folder.</returns>
    public static string ProjectRoot(string documentDirectory)
    {
        for (var directory = new DirectoryInfo(documentDirectory); directory is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.Name, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return directory.Parent?.FullName ?? documentDirectory;
            }
        }

        return documentDirectory;
    }

    /// <summary>Whether a reference is a file path rather than a binding, an <c>asset://</c> id or a family name.</summary>
    /// <param name="reference">The reference as written.</param>
    /// <returns>True when it has a file extension and is neither a binding nor an asset id.</returns>
    public static bool LooksLikeFile(string reference) =>
        !reference.StartsWith('{')
        && !reference.StartsWith("asset://", StringComparison.OrdinalIgnoreCase)
        && reference.Contains('.', StringComparison.Ordinal);

    /// <summary>The existing file a reference names, or <c>null</c>.</summary>
    /// <param name="reference">The reference as written, for example <c>Assets/UI/theme.pss</c>.</param>
    /// <param name="documentDirectory">Absolute folder of the referencing document.</param>
    /// <param name="projectRoot">Absolute project folder.</param>
    /// <param name="documentFirst">Whether the document-relative candidate is tried before the project-relative one.</param>
    /// <returns>The absolute file path, or <c>null</c> when neither candidate exists.</returns>
    public static string? Resolve(string reference, string documentDirectory, string projectRoot, bool documentFirst)
    {
        var normalized = reference.Trim().Trim('"', '\'').Replace('\\', '/');
        if (normalized.Length == 0)
        {
            return null;
        }

        var roots = documentFirst ? new[] { documentDirectory, projectRoot } : [projectRoot, documentDirectory];
        foreach (var root in roots)
        {
            var absolute = Path.GetFullPath(Path.Combine(root, normalized));
            if (File.Exists(absolute))
            {
                return absolute;
            }
        }

        return null;
    }
}
