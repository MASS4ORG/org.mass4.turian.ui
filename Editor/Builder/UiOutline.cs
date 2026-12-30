using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// An element the document draws without containing it: one a variant takes from its base, or an instance from its
/// template. Changes to it are written in <paramref name="Container"/>.
/// </summary>
/// <param name="Id">Its id in the hierarchy, the canvas and the selection.</param>
/// <param name="Element">The element as it is drawn.</param>
/// <param name="Container">The variant's root or the instance, which holds the changes.</param>
/// <param name="Target">What a change names it by, or null when it has neither name nor id.</param>
/// <param name="BaseAttributes">Its attributes without the document's own overrides.</param>
public sealed record UiInheritedElement(UiNodeId Id, UiElement Element, UiNodeId Container, string? Target,
    IReadOnlyDictionary<string, string> BaseAttributes)
{
    internal const string IdPrefix = "id:";

    // Ids of source elements count up from zero and never get here.
    internal const int FirstId = 1 << 30;

    /// <summary>Whether an id belongs to an inherited element rather than to one of the source.</summary>
    /// <param name="id">The id.</param>
    public static bool Owns(UiNodeId id) => id.Value >= FirstId;

    /// <summary>The document's <c>&lt;Override&gt;</c> elements for this one, the one that wins last.</summary>
    /// <param name="tree">The document's source.</param>
    public IEnumerable<UiSourceElement> OverridesIn(UiSourceTree tree) =>
        ChangesIn(tree).Where(static change => change.LocalName == nameof(UiChangeKind.Override));

    /// <summary>The document's overrides and moves of this element.</summary>
    /// <param name="tree">The document's source.</param>
    public IEnumerable<UiSourceElement> ChangesIn(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return (tree.Find(Container)?.Elements ?? []).Where(change =>
            change.LocalName is nameof(UiChangeKind.Override) or nameof(UiChangeKind.Move)
            && change.Attribute("target")?.Value is { } target && Names(target));
    }

    // A document may name an element by its id although a name would do.
    bool Names(string target) => target == Target || (Element.AuthoredId is { } id
        && target.StartsWith(IdPrefix, StringComparison.Ordinal)
        && Guid.TryParse(target.AsSpan(IdPrefix.Length), out var written) && written == id);
}

/// <summary>One element of the hierarchy: of the source, inherited, or both sides of an instance.</summary>
public sealed class UiOutlineNode
{
    readonly List<UiOutlineNode> children = [];

    internal UiOutlineNode(UiNodeId id, UiSourceElement? source, UiInheritedElement? inherited, UiElement? drawn,
        UiOutlineNode? parent, UiOutlineNode? owner)
    {
        (Id, Source, Inherited, Drawn, Parent, Owner) = (id, source, inherited, drawn, parent, owner);
        parent?.children.Add(this);
    }

    /// <summary>Its id in the hierarchy, the canvas and the selection.</summary>
    public UiNodeId Id { get; }

    /// <summary>The source element, or null when the document only inherits it.</summary>
    public UiSourceElement? Source { get; }

    /// <summary>What the document inherits, or null for an element of the source.</summary>
    public UiInheritedElement? Inherited { get; }

    /// <summary>The element as it was last drawn, or null when it was not.</summary>
    public UiElement? Drawn { get; }

    /// <summary>The element that contains it, or null for the root.</summary>
    public UiOutlineNode? Parent { get; }

    /// <summary>The outermost instance whose template it comes from, or null when it stands in the document.</summary>
    public UiOutlineNode? Owner { get; }

    /// <summary>The contained elements in document order.</summary>
    public IReadOnlyList<UiOutlineNode> Children => children;

    /// <summary>The element's tag.</summary>
    public string Tag => Source?.LocalName ?? Inherited!.Element.Tag;

    /// <summary>Where a change that names the element is written, or null outside a variant and an instance.</summary>
    internal UiNodeId? Container { get; init; }

    /// <summary>What a change names the element by, or null when nothing reaches it.</summary>
    internal string? Target { get; init; }

    /// <summary>
    /// Whether it is the outermost element of a base or a template, which changes cannot move or remove.
    /// </summary>
    internal bool IsTemplateRoot { get; init; }

    /// <summary>
    /// What the hierarchy calls it: the tag, then <c>#name</c>, <c>.class</c> and an instance's template.
    /// </summary>
    public string Label
    {
        get
        {
            if (Source is not null)
            {
                return UiHierarchyModel.Label(Source);
            }

            var drawn = Inherited!.Element;
            return drawn.Tag + (drawn.Name is { Length: > 0 } name ? " #" + name : string.Empty)
                + (drawn.Classes.Count > 0 ? " ." + string.Join('.', drawn.Classes) : string.Empty)
                + UiHierarchyModel.TemplateSuffix(drawn.Instance?.TemplateName);
        }
    }

