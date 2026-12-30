using System.Security;
using System.Text.RegularExpressions;

namespace Turian.Engine.UI;

/// <summary>
/// Turns one <c>&lt;Instance&gt;</c> into its own copy of the template: parameters substituted, the instance's changes
/// applied and its content put into the slots.
/// </summary>
static partial class UiExpansion
{
    [GeneratedRegex(@"\$([A-Za-z_][\w.\-]*)")]
    private static partial Regex Placeholder();

    /// <summary>Expands an instance.</summary>
    /// <param name="host">The <c>&lt;Instance&gt;</c> element.</param>
    /// <param name="template">Its template.</param>
    /// <param name="templates">The document declaring the template, null for the drawn one.</param>
    /// <param name="key">What names the template for recursion.</param>
    /// <param name="slotted">Receives the content put into slots.</param>
    /// <param name="report">Receives what could not be done.</param>
    public static UiElement Expand(UiElement host, UiTemplate template, UiDocumentReference? templates, string key,
        ISet<UiElement> slotted, Action<string> report)
    {
        var instance = host.Instance!;
        var outer = host.Scope ?? UiScope.Drawn;
        var sheets = templates is null || outer.Sheets.Contains(templates.Key)
            ? outer.Sheets
            : [templates.Key, .. outer.Sheets];
        var scope = new UiScope(templates, [.. outer.Chain, key], sheets);

        var raw = Substitute(template, instance.Parameters,
            name => report($"Template '{template.Name}' has no value for ${name}"));
        var root = UiXmlParser.ParseFragment(raw);
        Link(root, template.Root);

        foreach (var change in instance.Changes ?? [])
        {
            root = UiChanges.Apply(root, change, outer, report);
        }

        foreach (var (change, from) in host.Forwarded ?? [])
        {
            root = UiChanges.Apply(root, change, from ?? UiScope.Drawn, report);
        }

        Locate(root, host);
        Fill(root, host, template.Name, slotted, report);
        return root;

        // Pairs each parsed element with the one the template writes, which holds its position.
        void Link(UiElement element, UiElement original)
        {
            element.Written = original;
            element.Scope = scope;
            foreach (var (name, value) in original.Attributes.Concat(original.InlineStyle))
            {
                var match = Placeholder().Match(value);
                // A value the instance passes in belongs to whoever wrote the instance.
                if (!match.Success
                    || NameIn(match.Groups[1].Value, instance.Parameters, template) is not { } parameter
                    || !instance.Parameters.ContainsKey(parameter))
                {
                    continue;
                }

                (element.Writers ??= new(StringComparer.Ordinal))[name] =
                    host.Writers is { } passed && passed.TryGetValue(parameter, out var writer) ? writer : outer.Writer;
            }

            foreach (var (child, source) in element.Children.Zip(original.Children))
            {
                Link(child, source);
            }

            var changes = element.Instance?.Changes ?? [];
            foreach (var (change, source) in changes.Zip(original.Instance?.Changes ?? []))
            {
                foreach (var (child, written) in (change.Elements ?? []).Zip(source.Elements ?? []))
                {
                    Link(child, written);
                }
            }
        }
    }

    /// <summary>The template's body with its placeholders filled in; one without a value stays as written.</summary>
    /// <param name="template">The template.</param>
    /// <param name="parameters">Values that win over the template's defaults.</param>
    /// <param name="missing">Receives the name of each placeholder left as written.</param>
    public static string Substitute(UiTemplate template, IReadOnlyDictionary<string, string> parameters,
        Action<string>? missing = null) => Placeholder().Replace(template.RawXml, match =>
    {
        var token = match.Groups[1].Value;
        if (NameIn(token, parameters, template) is not { } name)
        {
            missing?.Invoke(token.Split('.', '-')[0]);
            return match.Value;
        }

        return SecurityElement.Escape(parameters.GetValueOrDefault(name) ?? template.Defaults[name])
            + token[name.Length..];
    });

