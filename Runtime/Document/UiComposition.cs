namespace Turian.Engine.UI;

/// <summary>A <c>&lt;Style&gt;</c> reference and the document it is relative to, null for the drawn one.</summary>
/// <param name="Owner">The referenced document that declares it, or null.</param>
/// <param name="Source">The <c>src</c> as written.</param>
public readonly record struct UiStyleReference(UiDocumentReference? Owner, string Source)
{
    /// <summary>Whether the sheet styles only what <see cref="Owner"/>'s templates draw.</summary>
    public bool TemplatesOnly { get; init; }
}

/// <summary>
/// A document with everything it refers to loaded: a variant merged over its base, and the documents its
/// <c>&lt;Instance src&gt;</c> elements take templates from. A document that uses neither is passed through unchanged.
/// </summary>
[PublicAPI]
public sealed class UiComposition
{
    readonly UiDocumentResolver? resolver;
    readonly Dictionary<(string From, string Source), UiDocumentReference> links = [];
    readonly List<UiDocumentReference> references = [];
    readonly HashSet<string> visited = new(StringComparer.Ordinal);
    readonly HashSet<string> baseKeys = new(StringComparer.Ordinal);
    readonly List<UiStyleReference> styleSheets = [];
    readonly List<string> diagnostics = [];
    readonly List<(string Reference, UiDocumentReference? From)> missing = [];

    UiComposition(UiDocument document, UiDocumentResolver? resolver)
    {
        this.resolver = resolver;
        Document = document;
    }

    /// <summary>The document to draw: the given one, or the merge of a variant and its bases.</summary>
    public UiDocument Document { get; private set; }

    /// <summary>The document a variant builds on, followed to the first that is not itself a variant.</summary>
    public UiDocumentReference? Base { get; private set; }

    /// <summary>Every other document this one draws from, directly or through others, each once.</summary>
    public IReadOnlyList<UiDocumentReference> References => references;

    /// <summary>
    /// The style sheets to load, lowest priority first: template documents, base documents, own. Hand each to
    /// <see cref="UiRenderer.AddStyleSheet"/>, which keeps those of template documents to their templates.
    /// </summary>
    public IReadOnlyList<UiStyleReference> StyleSheets => styleSheets;

    /// <summary>Missing documents, base cycles and variant changes that could not be applied.</summary>
    public IReadOnlyList<string> Diagnostics => diagnostics;

    /// <summary>References that did not resolve, which a tool retries to notice a file appearing.</summary>
    public IReadOnlyList<(string Reference, UiDocumentReference? From)> Missing => missing;

    /// <summary>Loads what a document refers to.</summary>
    /// <param name="document">The document to draw.</param>
    /// <param name="resolver">Loads referenced documents; without one every reference is reported missing.</param>
    public static UiComposition Compose(UiDocument document, UiDocumentResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(document);
        var composition = new UiComposition(document, resolver);
        var baseSheets = composition.MergeBases();
        // The merged tree says itself who wrote what; the templates are those of the document that declares them.
        composition.LoadSources([composition.Document.Root], null);
        composition.LoadSources(composition.Document.Templates.Values.Select(static t => t.Root), composition.Base);
        composition.styleSheets.AddRange(baseSheets);
        composition.styleSheets.AddRange(document.StyleSheets.Select(static src => new UiStyleReference(null, src)));
        return composition;
    }

