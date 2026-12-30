namespace Turian.Engine.UI;

/// <summary>Applies a variant's or an instance's changes to a tree that was copied for them.</summary>
static class UiChanges
{
    /// <summary>
    /// Applies one change and returns the root, which an override replaces. What cannot be done is reported and
    /// skipped.
    /// </summary>
    /// <param name="root">The copied tree; its child lists are edited.</param>
    /// <param name="change">The change.</param>
    /// <param name="scope">Where the change was written.</param>
    /// <param name="report">Receives what could not be applied.</param>
    public static UiElement Apply(UiElement root, UiChange change, UiScope scope, Action<string> report)
    {
        var (head, rest) = Split(change.Target);
        if (Find(root, head) is not var (target, parent))
        {
            report($"<{change.Kind}>: there is no element '{change.Target}'");
            return root;
        }

        var destination = change.Destination;
        if (change.Kind == UiChangeKind.Move)
        {
            var (otherHead, otherRest) = Split(destination!);
            if ((rest is null) != (otherRest is null) || (rest is not null && head != otherHead))
            {
                report($"<Move>: '{change.Target}' cannot leave its instance for '{destination}'");
                return root;
            }

            destination = otherRest ?? destination;
        }

        if (rest is not null)
        {
            if (target.Instance is null)
            {
                report($"<{change.Kind}>: '{head}' in '{change.Target}' is not an instance");
            }
            else
            {
                (target.Forwarded ??= []).Add((change with { Target = rest, Destination = destination }, scope));
            }

            return root;
        }

        switch (change.Kind)
        {
            case UiChangeKind.Override:
                var replaced = Overridden(target, change, scope);
                if (parent is null)
                {
                    return replaced;
                }

                parent.Children[parent.Children.IndexOf(target)] = replaced;
                break;
            case UiChangeKind.Insert:
                if (change.Place != UiChangePlace.Into && parent is null)
                {
                    report($"<Insert>: nothing can stand beside the root '{change.Target}'");
                    break;
                }

                Put(target, parent, change.Place!.Value,
                    [.. change.Elements!.Select(e => Inserted(e, scope))]);
                break;
            case UiChangeKind.Remove:
                if (parent is null)
                {
                    report($"<Remove>: the root '{change.Target}' cannot be removed");
                }

                parent?.Children.Remove(target);
                break;
            default:
                Move(root, target, parent, change, destination!, scope, report);
                break;
        }

        return root;
    }

    /// <summary>Gives a copy of an element new attribute values.</summary>
    public static UiElement With(UiElement source, IReadOnlyDictionary<string, string> values)
    {
        var instance = source.Instance;
        var repeat = source.Repeat;
        if (instance is not null)
        {
            var parameters = new Dictionary<string, string>(instance.Parameters, StringComparer.Ordinal);
            foreach (var (name, value) in values.Where(static p => p.Key is not ("template" or "src" or "name")))
            {
                parameters[name] = value;
            }

            instance = instance with
            {
                TemplateName = values.GetValueOrDefault("template") ?? instance.TemplateName,
                Parameters = parameters,
                Source = values.GetValueOrDefault("src") ?? instance.Source,
            };
        }

        if (repeat is not null)
        {
            repeat = new UiRepeat(
                values.TryGetValue("items", out var items) && BindingExpression.IsBinding(items)
                    ? BindingExpression.Parse(items).Path
                    : repeat.ItemsPath,
                values.GetValueOrDefault("as") ?? repeat.ItemAlias);
        }

        var copy = source.Copy(source.Children, repeat, instance);
        foreach (var (name, value) in values)
        {
            UiXmlParser.Replace(copy, name, value);
        }

        return copy;
    }

    static UiElement Overridden(UiElement target, UiChange change, UiScope scope)
    {
        var copy = With(target, change.Attributes!);
        var writers = copy.Writers ??= new(StringComparer.Ordinal);
        foreach (var name in change.Attributes!.Keys)
        {
            writers[name] = scope.Writer;
        }

        if (change.Attributes.ContainsKey("style"))
        {
            foreach (var property in copy.InlineStyle.Keys)
            {
                writers[property] = scope.Writer;
            }
        }

        if (scope.IsLocal)
        {
            copy.LocalChange |= UiLocalChange.Overridden;
            copy.Unchanged ??= target;

            // The drawn variant's source holds no inherited element, only the override that changed it.
            if (copy.Base is not null)
            {
                copy.Origin = new UiElement { Tag = copy.Tag, Line = change.Line, Column = change.Column };
            }
        }

        return copy;
    }

    static UiElement Inserted(UiElement element, UiScope scope)
    {
        var copy = element.Copy([.. element.Children.Select(child => Inserted(child, scope))]);
        copy.Scope = scope;
        if (scope.Writer is null)
        {
            if (scope.IsLocal)
            {
                copy.LocalChange |= UiLocalChange.Inserted;
            }

            copy.Origin = copy.Written;
        }
        else
        {
            // A base has it, so to the drawn document it is inherited and no position of its own source.
            copy.Base = copy.Written;
            copy.Origin = new UiElement { Tag = copy.Tag };
        }

        return copy;
    }

    static void Move(UiElement root, UiElement target, UiElement? parent, UiChange change, string destination,
        UiScope scope, Action<string> report)
    {
        if (parent is null)
        {
            report($"<Move>: the root '{change.Target}' cannot be moved");
        }
        else if (Find(root, destination) is not var (anchor, around))
        {
            report($"<Move>: there is no element '{change.Destination}'");
        }
        else if (target.DescendantsAndSelf().Contains(anchor))
        {
            report($"<Move>: '{change.Target}' cannot move into itself");
        }
        else if (change.Place != UiChangePlace.Into && around is null)
        {
            report($"<Move>: nothing can stand beside the root '{change.Destination}'");
        }
        else
        {
            parent.Children.Remove(target);
            Put(anchor, around, change.Place!.Value, [target]);
            if (scope.IsLocal)
            {
                target.LocalChange |= UiLocalChange.Moved;
            }
        }
    }

    static void Put(UiElement anchor, UiElement? parent, UiChangePlace place, List<UiElement> elements)
    {
        if (place == UiChangePlace.Into)
        {
            anchor.Children.AddRange(elements);
            return;
        }

        var index = parent!.Children.IndexOf(anchor);
        parent.Children.InsertRange(place == UiChangePlace.After ? index + 1 : index, elements);
    }

    static (string Head, string? Tail) Split(string path)
    {
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        return slash < 0 ? (path, null) : (path[..slash], path[(slash + 1)..]);
    }

    // The first element with the name or id, and its parent. A slot is a place in a template, not an element of it.
    static (UiElement Element, UiElement? Parent)? Find(UiElement element, string name, UiElement? parent = null)
    {
        if (element.Tag != UiElement.SlotTag && Matches(element, name))
        {
            return (element, parent);
        }

        foreach (var child in element.Children)
        {
            if (Find(child, name, element) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    static bool Matches(UiElement element, string target) =>
        target.StartsWith("id:", StringComparison.Ordinal)
            ? Guid.TryParse(target.AsSpan(3), out var id) && element.AuthoredId == id
            : element.Name == target;
}
