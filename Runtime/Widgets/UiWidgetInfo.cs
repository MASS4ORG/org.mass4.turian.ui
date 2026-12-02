namespace Turian.Engine.UI;

/// <summary>One attribute of a widget: a public property the renderer assigns before each render.</summary>
[PublicAPI]
public sealed class UiWidgetProperty
{
    internal UiWidgetProperty(string attribute, PropertyInfo property, object? defaultValue, bool isText)
    {
        Attribute = attribute;
        Property = property;
        Default = defaultValue;
        IsText = isText;
    }

    /// <summary>The attribute name in a <c>.ui</c> document, e.g. <c>image-normal</c>.</summary>
    public string Attribute { get; }

    /// <summary>The property name, e.g. <c>ImageNormal</c>.</summary>
    public string Name => Property.Name;

    /// <summary>The property type, one of the types <see cref="UiAttributeValue"/> supports.</summary>
    public Type ValueType => Property.PropertyType;

    /// <summary>The value a freshly constructed widget holds, used when the attribute is absent.</summary>
    public object? Default { get; }

    /// <summary>Whether the property holds localized text (<see cref="UiTextAttribute"/>).</summary>
    public bool IsText { get; }

    /// <summary>The property itself, for custom attributes such as tooltips or ranges a tool forwards.</summary>
    public PropertyInfo Property { get; }
}

/// <summary>What the catalog knows about a widget type: its tag, metadata, declared events and attributes.</summary>
[PublicAPI]
public sealed class UiWidgetInfo
{
    readonly ConstructorInfo constructor;

    internal UiWidgetInfo(Type type, ConstructorInfo constructor, string tag, string category, string description,
        IReadOnlyList<string> events, IReadOnlyList<UiWidgetProperty> properties)
    {
        Type = type;
        this.constructor = constructor;
        Tag = tag;
        Category = category;
        Description = description;
        Events = events;
        Properties = properties;
    }

    /// <summary>The element tag in a <c>.ui</c> document.</summary>
    public string Tag { get; }

    /// <summary>The widget class.</summary>
    public Type Type { get; }

    /// <summary>The group the editor lists the widget under.</summary>
    public string Category { get; }

    /// <summary>A sentence describing the widget; empty when its author wrote none.</summary>
    public string Description { get; }

    /// <summary>The events the widget declares with <see cref="UiEventAttribute"/>.</summary>
    public IReadOnlyList<string> Events { get; }

    /// <summary>The attributes the widget reads, in declaration order.</summary>
    public IReadOnlyList<UiWidgetProperty> Properties { get; }

    internal UiWidget Create() => (UiWidget)constructor.Invoke(null);
}
