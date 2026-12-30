using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    /// <summary>Whether an element can become a template: a widget of a document that is not a variant.</summary>
    /// <param name="id">The element.</param>
    public bool CanExtractTemplate(UiNodeId id) => !IsReadOnly && !UiOutline.IsVariant(tree)
        && tree.Find(id) is { Parent: UiSourceElement, IsClosed: true } element
        && !UiWidgetCatalog.IsStructural(element.LocalName);

    /// <summary>
    /// Moves an element into a new <c>&lt;Template&gt;</c> of the document and leaves an <c>&lt;Instance&gt;</c> of it
    /// in
    /// its place, as one undo step. The template is called after the element.
    /// </summary>
    /// <param name="id">The element.</param>
    /// <returns>The instance, which is selected, or null when the element cannot be extracted.</returns>
    public UiNodeId? ExtractTemplate(UiNodeId id)
    {
        if (IsReadOnly) { LastError = ReadOnlyMessage; return null; }
        if (!CanExtractTemplate(id)) { return null; }

        var element = tree.Find(id)!;
        var parent = (UiSourceElement)element.Parent!;
        var index = parent.Elements.ToList().IndexOf(element);
        var root = tree.Root!;
        var name = TemplateName(element);
        var prefix = root.Prefix.Length > 0 ? root.Prefix + ":" : string.Empty;
        try
        {
            var edit = tree.InsertElement(parent.Id, index, prefix + "Instance",
                [("id", Guid.NewGuid().ToString("D")), ("template", name)]);
            var working = tree.Apply(edit);
            var instance = working.Elements[edit.FocusIndex!.Value].Id;
            var before = working.Root!.Elements.TakeWhile(static e => !UiStructure.IsVisual(e)).Count();
            edit = working.InsertElement(root.Id, before, prefix + "Template", [("name", name)]);
            working = working.Apply(edit);
            var template = working.Elements[edit.FocusIndex!.Value].Id;
            working = working.Apply(working.MoveElement(id, template, 0)!);
            return CommitSelection(working, "Extract template", null, [instance]) ? instance : null;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return null;
        }
    }

    /// <summary>
    /// Writes or removes one attribute of the <c>&lt;Override&gt;</c> that a variant or an instance has for an element
    /// it
    /// inherits. The override is created with its first attribute and removed with its last, which gives the element
    /// back
    /// its inherited values.
    /// </summary>
    /// <param name="element">The inherited element.</param>
    /// <param name="attribute">The attribute to override.</param>
    /// <param name="value">The value, or null to fall back to the inherited one.</param>
    /// <param name="sharedKey">The undo key of a gesture; null makes consecutive edits of the attribute one
    /// step.</param>
    /// <returns>Whether the document changed.</returns>
    public bool SetOverride(UiInheritedElement element, string attribute, string? value, string? sharedKey = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(attribute);
        if (IsReadOnly) { LastError = ReadOnlyMessage; return false; }
        if (element.Target is not { } target || tree.Find(element.Container) is null)
        {
            LastError = Unreachable;
            return false;
        }

        var written = element.OverridesIn(tree).Select(static e => e.Id).ToList();
        try
        {
            var working = value is null
                ? WithoutOverride(tree, written, attribute)
                : written.Count > 0
                    ? tree.SetAttribute(written[^1], attribute, value) is { } edit ? tree.Apply(edit) : tree
                    : AddChange(tree, element.Container, UiChangeKind.Override,
                        [("target", target), (attribute, value)]).Tree;
            return !ReferenceEquals(working, tree)
                && CommitSelection(working, $"Override {attribute}",
                    sharedKey ?? (value is null ? null : $"override:{element.Container}:{target}:{attribute}"), null);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            LastError = exception.Message;
            return false;
        }
    }

    /// <summary>Removes the overrides and moves of inherited elements, as one undo step.</summary>
    /// <param name="elements">The inherited elements.</param>
    public bool RevertInherited(IEnumerable<UiInheritedElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        return RemoveElements(elements.SelectMany(e => e.ChangesIn(tree)).Select(static e => e.Id), "Revert to inherited");
    }

    static UiSourceTree WithoutOverride(UiSourceTree working, List<UiNodeId> written, string attribute)
    {
        foreach (var id in written)
        {
            if (working.RemoveAttribute(id, attribute) is not { } edit)
            {
                continue;
            }

            working = working.Apply(edit);
            if (working.Find(id)!.Attributes.All(static a => a.Name == "target"))
            {
                working = working.Apply(working.DeleteElement(id));
            }
        }

        return working;
    }

    // "exit-button" becomes ExitButton, and a number is added while the document has a template of that name.
    string TemplateName(UiSourceElement element)
    {
        var words = (element.Attribute("name")?.Value ?? string.Empty)
            .Split(['-', '_', ' ', '.', ':'], StringSplitOptions.RemoveEmptyEntries);
        var stem = words.Length == 0 ? element.LocalName + "Template"
            : string.Concat(words.Select(static word => char.ToUpperInvariant(word[0]) + word[1..]));
        var taken = tree.Elements.Where(static e => e.LocalName == "Template")
            .Select(static e => e.Attribute("name")?.Value).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var name = stem;
        for (var suffix = 2; taken.Contains(name); suffix++)
        {
            name = stem + suffix;
        }

        return name;
    }

    // An inherited element can be selected although the source does not contain it.
    bool CanSelect(UiNodeId id) => tree.Find(id) is not null
        || (UiInheritedElement.Owns(id) && (UiOutline.IsVariant(tree)
            || tree.Elements.Any(static e => e.LocalName == "Instance")));
}
