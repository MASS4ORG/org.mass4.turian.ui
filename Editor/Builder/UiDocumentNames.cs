using System.Linq;

namespace Turian.Editor.UI;

/// <summary>The templates of new UI sources and the checks on where they may be written.</summary>
public static class UiNewDocuments
{
    /// <summary>The minimal valid <c>.ui</c> document: the root element and one empty container.</summary>
    public const string DocumentSource =
        "<UI xmlns=\"https://turian.mass4.org/ui\">\n    <VisualElement name=\"root\" />\n</UI>\n";

    /// <summary>The minimal valid <c>.pss</c> style sheet: one rule.</summary>
    public const string StyleSheetSource =
        "/* UI style sheet. */\n\nVisualElement {\n    flex-direction = column;\n}\n";

    /// <summary>
    /// Checks the path the save dialog returned for a new document: inside the project's Assets folder, a new file, the
    /// <c>.ui</c> extension (added when the user typed none).
    /// </summary>
    /// <param name="assetsDirectory">Absolute Assets folder of the open project.</param>
    /// <param name="chosen">The path the dialog returned.</param>
    /// <param name="path">The absolute file path to create, when valid.</param>
    /// <param name="error">Why the path is not usable, when invalid.</param>
    /// <returns>True when the path is usable.</returns>
    public static bool TryAccept(string assetsDirectory, string? chosen, out string path, out string error)
    {
        path = string.Empty;
        error = string.Empty;
        if (assetsDirectory.Length == 0 || !Directory.Exists(assetsDirectory))
        {
            error = "Open a project first.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(chosen))
        {
            error = "Choose a file name such as Menu.ui.";
            return false;
        }

        var extension = Path.GetExtension(chosen);
        if (extension.Length > 0 && !extension.Equals(".ui", StringComparison.OrdinalIgnoreCase))
        {
            error = "UI documents use the .ui extension.";
            return false;
        }

        var full = Path.GetFullPath(extension.Length == 0 ? chosen + ".ui" : chosen);
        var relative = Path.GetRelativePath(assetsDirectory, full);
        if (LeavesFolder(relative))
        {
            error = "Save the document inside the project's Assets folder.";
            return false;
        }

        if (File.Exists(full))
        {
            error = "A file with that name already exists.";
            return false;
        }

        path = full;
        return true;
    }

    /// <summary>Whether a path made relative to a folder lies outside it, or on another root.</summary>
    /// <param name="relative">The result of <see cref="Path.GetRelativePath"/>.</param>
    public static bool LeavesFolder(string relative) => relative == ".."
        || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        || Path.IsPathRooted(relative);

    /// <summary>Writes a new source into a folder under the first free name derived from a default one.</summary>
    /// <param name="directory">Absolute folder; created when missing.</param>
    /// <param name="defaultName">File name to try first, such as <c>NewUI.ui</c>; a number is added when taken.</param>
    /// <param name="content">The template to write.</param>
    /// <returns>The path of the new file.</returns>
    public static string Write(string directory, string defaultName, string content)
    {
        Directory.CreateDirectory(directory);
        var stem = Path.GetFileNameWithoutExtension(defaultName);
        var extension = Path.GetExtension(defaultName);
        var path = Path.Combine(directory, defaultName);
        for (var index = 1; File.Exists(path); index++)
        {
            path = Path.Combine(directory, $"{stem} {index}{extension}");
        }

        File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
        return path;
    }
}

/// <summary>One line of the diagnostics strip.</summary>
/// <param name="Severity">How serious it is.</param>
/// <param name="Text">The message with its line and column when known.</param>
public readonly record struct UiDiagnosticLine(UiPreviewSeverity Severity, string Text);

/// <summary>Merges the source tree's problems with the preview's into the lines of the diagnostics strip.</summary>
public static class UiDiagnosticsList
{
    /// <summary>Source problems first, then preview problems the source tree did not already report.</summary>
    /// <param name="session">The document.</param>
    /// <param name="preview">Its preview, or null.</param>
    public static IReadOnlyList<UiDiagnosticLine> Collect(UiBuilderSession session, UiPreviewSession? preview)
    {
        ArgumentNullException.ThrowIfNull(session);
        var lines = session.Diagnostics
            .Select(static d => new UiDiagnosticLine(UiPreviewSeverity.Error, d.ToString()))
            .ToList();
        foreach (var diagnostic in preview?.Diagnostics ?? [])
        {
            // The runtime parser fails on the same malformed XML the source tree already pointed at.
            if (diagnostic.Severity == UiPreviewSeverity.Error && diagnostic.Line > 0 && lines.Count > 0)
            {
                continue;
            }

            lines.Add(new UiDiagnosticLine(diagnostic.Severity, diagnostic.ToString()));
        }

        return lines;
    }
}
