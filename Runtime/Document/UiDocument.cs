namespace Turian.Engine.UI;

/// <summary>
/// A parsed <c>.ui</c> document: an ordered list of stylesheet references, named templates, the
/// visual-element tree, and any explicit <c>&lt;Bindings&gt;</c>. Authored as XML; round-trips to
/// JSON for tooling and for the baked import artifact.
/// </summary>
public sealed class UiDocument
{
    /// <summary>
    /// Fully-qualified <c>UiController</c> type from the root <c>controller</c> attribute, or <c>null</c>.
    /// </summary>
    public string? ControllerType { get; init; }

    /// <summary>Name of the initially focused element, or null to focus the first available control.</summary>
    public string? InitialFocus { get; init; }

    /// <summary>Handler called for Cancel when no focused child or popup claims it.</summary>
    public string? CancelHandler { get; init; }

    /// <summary><c>src</c> of each <c>&lt;Style&gt;</c>, in the order they should be applied.</summary>
    public List<string> StyleSheets { get; init; } = [];

    /// <summary>The document a variant builds on, from the root <c>base</c> attribute, or null.</summary>
    public string? Base { get; init; }

    /// <summary>A variant's changes to its base, in document order; null when the document is not a variant.</summary>
    public List<UiChange>? Changes { get; init; }

    /// <summary>Named <c>&lt;Template&gt;</c> sub-trees, keyed by name.</summary>
    public Dictionary<string, UiTemplate> Templates { get; init; } = [];

    /// <summary>The root visual element (the single child of <c>&lt;UI&gt;</c>).</summary>
    public UiElement Root { get; init; } = new();

    /// <summary>Bindings collected from every <c>&lt;Bindings&gt;</c> block, flattened.</summary>
    public List<UiBinding> Bindings { get; init; } = [];

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Serializes the document to JSON (used by tooling and the baked import artifact).</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Rebuilds a document from JSON produced by <see cref="ToJson"/>.</summary>
    /// <param name="json">JSON text.</param>
    public static UiDocument FromJson(string json) =>
        JsonSerializer.Deserialize<UiDocument>(json, JsonOptions)
        ?? throw new JsonException("The JSON did not contain a UI document");

    /// <summary>Finds the first element in the tree with the given <c>name</c>.</summary>
    /// <param name="name">The element name.</param>
    public UiElement? Find(string name) => Root.Find(name);

    /// <summary>
    /// A document that draws one of the templates in place of the content, for editing it alone: same sheets, templates
    /// and bindings, and every element located where the template writes it. Null when there is no such template.
    /// </summary>
    /// <param name="name">The template's name.</param>
    /// <param name="parameters">Values for its placeholders, over its defaults; others stay as written.</param>
    public UiDocument? ShowTemplate(string name, IReadOnlyDictionary<string, string>? parameters = null) =>
        Templates.GetValueOrDefault(name) is not { } template
            ? null
            : new UiDocument
            {
                StyleSheets = StyleSheets,
                Templates = Templates,
                Bindings = Bindings,
                Root = Filled(template, parameters ?? new Dictionary<string, string>()),
            };

    /// <summary>
    /// A template's content with its placeholders filled, each element located where the template writes it.
    /// </summary>
    /// <param name="template">The template.</param>
    /// <param name="parameters">Values for its placeholders, over its defaults; others stay as written.</param>
    internal static UiElement Filled(UiTemplate template, IReadOnlyDictionary<string, string> parameters) =>
        At(UiXmlParser.ParseFragment(UiExpansion.Substitute(template, parameters)), template.Root);

