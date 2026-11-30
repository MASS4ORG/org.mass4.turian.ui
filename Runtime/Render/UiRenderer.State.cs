namespace Turian.Engine.UI;

public sealed partial class UiRenderer
{
    /// <summary>
    /// The values the controls of the last rendered frame hold (a toggle's checked state, a tab page, a field's text, a
    /// slider's or dropdown's value, a list selection, a window's open state), keyed by element identity. Hand it to
    /// <see cref="RestoreState"/> of the renderer that replaces this one after a reload.
    /// </summary>
    /// <returns>The values; empty when nothing was drawn.</returns>
    public IReadOnlyDictionary<string, object> CaptureState()
    {
        var lists = ListPrefixes();
        var snapshot = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, value) in state)
        {
            if (IsPlain(value) && (!rendered || IsLive(key, lists)))
            {
                snapshot[key] = value;
            }
        }

        return snapshot;
    }

    // Behaviors hold live Gui handles; only plain values are carried.
    static bool IsPlain(object value) => value is bool or int or float or string;

    List<string> ListPrefixes() =>
        [.. touched.Where(static key => key.EndsWith(":list", StringComparison.Ordinal)).Select(static key => key + "[")];

    // A row scrolled out of view is not drawn, but it lives as long as its list does.
    bool IsLive(string key, List<string> lists) =>
        touched.Contains(key) || lists.Exists(list => key.StartsWith(list, StringComparison.Ordinal));

    /// <summary>
    /// Sets the controls to values from <see cref="CaptureState"/> of an earlier renderer of the same document. An
    /// entry only applies to the element that has the same identity and tag, and a property bound to data still reads
    /// the data: the value only stands in for the authored default. Meant for a renderer that has not drawn yet.
    /// </summary>
    /// <param name="snapshot">The values to restore.</param>
    public void RestoreState(IReadOnlyDictionary<string, object> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        foreach (var (key, value) in snapshot)
        {
            state[key] = value;
        }
    }

    /// <summary>
    /// Names the element for this visit: its authored <c>id</c>, else its <c>name</c>, else its tag and index chain from
    /// the nearest element that has one, prefixed by the list row it is in and followed by the occurrence count when
    /// a <c>Repeat</c> or template draws it more than once.
    /// </summary>
    string Visit(UiElement el)
    {
        if (paths.Count == 0)
        {
            RegisterPaths(document.Root, document.Root.Tag);
        }

        var identity = keyScope + (Anchor(el) ?? (paths.TryGetValue(el, out var path) ? path : el.Tag));
        var count = occurrences.GetValueOrDefault(identity);
        occurrences[identity] = count + 1;
        return identities[el] = count == 0 ? identity : $"{identity}~{count}";
    }

    static string? Anchor(UiElement el) =>
        el.AuthoredId is { } id ? "id:" + id.ToString("N") : el.Name is { Length: > 0 } name ? name : null;

    void RegisterPaths(UiElement el, string path)
    {
        paths[el] = path;
        var anchor = Anchor(el) ?? path;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var child in el.Children)
        {
            var index = counts.GetValueOrDefault(child.Tag);
            counts[child.Tag] = index + 1;
            RegisterPaths(child, $"{anchor}/{child.Tag}[{index}]");
        }
    }
}
