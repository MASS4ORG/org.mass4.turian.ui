using System.Linq;

namespace Turian.Editor.UI;

public sealed partial class UiSourceTree
{
    /// <summary>The newline style the document already uses (LF when it has no line breaks).</summary>
    public string NewLine => newLine ??= DetectNewLine();

    /// <summary>The indentation step the document already uses, falling back to four spaces.</summary>
    public string IndentUnit => indentUnit ??= DetectIndentUnit();

    /// <summary>Whether only spaces and tabs precede the offset on its line.</summary>
    bool BeginsLine(int offset, out int lineStart)
    {
        lineStart = SkipBlanksBackward(offset);
        return lineStart == 0 || Source[lineStart - 1] == '\n';
    }

    /// <summary>Whether only spaces, tabs and the line break follow the offset on its line.</summary>
    bool EndsLine(int offset, out int lineEnd)
    {
        var i = SkipBlanksForward(offset);
        if (Source.AsSpan(i).StartsWith("\r\n")) { i++; }
        lineEnd = i < Source.Length ? i + 1 : i;
        return i >= Source.Length || Source[i] == '\n';
    }

    string LineIndent(int offset)
    {
        var start = offset == 0 ? 0 : Source.LastIndexOf('\n', offset - 1) + 1;
        return Source[start..SkipBlanksForward(start)];
    }

    int SkipBlanksForward(int i)
    {
        while (i < Source.Length && Source[i] is ' ' or '\t') { i++; }
        return i;
    }

    int SkipBlanksBackward(int i)
    {
        while (i > 0 && Source[i - 1] is ' ' or '\t') { i--; }
        return i;
    }

    /// <summary>Moves a block between indentation levels and into this document's newline style.</summary>
    string Reindent(string block, string from, string to)
    {
        var lines = block.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length > 0 && lines[i].StartsWith(from, StringComparison.Ordinal))
            {
                lines[i] = to + lines[i][from.Length..];
            }
        }
        return string.Join(NewLine, lines);
    }

    string DetectNewLine()
    {
        var crlf = 0;
        var lf = 0;
        for (var i = Source.IndexOf('\n', StringComparison.Ordinal); i >= 0; i = Source.IndexOf('\n', i + 1))
        {
            if (i > 0 && Source[i - 1] == '\r') { crlf++; }
            else { lf++; }
        }
        return crlf > lf ? "\r\n" : "\n";
    }

    string DetectIndentUnit()
    {
        foreach (var element in Elements.Where(static e => e.Parent is UiSourceElement))
        {
            if (!BeginsLine(element.Span.Start, out _)) { continue; }
            var child = LineIndent(element.Span.Start);
            var parent = LineIndent(element.Parent!.Span.Start);
            if (child.Length > parent.Length && child.StartsWith(parent, StringComparison.Ordinal))
            {
                return child[parent.Length..];
            }
        }
        return Source.Contains("\n\t", StringComparison.Ordinal) ? "\t" : "    ";
    }

    /// <summary>How the document ends a self-closing tag, with or without a space.</summary>
    internal string SelfCloseSuffix()
    {
        var first = Elements.FirstOrDefault(static e => e.IsSelfClosing);
        return first is not null && first.StartTag.Length > 2 && !UiXmlText.IsSpace(Source[first.StartTag.End - 3])
            ? "/>" : " />";
    }
}