    // A parsed fragment counts lines from its own start, so each element takes the template's position.
    static UiElement At(UiElement element, UiElement written)
    {
        var instance = element.Instance;
        if (instance?.Changes is { } changes)
        {
            instance = instance with
            {
                Changes = [.. changes.Zip(written.Instance!.Changes!, static (change, original) =>
                    original with
                    {
                        Attributes = change.Attributes,
                        Elements = change.Elements is null
                            ? null
                            : [.. change.Elements.Zip(original.Elements!, At)],
                    })],
            };
        }

        var copy = element.Copy([.. element.Children.Zip(written.Children, At)], instance: instance, at: written);
        copy.Written = copy;
        return copy;
    }

    /// <summary>Every element in the tree, depth-first.</summary>
    public IEnumerable<UiElement> Elements() => Root.DescendantsAndSelf();
}

/// <summary>What a <see cref="UiChange"/> does, named after its element.</summary>
public enum UiChangeKind
{
    /// <summary>Replaces attributes of the target.</summary>
    Override,

    /// <summary>Adds elements into or beside the target.</summary>
    Insert,

    /// <summary>Takes the target out.</summary>
    Remove,

    /// <summary>Puts the target elsewhere.</summary>
    Move,
}

/// <summary>Where inserted or moved elements go, relative to the element named.</summary>
public enum UiChangePlace
{
    /// <summary>After the last child of it.</summary>
    Into,

    /// <summary>As the sibling in front of it.</summary>
    Before,

    /// <summary>As the sibling behind it.</summary>
    After,
}

/// <summary>One change a variant makes to its base, or an <c>&lt;Instance&gt;</c> to its copy of a template.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Target">
/// The element changed, or for an insert the element named by <c>into</c>, <c>before</c> or <c>after</c>: a <c>name</c>
/// or <c>id:guid</c>, with <c>instance/name</c> reaching into an instance's template.
/// </param>
/// <param name="Line">Source line of the declaration.</param>
/// <param name="Column">Source column of the declaration.</param>
public sealed record UiChange(UiChangeKind Kind, string Target, int Line = 0, int Column = 0)
{
    /// <summary>The values an override replaces, keyed by attribute name.</summary>
    public Dictionary<string, string>? Attributes { get; init; }

    /// <summary>Where an insert or a move puts the elements.</summary>
    public UiChangePlace? Place { get; init; }

    /// <summary>The element a move is relative to.</summary>
    public string? Destination { get; init; }

    /// <summary>The elements an insert adds.</summary>
    public List<UiElement>? Elements { get; init; }
}

/// <summary>A named, reusable sub-tree declared with <c>&lt;Template&gt;</c>.</summary>
/// <param name="Name">The template's name, referenced by <c>&lt;Instance template="…"&gt;</c>.</param>
/// <param name="Root">The template's single root element (with <c>$param</c> placeholders unsubstituted).</param>
/// <param name="RawXml">The template body as XML, for <c>$param</c> substitution at instance time.</param>
/// <param name="Line">Source line of the declaration.</param>
public sealed record UiTemplate(string Name, UiElement Root, string RawXml = "", int Line = 0)
{
    /// <summary>
    /// The parameters the <c>&lt;Template&gt;</c> declares, with the value an instance may leave out.
    /// </summary>
    public Dictionary<string, string> Defaults { get; init; } = [];

    /// <summary>The names of the <c>&lt;Slot&gt;</c> elements, the default slot being the empty name.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Slots =>
        [.. Root.DescendantsAndSelf().Where(static e => e.Tag == UiElement.SlotTag)
            .Select(static e => e.Name ?? string.Empty).Distinct(StringComparer.Ordinal)];
}

/// <summary>An entry from a <c>&lt;Bindings&gt;</c> block.</summary>
/// <param name="Element">Target element <c>name</c>.</param>
/// <param name="Property">Target property, e.g. <c>text</c> or <c>enabled</c>.</param>
/// <param name="Path">Data-context path.</param>
/// <param name="Mode">Binding direction.</param>
/// <param name="Converter">Optional named converter.</param>
public sealed record UiBinding(
    string Element,
    string Property,
    string Path,
    BindingMode Mode = BindingMode.Default,
    string? Converter = null);
