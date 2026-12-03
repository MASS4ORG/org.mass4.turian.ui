namespace Turian.Engine.UI;

/// <summary>
/// Names and describes a <see cref="UiWidget"/> for tools. Optional: without it the tag is the type name minus a
/// trailing <c>Widget</c>.
/// </summary>
[PublicAPI]
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class UiWidgetAttribute : Attribute
{
    /// <summary>The element tag in a <c>.ui</c> document, or null for the type name without a trailing <c>Widget</c>.</summary>
    public string? Tag { get; set; }

    /// <summary>The group the editor lists the widget under, or null for the default group.</summary>
    public string? Category { get; set; }

    /// <summary>A sentence describing the widget for tooltips and palettes.</summary>
    public string? Description { get; set; }
}

/// <summary>Overrides the attribute name of a widget property, which is otherwise its kebab-case property name.</summary>
/// <param name="name">The attribute name as written in a <c>.ui</c> document.</param>
[PublicAPI]
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class UiAttributeAttribute(string name) : Attribute
{
    /// <summary>The attribute name as written in a <c>.ui</c> document.</summary>
    public string Name { get; } = name;
}

/// <summary>
/// Marks a string property as text shown to the player: the renderer assigns its localized value, honouring the
/// <c>&lt;attribute&gt;-key</c> attribute. The attribute named <c>text</c> falls back to the element's inner text.
/// </summary>
[PublicAPI]
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class UiTextAttribute : Attribute;

/// <summary>Declares an event a widget raises through <see cref="UiWidgetContext.Raise"/>, so tools can offer a handler for it.</summary>
/// <param name="name">The event name, e.g. <c>click</c>.</param>
[PublicAPI]
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class UiEventAttribute(string name) : Attribute
{
    /// <summary>The event name, e.g. <c>click</c>.</summary>
    public string Name { get; } = name;
}

/// <summary>Keeps a public property out of the widget's attributes.</summary>
[PublicAPI]
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class UiIgnoreAttribute : Attribute;

/// <summary>Marks an attribute that holds a secret, so tools never show its value.</summary>
[PublicAPI]
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class UiSecretAttribute : Attribute;
