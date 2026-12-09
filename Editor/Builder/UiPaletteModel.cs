using System.Linq;

namespace Turian.Editor.UI;

/// <summary>One thing the palette inserts: a widget or an instance of a template the document declares.</summary>
/// <param name="Name">The widget tag, or the template name.</param>
/// <param name="Category">The widget category, or the templates group.</param>
/// <param name="Description">What the widget is for; empty for templates.</param>
/// <param name="InstanceXml">The source of a template instance, or null for a widget.</param>
public sealed record UiPaletteEntry(string Name, string Category, string Description, string? InstanceXml = null);

/// <summary>
/// The widgets and templates a builder can insert, grouped as the add-child menu groups widgets, and filtered by text.
/// </summary>
public sealed class UiPaletteModel
{
    const string TemplatesCategory = "Templates";

    /// <summary>Builds the entries from the discovered widgets and the templates declared at the root.</summary>
    /// <param name="tree">The document's source tree.</param>
    public UiPaletteModel(UiSourceTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var entries = new List<UiPaletteEntry>();
        foreach (var (category, tags) in UiHierarchyModel.AddChildGroups())
        {
            foreach (var tag in tags)
            {
                entries.Add(new UiPaletteEntry(tag, category, UiWidgetCatalog.Find(tag)?.Description ?? string.Empty));
            }
        }

        if (tree.Root is { } root)
        {
            foreach (var template in root.Elements.Where(static e => e.LocalName == "Template"))
            {
                if (template.Attribute("name")?.Value is { Length: > 0 } name)
                {
                    var instance = "<Instance template=\"" + UiXmlText.EscapeAttribute(name, '"') + "\" />";
                    entries.Add(new UiPaletteEntry(name, TemplatesCategory, string.Empty, instance));
                }
            }
        }

        Entries = entries;
    }

    /// <summary>Every entry: widgets by category, then the templates.</summary>
    public IReadOnlyList<UiPaletteEntry> Entries { get; }

    /// <summary>Entries whose name, description or category contains the text, ignoring case; empty text returns all.</summary>
    /// <param name="text">The search text.</param>
    public IReadOnlyList<UiPaletteEntry> Filter(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var needle = text.Trim();
        if (needle.Length == 0)
        {
            return Entries;
        }

        return [.. Entries.Where(entry => entry.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || entry.Description.Contains(needle, StringComparison.OrdinalIgnoreCase)
            || entry.Category.Contains(needle, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>Inserts a widget with its starter content, or a template instance, at an index as one undo step.</summary>
    /// <param name="session">The document.</param>
    /// <param name="entry">The entry to insert.</param>
    /// <param name="parent">The element to insert into.</param>
    /// <param name="index">The position among the parent's children.</param>
    /// <returns>The new element, or null when it was refused.</returns>
    public static UiNodeId? Insert(UiBuilderSession session, UiPaletteEntry entry, UiNodeId parent, int index)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entry);
        return entry.InstanceXml is { } xml
            ? session.InsertFragment(parent, index, xml)
            : UiHierarchyModel.AddChild(session, parent, entry.Name, index);
    }
}
