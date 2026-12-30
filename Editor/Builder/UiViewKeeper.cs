using System.Linq;

namespace Turian.Editor.UI;

/// <summary>
/// The view of one open document: preview size and zoom, collapsed rows, selection and preview data. It is restored the
/// first time a store is there and written back when it changes, never into the document.
/// </summary>
/// <param name="session">The document.</param>
/// <param name="preview">Its preview, which shows the restored size and data.</param>
/// <param name="store">Gives the project's store, or null while there is none.</param>
public sealed class UiViewKeeper(UiBuilderSession session, UiPreviewSession preview, Func<UiWorkspaceStore?> store)
{
    bool restored;
    bool changed;
    int version = -1;

    /// <summary>What the panels show and what is remembered for next time.</summary>
    public UiDocumentView View { get; private set; } = new();

    /// <summary>Whether the stored view, or the lack of one, has been applied.</summary>
    public bool IsRestored => restored;

    /// <summary>Changes the preview size and remembers it for the document.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    public void SetSize(int width, int height)
    {
        preview.Resize(width, height);
        View.Width = preview.Width;
        View.Height = preview.Height;
        changed = true;
    }

    /// <summary>Changes how the preview scales the document to the screen and remembers it for the document.</summary>
    /// <param name="scaling">How the document scales.</param>
    /// <param name="referenceWidth">The width the document is designed for.</param>
    /// <param name="referenceHeight">The height the document is designed for.</param>
    public void SetScaling(UiPreviewScaling scaling, int referenceWidth, int referenceHeight)
    {
        preview.SetScaling(scaling, referenceWidth, referenceHeight);
        View.Scaling = scaling;
        View.ReferenceWidth = UiPreviewSession.ClampSize(referenceWidth);
        View.ReferenceHeight = UiPreviewSession.ClampSize(referenceHeight);
        changed = true;
    }

    /// <summary>Changes the canvas scale and remembers it for the document.</summary>
    /// <param name="zoom">0 to fit the canvas, otherwise a scale factor.</param>
    public void SetZoom(float zoom)
    {
        View.Zoom = UiDocumentViews.CleanZoom(zoom);
        if (View.Zoom <= 0f)
        {
            View.PanX = 0f;
            View.PanY = 0f;
        }

        changed = true;
    }

    /// <summary>Changes the canvas pan, which only a fixed zoom uses, and remembers it for the document.</summary>
    /// <param name="x">Horizontal offset from the centered place, in screen pixels.</param>
    /// <param name="y">Vertical offset from the centered place, in screen pixels.</param>
    public void SetPan(float x, float y)
    {
        View.PanX = x;
        View.PanY = y;
        changed = true;
    }

    /// <summary>Replaces the canvas guides and remembers them; a guide edit never changes the document.</summary>
    /// <param name="guides">The guides, in preview pixels.</param>
    public void SetGuides(IReadOnlyList<UiGuide> guides)
    {
        ArgumentNullException.ThrowIfNull(guides);
        View.Guides = [.. guides];
        changed = true;
    }

    /// <summary>Shows or hides the canvas rulers and remembers it for the document.</summary>
    /// <param name="visible">Whether the rulers show.</param>
    public void SetRulers(bool visible)
    {
        View.RulersVisible = visible;
        changed = true;
    }

    /// <summary>Shows or hides the layout overlays and remembers it for the document.</summary>
    /// <param name="visible">Whether the padding, margin and gap bands show.</param>
    public void SetLayoutOverlays(bool visible)
    {
        View.LayoutOverlays = visible;
        changed = true;
    }

    /// <summary>Remembers which hierarchy rows are collapsed, as <see cref="UiNodePath"/>s.</summary>
    /// <param name="collapsed">The collapsed rows.</param>
    public void SetCollapsed(IReadOnlyList<string> collapsed)
    {
        ArgumentNullException.ThrowIfNull(collapsed);
        if (!View.Collapsed.SequenceEqual(collapsed))
        {
            View.Collapsed = [.. collapsed];
            changed = true;
        }
    }

    /// <summary>Sets the preview data text, which the workspace state keeps instead of the document.</summary>
    /// <param name="json">JSON text; invalid text keeps the last good data and shows a diagnostic.</param>
    public void SetData(string json)
    {
        preview.DataJson = json;
        changed = true;
    }

    /// <summary>Restores the stored view the first time there is a store, then writes what changed since.</summary>
    public void Sync()
    {
        if (store() is not { } current || session.Path is not { } path)
        {
            return;
        }

        if (!restored)
        {
            restored = true;
            if (current.Load(path) is { } stored)
            {
                Apply(UiDocumentViews.Clean(stored));
            }

            version = session.Version;
            return;
        }

        if (changed || session.Version != version
                    || !string.Equals(preview.DataJson, View.Data, StringComparison.Ordinal))
        {
            Remember();
        }
    }

    /// <summary>Writes the view now, such as when the document closes.</summary>
    public void Remember()
    {
        if (!restored || store() is not { } current || session.Path is not { } path)
        {
            return;
        }

        var selected = session.Selection.Select(session.Tree.Find).OfType<UiSourceElement>();
        View.Selected = [.. selected.Select(UiNodePath.Of)];
        View.Data = preview.DataJson;
        current.Save(path, View);
        changed = false;
        version = session.Version;
    }

    void Apply(UiDocumentView stored)
    {
        View = stored;
        preview.Resize(View.Width, View.Height);
        View.Width = preview.Width;
        View.Height = preview.Height;
        preview.SetScaling(View.Scaling, View.ReferenceWidth, View.ReferenceHeight);
        preview.DataJson = View.Data;
        session.Select(View.Selected.Select(p => UiNodePath.Find(session.Tree, p)?.Id).OfType<UiNodeId>());
    }
}
