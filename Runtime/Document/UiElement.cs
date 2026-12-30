namespace Turian.Engine.UI;

/// <summary>A single node in a parsed <c>.ui</c> document tree.</summary>
[PublicAPI]
public sealed class UiElement
{
    /// <summary>Local element name, e.g. <c>Label</c>, <c>Button</c>, <c>VisualElement</c>.</summary>
    public string Tag { get; init; } = "VisualElement";

    /// <summary>XML namespace the element was declared in, or <c>null</c> for the default UI namespace.</summary>
    public string? Namespace { get; init; }

    /// <summary>The <c>name</c> attribute — the element's id within the document, or <c>null</c>.</summary>
    public string? Name { get; init; }

    /// <summary>The authored GUID used to reference this source element, when present and valid.</summary>
    [JsonIgnore]
    public Guid? AuthoredId => Attributes.TryGetValue("id", out var value) && Guid.TryParse(value, out var id)
        && id != Guid.Empty ? id : null;

    /// <summary>Style classes from the <c>class</c> attribute.</summary>
    public List<string> Classes { get; init; } = [];

    /// <summary>
    /// Every attribute as written, keyed by name. Includes <c>style</c>, typed attributes and any
    /// unknown ones; excludes <c>name</c>, <c>class</c>, <c>binding-*</c> and recognised events.
    /// </summary>
    public Dictionary<string, string> Attributes { get; init; } = [];

    /// <summary>Declarations parsed from the inline <c>style="prop: val; …"</c> attribute.</summary>
    public Dictionary<string, string> InlineStyle { get; init; } = [];

    /// <summary>Bindings declared inline as <c>binding-&lt;attr&gt;="{ … }"</c>.</summary>
    public List<UiAttributeBinding> AttributeBindings { get; init; } = [];

    /// <summary>Event handlers: event name (e.g. <c>click</c>) → controller method name.</summary>
    public Dictionary<string, string> Events { get; init; } = [];

    /// <summary>Inner text of a leaf element (used as <c>text</c> when no <c>text</c> attribute is set).</summary>
    public string? Text { get; init; }

    /// <summary>
    /// Set when this element is a <c>&lt;Repeat&gt;</c>; its <see cref="Children"/> are the row template.
    /// </summary>
    public UiRepeat? Repeat { get; init; }

    /// <summary>Set when this element is an <c>&lt;Instance&gt;</c> of a template.</summary>
    public UiInstanceRef? Instance { get; init; }

    /// <summary>Child elements in document order.</summary>
    public List<UiElement> Children { get; init; } = [];

    /// <summary>1-based source line, for diagnostics. 0 when unknown.</summary>
    public int Line { get; init; }

    /// <summary>1-based source column, for diagnostics. 0 when unknown.</summary>
    public int Column { get; init; }

    /// <summary>
    /// For an element created by expanding an <c>&lt;Instance&gt;</c>, the template element it was copied from, whose
    /// <see cref="Line"/> and <see cref="Column"/> locate it in the source. Null for elements parsed from the document.
    /// </summary>
    [JsonIgnore]
    public UiElement? Origin { get; internal set; }

    /// <summary>The element holding this one's source position: <see cref="Origin"/> when set, else itself.</summary>
    [JsonIgnore]
    public UiElement SourceElement => Origin ?? this;

    /// <summary>
    /// The referenced document that wrote this element, as a template, a base or a variant of one; null for the drawn
    /// document.
    /// </summary>
    [JsonIgnore]
    public UiDocumentReference? WrittenIn => Scope?.Writer;

    /// <summary>The element as <see cref="WrittenIn"/> writes it, with its line and column there.</summary>
    [JsonIgnore]
    public UiElement Written
    {
        get => written ?? this;
        internal set => written = value;
    }

    /// <summary>
    /// For an element an instance expands to, the outermost such <c>&lt;Instance&gt;</c> of the drawn document. Null
    /// for elements the documents place themselves, slot content included.
    /// </summary>
    [JsonIgnore]
    public UiElement? Host { get; internal set; }

    /// <summary>
    /// What a change names an element of an instance by, such as <c>card/title</c>; a change written on
    /// <see cref="Host"/> leaves out the first segment. Null when no name or id reaches it.
    /// </summary>
    [JsonIgnore]
    public string? TargetPath { get; internal set; }

    /// <summary>What the changes the drawn document writes did to this element.</summary>
    [JsonIgnore]
    public UiLocalChange LocalChange { get; internal set; }

    /// <summary>The tag that marks where an instance's content goes in a template.</summary>
    internal const string SlotTag = "Slot";

    UiElement? written;

    // Where the element was written and which templates led to it; null for the drawn document's own.
    internal UiScope? Scope { get; set; }

