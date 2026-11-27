using System.Text;

namespace Turian.Editor.UI;

/// <summary>Decodes and encodes a source file while remembering its byte order mark and encoding.</summary>
sealed class UiFileText
{
    static readonly byte[] Utf8Bom = [0xef, 0xbb, 0xbf];
    static readonly byte[] Utf16LittleEndianBom = [0xff, 0xfe];
    static readonly byte[] Utf16BigEndianBom = [0xfe, 0xff];

    UiFileText(Encoding encoding, byte[] preamble)
    {
        Encoding = encoding;
        Preamble = preamble;
    }

    /// <summary>Encoding used to read and write the text, without its preamble.</summary>
    public Encoding Encoding { get; }
    /// <summary>Leading byte order mark bytes, possibly empty.</summary>
    public byte[] Preamble { get; }

    /// <summary>The convention for new files: UTF-8 without a byte order mark.</summary>
    public static UiFileText Default() => new(new UTF8Encoding(false, true), []);

    /// <summary>Reads text and detects the byte order mark.</summary>
    /// <exception cref="IOException">The bytes are not valid in the detected encoding.</exception>
    public static (UiFileText Format, string Text) Decode(byte[] bytes)
    {
        var format = bytes.AsSpan().StartsWith(Utf8Bom) ? new UiFileText(new UTF8Encoding(true, true), Utf8Bom)
            : bytes.AsSpan().StartsWith(Utf16LittleEndianBom)
                ? new UiFileText(new UnicodeEncoding(false, true, true), Utf16LittleEndianBom)
            : bytes.AsSpan().StartsWith(Utf16BigEndianBom)
                ? new UiFileText(new UnicodeEncoding(true, true, true), Utf16BigEndianBom)
            : Default();
        try
        {
            return (format, format.Encoding.GetString(bytes, format.Preamble.Length, bytes.Length - format.Preamble.Length));
        }
        catch (DecoderFallbackException exception)
        {
            throw new IOException("The file is not valid text in its encoding.", exception);
        }
    }

    /// <summary>Encodes text with the original preamble.</summary>
    public byte[] Encode(string text)
    {
        var content = Encoding.GetBytes(text);
        var bytes = new byte[Preamble.Length + content.Length];
        Preamble.CopyTo(bytes, 0);
        content.CopyTo(bytes, Preamble.Length);
        return bytes;
    }
}
