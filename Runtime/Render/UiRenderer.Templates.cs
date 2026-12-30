namespace Turian.Engine.UI;

// Templates and lists: what an <Instance> or <Repeat> draws, and which document its names resolve in.
public sealed partial class UiRenderer
{
    // Each instance has its own tree, since changes, content and positions differ from one to the next.
    readonly Dictionary<UiElement, UiElement?> expansions = new(ReferenceEqualityComparer.Instance);
    readonly HashSet<UiElement> slotted = new(ReferenceEqualityComparer.Instance);
    readonly List<string> templateDiagnostics = [];

    readonly Dictionary<string, List<StyleSheet>> templateSheets = new(StringComparer.Ordinal);
    string[] appliedScope = [];
    int scopedSheets;
    UiComposition? composition;

    /// <summary>
    /// Loads the documents that <c>&lt;Instance src&gt;</c> and a variant's <c>base</c> name. Set it before the first
    /// frame.
    /// </summary>
    public UiDocumentResolver? DocumentResolver { get; set; }

    /// <summary>The document being drawn with what it refers to, loaded on first use.</summary>
    public UiComposition Composition
    {
        get
        {
            if (composition is null)
            {
                composition = UiComposition.Compose(source, DocumentResolver);
                foreach (var message in composition.Diagnostics)
                {
                    ReportDiagnostic(message);
                }
            }

            return composition;
        }
    }

    /// <summary>
    /// The tree an <c>&lt;Instance&gt;</c> of the drawn document, or of another expansion, was last expanded to,
    /// holding
    /// the elements the sinks report; null when it was not expanded.
    /// </summary>
    /// <param name="instance">The <c>&lt;Instance&gt;</c> element.</param>
    public UiElement? ExpansionOf(UiElement instance) => expansions.GetValueOrDefault(instance);

    /// <summary>
    /// What templates could not do so far: missing or recursive templates, parameters without a value, changes that do
    /// not apply and content without a slot.
    /// </summary>
    public IReadOnlyList<string> TemplateDiagnostics => templateDiagnostics;

    /// <summary>
    /// Adds a sheet of <see cref="Composition"/>: to <see cref="StyleSheets"/>, or for a template document's one to
    /// what
    /// its templates draw, below those.
    /// </summary>
    /// <param name="reference">The composition's entry the sheet was loaded from.</param>
    /// <param name="sheet">The loaded sheet.</param>
    public void AddStyleSheet(UiStyleReference reference, StyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!reference.TemplatesOnly || reference.Owner is not { } owner)
        {
            StyleSheets.Add(sheet);
        }
        else if (templateSheets.TryGetValue(owner.Key, out var sheets))
        {
            sheets.Add(sheet);
        }
        else
        {
            templateSheets[owner.Key] = [sheet];
        }
    }

    // Guinevere resolves against one list, so it is edited while the tree is walked, the same way in both passes.
    // shortcut: every switch clears Guinevere's style cache; hand it a sheet set per scope once it takes one.
    void ApplyScope(Gui gui, string[] scope)
    {
        for (; scopedSheets > 0; scopedSheets--)
        {
            gui.StyleSheets.RemoveAt(0);
        }

        foreach (var key in scope)
        {
            foreach (var sheet in templateSheets.GetValueOrDefault(key) ?? [])
            {
                gui.StyleSheets.Insert(scopedSheets++, sheet);
            }
        }

        appliedScope = scope;
    }

    void ReportTemplate(string message)
    {
        if (!templateDiagnostics.Contains(message))
        {
            templateDiagnostics.Add(message);
        }

        ReportDiagnostic(message);
    }

    // Expands an instance once, or reports why nothing can be drawn.
    UiElement? Expand(UiElement host, UiInstanceRef instance)
    {
        if (!expansions.TryGetValue(host, out var expanded))
        {
            expansions[host] = expanded = Build(host, instance);
        }

        return expanded;
    }

    UiElement? Build(UiElement host, UiInstanceRef instance)
    {
        var writer = host.Writers is { } writers && writers.TryGetValue("src", out var other) ? other : host.WrittenIn;
        UiDocumentReference? templates;
        if (instance.Source is { } reference)
        {
            if ((templates = Composition.Find(writer, reference)) is null)
            {
                ReportTemplate($"Template '{instance.TemplateName}' is unavailable: document not found: {reference}");
                return null;
            }
        }
        else
        {
            // A variant declares no templates, so what it writes names those of its base.
            templates = writer is null || writer.Document.Base is not null ? Composition.Base ?? writer : writer;
        }

        if (!(templates?.Document ?? document).Templates.TryGetValue(instance.TemplateName, out var template))
        {
            var where = instance.Source ?? "the document";
            ReportTemplate($"Template '{instance.TemplateName}' is not declared in {where}");
            return null;
        }

        var key = $"{templates?.Key}#{instance.TemplateName}";
        if (host.Scope?.Chain.Contains(key) == true)
        {
            ReportTemplate($"Template '{instance.TemplateName}' is recursive");
            return null;
        }

        return UiExpansion.Expand(host, template, templates, key, slotted, ReportTemplate);
    }

    void RenderInstance(Gui gui, UiElement host, UiInstanceRef instance)
    {
        if (Expand(host, instance) is not { } expanded)
        {
            return;
        }

        RegisterPaths(expanded, $"{identities[host]}/{instance.TemplateName}");
        var outer = instanceHost;
        var outerNavigationScope = EnterNavigationScope();
        instanceHost = (host, expanded);
        // A name in the template repeats per instance, and a layout id must be unique under its parent.
        using var item = gui.ItemKey(identities[host]);
        try
        {
            RenderElement(gui, expanded);
        }
        finally
        {
            instanceHost = outer;
            navigationScope = outerNavigationScope;
        }
    }

    void RenderRepeat(Gui gui, UiElement el, UiRepeat repeat)
    {
        if (DataResolver?.Invoke(repeat.ItemsPath) is not IEnumerable items || items is string)
        {
            return;
        }

        var index = 0;
        foreach (var item in items)
        {
            using var itemKey = gui.ItemKey($"{identities[el]}[{index++}]");
            repeatScope.Push((repeat.ItemAlias, item));
            var outerNavigationScope = EnterNavigationScope();
            try
            {
                foreach (var child in el.Children)
                {
                    RenderElement(gui, child);
                }
            }
            finally
            {
                repeatScope.Pop();
                navigationScope = outerNavigationScope;
            }
        }
    }
}
