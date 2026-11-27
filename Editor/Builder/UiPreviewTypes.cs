namespace Turian.Editor.UI;

/// <summary>How serious a <see cref="UiPreviewDiagnostic"/> is.</summary>
public enum UiPreviewSeverity
{
    /// <summary>The preview is drawn but differs from what the author intended, for example a missing image.</summary>
    Warning,
    /// <summary>The preview could not be produced from the current source.</summary>
    Error,
}

/// <summary>A problem found while building the preview; Line and Column are 1-based, or 0 when unknown.</summary>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Message">Human readable description.</param>
/// <param name="Line">1-based source line, or 0.</param>
/// <param name="Column">1-based source column, or 0.</param>
public readonly record struct UiPreviewDiagnostic(UiPreviewSeverity Severity, string Message, int Line = 0, int Column = 0)
{
    /// <inheritdoc />
    public override string ToString() => Line > 0 ? $"{Line}:{Column}: {Message}" : Message;
}

/// <summary>Where one drawing of a source element landed in the preview, in preview pixels.</summary>
/// <param name="Id">The source element.</param>
/// <param name="Rect">Laid-out rectangle relative to the top-left of the preview image.</param>
/// <param name="Clip">What the clipping containers around the element leave visible, or null.</param>
public readonly record struct UiElementBounds(UiNodeId Id, Rect Rect, Rect? Clip = null)
{
    /// <summary>The part of <see cref="Rect"/> that is drawn, or null when it is clipped away entirely.</summary>
    public Rect? Visible
    {
        get
        {
            if (Clip is not { } clip)
            {
                return Rect;
            }

            var x = Math.Max(Rect.X, clip.X);
            var y = Math.Max(Rect.Y, clip.Y);
            var right = Math.Min(Rect.X + Rect.W, clip.X + clip.W);
            var bottom = Math.Min(Rect.Y + Rect.H, clip.Y + clip.H);
            return right > x && bottom > y ? new Rect(x, y, right - x, bottom - y) : null;
        }
    }
}

/// <summary>Resolves the folder a project's relative asset references start from.</summary>
public static class UiProjectPaths
{
    /// <summary>
    /// The project folder of a document: the parent of the nearest <c>Assets</c> ancestor, or the document's own
    /// folder when it is not inside one.
    /// </summary>
    /// <param name="documentDirectory">Absolute folder of the <c>.ui</c> file.</param>
    public static string ProjectRoot(string documentDirectory)
    {
        for (var directory = new DirectoryInfo(documentDirectory); directory is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.Name, "Assets", StringComparison.OrdinalIgnoreCase))
            {
                return directory.Parent?.FullName ?? documentDirectory;
            }
        }

        return documentDirectory;
    }
}
