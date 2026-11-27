using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiPreviewSession
{
    readonly Dictionary<UiNodeId, int> shownTabs = [];
    readonly HashSet<UiNodeId> openedWindows = [];
    string dataJson = string.Empty;
    int revision;
    int renderedRevision;

    /// <summary>
    /// Object that binding paths resolve against (a dictionary or any object with properties), or null for none, in
    /// which case bound text is empty and <c>Repeat</c> draws nothing. Assigning a different object renders again;
    /// <see cref="DataJson"/> sets it from text.
    /// </summary>
    public object? Data { get; set; }

    /// <summary>
    /// The sample data as JSON text. A valid object replaces <see cref="Data"/>; invalid text sets
    /// <see cref="DataError"/> and a diagnostic, and the last good data keeps rendering. Empty text means no data.
    /// </summary>
    public string DataJson
    {
        get => dataJson;
        set
        {
            value ??= string.Empty;
            if (string.Equals(value, dataJson, StringComparison.Ordinal))
            {
                return;
            }

            dataJson = value;
            revision++;
            if (UiPreviewData.TryParse(value, out var parsed, out var error))
            {
                Data = parsed;
                DataError = null;
            }
            else
            {
                DataError = error;
            }
        }
    }

    /// <summary>Why <see cref="DataJson"/> is not usable, or null when it is.</summary>
    public string? DataError { get; private set; }

    /// <summary>
    /// Shows the content around an element the document does not draw right now, in the preview only: the owning
    /// <c>Tab</c> becomes the shown page of its <c>Tabs</c>, and a closed <c>Window</c> opens. The source is never
    /// touched, and the choices last until the preview is disposed.
    /// </summary>
    /// <param name="id">The element to show.</param>
    /// <returns>True when something was revealed and the next <see cref="Update"/> renders again.</returns>
    public bool Reveal(UiNodeId id)
    {
        if (session.Tree.Find(id) is not { } element || RectsOf(id).Count > 0)
        {
            return false;
        }

        var changed = false;
        for (UiSourceNode? node = element; node is UiSourceElement current; node = node.Parent)
        {
            if (current.LocalName == "Window")
            {
                changed |= openedWindows.Add(current.Id);
            }

            if (current is { LocalName: "Tab", Parent: UiSourceElement { LocalName: "Tabs" } tabs })
            {
                var page = tabs.Elements.Where(static e => e.LocalName == "Tab").ToList().IndexOf(current);
                changed |= !shownTabs.TryGetValue(tabs.Id, out var shown) || shown != page;
                shownTabs[tabs.Id] = page;
            }
        }

        if (changed)
        {
            revision++;
        }

        return changed;
    }

    void AddDataDiagnostic()
    {
        if (DataError is { } error)
        {
            diagnostics.Add(new UiPreviewDiagnostic(UiPreviewSeverity.Error, "Preview data: " + error));
        }
    }

    void AddOverrides(UiRenderer renderer, Dictionary<(int Line, int Column), UiSourceElement> index)
    {
        if (shownTabs.Count == 0 && openedWindows.Count == 0)
        {
            return;
        }

        UiNodeId? Source(UiElement element)
        {
            var origin = element.SourceElement;
            return index.TryGetValue((origin.Line, origin.Column), out var source) ? source.Id : null;
        }

        renderer.ActiveTabOverride = element =>
            Source(element) is { } id && shownTabs.TryGetValue(id, out var page) ? page : null;
        renderer.WindowOpenOverride = element => Source(element) is { } id && openedWindows.Contains(id);
    }
}
