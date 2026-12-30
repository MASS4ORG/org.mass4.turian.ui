namespace Turian.Engine.UI;

/// <summary>
/// Parses the <c>.ui</c> XML authoring format into a <see cref="UiDocument"/>. Reports the source
/// location of the first structural error via <see cref="UiParseException"/>.
/// </summary>
public static class UiXmlParser
{
    /// <summary>The default XML namespace for the UI vocabulary.</summary>
    public const string Namespace = "https://turian.mass4.org/ui";

    static readonly HashSet<string> EventAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "click", "value-changed", "changed", "submit", "activated", "selection-changed", "close", "cancel",
    };

    /// <summary>Whether <paramref name="name"/> is an attribute the parser reads as an event handler.</summary>
    /// <param name="name">The attribute name.</param>
    internal static bool IsEventAttribute(string name) => EventAttributes.Contains(name);

    /// <summary>Parses <paramref name="xml"/> into a document.</summary>
    /// <param name="xml">The <c>.ui</c> document text.</param>
    /// <exception cref="UiParseException">The document is not well-formed <c>.ui</c> XML.</exception>
    public static UiDocument Parse(string xml)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xml);

        XDocument xdoc;
        try
        {
            xdoc = XDocument.Parse(xml, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            throw new UiParseException(ex.Message.Split('.')[0], ex.LineNumber, ex.LinePosition);
        }

        var root = xdoc.Root ?? throw new UiParseException("The document is empty", 1, 1);
        if (root.Name.LocalName != "UI")
        {
            throw Fail(root, $"Root element must be <UI>, found <{root.Name.LocalName}>");
        }

        if (OptionalAttribute(root, "base") is { } baseReference)
        {
            return ParseVariant(root, baseReference);
        }

        var styleSheets = new List<string>();
        var templates = new Dictionary<string, UiTemplate>();
        var bindings = new List<UiBinding>();
        UiElement? visualRoot = null;
        var strayRoots = new List<UiElement>();

        foreach (var child in root.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Style":
                    styleSheets.Add(RequireAttr(child, "src"));
                    break;

                case "Template":
                    {
                        var template = ParseTemplate(child, bindings);
                        templates[template.Name] = template;
                        break;
                    }

                case "Bindings":
                    CollectBindings(child, bindings);
                    break;

                default:
                    if (visualRoot is null)
                    {
                        visualRoot = ParseElement(child, bindings);
                    }
                    else
                    {
                        strayRoots.Add(ParseElement(child, bindings));
                    }

                    break;
            }
        }

        // A library shows its templates stacked, so it can be looked at; the container has no place in the source.
        if (visualRoot is null && templates.Count > 0)
        {
            visualRoot = new UiElement { Tag = "VisualElement" };
            visualRoot.Children.AddRange(templates.Values.Select(static t =>
                t.Defaults.Count == 0 ? t.Root : UiDocument.Filled(t, new Dictionary<string, string>())));
        }

        if (visualRoot is null)
        {
            throw Fail(root, "<UI> must contain a visual element or a template");
        }

        if (strayRoots.Count > 0)
        {
            var wrapper = new UiElement { Tag = "VisualElement", Line = visualRoot.Line };
            wrapper.Children.Add(visualRoot);
            wrapper.Children.AddRange(strayRoots);
            visualRoot = wrapper;
        }

        return new UiDocument
        {
            ControllerType = OptionalAttribute(root, "controller"),
            InitialFocus = OptionalAttribute(root, "initial-focus"),
            CancelHandler = OptionalAttribute(root, "cancel"),
            StyleSheets = styleSheets,
            Templates = templates,
            Root = visualRoot,
            Bindings = bindings,
        };
    }

    /// <summary>
    /// Parses a single element fragment (one XML element, with its own namespace declaration) —
    /// used to expand a <c>&lt;Template&gt;</c> after <c>$param</c> substitution.
    /// </summary>
    /// <param name="xml">One well-formed XML element.</param>
    /// <exception cref="UiParseException">The fragment is not well-formed.</exception>
    public static UiElement ParseFragment(string xml)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xml);
        XElement el;
        try
        {
            el = XElement.Parse(xml, LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            throw new UiParseException(ex.Message.Split('.')[0], ex.LineNumber, ex.LinePosition);
        }

        return ParseElement(el, []);
    }

    static UiDocument ParseVariant(XElement root, string baseReference)
    {
        var styleSheets = new List<string>();
        var changes = new List<UiChange>();
        var bindings = new List<UiBinding>();
        foreach (var child in root.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Style":
                    styleSheets.Add(RequireAttr(child, "src"));
                    break;
                case var tag when IsChange(tag):
                    changes.Add(ParseChange(child, bindings));
                    break;
                default:
                    throw Fail(child, "A variant holds only <Style>, <Override>, <Insert>, <Remove> and <Move>, "
                        + $"found <{child.Name.LocalName}>");
            }
        }

        return new UiDocument
        {
            Base = baseReference,
            Changes = changes,
            Bindings = bindings,
            StyleSheets = styleSheets,
            ControllerType = OptionalAttribute(root, "controller"),
            InitialFocus = OptionalAttribute(root, "initial-focus"),
            CancelHandler = OptionalAttribute(root, "cancel"),
        };
    }

    static bool IsChange(string tag) => tag is "Override" or "Insert" or "Remove" or "Move";

    static UiChange ParseChange(XElement el, List<UiBinding> bindings)
    {
        var kind = Enum.Parse<UiChangeKind>(el.Name.LocalName);
        var (line, column) = (LineOf(el), ColumnOf(el));
        switch (kind)
        {
            case UiChangeKind.Remove:
                return new UiChange(kind, RequireAttr(el, "target"), line, column);
            case UiChangeKind.Move:
                var (moveTo, destination) = ParsePlace(el);
                return new UiChange(kind, RequireAttr(el, "target"), line, column)
                {
                    Place = moveTo,
                    Destination = destination,
                };
            case UiChangeKind.Insert:
                var (place, target) = ParsePlace(el);
                var elements = el.Elements().Select(child => ParseElement(child, bindings)).ToList();
                return elements.Count == 0
                    ? throw Fail(el, "<Insert> needs at least one element")
                    : new UiChange(kind, target, line, column) { Place = place, Elements = elements };
            default:
                return new UiChange(kind, RequireAttr(el, "target"), line, column) { Attributes = ParseValues(el) };
        }
    }

    static (UiChangePlace Place, string Name) ParsePlace(XElement el)
    {
        var places = el.Attributes().Where(static a => a.Name.LocalName is "into" or "before" or "after").ToList();
        return places.Count == 1
            ? (Enum.Parse<UiChangePlace>(places[0].Name.LocalName, ignoreCase: true), places[0].Value)
            : throw Fail(el, $"<{el.Name.LocalName}> takes exactly one of into, before and after");
    }

    static Dictionary<string, string> ParseValues(XElement el)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in el.Attributes().Where(static a => !a.IsNamespaceDeclaration))
        {
            var name = attribute.Name.LocalName;
            if (name is "target") { continue; }
            if (name is "name") { throw Fail(el, "<Override> cannot rename an element"); }
            if (BindingExpression.IsBinding(attribute.Value)) { ParseBindingExpr(el, attribute.Value); }
            attributes[name] = attribute.Value;
        }

        return attributes;
    }

    /// <summary>Gives an attribute a new value, dropping whatever the old one was read as.</summary>
    internal static void Replace(UiElement element, string name, string value)
    {
        if (name == "class")
        {
            element.Classes.Clear();
        }
        else if (name == "style")
        {
            element.InlineStyle.Clear();
        }
        else
        {
            var target = name.StartsWith("binding-", StringComparison.Ordinal) ? name["binding-".Length..] : name;
            element.Attributes.Remove(target);
            element.Events.Remove(target);
            element.AttributeBindings.RemoveAll(b => b.TargetAttribute == target);
        }

        ParseAttribute(new XElement(element.Tag), element, name, value);
    }

    static void CollectBindings(XElement bindingsElement, List<UiBinding> into)
    {
        foreach (var b in bindingsElement.Elements().Where(static e => e.Name.LocalName == "Binding"))
        {
            into.Add(ParseBinding(b));
        }
    }

    static UiTemplate ParseTemplate(XElement child, List<UiBinding> bindings)
    {
        var name = RequireAttr(child, "name");
        var body = child.Elements().SingleOrDefault()
                   ?? throw Fail(child, "<Template> must contain exactly one root element");
        return new UiTemplate(name, ParseElement(body, bindings), body.ToString(SaveOptions.DisableFormatting),
            LineOf(child))
        {
            Defaults = child.Attributes()
                .Where(static a => a.Name.LocalName != "name" && !a.IsNamespaceDeclaration)
                .ToDictionary(static a => a.Name.LocalName, static a => a.Value, StringComparer.Ordinal),
        };
    }

    static UiElement ParseElement(XElement el, List<UiBinding> bindings)
    {
        var tag = el.Name.LocalName;
        var ns = el.Name.NamespaceName;

        var childElements = el.Elements().ToList();
        var innerText = childElements.Count == 0 ? el.Value.Trim() : string.Empty;

        var element = new UiElement
        {
            Tag = tag,
            Namespace = ElementNamespace(ns),
            Name = el.Attribute("name")?.Value,
            Text = innerText.Length > 0 ? innerText : null,
            Repeat = ParseRepeat(el),
            Instance = ParseInstance(el, bindings),
            Line = LineOf(el),
            Column = ColumnOf(el),
        };

        foreach (var attr in el.Attributes())
        {
            if (attr.IsNamespaceDeclaration)
            {
                continue;
            }

            ParseAttribute(el, element, attr.Name.LocalName, attr.Value);
        }

        foreach (var childEl in childElements)
        {
            if (childEl.Name.LocalName == "Bindings")
            {
                CollectBindings(childEl, bindings);
                continue;
            }

            // An instance's changes are read with it; its other children are the content of its slots.
            if (element.Instance is null || !IsChange(childEl.Name.LocalName))
            {
                element.Children.Add(ParseElement(childEl, bindings));
            }
        }

        return element;
    }

    static string? ElementNamespace(string ns) => string.IsNullOrEmpty(ns) || ns == Namespace ? null : ns;

    static UiRepeat? ParseRepeat(XElement el)
    {
        if (el.Name.LocalName != "Repeat")
        {
            return null;
        }

        var items = RequireAttr(el, "items");
        if (!BindingExpression.IsBinding(items))
        {
            throw Fail(el, "<Repeat items> must be a binding expression, e.g. items=\"{Path.To.List}\"");
        }

        return new UiRepeat(BindingExpression.Parse(items).Path, el.Attribute("as")?.Value ?? "item");
    }

    static UiInstanceRef? ParseInstance(XElement el, List<UiBinding> bindings)
    {
        if (el.Name.LocalName != "Instance")
        {
            return null;
        }

        var template = RequireAttr(el, "template");
        var parameters = el.Attributes()
            .Where(static a => a.Name.LocalName is not ("template" or "name" or "src") && !a.IsNamespaceDeclaration)
            .ToDictionary(static a => a.Name.LocalName, static a => a.Value, StringComparer.Ordinal);
        var changes = el.Elements().Where(static e => IsChange(e.Name.LocalName))
            .Select(e => ParseChange(e, bindings)).ToList();
        return new UiInstanceRef(template, parameters, el.Attribute("src")?.Value)
        {
            Changes = changes.Count > 0 ? changes : null,
        };
    }

    static void ParseAttribute(XElement source, UiElement element, string name, string value)
    {
        switch (name)
        {
            case "name": return;
            case "class":
                element.Classes.AddRange(value.Split(' ', StringSplitOptions.RemoveEmptyEntries
                    | StringSplitOptions.TrimEntries));
                return;
            case "style":
                ParseInlineStyle(element, value);
                return;
        }

        if (IsStructuralAttribute(element.Tag, name))
        {
            return;
        }

        ParseContentAttribute(source, element, name, value);
    }

    static bool IsStructuralAttribute(string tag, string name) =>
        tag == "Instance" && name == "template" || tag == "Repeat" && name is "items" or "as";

    static void ParseInlineStyle(UiElement element, string value)
    {
        foreach (var declaration in value.Split(';', StringSplitOptions.RemoveEmptyEntries
                     | StringSplitOptions.TrimEntries))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                element.InlineStyle[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
            }
        }
    }

    static void ParseContentAttribute(XElement source, UiElement element, string name, string value)
    {
        if (name.StartsWith("binding-", StringComparison.Ordinal))
        {
            var target = name["binding-".Length..];
            element.AttributeBindings.Add(new UiAttributeBinding(target, ParseBindingExpr(source, value)));
            return;
        }

        if (EventAttributes.Contains(name))
        {
            element.Events[name] = BindingExpression.IsBinding(value) ? value[1..^1].Trim() : value;
            return;
        }

        if (BindingExpression.IsBinding(value))
        {
            element.AttributeBindings.Add(new UiAttributeBinding(name, ParseBindingExpr(source, value)));
            return;
        }

        element.Attributes[name] = value;
    }

    static UiBinding ParseBinding(XElement b)
    {
        var mode = BindingMode.Default;
        var modeAttr = b.Attribute("mode")?.Value;
        if (modeAttr is not null && Enum.TryParse<BindingMode>(modeAttr, ignoreCase: true, out var parsedMode))
        {
            mode = parsedMode;
        }

        return new UiBinding(
            RequireAttr(b, "element"),
            RequireAttr(b, "property"),
            RequireAttr(b, "path"),
            mode,
            b.Attribute("converter")?.Value);
    }

    static BindingExpression ParseBindingExpr(XElement el, string value)
    {
        try
        {
            return BindingExpression.Parse(value);
        }
        catch (FormatException ex)
        {
            throw Fail(el, ex.Message);
        }
    }

    static string RequireAttr(XElement el, string name) =>
        el.Attribute(name)?.Value
        ?? throw Fail(el, $"<{el.Name.LocalName}> requires a '{name}' attribute");

    static string? OptionalAttribute(XElement el, string name) => el.Attribute(name)?.Value;

    static int LineOf(XElement el) => el is IXmlLineInfo li && li.HasLineInfo() ? li.LineNumber : 0;

    static int ColumnOf(XElement el) => el is IXmlLineInfo li && li.HasLineInfo() ? li.LinePosition : 0;

    static UiParseException Fail(XElement el, string message) =>
        new(message, LineOf(el), ColumnOf(el));
}