    /// <summary>The element and everything it contains, parents first.</summary>
    public IEnumerable<UiOutlineNode> Subtree() => new[] { this }.Concat(children.SelectMany(static c => c.Subtree()));

    /// <summary>Whether the element is one of some elements or inside one.</summary>
    /// <param name="ids">The elements.</param>
    public bool IsInside(IReadOnlyCollection<UiNodeId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Contains(Id) || Parent?.IsInside(ids) == true;
    }
}

/// <summary>
/// The elements of a document as the author sees them: the source elements, and those a variant or an instance inherits
/// with ids of their own that stay the same from one render to the next.
/// </summary>
public sealed class UiOutline
{
    static readonly HashSet<string> Changes = new(Enum.GetNames<UiChangeKind>(), StringComparer.Ordinal);

    readonly Dictionary<UiNodeId, UiOutlineNode> byId = [];
    readonly Dictionary<UiElement, UiOutlineNode> byDrawn = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<(int Line, int Column), UiSourceElement> positions;
    readonly Dictionary<string, UiNodeId> ids;
    readonly HashSet<string> used = new(StringComparer.Ordinal);
    readonly UiComposition? composition;
    readonly Func<UiElement, UiElement?> expansionOf;

    UiOutline(UiSourceTree tree, UiComposition? composition, Func<UiElement, UiElement?>? expansionOf,
        Dictionary<string, UiNodeId>? ids)
    {
        this.composition = composition;
        this.expansionOf = expansionOf ?? (static _ => null);
        this.ids = ids ?? [];
        positions = composition is null ? [] : UiSourcePositions.Index(tree);
        if (tree.Root is not { } root)
        {
            return;
        }

        if (composition?.Base is not null)
        {
            Root = AddDrawn(composition.Document.Root, null, null, new Place(root.Id, string.Empty, "base", []),
                isRoot: true);
            return;
        }

        var drawn = new Dictionary<UiNodeId, UiElement>();
        foreach (var element in composition?.Document.Root.DescendantsAndSelf() ?? [])
        {
            if (SourceOf(element) is { } source)
            {
                drawn.TryAdd(source.Id, element);
            }
        }

        Root = AddSource(root, null, drawn);
    }

    /// <summary>The root element of the document, or of a variant's base; null for a document without one.</summary>
    public UiOutlineNode? Root { get; }

    /// <summary>Every element, parents before their children.</summary>
    public IEnumerable<UiOutlineNode> Nodes => Root?.Subtree() ?? [];

    /// <summary>The outline of a source without what it inherits.</summary>
    /// <param name="tree">The source.</param>
    public static UiOutline Of(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return new UiOutline(tree, null, null, null);
    }

    /// <summary>The outline of a rendered document.</summary>
    /// <param name="tree">The source it was rendered from.</param>
    /// <param name="composition">What was rendered.</param>
    /// <param name="expansionOf">The tree an instance was expanded to, or null.</param>
    /// <param name="ids">The ids given to inherited elements so far, which the outline adds to.</param>
    internal static UiOutline Of(UiSourceTree tree, UiComposition composition, Func<UiElement, UiElement?> expansionOf,
        Dictionary<string, UiNodeId> ids) => new(tree, composition, expansionOf, ids);

    /// <summary>Whether a source is a variant: its root names a base document.</summary>
    /// <param name="tree">The source.</param>
    public static bool IsVariant(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return !string.IsNullOrWhiteSpace(tree.Root?.Attribute("base")?.Value);
    }

    /// <summary>Whether a source element changes what its variant or instance inherits.</summary>
    internal static bool IsChange(UiSourceElement element) => Changes.Contains(element.LocalName);

    /// <summary>The element with an id, or null.</summary>
    /// <param name="id">The id.</param>
    public UiOutlineNode? Find(UiNodeId id) => byId.GetValueOrDefault(id);

    /// <summary>The element something the renderer reported belongs to, or null.</summary>
    /// <param name="drawn">The drawn element.</param>
    public UiNodeId? IdOf(UiElement drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        return byDrawn.TryGetValue(drawn, out var node) ? node.Id
            : drawn.Host is { } host ? IdOf(host)
            : SourceOf(drawn)?.Id;
    }

