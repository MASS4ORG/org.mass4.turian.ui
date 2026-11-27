using System.Linq;
using Gaya.Sdk;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    bool diagnosticsOpen;

    void Toolbar(Gui gui, UiWorkspaceDocument open)
    {
        var session = open.Session;
        var canEdit = !open.IsReadOnly;
        var view = open.Views.View;
        using (gui.Node(-1, UiBuilderStyle.Row).ExpandWidth().Direction(Axis.Horizontal)
                   .Gap(UiBuilderStyle.Gap).Enter())
        {
            Tool(gui, open, open.IsDirty ? "Save *" : "Save", "save", 52f, () => SaveDocument(open),
                canEdit && open.IsDirty);
            Tool(gui, open, "Undo", "undo", 48f, () => session.Undo(), canEdit && session.CanUndo);
            Tool(gui, open, "Redo", "redo", 48f, () => session.Redo(), canEdit && session.CanRedo);
            Tool(gui, open, $"{view.Width}x{view.Height}", "size", 84f, () => NextSize(open),
                tooltip: "Preview size; click for the next one");
            Tool(gui, open, UiViewSizes.ZoomLabel(view.Zoom), "zoom", 52f, () => NextZoom(open),
                tooltip: "Canvas zoom; click for the next step");
            Tool(gui, open, "Data", "data", 48f, ToggleData, engaged: DataOpen,
                tooltip: "Sample data the preview binds, kept in your workspace state and never in the document");
            UiBuilderStyle.Text(gui, Path.GetFileName(session.Path!), "file", Theme.InkDim);
        }
    }

    // A toolbar button: its action runs at the start of the next frame, so both passes see one document.
    static void Tool(Gui gui, UiWorkspaceDocument open, string label, string id, float width, Action action,
        bool enabled = true, bool engaged = false, string? tooltip = null)
    {
        if (UiBuilderStyle.Button(gui, label, id, Theme.Scale(width), enabled, engaged, tooltip))
        {
            open.Defer(action);
        }
    }

    // Saving goes through the workspace, which refuses read-only and conflicted writes and reports failures.
    void SaveDocument(UiWorkspaceDocument open, bool overwrite = false)
    {
        if (Workspace.Find(open.Id) is { } tab)
        {
            Workspace.Save(tab, overwrite);
        }
    }

    static void NextZoom(UiWorkspaceDocument open) =>
        open.Views.SetZoom(UiViewSizes.NextZoom(open.Views.View.Zoom));

    static void NextSize(UiWorkspaceDocument open)
    {
        var (width, height) = UiViewSizes.NextPreset(open.Views.View.Width, open.Views.View.Height);
        open.Views.SetSize(width, height);
    }

    internal void ToggleData() => DataOpen = !DataOpen;

    void Banners(Gui gui, AssetWrapper tab, UiWorkspaceDocument open)
    {
        var banners = open.Banners;
        for (var i = 0; i < banners.Count; i++)
        {
            var banner = banners[i];
            var id = "banner" + i;
            switch (banner.Kind)
            {
                case UiBannerKind.Conflict:
                    ConflictBanner(gui, tab, open, banner.Text, id);
                    break;
                case UiBannerKind.ReadOnly:
                    UiBuilderStyle.Banner(gui, StatusKind.Info, banner.Text, id);
                    break;
                case UiBannerKind.Error:
                    UiBuilderStyle.Banner(gui, StatusKind.Error, banner.Text, id);
                    break;
                default:
                    if (UiBuilderStyle.Banner(gui, StatusKind.Info, banner.Text, id, "Dismiss") == 0)
                    {
                        open.Defer(open.DismissNotice);
                    }

                    break;
            }
        }
    }

    // A deleted file has nothing to reload, so overwriting, which writes it again, is the only way out besides closing.
    void ConflictBanner(Gui gui, AssetWrapper tab, UiWorkspaceDocument open, string text, string id)
    {
        string[] actions = open.Session.IsSourceMissing ? ["Overwrite"] : ["Reload", "Overwrite"];
        var choice = UiBuilderStyle.Banner(gui, StatusKind.Conflict, text, id, actions);
        if (choice < 0)
        {
            return;
        }

        if (actions[choice] == "Reload")
        {
            open.Defer(() => Workspace.Reload(tab));
        }
        else
        {
            open.Defer(() => SaveDocument(open, overwrite: true));
        }
    }

    void Diagnostics(Gui gui, UiWorkspaceDocument open)
    {
        var lines = open.Diagnostics;
        if (lines.Count == 0)
        {
            return;
        }

        DiagnosticsSummary(gui, open, lines);
        if (diagnosticsOpen)
        {
            DiagnosticsLines(gui, lines);
        }
    }

    void DiagnosticsSummary(Gui gui, UiWorkspaceDocument open, IReadOnlyList<UiDiagnosticLine> lines)
    {
        var errors = lines.Count(static l => l.Severity == UiPreviewSeverity.Error);
        var summary = $"{errors} error(s), {lines.Count - errors} warning(s)";
        if (!diagnosticsOpen)
        {
            summary += ": " + lines[0].Text;
        }

        using (gui.Node(-1, UiBuilderStyle.Row).ExpandWidth().Direction(Axis.Horizontal)
                   .Gap(UiBuilderStyle.Gap).Enter())
        {
            if (UiBuilderStyle.Button(gui, diagnosticsOpen ? "Hide" : "Show", "diagnostics/toggle", Theme.Scale(48f)))
            {
                open.Defer(() => diagnosticsOpen = !diagnosticsOpen);
            }

            UiBuilderStyle.Text(gui, summary, "diagnostics/summary", errors > 0 ? Theme.Error : Theme.Warning);
        }
    }

    static void DiagnosticsLines(Gui gui, IReadOnlyList<UiDiagnosticLine> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var color = lines[i].Severity == UiPreviewSeverity.Error ? Theme.Error : Theme.Warning;
            UiBuilderStyle.Text(gui, lines[i].Text, "diagnostics/line" + i, color);
        }
    }

    /// <inheritdoc />
    protected override void DrawOutdated(Gui gui, AssetWrapper outdated)
    {
        base.DrawOutdated(gui, outdated);
        if (UiBuilderStyle.Button(gui, "Save and reopen", "outdated/reopen", Theme.Scale(120f)))
        {
            SaveAndReopen(outdated);
        }
    }

    // A failed save keeps the tab, and the workspace says why.
    void SaveAndReopen(AssetWrapper outdated)
    {
        if (Workspace.Save(outdated).Succeeded && outdated.SourcePath is { } path)
        {
            Workspace.Close(outdated);
            Workspace.Open(path);
        }
    }
}
