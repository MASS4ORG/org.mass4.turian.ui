using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    bool diagnosticsOpen;

    /// <inheritdoc />
    public void RenderHeader(Gui gui, PanelHeaderContext context)
    {
        focused = context.IsFocused;
        if (context.IsFocused && gui.Pass == Pass.Pass2Render && PreviewDataShortcut(gui.Input)
            && Workspace.Find(DocumentId)?.Document is UiWorkspaceDocument { IsDisposed: false } open)
        {
            open.Defer(ToggleData);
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

    internal void ToggleData() => DataOpen = !DataOpen;

    static bool PreviewDataShortcut(IInputHandler input) => input.IsKeyPressed(KeyboardKey.D)
        && (input.IsKeyDown(KeyboardKey.LeftControl) || input.IsKeyDown(KeyboardKey.RightControl))
        && (input.IsKeyDown(KeyboardKey.LeftShift) || input.IsKeyDown(KeyboardKey.RightShift))
        && !input.IsKeyDown(KeyboardKey.LeftAlt) && !input.IsKeyDown(KeyboardKey.RightAlt);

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
            if (UiBuilderStyle.Button(gui, diagnosticsOpen ? "Hide" : "Show", "diagnostics/toggle", Theme.HeaderHeight * 2f))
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
        if (UiBuilderStyle.Button(gui, "Save and reopen", "outdated/reopen", Theme.LabelWidth * 1.25f))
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
