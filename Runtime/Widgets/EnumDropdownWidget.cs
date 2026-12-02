using System.Runtime.CompilerServices;

namespace Turian.Engine.UI;

/// <summary>One choice of a dropdown: its label, the value a binding receives, and the element that styles it.</summary>
sealed record DropdownOption(string Label, object? Value, UiElement Style)
{
    /// <summary>The tag of an option element and of the styled option rows.</summary>
    public const string Tag = "Option";

    /// <summary>Style source of options that come from bound items or an enum, which have no element of their own.</summary>
    public static readonly UiElement ItemStyle = new() { Tag = Tag };
}

/// <summary>A dropdown over the declared values of its bound <c>value</c>'s enum type.</summary>
[PublicAPI]
[UiWidget(Category = "Input", Description = "Picks one value of an enum.")]
public sealed class EnumDropdownWidget : DropdownWidget
{
    /// <summary>Options per enum type, without keeping collectible user assemblies alive.</summary>
    static readonly ConditionalWeakTable<Type, DropdownOption[]> enumOptions = [];

    private protected override IReadOnlyList<DropdownOption> Options(UiWidgetContext ui) =>
        ui.TryGetBound("value", out var bound) && bound is Enum current
            ? enumOptions.GetValue(current.GetType(), static type => [.. Enum.GetValues(type).Cast<Enum>().Distinct()
                .Select(static value => new DropdownOption(value.ToString(), value, DropdownOption.ItemStyle))])
            : [];
}
