namespace Turian.Engine.UI;

/// <summary>
/// Converts between the text of a <c>.ui</c> attribute and the typed value of a widget property, with the invariant
/// culture so a value written by <see cref="Format"/> parses back to itself. The renderer and the editor share it.
/// </summary>
/// <remarks>
/// Supported types are <see cref="string"/>, <see cref="bool"/>, <see cref="int"/>, <see cref="float"/>,
/// <see cref="double"/>, enums, <c>Guinevere.Color</c> and <see cref="Guid"/>, and the nullable forms of the value types.
/// </remarks>
[PublicAPI]
public static class UiAttributeValue
{
    /// <summary>Whether a widget property of <paramref name="type"/> can be an attribute.</summary>
    /// <param name="type">The property type.</param>
    /// <returns>True for the supported types and their nullable forms.</returns>
    public static bool IsSupported(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var core = Nullable.GetUnderlyingType(type) ?? type;
        return core == typeof(string) || core == typeof(bool) || core == typeof(int) || core == typeof(float)
               || core == typeof(double) || core.IsEnum || core == typeof(GuiColor) || core == typeof(Guid);
    }

    /// <summary>Parses attribute text into a value of <paramref name="type"/>.</summary>
    /// <param name="text">The attribute text; null never parses.</param>
    /// <param name="type">The property type.</param>
    /// <param name="value">The parsed value, boxed; null for empty text of a nullable type.</param>
    /// <returns>True when the text is a valid value of the type.</returns>
    public static bool TryParse(string? text, Type type, out object? value)
    {
        ArgumentNullException.ThrowIfNull(type);
        value = null;
        if (text is null)
        {
            return false;
        }

        var nullable = Nullable.GetUnderlyingType(type);
        var core = nullable ?? type;
        if (nullable is not null && string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (core == typeof(string))
        {
            value = text;
            return true;
        }

        return TryParseScalar(text.Trim(), core, out value);
    }

    /// <summary>Writes a value as attribute text that <see cref="TryParse"/> reads back.</summary>
    /// <param name="value">The value; null writes empty text.</param>
    /// <param name="type">The property type.</param>
    /// <returns>The attribute text.</returns>
    public static string Format(object? value, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return value switch
        {
            null => string.Empty,
            string text => text,
            bool flag => flag ? "true" : "false",
            int number => number.ToString(CultureInfo.InvariantCulture),
            float number => number.ToString("R", CultureInfo.InvariantCulture),
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            Enum member => member.ToString(),
            Guid id => id.ToString("D"),
            GuiColor color => FormatColor(color),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        };
    }

    /// <summary>Converts a value a binding produced into a value of <paramref name="type"/>.</summary>
    /// <param name="value">The bound value; text is parsed, numbers are converted.</param>
    /// <param name="type">The property type.</param>
    /// <param name="converted">The converted value, boxed.</param>
    /// <returns>
    /// True when the value fits the type. Null fits only a nullable type, so a caller falls back to its default.
    /// </returns>
    public static bool TryConvert(object? value, Type type, out object? converted)
    {
        ArgumentNullException.ThrowIfNull(type);
        converted = null;
        var nullable = Nullable.GetUnderlyingType(type);
        var core = nullable ?? type;
        if (value is null)
        {
            return nullable is not null;
        }

        if (core.IsInstanceOfType(value))
        {
            converted = value;
            return true;
        }

        if (core == typeof(string))
        {
            converted = Format(value, core);
            return true;
        }

        if (value is string text)
        {
            return TryParse(text, type, out converted);
        }

        return TryConvertNumber(value, core, out converted) || TryConvertEnum(value, core, out converted);
    }

    static bool TryParseScalar(string text, Type core, out object? value)
    {
        value = null;
        if (core == typeof(bool) && UiValue.TryBool(text, out var flag))
        {
            value = flag;
        }
        else if (core == typeof(int) && TryInt(text, out var number))
        {
            value = number;
        }
        else if (core == typeof(float) && UiValue.TryFloat(text, out var single))
        {
            value = single;
        }
        else if (core == typeof(double)
                 && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
        {
            value = real;
        }
        else if (core.IsEnum && TryEnum(text, core, out var member))
        {
            value = member;
        }
        else if (core == typeof(GuiColor) && TryColor(text, out var color))
        {
            value = color;
        }
        else if (core == typeof(Guid) && Guid.TryParse(text, out var id))
        {
            value = id;
        }

        return value is not null;
    }

    static bool TryInt(string text, out int number)
    {
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return true;
        }

        // A fractional index such as "1.5" has always meant its integer part.
        var whole = UiValue.TryFloat(text, out var fraction) && float.IsFinite(fraction)
                    && Math.Abs(fraction) < int.MaxValue;
        number = whole ? (int)fraction : 0;
        return whole;
    }

    static bool TryEnum(string text, Type enumType, out object? member)
    {
        member = null;
        if (!Enum.TryParse(enumType, text, ignoreCase: true, out var parsed))
        {
            return false;
        }

        if (!Enum.IsDefined(enumType, parsed) && !enumType.IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return false;
        }

        member = parsed;
        return true;
    }

    static bool TryConvertNumber(object value, Type core, out object? converted)
    {
        converted = null;
        if (value is not (sbyte or byte or short or ushort or int or uint or long or ulong or float or double
            or decimal))
        {
            return false;
        }

        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        if (core == typeof(double))
        {
            converted = number;
        }
        else if (core == typeof(float))
        {
            converted = (float)number;
        }
        else if (core == typeof(int) && double.IsFinite(number) && Math.Abs(number) < int.MaxValue)
        {
            converted = (int)number;
        }

        return converted is not null;
    }

    static bool TryConvertEnum(object value, Type core, out object? converted)
    {
        converted = null;
        if (!core.IsEnum || value is not (int or long or short or byte))
        {
            return false;
        }

        var member = Enum.ToObject(core, value);
        if (!Enum.IsDefined(core, member))
        {
            return false;
        }

        converted = member;
        return true;
    }

    /// <summary>Reads hex colors, short spellings included, as Guinevere does and names or <c>rgb()</c> as PSS does.</summary>
    static bool TryColor(string text, out GuiColor color) => text.StartsWith('#')
        ? ColorText.TryParse(text, out color)
        : UiValue.TryColor(text, out color);

    static string FormatColor(GuiColor color) => ColorText.ToHex(color, alpha: color.A != 255);
}
