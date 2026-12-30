namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>
    /// Sets one declaration of an element's inline style and keeps the rest of the style text. Edits that share a
    /// <paramref name="sharedKey"/> are one undo step, such as the frames of one drag.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <param name="property">The style property, such as <c>width</c>.</param>
    /// <param name="value">The value text, such as <c>120px</c>.</param>
    /// <param name="sharedKey">The undo key of the gesture, or null for a step of its own.</param>
    /// <returns>False when refused (read-only or invalid) or when the style already has the value.</returns>
    public bool SetStyleDeclaration(UiNodeId id, string property, string value, string? sharedKey = null)
        => Edit(t => t.SetStyleDeclaration(id, property, value), sharedKey);

    /// <summary>Sets or removes several declarations of an element's inline style as one undo step.</summary>
    /// <param name="id">The element.</param>
    /// <param name="declarations">The properties with their values; a null value removes the property.</param>
    /// <param name="sharedKey">The undo key of the gesture, or null for a step of its own.</param>
    /// <returns>Whether the document changed.</returns>
    public bool SetStyleDeclarations(UiNodeId id, IReadOnlyList<(string Property, string? Value)> declarations,
        string? sharedKey = null)
    {
        ArgumentNullException.ThrowIfNull(declarations);
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        var working = tree;
        try
        {
            foreach (var (property, value) in declarations)
            {
                var edit = value is null
                    ? working.RemoveStyleDeclaration(id, property)
                    : working.SetStyleDeclaration(id, property, value);
                working = edit is null ? working : working.Apply(edit);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }

        return !ReferenceEquals(working, tree) && CommitSelection(working, "Set layout", sharedKey, null);
    }
}
