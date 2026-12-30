using System.Linq;

namespace Turian.Editor.UI;

/// <summary>A place the user came through on the way into a template.</summary>
/// <param name="Path">The document's source file.</param>
/// <param name="Title">What the breadcrumb shows.</param>
/// <param name="Template">The template that was open in the document, or null for the document itself.</param>
/// <param name="Context">What the template was shown with, or null.</param>
public sealed record UiTrailStep(string Path, string Title, string? Template, UiTemplateContext? Context = null);

public sealed partial class UiWorkspaceDocument
{
    // A new variant the studio is still giving its metadata; it opens once it has an id.
    string? created;

    /// <summary>The documents and templates the user came through to what is shown now, the outermost first.</summary>
    public IReadOnlyList<UiTrailStep> Trail { get; private set; } = [];

    /// <summary>The template shown alone, or null while the whole document shows.</summary>
    public UiSourceElement? OpenedTemplate => Preview.Isolated is { } id ? Session.Tree.Find(id) : null;

    /// <summary>The name of what is shown now, which ends the breadcrumb.</summary>
    public string ShownTitle => OpenedTemplate?.Attribute("name")?.Value ?? Title;

    /// <summary>Whether the document builds on a base document and holds only its changes to it.</summary>
    public bool IsVariant => UiOutline.IsVariant(Session.Tree);

    /// <summary>The elements of the document with those it inherits, as of the last render.</summary>
    public UiOutline Outline => Preview.Outline;

    /// <summary>The selected elements, in selection order.</summary>
    public IReadOnlyList<UiOutlineNode> SelectedNodes =>
        [.. Session.Selection.Select(Outline.Find).OfType<UiOutlineNode>()];

    /// <summary>The templates of the project's other documents.</summary>
    public IReadOnlyList<UiSharedTemplate> SharedTemplates => host.Templates.In(
        UiProjectPaths.ProjectRoot(Path.GetDirectoryName(Session.Path!)!));

    /// <summary>
    /// The element new children go into: the primary selection, else the content of the opened template or of the base,
    /// else the first visual top-level element.
    /// </summary>
    public UiNodeId? InsertTarget => Session.PrimarySelection ?? OpenedTemplate?.Elements.FirstOrDefault()?.Id
        ?? (IsVariant ? Outline.Root?.Id : UiStructure.DefaultParent(Session.Tree));

    /// <summary>
    /// The template an <c>&lt;Instance&gt;</c> draws and the document that declares it, null for this one.
    /// </summary>
    /// <param name="id">The instance, in the source or inherited.</param>
    /// <returns>Null when the element is no instance or its template is missing.</returns>
    public (UiTemplate Template, UiDocumentReference? Owner)? TemplateOf(UiNodeId id) =>
        Outline.Find(id) is { } node ? Outline.TemplateOf(node) : null;

    /// <summary>
    /// The inline style in effect on an element. An instance has no box, so its style is that of its template's
    /// content.
    /// </summary>
    /// <param name="id">The element.</param>
    internal string StyleOf(UiNodeId id) => SubjectOf(Styled(id)).Field("style").Value;

    /// <summary>Writes inline style declarations of an element, inherited or not, as one undo step.</summary>
    /// <param name="id">The element.</param>
    /// <param name="declarations">The properties with their values; a null value removes one.</param>
    /// <param name="sharedKey">The undo key of the gesture, or null for a step of its own.</param>
    internal void SetStyles(UiNodeId id, IReadOnlyList<(string Property, string? Value)> declarations,
        string? sharedKey = null) => SubjectOf(Styled(id)).SetStyles(declarations, sharedKey);

    /// <summary>The element whose style places an element: itself, or the content an instance draws.</summary>
    /// <param name="id">The element.</param>
    internal UiNodeId Styled(UiNodeId id)
    {
        var node = Outline.Find(id);
        while (node?.Tag == "Instance" && node.Children.LastOrDefault(static child => child.IsTemplateRoot) is { } content)
        {
            node = content;
        }

        return node?.Id ?? id;
    }

    /// <summary>Whether a double-click opens the element: a template, or an instance whose template exists.</summary>
    /// <param name="id">The element.</param>
    public bool CanOpenTemplate(UiNodeId id) => TemplateOf(id) is not null
        || (id != Preview.Isolated && Session.Tree.Find(id) is { LocalName: "Template" });

