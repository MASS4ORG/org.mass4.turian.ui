namespace Turian.Editor.UI;

/// <summary>Elements dragged in a hierarchy to move them: the selection when the dragged row was part of it.</summary>
/// <param name="Document">The document the elements belong to.</param>
/// <param name="Ids">The elements to move.</param>
sealed record UiElementDrag(UiWorkspaceDocument Document, IReadOnlyList<UiNodeId> Ids);

/// <summary>A palette entry dragged to insert it where it is dropped.</summary>
/// <param name="Document">The document the entry inserts into.</param>
/// <param name="Entry">The entry to insert.</param>
sealed record UiPaletteDrag(UiWorkspaceDocument Document, UiPaletteEntry Entry);
