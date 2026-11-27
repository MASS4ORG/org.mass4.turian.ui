using System.Linq;
using Gaya.Sdk;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderPanel
{
    bool diagnosticsOpen;
    internal bool DataOpen { get; set; }

    static ThemeTokens Theme => UiBuilderStyle.Theme;

    void Toolbar(Gui gui)
    {
        var session = documents.Session;
        var open = session is not null;
        var dirty = session?.IsDirty == true;
        var canEdit = session is { IsReadOnly: false };
        var view = documents.View;
        using (gui.Node(-1, UiBuilderStyle.Row).ExpandWidth().Direction(Axis.Horizontal).Gap(UiBuilderStyle.Gap).Enter())
        {
            var canCreate = saveDialog is not null && AssetsDirectory().Length > 0;
            Tool(gui, "New", "new", 44f, NewDocument, canCreate,
                tooltip: "Create a .ui document in the project's Assets folder");
            Tool(gui, dirty ? "Save *" : "Save", "save", 52f, SaveDocument, canEdit && dirty);
            Tool(gui, "Undo", "undo", 48f, Undo, canEdit && CanUndo);
            Tool(gui, "Redo", "redo", 48f, Redo, canEdit && CanRedo);
            Tool(gui, $"{view.Width}x{view.Height}", "size", 84f, NextSize, open,
                tooltip: "Preview size; click for the next one");
            Tool(gui, UiViewSizes.ZoomLabel(view.Zoom), "zoom", 52f, NextZoom, open,
                tooltip: "Canvas zoom; click for the next step");
            Tool(gui, "Data", "data", 48f, ToggleData, open, DataOpen,
                "Sample data the preview binds, kept in your workspace state and never in the document");
            if (session?.Path is { } path)
            {
                UiBuilderStyle.Text(gui, Path.GetFileName(path), "file", Theme.InkDim);
            }
        }
    }

    // A toolbar button: its action runs at the start of the next frame, so both passes see one document.
    void Tool(Gui gui, string label, string id, float width, Action action, bool enabled, bool engaged = false,
        string? tooltip = null)
    {
        if (UiBuilderStyle.Button(gui, label, id, Theme.Scale(width), enabled, engaged, tooltip))
        {
            Defer(action);
        }
    }

    internal void SaveDocument() => documents.TrySave(out _);

    internal void NextZoom() => documents.SetZoom(UiViewSizes.NextZoom(documents.View.Zoom));

    internal void ToggleData() => DataOpen = !DataOpen;
    // The host's save dialog picks the file; its answer arrives mid-render, so it is applied at the next frame.
    internal void NewDocument()
    {
        var assets = AssetsDirectory();
        saveDialog?.SaveNewFile("New UI Document", assets, "NewUI.ui",
            chosen => Defer(() => CreateDocument(assets, chosen)));
    }

    void CreateDocument(string assets, string? chosen)
    {
        if (chosen is null)
        {
            return;
        }

        if (UiNewDocuments.TryAccept(assets, chosen, out var path, out var error))
        {
            documents.Create(path);
        }
        else
        {
            documents.ShowNotice(error, isError: true);
        }
    }

    string AssetsDirectory() => settings?.Settings?.AssetsAbsoluteDir ?? string.Empty;

    internal void NextSize()
    {
        var (width, height) = UiViewSizes.NextPreset(documents.View.Width, documents.View.Height);
        documents.SetSize(width, height);
    }

    void Banners(Gui gui)
    {
        var banners = documents.Banners();
        for (var i = 0; i < banners.Count; i++)
        {
            var banner = banners[i];
            var id = "banner" + i;
            switch (banner.Kind)
            {
                case UiBannerKind.Conflict:
                    ConflictBanner(gui, banner.Text, id);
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
                        Defer(documents.DismissNotice);
                    }

                    break;
            }
        }
    }

    void ConflictBanner(Gui gui, string text, string id)
    {
        var choice = UiBuilderStyle.Banner(gui, StatusKind.Conflict, text, id, "Reload", "Overwrite");
        if (choice == 0)
        {
            Defer(() => documents.Reload());
        }
        else if (choice == 1)
        {
            Defer(() => documents.Overwrite());
        }
    }

    void Diagnostics(Gui gui)
    {
        var lines = UiDiagnosticsList.Collect(documents.Session!, documents.Preview);
        if (lines.Count == 0)
        {
            return;
        }

        var errors = lines.Count(static l => l.Severity == UiPreviewSeverity.Error);
        var summary = $"{errors} error(s), {lines.Count - errors} warning(s)";
        if (!diagnosticsOpen)
        {
            summary += ": " + lines[0].Text;
        }

        using (gui.Node(-1, UiBuilderStyle.Row).ExpandWidth().Direction(Axis.Horizontal).Gap(UiBuilderStyle.Gap).Enter())
        {
            if (UiBuilderStyle.Button(gui, diagnosticsOpen ? "Hide" : "Show", "diagnostics/toggle", Theme.Scale(48f)))
            {
                Defer(() => diagnosticsOpen = !diagnosticsOpen);
            }

            UiBuilderStyle.Text(gui, summary, "diagnostics/summary", errors > 0 ? Theme.Error : Theme.Warning);
        }

        if (!diagnosticsOpen)
        {
            return;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var color = lines[i].Severity == UiPreviewSeverity.Error ? Theme.Error : Theme.Warning;
            UiBuilderStyle.Text(gui, lines[i].Text, "diagnostics/line" + i, color);
        }
    }
}