    /// <summary>The element of the base document an element of a merged variant was copied from, or null.</summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    public UiElement? BaseElementOf(UiElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Base;
    }

    /// <summary>
    /// The attributes an element, inherited or expanded from a template, has without the overrides the drawn document
    /// writes, spelled as in a source; its current ones when there are none. Bindings and styles are rewritten, so
    /// their
    /// spacing may differ.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/> or of an expansion.</param>
    public IReadOnlyDictionary<string, string> BaseAttributesOf(UiElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return UiVariant.AttributesOf(element.Unchanged ?? element);
    }

    /// <summary>The loaded document a <c>src</c> names from another, or null when it is missing.</summary>
    /// <param name="from">The referring document, or null for the drawn one.</param>
    /// <param name="source">The <c>src</c> as written.</param>
    public UiDocumentReference? Find(UiDocumentReference? from, string source) =>
        links.GetValueOrDefault((from?.Key ?? string.Empty, source));

    UiDocumentReference? Load(string reference, UiDocumentReference? from)
    {
        if (resolver?.Invoke(reference, from) is { } loaded)
        {
            return loaded;
        }

        diagnostics.Add($"Document not found: {reference}");
        missing.Add((reference, from));
        return null;
    }

    void Remember(UiDocumentReference reference)
    {
        if (!references.Exists(known => known.Key == reference.Key))
        {
            references.Add(reference);
        }
    }

    // The documents from this one down to the first that is not a variant, or null when the chain breaks.
    List<UiDocumentReference>? BasesOf(UiDocument document, UiDocumentReference? from)
    {
        var chain = new List<UiDocumentReference>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (from is not null)
        {
            seen.Add(from.Key);
        }

        while (document.Base is { } reference)
        {
            if (Load(reference, from) is not { } loaded)
            {
                return null;
            }

            if (!seen.Add(loaded.Key))
            {
                diagnostics.Add($"Variant cycle: {reference} is its own base");
                return null;
            }

            Remember(loaded);
            chain.Add(loaded);
            (document, from) = (loaded.Document, loaded);
        }

        return chain;
    }

    // Returns the sheets of the bases, the one furthest from the drawn document first.
    List<UiStyleReference> MergeBases()
    {
        var variant = Document;
        if (variant.Base is null)
        {
            return [];
        }

        if (BasesOf(variant, null) is not { } chain)
        {
            Document = new UiDocument();
            return [];
        }

        Base = chain[^1];
        baseKeys.UnionWith(chain.Select(static c => c.Key));
        List<(UiDocument, UiDocumentReference?)> variants =
            [(variant, null), .. chain.Take(chain.Count - 1).Select(static c => (c.Document, (UiDocumentReference?)c))];
        variants.Reverse();
        Document = UiVariant.Merge(Base, variants, diagnostics);
        return [.. Enumerable.Reverse(chain)
            .SelectMany(static b => b.Document.StyleSheets.Select(src => new UiStyleReference(b, src)))];
    }

    // Loads what instances name, in the tree, in what changes add to it and in the documents found.
    void LoadSources(IEnumerable<UiElement> roots, UiDocumentReference? owner)
    {
        var pending = new Stack<(UiElement Element, UiDocumentReference? Writer)>(
            roots.Reverse().Select(root => (root, owner)));
        while (pending.TryPop(out var next))
        {
            var (element, inherited) = next;
            var writer = element.Scope is { } scope ? scope.Writer : inherited;
            foreach (var child in Enumerable.Reverse(element.Children))
            {
                pending.Push((child, writer));
            }

            var changes = (element.Instance?.Changes ?? []).Select(change => (change, writer))
                .Concat((element.Forwarded ?? []).Select(static f => (f.Change, f.Scope?.Writer)));
            foreach (var (change, from) in changes)
            {
                foreach (var added in change.Elements ?? [])
                {
                    pending.Push((added, from));
                }

                if (change.Attributes?.GetValueOrDefault("src") is { } replaced && replaced.EndsWith(".ui",
                        StringComparison.OrdinalIgnoreCase))
                {
                    LoadSource(replaced, from);
                }
            }

            if (element.Instance?.Source is { } source)
            {
                LoadSource(source,
                    element.Writers is { } writers && writers.TryGetValue("src", out var other) ? other : writer);
            }
        }
    }

    // A template document's sheets come before those of the document that refers to it.
    void LoadSource(string source, UiDocumentReference? owner)
    {
        if (links.ContainsKey((owner?.Key ?? string.Empty, source)))
        {
            return;
        }

        if (source.Contains('$', StringComparison.Ordinal))
        {
            diagnostics.Add($"<Instance src=\"{source}\">: src cannot be a template parameter");
            return;
        }

        if (Load(source, owner) is not { } loaded)
        {
            return;
        }

        // Templates and sheets of a variant are those of its base.
        if (loaded.Document.Base is not null)
        {
            if (BasesOf(loaded.Document, loaded) is not { } chain)
            {
                return;
            }

            Remember(loaded);
            loaded = chain[^1];
        }

        links[(owner?.Key ?? string.Empty, source)] = loaded;
        Remember(loaded);
        if (visited.Add(loaded.Key))
        {
            LoadSources(loaded.Document.Templates.Values.Select(static t => t.Root), loaded);
            if (!baseKeys.Contains(loaded.Key))
            {
                styleSheets.AddRange(loaded.Document.StyleSheets
                    .Select(src => new UiStyleReference(loaded, src) { TemplatesOnly = true }));
            }
        }
    }
}
