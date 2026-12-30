using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiPreviewSession
{
    /// <summary>
    /// The elements that hide their content until they are open, which a reveal opens in the preview.
    /// </summary>
    static readonly HashSet<string> openableTags = new(StringComparer.Ordinal)
    {
        "Window", "Popup", "ModalPopup", "Dialog", "Flyout", "ContextMenu", "Menu", "Toast",
    };

    Dictionary<UiNodeId, int> shownTabs = [];
    HashSet<UiNodeId> openedWindows = [];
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
    /// <c>Tab</c> becomes the shown page of its <c>Tabs</c>, and a closed <c>Window</c>, <c>Popup</c>,
    /// <c>ModalPopup</c>,
    /// <c>Dialog</c>, <c>Flyout</c>, <c>ContextMenu</c>, <c>Menu</c> of a menu bar or <c>Toast</c> opens. The source is
    /// never
    /// touched. Only one element is revealed at a time: whatever an earlier call opened for another element closes.
    /// </summary>
    /// <param name="id">The element to show, or null to put everything back as the document has it.</param>
    /// <returns>True when the shown content changed and the next <see cref="Update"/> renders again.</returns>
    public bool Reveal(UiNodeId? id)
    {
        var pages = new Dictionary<UiNodeId, int>();
        var windows = new HashSet<UiNodeId>();
        var untouched = shownTabs.Count == 0 && openedWindows.Count == 0;
        if (id is { } shown && !(untouched && RectsOf(shown).Count > 0) && Current(shown) is { } element)
        {
            // An element that is visible on its own, such as the title of a closed menu, needs no opening itself.
            if (openableTags.Contains(element.Tag) && (openedWindows.Contains(shown) || RectsOf(shown).Count == 0))
            {
                windows.Add(shown);
            }

            for (var current = element; current is not null; current = current.Parent)
            {
                if (current.Id != shown && openableTags.Contains(current.Tag))
                {
                    windows.Add(current.Id);
                }

                if (current is { Tag: "Tab", Parent: { Tag: "Tabs" } tabs })
                {
                    pages[tabs.Id] = tabs.Children.Where(static e => e.Tag == "Tab").ToList().IndexOf(current);
                }
            }
        }

        if (windows.SetEquals(openedWindows) && pages.Count == shownTabs.Count && !pages.Except(shownTabs).Any())
        {
            return false;
        }

        openedWindows = windows;
        shownTabs = pages;
        revision++;
        return true;
    }

    // The outline lags behind an edit until the next render, which matters only for elements of the source.
    UiOutlineNode? Current(UiNodeId id) =>
        (UiInheritedElement.Owns(id) || ReferenceEquals(outlineTree, session.Tree) ? Outline : UiOutline.Of(session.Tree))
        .Find(id);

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
            if (ReferenceEquals(outlineTree, renderedTree) && outline?.IdOf(element) is { } known)
            {
                return known;
            }

            var origin = element.SourceElement;
            return index.TryGetValue((origin.Line, origin.Column), out var source) ? source.Id : null;
        }

        renderer.ActiveTabOverride = element =>
            Source(element) is { } id && shownTabs.TryGetValue(id, out var page) ? page : null;
        renderer.WindowOpenOverride = element => Source(element) is { } id && openedWindows.Contains(id);
    }
}
