using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Scopes = System.Collections.Generic.List<(string Alias, System.Text.Json.Nodes.JsonObject Item)>;

namespace Turian.Editor.UI;

/// <summary>
/// The sample data a preview binds: parsing the JSON text the builder keeps in workspace state, and a starting text
/// derived from the binding paths a document uses.
/// </summary>
public static partial class UiPreviewData
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Parses JSON text into the nested dictionaries and lists that bindings resolve against.</summary>
    /// <param name="json">The text; empty means no data.</param>
    /// <param name="data">The data, or null for empty text or on failure.</param>
    /// <param name="error">Why the text is not usable, or null.</param>
    /// <returns>True when the text is empty or a valid JSON object.</returns>
    public static bool TryParse(string? json, out object? data, out string? error)
    {
        data = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "the root must be a JSON object.";
                return false;
            }

            data = Convert(document.RootElement);
            return true;
        }
        catch (JsonException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Builds sample data for every binding path of a document: <c>{Path}</c> values, <c>{item.Field}</c> members of
    /// the alias a <c>List</c>, <c>Grid</c> or <c>Repeat</c> declares, and the collections of <c>items</c> and
    /// <c>binding-items</c>, each holding one sample item.
    /// </summary>
    /// <param name="tree">The document source.</param>
    /// <returns>Indented JSON, or an empty object when the document binds nothing.</returns>
    public static string Seed(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var root = new JsonObject();
        if (tree.Root is { } top)
        {
            Collect(tree, top, root, []);
        }

        return root.ToJsonString(Indented);
    }

    static object? Convert(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .ToDictionary(static p => p.Name, static p => Convert(p.Value)),
        JsonValueKind.Array => element.EnumerateArray().Select(Convert).ToList(),
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.TryGetInt64(out var integer) ? integer : element.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    static void Collect(UiSourceTree tree, UiSourceElement element, JsonObject root, Scopes scopes)
    {
        var pushed = false;
        foreach (var attribute in element.Attributes)
        {
            var bound = attribute.Name.StartsWith("binding-", StringComparison.Ordinal);
            var name = bound ? attribute.Name[8..] : attribute.Name;
            if (name is "style" or "as" || attribute.Name.StartsWith("xmlns", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var path in Paths(attribute.Value))
            {
                if (name == "items" && !pushed)
                {
                    var alias = element.Attribute("as")?.Value is { Length: > 0 } declared ? declared : "item";
                    scopes.Add((alias, PlaceList(root, scopes, path)));
                    pushed = true;
                }
                else if (name != "items")
                {
                    PlaceValue(root, scopes, path, name);
                }
            }
        }

        foreach (var child in element.Children)
        {
            if (child is UiSourceElement nested)
            {
                Collect(tree, nested, root, scopes);
            }
            else if (child.Kind == UiNodeKind.Text)
            {
                foreach (var path in Paths(tree.Slice(child.Span)))
                {
                    PlaceValue(root, scopes, path, "text");
                }
            }
        }

        if (pushed)
        {
            scopes.RemoveAt(scopes.Count - 1);
        }
    }

    static IEnumerable<string> Paths(string text)
    {
        foreach (Match match in Binding().Matches(text))
        {
            var path = match.Groups[1].Value.Split(',')[0].Trim();
            if (PathPattern().IsMatch(path))
            {
                yield return path;
            }
        }
    }

    // A path through an alias lives in that alias's sample item; any other path starts at the document's data.
    static (JsonObject Start, string[] Segments) Resolve(JsonObject root, Scopes scopes,
        string path)
    {
        var segments = path.Split('.');
        for (var i = scopes.Count - 1; i >= 0; i--)
        {
            if (segments[0] == scopes[i].Alias && segments.Length > 1)
            {
                return (scopes[i].Item, segments[1..]);
            }
        }

        return (root, segments);
    }

    static JsonObject Descend(JsonObject start, string[] segments)
    {
        var current = start;
        foreach (var segment in segments[..^1])
        {
            current = current[segment] switch
            {
                JsonObject nested => nested,
                JsonArray { Count: > 0 } list when list[0] is JsonObject first => first,
                _ => Replace(current, segment, new JsonObject()),
            };
        }

        return current;
    }

    static JsonObject Replace(JsonObject parent, string key, JsonObject value)
    {
        parent[key] = value;
        return value;
    }

    static JsonObject PlaceList(JsonObject root, Scopes scopes, string path)
    {
        var (start, segments) = Resolve(root, scopes, path);
        var parent = Descend(start, segments);
        var key = segments[^1];
        if (parent[key] is JsonArray { Count: > 0 } existing && existing[0] is JsonObject item)
        {
            return item;
        }

        // Members seen earlier through the collection's path move into its sample item.
        var sample = parent[key] is JsonObject members ? (JsonObject)members.DeepClone() : new JsonObject();
        parent[key] = new JsonArray(sample);
        return sample;
    }

    static void PlaceValue(JsonObject root, Scopes scopes, string path, string attribute)
    {
        var (start, segments) = Resolve(root, scopes, path);
        var parent = Descend(start, segments);
        var key = segments[^1];
        parent[key] ??= attribute switch
        {
            "enabled" or "visible" or "checked" or "open" => JsonValue.Create(true),
            "value" or "min" or "max" or "selected-index" or "progress" or "x" or "y" => JsonValue.Create(0),
            _ => JsonValue.Create(key),
        };
    }

    [GeneratedRegex(@"\{([^{}]*)\}")]
    private static partial Regex Binding();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$")]
    private static partial Regex PathPattern();
}
