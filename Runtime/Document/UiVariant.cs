namespace Turian.Engine.UI;

/// <summary>Copies a base document's tree and applies the changes of its variants.</summary>
static class UiVariant
{
    /// <summary>Merges variants, nearest to the base first; the last one is the document being drawn.</summary>
    /// <param name="baseDocument">The document that is not a variant.</param>
    /// <param name="variants">The variant documents, the drawn one without a reference.</param>
    /// <param name="diagnostics">Receives what could not be applied.</param>
    public static UiDocument Merge(UiDocumentReference baseDocument,
        IReadOnlyList<(UiDocument Document, UiDocumentReference? Reference)> variants, List<string> diagnostics)
    {
        var document = baseDocument.Document;
        var root = Copy(document.Root, new UiScope(baseDocument, [], []));
        foreach (var (variant, reference) in variants)
        {
            var scope = new UiScope(reference, [], []);
            foreach (var change in variant.Changes ?? [])
            {
                root = UiChanges.Apply(root, change, scope, diagnostics.Add);
            }
        }

        var drawn = variants[^1].Document;
        UiDocument[] all = [.. variants.Select(static v => v.Document)];
        return new UiDocument
        {
            ControllerType = Last(all, static v => v.ControllerType) ?? document.ControllerType,
            InitialFocus = Last(all, static v => v.InitialFocus) ?? document.InitialFocus,
            CancelHandler = Last(all, static v => v.CancelHandler) ?? document.CancelHandler,
            StyleSheets = drawn.StyleSheets,
            Templates = document.Templates,
            Bindings = [.. document.Bindings, .. all.SelectMany(static v => v.Bindings)],
            Root = root,
        };

        static UiElement Copy(UiElement source, UiScope scope)
        {
            var copy = source.Copy([.. source.Children.Select(child => Copy(child, scope))]);
            copy.Scope = scope;
            copy.Base = source;
            copy.Origin = new UiElement { Tag = source.Tag };
            return copy;
        }
    }

    /// <summary>The element's attributes as a document writes them.</summary>
    public static IReadOnlyDictionary<string, string> AttributesOf(UiElement element)
    {
        var result = new Dictionary<string, string>(element.Attributes, StringComparer.Ordinal);
        if (element.Name is { } name) { result["name"] = name; }
        if (element.Text is { } text) { result.TryAdd("text", text); }
        if (element.Classes.Count > 0) { result["class"] = string.Join(' ', element.Classes); }
        if (element.InlineStyle.Count > 0)
        {
            result["style"] = string.Join("; ", element.InlineStyle.Select(static p => $"{p.Key}: {p.Value}"));
        }

        if (element.Instance is { } instance) { result["template"] = instance.TemplateName; }
        if (element.Repeat is { } repeat)
        {
            result["items"] = $"{{{repeat.ItemsPath}}}";
            result["as"] = repeat.ItemAlias;
        }

        foreach (var (eventName, handler) in element.Events) { result[eventName] = handler; }
        foreach (var binding in element.AttributeBindings)
        {
            var e = binding.Expression;
            var mode = e.Mode == BindingMode.Default ? string.Empty : $", mode={e.Mode}";
            var converter = e.Converter is null ? string.Empty : $" | {e.Converter}";
            result[binding.TargetAttribute] = $"{{{e.Path}{mode}{converter}}}";
        }

        return result;
    }

    static string? Last(IReadOnlyList<UiDocument> variants, Func<UiDocument, string?> value) =>
        variants.Select(value).LastOrDefault(static v => v is not null);
}