    /// <summary>The template an instance draws and the document that declares it, null for the drawn one.</summary>
    /// <param name="node">The instance.</param>
    /// <returns>Null when the element is no instance or its template is missing.</returns>
    public (UiTemplate Template, UiDocumentReference? Owner)? TemplateOf(UiOutlineNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (composition is null || node.Drawn?.Instance is not { } instance)
        {
            return null;
        }

        // A variant declares no templates, so what it writes names those of its base.
        var writer = node.Drawn.WrittenIn;
        var from = writer is null || writer.Document.Base is not null ? composition.Base ?? writer : writer;
        var owner = instance.Source is { } source
            ? composition.Find(writer, source) ?? composition.Find(null, source)
            : from;
        if (instance.Source is not null && owner is null)
        {
            return null;
        }

        return (owner?.Document ?? composition.Document).Templates.TryGetValue(instance.TemplateName, out var template)
            ? (template, owner)
            : null;
    }

    // The drawn elements of a base or a template: who holds changes to them, how those reach them, and which names an
    // earlier element took.
    readonly record struct Place(UiNodeId Container, string? Prefix, string Key, HashSet<string> Names);

    UiSourceElement? SourceOf(UiElement element) =>
        positions.GetValueOrDefault((element.SourceElement.Line, element.SourceElement.Column));

    UiOutlineNode AddSource(UiSourceElement source, UiOutlineNode? parent, Dictionary<UiNodeId, UiElement> drawn)
    {
        var element = drawn.GetValueOrDefault(source.Id);
        var node = new UiOutlineNode(source.Id, source, null, element, parent, null);
        byId[source.Id] = node;
        var isInstance = source.LocalName == "Instance";
        foreach (var child in source.Elements.Where(child => !isInstance || !IsChange(child)))
        {
            AddSource(child, node, drawn);
        }

        if (isInstance && element is not null)
        {
            AddExpansion(element, node, new Place(source.Id, string.Empty, source.Id.ToString(), []));
        }

        return node;
    }

    // An element of a merged variant or of an expanded template.
    UiOutlineNode AddDrawn(UiElement element, UiOutlineNode? parent, UiOutlineNode? owner, Place place,
        bool isRoot = false)
    {
        var target = Segment(element) is { } segment && place.Names.Add(segment) && place.Prefix is not null
            ? place.Prefix + segment
            : null;
        // What the document inserts stands in its source.
        var source = element.LocalChange.HasFlag(UiLocalChange.Inserted) && SourceOf(element) is { } written
            && IsInsertedBy(written, place.Container) ? written : null;
        UiInheritedElement? inherited = null;
        if (source is null)
        {
            var key = place.Key + "/" + (target ?? $"{parent?.Id}:{element.Written.Line}:{element.Written.Column}");
            while (!used.Add(key))
            {
                key += "'";
            }

            if (!ids.TryGetValue(key, out var id))
            {
                ids[key] = id = new UiNodeId(UiInheritedElement.FirstId + ids.Count);
            }

            inherited = new UiInheritedElement(id, element, place.Container, target,
                composition!.BaseAttributesOf(element));
        }

        var node = new UiOutlineNode(source?.Id ?? inherited!.Id, source, inherited, element, parent, owner)
        {
            Container = place.Container,
            Target = target,
            IsTemplateRoot = isRoot,
        };
        byId[node.Id] = byDrawn[element] = node;
        foreach (var child in element.Children.Where(child => owner is null || Belongs(child)))
        {
            AddDrawn(child, node, owner, place);
        }

        if (element.Instance is not null)
        {
            AddExpansion(element, node, source is not null
                ? new Place(source.Id, string.Empty, source.Id.ToString(), [])
                : place with { Prefix = target is null ? null : target + "/", Names = [] });
        }

        return node;
    }

    void AddExpansion(UiElement instance, UiOutlineNode node, Place place)
    {
        if (expansionOf(instance) is { } root && Belongs(root))
        {
            AddDrawn(root, node, node.Owner ?? node, place, isRoot: true);
        }
    }

    // A template of this document can hold an <Insert> too, whose elements belong to that template.
    static bool IsInsertedBy(UiSourceElement element, UiNodeId container)
    {
        for (var parent = element.Parent as UiSourceElement; parent is not null; parent = parent.Parent as UiSourceElement)
        {
            if (parent.LocalName == nameof(UiChangeKind.Insert) && (parent.Parent as UiSourceElement)?.Id == container)
            {
                return true;
            }
        }

        return false;
    }

    // The content a slot takes is a child of the instance already, so only the template's own elements are added.
    bool Belongs(UiElement element) => element.Host is not null && !byDrawn.ContainsKey(element);

    static string? Segment(UiElement element) => element.Name is { Length: > 0 } name ? name
        : element.AuthoredId is { } id ? UiInheritedElement.IdPrefix + id.ToString("D") : null;
}
