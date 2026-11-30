using System.Threading;

namespace Turian.Engine.UI;

/// <summary>The unsaved source of an open UI document, which the editor viewports draw in place of the saved asset.</summary>
/// <param name="Document">The parsed unsaved source.</param>
/// <param name="Version">Changes whenever <paramref name="Document"/> was parsed again, so a renderer built from it is replaced.</param>
/// <param name="Data">Sample data bound to the document, or null for none.</param>
public sealed record UiPreviewDocument(UiDocument Document, int Version, object? Data = null);

/// <summary>The elements of one UI document that the viewports outline as selected.</summary>
/// <param name="DocumentId">Asset id of the document whose elements are outlined.</param>
/// <param name="SelectedKeys">The <c>(Line, Column)</c> source positions of the selected elements.</param>
/// <param name="Outline">Color of the selection outline, or null for white.</param>
/// <param name="OutlineWidth">Thickness of the selection outline in canvas units.</param>
public sealed record UiSelectionOwner(
    Guid DocumentId,
    IReadOnlySet<(int Line, int Column)> SelectedKeys,
    GuiColor? Outline = null,
    float OutlineWidth = 2f);

/// <summary>
/// What the open UI documents tell the editor viewports to draw: the unsaved source of every dirty one, and the one
/// selection to outline. It is immutable, so a viewport reads one consistent copy.
/// </summary>
/// <param name="Documents">Unsaved documents by asset id; a clean document is absent and draws from the saved asset.</param>
/// <param name="Owner">The selection to outline, or null for none.</param>
public sealed record UiViewportPreviewState(
    IReadOnlyDictionary<Guid, UiPreviewDocument> Documents,
    UiSelectionOwner? Owner = null);

/// <summary>
/// The process-wide preview state of the open <c>.ui</c> tabs. The studio publishes it and every non-playing
/// <see cref="UiManager"/> reads it while drawing, so it is swapped as a whole.
/// </summary>
public static class UiViewportPreview
{
    static UiViewportPreviewState? current;

    /// <summary>The published state, or null when no UI document is open.</summary>
    public static UiViewportPreviewState? Current => Volatile.Read(ref current);

    /// <summary>Publishes the state of the open documents, replacing the previous one.</summary>
    /// <param name="state">The new state.</param>
    public static void Set(UiViewportPreviewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Volatile.Write(ref current, state);
    }

    /// <summary>Withdraws the state, so every viewport draws the saved assets only.</summary>
    public static void Clear() => Volatile.Write(ref current, null);
}
