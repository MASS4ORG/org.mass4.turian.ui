using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    // Attributes that name another element; the runtime accepts a leading '#' on these.
    static readonly HashSet<string> HashedReferences = new(StringComparer.Ordinal)
    {
        "focus-left", "focus-right", "focus-up", "focus-down", "focus-next", "focus-previous", "anchor",
    };

    /// <summary>
    /// Renames an element's <c>name</c> and rewrites every reference that names the old name; references by id and
    /// unrelated text stay. Null when the name is unchanged.
    /// </summary>
    /// <exception cref="ArgumentException">The name is not an XML name or contains a colon.</exception>
    /// <exception cref="InvalidOperationException">Another element already has the name.</exception>
    public UiEdit? RenameName(UiNodeId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var element = RequireTag(id);
        if (!UiXmlText.IsName(name) || name.Contains(':', StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{name}' is not a valid name.", nameof(name));
        }

        var old = element.Attribute("name")?.Value;
        if (old == name) { return null; }
        if (Elements.Any(other => other != element && other.Attribute("name")?.Value == name))
        {
            throw new InvalidOperationException($"Another element is already named '{name}'.");
        }

        var patches = new List<UiTextPatch>
        {
            element.Attribute("name") is { } attribute
                ? new UiTextPatch(attribute.ValueSpan.Start, attribute.ValueSpan.Length, name)
                : AddAttributePatch(element, "name", name),
        };
        if (old is not null)
        {
            foreach (var candidate in Elements)
            {
                foreach (var (span, reference, isId) in References(candidate))
                {
                    if (!isId && reference == old) { patches.Add(new UiTextPatch(span.Start, span.Length, name)); }
                }
            }
        }

        return CreateEdit($"Rename name to {name}", patches, focusIndex: element.Index);
    }

    // Value ranges of the attributes that name or id another element, with the name or the id (after "id:") as written.
    static IEnumerable<(UiSpan Span, string Text, bool IsId)> References(UiSourceElement element)
    {
        foreach (var attribute in element.Attributes)
        {
            var hashed = HashedReferences.Contains(attribute.Name);
            var plain = attribute.Name == "element" && element.LocalName == "Binding"
                        || attribute.Name == "initial-focus" && element.Parent is not UiSourceElement;
            if (!hashed && !plain) { continue; }

            var raw = attribute.RawValue;
            var offset = raw.Length - raw.TrimStart().Length;
            var core = raw.Trim();
            if (hashed)
            {
                var bare = core.TrimStart('#');
                offset += core.Length - bare.Length;
                core = bare;
            }

            var isId = core.StartsWith("id:", StringComparison.Ordinal);
            if (isId)
            {
                offset += 3;
                core = core[3..];
            }

            if (core.Length == 0) { continue; }
            var start = attribute.ValueSpan.Start + offset;
            yield return (new UiSpan(start, start + core.Length), core, isId);
        }
    }
}