    // This element as it was before the drawn document's first override of it, or null when it has none.
    internal UiElement? Unchanged { get; set; }

    // The element of a variant's base this one was copied from.
    internal UiElement? Base { get; set; }

    // The documents that wrote single values, where they differ from the element's: overrides and parameters.
    internal Dictionary<string, UiDocumentReference?>? Writers { get; set; }

    // Changes from outside that name something inside this instance's template.
    internal List<(UiChange Change, UiScope? Scope)>? Forwarded { get; set; }

    // The slot of an inner instance that passed-on content goes to, in place of its own slot attribute.
    internal string? RoutedSlot { get; set; }

    /// <summary>A copy with its own lists that stays located and attributed like this element.</summary>
    internal UiElement Copy(List<UiElement> children, UiRepeat? repeat = null, UiInstanceRef? instance = null,
        UiElement? at = null) => new()
        {
            Tag = Tag,
            Namespace = Namespace,
            Name = Name,
            Text = Text,
            Repeat = repeat ?? Repeat,
            Instance = instance ?? Instance,
            Line = (at ?? this).Line,
            Column = (at ?? this).Column,
            Classes = [.. Classes],
            Attributes = new Dictionary<string, string>(Attributes),
            InlineStyle = new Dictionary<string, string>(InlineStyle),
            AttributeBindings = [.. AttributeBindings],
            Events = new Dictionary<string, string>(Events),
            Children = children,
            Origin = Origin,
            Written = Written,
            Host = Host,
            TargetPath = TargetPath,
            LocalChange = LocalChange,
            Scope = Scope,
            Base = Base,
            Unchanged = Unchanged,
            Writers = Writers is null ? null : new(Writers, StringComparer.Ordinal),
            Forwarded = Forwarded is null ? null : [.. Forwarded],
            RoutedSlot = RoutedSlot,
        };

    /// <summary>Depth-first enumeration of this element and its descendants.</summary>
    public IEnumerable<UiElement> DescendantsAndSelf()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var d in child.DescendantsAndSelf())
            {
                yield return d;
            }
        }
    }

    /// <summary>Finds the first descendant (or self) with the given <c>name</c>.</summary>
    /// <param name="name">The element name to search for.</param>
    public UiElement? Find(string name) =>
        DescendantsAndSelf().FirstOrDefault(e => e.Name == name);
}

/// <summary>An inline <c>binding-&lt;attr&gt;</c> on an element.</summary>
/// <param name="TargetAttribute">The attribute the binding drives, e.g. <c>text</c>.</param>
/// <param name="Expression">The parsed <c>{ … }</c>.</param>
public sealed record UiAttributeBinding(string TargetAttribute, BindingExpression Expression);

/// <summary>A <c>&lt;Repeat items="{…}" as="x"&gt;</c> loop.</summary>
/// <param name="ItemsPath">Data-context path to the collection.</param>
/// <param name="ItemAlias">Name the current item is bound to inside the loop body (default <c>item</c>).</param>
public sealed record UiRepeat(string ItemsPath, string ItemAlias = "item");

/// <summary>A reference to a named <c>&lt;Template&gt;</c> from an <c>&lt;Instance&gt;</c>.</summary>
/// <param name="TemplateName">The template's <c>name</c>.</param>
/// <param name="Parameters">Attribute values passed to the template, substituted for <c>{param}</c>
/// placeholders.</param>
/// <param name="Source">The document declaring the template, from <c>src</c>; null for the instance's own.</param>
public sealed record UiInstanceRef(string TemplateName, Dictionary<string, string> Parameters, string? Source = null)
{
    /// <summary>
    /// The changes this instance makes to its copy of the template, in order; null when it makes none.
    /// </summary>
    public List<UiChange>? Changes { get; init; }
}

/// <summary>What the drawn document's changes did to an element.</summary>
[Flags]
public enum UiLocalChange
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>An <c>&lt;Override&gt;</c> replaced attributes.</summary>
    Overridden = 1,

    /// <summary>An <c>&lt;Insert&gt;</c> added it.</summary>
    Inserted = 2,

    /// <summary>A <c>&lt;Move&gt;</c> put it where it is.</summary>
    Moved = 4,
}

/// <summary>Where an element was written, the templates expanded to reach it and whose sheets style it.</summary>
/// <param name="Writer">The referenced document, or null for the drawn one.</param>
/// <param name="Chain">Template keys, which meeting again is recursion.</param>
/// <param name="Sheets">Document keys whose template-only sheets apply, the innermost first.</param>
sealed record UiScope(UiDocumentReference? Writer, string[] Chain, string[] Sheets)
{
    public static readonly UiScope Drawn = new(null, [], []);

    // What the drawn document writes outside its templates, which is what a tool shows as changed and can undo.
    public bool IsLocal => Writer is null && Chain.Length == 0;
}