    // The longest declared name the placeholder starts with, so $a never takes part of $ab.
    static string? NameIn(string token, IReadOnlyDictionary<string, string> parameters, UiTemplate template)
    {
        for (var end = token.Length; end > 0; end = token.AsSpan(0, end).LastIndexOfAny('.', '-'))
        {
            var name = token[..end];
            if (parameters.ContainsKey(name) || template.Defaults.ContainsKey(name))
            {
                return name;
            }
        }

        return null;
    }

    // Says which instance of the drawn document holds each element and how a change can name it.
    static void Locate(UiElement root, UiElement host)
    {
        var (owner, prefix) = host.Host is { } outer ? (outer, host.TargetPath) : (host, Segment(host));
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in root.DescendantsAndSelf())
        {
            element.Host = owner;
            element.TargetPath = prefix is not null && element.Tag != UiElement.SlotTag
                && Segment(element) is { } segment && names.Add(segment)
                    ? $"{prefix}/{segment}"
                    : null;

            // Only the drawn document's source holds positions its tools can point at.
            element.Origin = element.WrittenIn is null ? element.Written : host.SourceElement;
            if (host.Base is not null && !element.LocalChange.HasFlag(UiLocalChange.Inserted))
            {
                element.Base ??= element.Written;
            }
        }
    }

    static string? Segment(UiElement element) =>
        element.Name is { Length: > 0 } name ? name
            : element.AuthoredId is { } id ? "id:" + id.ToString("D") : null;

    static void Fill(UiElement root, UiElement host, string template, ISet<UiElement> slotted, Action<string> report)
    {
        var content = host.Children
            .Where(static e => e.Tag != UiElement.SlotTag || e.Children.Count > 0)
            .GroupBy(static e => e.RoutedSlot ?? e.Attributes.GetValueOrDefault("slot") ?? "")
            .ToDictionary(static g => g.Key, static g => g.ToList(), StringComparer.Ordinal);
        var filled = new HashSet<string>(StringComparer.Ordinal);
        if (root.Tag == UiElement.SlotTag && content.TryGetValue(root.Name ?? "", out var whole))
        {
            filled.Add(root.Name ?? "");
            root.Children.Clear();
            root.Children.AddRange(whole);
            slotted.UnionWith(whole);
        }
        else
        {
            Walk(root);
        }

        foreach (var name in content.Keys.Where(name => !filled.Contains(name)))
        {
            report(name.Length == 0
                ? $"Template '{template}' has no <Slot> for the content of its instance"
                : $"Template '{template}' has no <Slot name=\"{name}\"> for the content of its instance");
        }

        void Walk(UiElement parent)
        {
            for (var i = 0; i < parent.Children.Count; i++)
            {
                var child = parent.Children[i];
                if (child.Tag != UiElement.SlotTag)
                {
                    Walk(child);
                    continue;
                }

                var name = child.Name ?? "";
                List<UiElement> placed;
                if (content.TryGetValue(name, out var given) && filled.Add(name))
                {
                    placed = given;
                    slotted.UnionWith(given);
                }
                else
                {
                    Walk(child);
                    placed = child.Children;
                }

                // A slot inside an inner instance passes the content on to the slot that <Slot> itself names.
                if (parent.Instance is not null)
                {
                    placed = [.. placed.Select(element => Routed(element, child, slotted))];
                }

                parent.Children.RemoveAt(i);
                parent.Children.InsertRange(i, placed);
                i += placed.Count - 1;
            }
        }
    }

    static UiElement Routed(UiElement element, UiElement slot, ISet<UiElement> slotted)
    {
        var copy = element.Copy(element.Children);
        copy.Origin = element.SourceElement;
        copy.RoutedSlot = slot.Attributes.GetValueOrDefault("slot") ?? "";
        if (slotted.Contains(element))
        {
            slotted.Add(copy);
        }

        return copy;
    }
}
