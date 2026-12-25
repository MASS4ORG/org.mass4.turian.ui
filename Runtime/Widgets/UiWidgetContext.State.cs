namespace Turian.Engine.UI;

public sealed partial class UiWidgetContext
{
    /// <summary>
    /// A value the widget keeps for this element between frames and across a reload of the document, such as a toggle's
    /// checked state. Values that are text, numbers or flags are part of the renderer's captured state.
    /// </summary>
    /// <param name="kind">Names the value among the element's state, e.g. <c>value</c>.</param>
    /// <param name="fallback">What to return before anything was stored or when the stored value has another type.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>The stored value, or <paramref name="fallback"/>.</returns>
    public T GetState<T>(string kind, T fallback) =>
        renderer.TryGetState(Element, kind, out var stored) && stored is T value ? value : fallback;

    /// <summary>Stores a value for <see cref="GetState{T}"/>.</summary>
    /// <param name="kind">Names the value among the element's state.</param>
    /// <param name="value">The value to keep.</param>
    public void SetState(string kind, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        renderer.SetState(Element, kind, value);
    }

    /// <summary>
    /// The stored object of a kind, created the first time. Meant for the behavior objects (drag, scroll, focus
    /// bookkeeping) a widget keeps; they are not part of the captured state.
    /// </summary>
    /// <param name="kind">Names the object among the element's state.</param>
    /// <typeparam name="T">The object type.</typeparam>
    /// <returns>The stored object.</returns>
    public T GetOrAddState<T>(string kind)
        where T : class, new()
    {
        if (GetState<T?>(kind, null) is { } existing)
        {
            return existing;
        }

        var created = new T();
        renderer.SetState(Element, kind, created);
        return created;
    }

    /// <summary>
    /// The value an interactive widget shows: a bound value, else the one it kept after the player changed it, else
    /// the authored one.
    /// </summary>
    /// <param name="attribute">The attribute, which is also the state kind the value is kept under.</param>
    /// <param name="authored">The property value the renderer assigned: the bound value when the attribute is bound.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>The value to show.</returns>
    public T Value<T>(string attribute, T authored)
    {
        var value = IsBound(attribute) ? authored : GetState(attribute, authored);
        reads[attribute] = value;
        return value;
    }

    /// <summary>
    /// Keeps a value the player chose and, when it differs from what <see cref="Value{T}"/> last returned for the
    /// attribute, writes it back through the binding. The widget raises its change event itself.
    /// </summary>
    /// <param name="attribute">The attribute, which is also the state kind.</param>
    /// <param name="value">The value the widget now holds.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>True when the value changed.</returns>
    public bool SetValue<T>(string attribute, T value) =>
        SetValue(attribute, value, reads.TryGetValue(attribute, out var read) && read is T typed
            ? typed
            : GetState<T>(attribute, default!));

    /// <summary>Like <see cref="SetValue{T}(string,T)"/>, comparing with <paramref name="previous"/> instead.</summary>
    /// <param name="attribute">The attribute, which is also the state kind.</param>
    /// <param name="value">The value the widget now holds.</param>
    /// <param name="previous">The value the widget showed when the frame began.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>True when the value changed.</returns>
    public bool SetValue<T>(string attribute, T value, T previous)
    {
        if (value is not null)
        {
            renderer.SetState(Element, attribute, value);
        }

        reads[attribute] = value;
        if (EqualityComparer<T>.Default.Equals(previous, value))
        {
            return false;
        }

        WriteBinding(attribute, value);
        return true;
    }

    /// <summary>Whether the attribute is driven by a binding, either <c>binding-&lt;attribute&gt;</c> or a <c>Bindings</c> entry.</summary>
    /// <param name="attribute">The attribute name.</param>
    /// <returns>True when a binding targets the attribute.</returns>
    public bool IsBound(string attribute) => Element.AttributeBindings.Exists(b => b.TargetAttribute == attribute);

    /// <summary>The raw value a binding produces for an attribute, for values that are not a supported property type.</summary>
    /// <param name="attribute">The attribute name, e.g. <c>items</c>.</param>
    /// <param name="value">The bound value, unconverted.</param>
    /// <returns>True when the attribute is bound.</returns>
    public bool TryGetBound(string attribute, out object? value)
    {
        var (bound, resolved) = renderer.BoundValue(Element, attribute);
        value = resolved;
        return bound;
    }

    /// <summary>Writes a value through the attribute's binding, unless it is unbound, one-way or one-time.</summary>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="value">The value.</param>
    public void WriteBinding(string attribute, object? value) => renderer.WriteBinding(Element, attribute, value);

    /// <summary>
    /// Runs the handler the document wires to an event: a data asset event channel, a bound <c>ButtonComponent</c> for
    /// <c>click</c>, or a controller method. An event the widget declares may also be written as a plain attribute.
    /// </summary>
    /// <param name="eventName">The event name, e.g. <c>value-changed</c>.</param>
    public void Raise(string eventName)
    {
        ArgumentException.ThrowIfNullOrEmpty(eventName);
        renderer.Fire(Element, eventName, info.Events.Contains(eventName));
    }
}
