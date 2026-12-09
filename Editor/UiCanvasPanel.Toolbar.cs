using System.Linq;
using System.Numerics;
using Gaya.Sdk;

namespace Turian.Editor.UI;

public sealed partial class UiCanvasPanel
{
    // Five rows: the size, the zoom, the rulers, the layout overlays and the data.
    const float SettingsHeight = 200f;

    bool diagnosticsOpen;

    bool settingsOpen;
    Vector2 settingsPosition;

    /// <inheritdoc />
    public void RenderHeader(Gui gui, PanelHeaderContext context)
    {
        focused = context.IsFocused;
        using (gui.Node(Theme.Scale(Theme.HeaderHeight), -1, $"{context.PanelId}/settings")
                   .ExpandHeight().AlignContentX(0.5f).AlignContentY(0.5f).Enter())
        {
            var interactable = gui.GetInteractable();
            var hot = interactable.OnHover();
            if (gui.Pass == Pass.Pass2Render && hot)
            {
                gui.DrawBackgroundRect(Theme.Hover);
            }

            gui.DrawText("…", Theme.Scale(11f), hot || settingsOpen ? Theme.Ink : Theme.InkDim);
            if (gui.Pass == Pass.Pass2Render && interactable.OnClick())
            {
                var anchor = gui.CurrentNode.Rect;
                var width = Theme.Scale(220f);
                var height = Theme.Scale(SettingsHeight);
                var screen = gui.RootNode!.Rect;
                settingsPosition = new Vector2(
                    Math.Clamp(anchor.X, screen.X, Math.Max(screen.X, screen.X + screen.W - width)),
                    Math.Clamp(anchor.Y + anchor.H, screen.Y, Math.Max(screen.Y, screen.Y + screen.H - height)));
                settingsOpen = true;
            }
        }

        if (Workspace.Find(DocumentId)?.Document is UiWorkspaceDocument open && !open.IsDisposed)
        {
            if (context.IsFocused && gui.Pass == Pass.Pass2Render && PreviewDataShortcut(gui.Input))
            {
                open.Defer(ToggleData);
            }

            gui.Popup(ref settingsOpen, () => Settings(gui, open), title: "Canvas", position: settingsPosition)
                .Width(Theme.Scale(220f)).Height(Theme.Scale(SettingsHeight));
        }
    }

    void Settings(Gui gui, UiWorkspaceDocument open)
    {
        var view = open.Views.View;
        Tool(gui, open, $"Resolution: {view.Width}x{view.Height}", "size", 190f, () => NextSize(open));
        Tool(gui, open, $"Zoom: {UiViewSizes.ZoomLabel(view.Zoom)}", "zoom", 190f, () => NextZoom(open));
        Tool(gui, open, view.RulersVisible ? "Rulers: On" : "Rulers: Off", "rulers", 190f,
            () => open.Views.SetRulers(!open.Views.View.RulersVisible));
        Tool(gui, open, view.LayoutOverlays ? "Layout overlays: On" : "Layout overlays: Off", "overlays", 190f,
            () => open.Views.SetLayoutOverlays(!open.Views.View.LayoutOverlays));
        Tool(gui, open, DataOpen ? "Hide Data (Ctrl+Shift+D)" : "Show Data (Ctrl+Shift+D)",
            "data", 190f, () =>
            {
                ToggleData();
                settingsOpen = false;
            });
    }

    static void Tool(Gui gui, UiWorkspaceDocument open, string label, string id, float width, Action action)
    {
        if (UiBuilderStyle.Button(gui, label, id, Theme.Scale(width)))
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
