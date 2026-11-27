using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;

namespace Turian.Editor.UI;

/// <summary>Entity escaping and decoding shared by the source tree and its edit operations.</summary>
static class UiXmlText
{
    /// <summary>Escapes an attribute value for the given quote character.</summary>
    public static string EscapeAttribute(string value, char quote)
    {
        Validate(value);
        return value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("\r", "&#13;", StringComparison.Ordinal).Replace("\n", "&#10;", StringComparison.Ordinal)
            .Replace("\t", "&#9;", StringComparison.Ordinal)
            .Replace(quote.ToString(), quote == '"' ? "&quot;" : "&apos;", StringComparison.Ordinal);
    }

    /// <summary>Escapes character data for element content.</summary>
    public static string EscapeText(string value)
    {
        Validate(value);
        return value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("]]>", "]]&gt;", StringComparison.Ordinal);
    }

    /// <summary>Decodes predefined and numeric entities; unknown references are kept verbatim.</summary>
    public static string Decode(string raw)
    {
        if (!raw.Contains('&', StringComparison.Ordinal)) { return raw; }
        var builder = new StringBuilder(raw.Length);
        var i = 0;
        while (i < raw.Length)
        {
            var semicolon = raw[i] == '&' ? raw.IndexOf(';', i + 1) : -1;
            if (semicolon > 0 && TryDecodeReference(raw.AsSpan(i + 1, semicolon - i - 1), out var decoded))
            {
                builder.Append(decoded);
                i = semicolon + 1;
            }
            else { builder.Append(raw[i++]); }
        }
        return builder.ToString();
    }

    /// <summary>Whether the character is XML whitespace.</summary>
    public static bool IsSpace(char c) => c is ' ' or '\t' or '\r' or '\n';

    /// <summary>Whether the text is empty or XML whitespace only.</summary>
    public static bool IsBlank(ReadOnlySpan<char> text)
    {
        foreach (var c in text) { if (!IsSpace(c)) { return false; } }
        return true;
    }

    /// <summary>Whether the text is a well-formed qualified XML name.</summary>
    public static bool IsName(string name) => name.Length > 0 && IsNameStart(name[0]) && name.All(IsNameChar);

    /// <summary>Whether the character may start a name.</summary>
    public static bool IsNameStart(char c) => c == ':' || XmlConvert.IsStartNCNameChar(c);

    /// <summary>Whether the reference body (between <c>&amp;</c> and <c>;</c>) is valid.</summary>
    public static bool IsValidReference(ReadOnlySpan<char> body) => TryDecodeReference(body, out _);

    /// <summary>Rejects characters XML cannot represent.</summary>
    public static void Validate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; }
            else if (!XmlConvert.IsXmlChar(c))
            {
                throw new ArgumentException($"U+{(int)c:X4} cannot be stored in an XML document.", nameof(value));
            }
        }
    }

    static bool IsNameChar(char c) => c == ':' || XmlConvert.IsNCNameChar(c);

    static bool TryDecodeReference(ReadOnlySpan<char> body, out string decoded)
    {
        decoded = Predefined(body);
        return decoded.Length > 0 || TryDecodeNumeric(body, out decoded);
    }

    static string Predefined(ReadOnlySpan<char> body) => body switch
    {
        "amp" => "&",
        "lt" => "<",
        "gt" => ">",
        "quot" => "\"",
        "apos" => "'",
        _ => string.Empty,
    };

    static bool TryDecodeNumeric(ReadOnlySpan<char> body, out string decoded)
    {
        decoded = string.Empty;
        if (body.Length < 2 || body[0] != '#') { return false; }
        var hex = body[1] == 'x';
        var style = hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None;
        if (!int.TryParse(hex ? body[2..] : body[1..], style, CultureInfo.InvariantCulture, out var code)
            || code == 0 || !Rune.IsValid(code))
        {
            return false;
        }
        decoded = char.ConvertFromUtf32(code);
        return true;
    }
}
