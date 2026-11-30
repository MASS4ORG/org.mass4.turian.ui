using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiBuilderSession
{
    // The target identity and the focus link are one document change.
    internal bool SetFocusTarget(UiNodeId origin, string attribute, UiNodeId target)
    {
        if (IsReadOnly || origin == target || tree.Find(origin) is not { } source
            || tree.Find(target) is not { } destination || source.Parent is null || destination.Parent is null
            || !source.IsClosed || !destination.IsClosed || TemplateOf(source) != TemplateOf(destination))
        {
            return false;
        }

        var working = tree;
        if (!Guid.TryParse(destination.Attribute("id")?.Value, out var id) || id == Guid.Empty
            || tree.Elements.Any(other => other.Id != target
                && Guid.TryParse(other.Attribute("id")?.Value, out var otherId) && otherId == id))
        {
            id = Guid.NewGuid();
            if (working.SetAttribute(target, "id", id.ToString("D")) is not { } identity)
            {
                return false;
            }
            working = working.Apply(identity);
        }

        if (working.SetAttribute(origin, attribute, $"id:{id:D}") is not { } link)
        {
            return false;
        }
        return Commit(working.Apply(link), "Set focus target", null, null);
    }

    static UiSourceElement? TemplateOf(UiSourceElement element)
    {
        for (UiSourceNode? node = element; node is UiSourceElement current; node = current.Parent)
        {
            if (current.LocalName is "Template" or "Repeat")
            {
                return current;
            }
        }
        return null;
    }
}