    /// <summary>
    /// Shows the template of an instance on its own for editing. One that another document declares opens in that
    /// document's tab, so its edits are saved there and reach every instance.
    /// </summary>
    /// <param name="id">The instance, or a template of this document.</param>
    /// <returns>Whether the template was found and opened.</returns>
    public bool OpenTemplate(UiNodeId id)
    {
        if (TemplateOf(id) is not var (template, owner))
        {
            return ShowTemplate(id);
        }

        IReadOnlyList<UiTrailStep> trail = [.. Trail, Here()];
        var context = new UiTemplateContext(
            Outline.Find(id)!.Drawn!.Instance!.Parameters, Preview.StyleSheetPaths);
        return owner is null
            ? Show(template.Name, trail, context)
            : OpenDocument(owner.Path, template.Name, trail, context);
    }

    // A template opened by itself shows its parameter defaults.
    bool ShowTemplate(UiNodeId id) => id != Preview.Isolated
        && Session.Tree.Find(id) is { LocalName: "Template" } template
        && template.Attribute("name")?.Value is { Length: > 0 } name && Show(name, [.. Trail, Here()], null);

    /// <summary>Opens the document a variant builds on.</summary>
    public bool OpenBase() => Session.Tree.Root?.Attribute("base")?.Value is { } reference
        && OpenDocument(Preview.Resolve(reference)?.Path, null, [.. Trail, Here()], null);

    /// <summary>Goes back to a step of <see cref="Trail"/>.</summary>
    /// <param name="step">The index of the step.</param>
    public void GoBack(int step)
    {
        if (step < 0 || step >= Trail.Count)
        {
            return;
        }

        var target = Trail[step];
        IReadOnlyList<UiTrailStep> trail = [.. Trail.Take(step)];
        if (target.Path == Session.Path)
        {
            Show(target.Template, trail, target.Context);
        }
        else
        {
            OpenDocument(target.Path, target.Template, trail, target.Context);
        }
    }

    /// <summary>Whether a variant can refer to this document, which takes an asset id.</summary>
    public bool CanCreateVariant => Guid.TryParse(Id, out _);

    /// <summary>
    /// Writes an empty variant of this document beside it and opens it. The variant refers to the document by asset id,
    /// so
    /// renaming or moving either keeps the link.
    /// </summary>
    /// <returns>The path of the variant, or null when it could not be written.</returns>
    public string? CreateVariant()
    {
        if (!Guid.TryParse(Id, out var asset))
        {
            return null;
        }

        try
        {
            return created = UiNewDocuments.Write(Path.GetDirectoryName(Session.Path!)!, Title + " Variant.ui",
                $"<UI xmlns=\"{UiXmlParser.Namespace}\" base=\"asset://{asset:D}\">\n</UI>\n");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            notice = "The variant could not be written: " + exception.Message;
            return null;
        }
    }

    UiTrailStep Here() => new(Session.Path!, ShownTitle, OpenedTemplate?.Attribute("name")?.Value, Preview.Context);

    bool OpenDocument(string? path, string? template, IReadOnlyList<UiTrailStep> trail, UiTemplateContext? context) =>
        path is not null && host.Workspace?.Open(path)?.Document is UiWorkspaceDocument other
        && other.Show(template, trail, context);

    // Shows a template alone, or the whole document, and selects what can be edited there.
    bool Show(string? template, IReadOnlyList<UiTrailStep> trail, UiTemplateContext? context)
    {
        var declared = template is null ? null : Session.Tree.Root?.Elements.LastOrDefault(element =>
            element.LocalName == "Template" && element.Attribute("name")?.Value == template);
        if (template is not null && declared is null)
        {
            notice = $"The template {template} is not in this document.";
        }

        Preview.Isolated = declared?.Id;
        Preview.Context = declared is null ? null : context;
        Trail = trail;
        Select(declared?.Elements.FirstOrDefault() is { } content ? [content.Id] : []);
        return declared is not null || template is null;
    }

    void FollowTemplates()
    {
        // An undo or an edit can remove the template that is open.
        if (Preview.Isolated is not null && OpenedTemplate is not { LocalName: "Template" })
        {
            Preview.Isolated = null;
            Preview.Context = null;
            Trail = [];
        }

        if (created is { } path && (host.Importer is null || File.Exists(path + ".meta")))
        {
            created = null;
            host.Workspace?.Open(path);
        }
    }
}
