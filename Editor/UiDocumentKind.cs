namespace Turian.Editor.UI;

/// <summary>The workspace kind that opens <c>.ui</c> sources as documents of the builder.</summary>
/// <param name="host">The studio services its documents work with.</param>
public sealed class UiDocumentKind(UiEditorHost host) : IWorkspaceDocumentKind
{
    /// <summary>The id of the kind, which the dock layout and the document panels share.</summary>
    public const string KindId = "turian.ui";

    /// <summary>What the kind is called in menus.</summary>
    public const string KindTitle = "UI Document";

    /// <inheritdoc />
    public string Id => KindId;

    /// <inheritdoc />
    public string Title => KindTitle;

    /// <inheritdoc />
    public bool CanOpen(string sourcePath)
        => string.Equals(Path.GetExtension(sourcePath), ".ui", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IWorkspaceDocument Open(DocumentOpenContext context) => new UiWorkspaceDocument(context, host);
}
