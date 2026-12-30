using System.Linq;

namespace Turian.Editor.UI;

/// <summary>One thing the palette inserts: a widget or an instance of a template the document declares.</summary>
/// <param name="Name">The widget tag, or the template name.</param>
/// <param name="Category">The widget category, or the templates group.</param>
/// <param name="Description">What the widget is for; empty for templates.</param>
/// <param name="InstanceXml">The source of a template instance or slot, or null for a widget.</param>
/// <param name="Source">The reference to the other document that declares the template, or null.</param>
public sealed record UiPaletteEntry(string Name, string Category, string Description, string? InstanceXml = null,
    string? Source = null)
{
    /// <summary>The name of the entry's icon in <see cref="UiWidgetIcons"/>.</summary>
    public string IconName => InstanceXml is null || Name == "Slot" ? Name : UiWidgetIcons.Instance;
}

/// <summary>
/// The widgets and templates a builder can insert, grouped as the add-child menu groups widgets, and filtered by text.
/// </summary>
public sealed class UiPaletteModel
{
    const string TemplatesCategory = "Templates";
    const string SharedCategory = "Project Templates";

    /// <summary>Builds the entries from the discovered widgets and the templates.</summary>
    /// <param name="tree">The document's source tree, whose root declares templates of its own.</param>
    /// <param name="shared">The templates of the project's other documents.</param>
    public UiPaletteModel(UiSourceTree tree, IEnumerable<UiSharedTemplate>? shared = null)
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
                    entries.Add(new UiPaletteEntry(name, TemplatesCategory, string.Empty, InstanceOf(name)));
                }
            }

            if (root.Elements.Any(static e => e.LocalName == "Template"))
            {
                entries.Add(new UiPaletteEntry("Slot", TemplatesCategory,
                    "Inside a template, the place where an instance puts content of its own", "<Slot />"));
            }
        }

        foreach (var template in shared ?? [])
        {
            var source = $"asset://{template.DocumentId:D}";
            entries.Add(new UiPaletteEntry(template.Name, SharedCategory, "Template of " + template.Title,
                InstanceOf(template.Name, source), source));
        }

        Entries = entries;
    }

    /// <summary>Every entry: widgets by category, then the templates.</summary>
    public IReadOnlyList<UiPaletteEntry> Entries { get; }

    // The id, which inserting replaces with a fresh one, lets a variant of the document reach the instance.
    static string InstanceOf(string template, string? source = null) =>
        $"<Instance id=\"{Guid.Empty:D}\"{(source is null ? string.Empty : $" src=\"{source}\"")}"
        + $" template=\"{UiXmlText.EscapeAttribute(template, '"')}\" />";

    /// <summary>
    /// Entries whose name, description or category contains the text, ignoring case; empty text returns all.
    /// </summary>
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

    /// <summary>
    /// Inserts a widget with its starter content, or a template instance, as one undo step and selects it.
    /// </summary>
    /// <param name="session">The document.</param>
    /// <param name="entry">The entry to insert.</param>
    /// <param name="slot">Where it goes.</param>
    /// <returns>The new element, or null when it was refused.</returns>
    public static UiNodeId? Insert(UiBuilderSession session, UiPaletteEntry entry, UiOutlineSlot slot)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(entry);
        var xml = entry.InstanceXml ?? UiStarterContent.For(entry.Name).ToXml(entry.Name, session.Tree);
        return session.InsertAt(slot, xml, "Insert " + entry.Name) is [var added, ..] ? added : null;
    }
}
