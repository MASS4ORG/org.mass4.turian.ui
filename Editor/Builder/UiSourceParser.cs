namespace Turian.Editor.UI;

/// <summary>Lossless, error tolerant XML scanner that builds the node tree and a gap-free token list.</summary>
sealed class UiSourceParser
{
    static readonly char[] TagBreaks = ['<', '>'];
    static readonly char[] NameBreaks = [' ', '\t', '\r', '\n', '/', '<', '>', '=', '"', '\''];

    static readonly (string Prefix, Action<UiSourceParser> Read)[] Markup =
    [
        ("<!--", static p => p.ReadDelimited(UiNodeKind.Comment, UiTokenKind.Comment, 4, "-->", "Unterminated comment")),
        ("<![CDATA[", static p => p.ReadDelimited(UiNodeKind.CData, UiTokenKind.CData, 9, "]]>",
            "Unterminated CDATA section")),
        ("<?", static p => p.ReadProcessingInstruction()),
        ("<!DOCTYPE", static p => p.ReadDocType()),
        ("</", static p => p.ReadEndTag()),
    ];

    readonly string s;
    readonly List<UiToken> tokens = [];
    readonly List<(string Message, int Offset)> problems = [];
    readonly UiSourceNode document;
    readonly List<UiSourceElement> open = [];
    int pos;
    bool hasRoot;

    UiSourceParser(string source)
    {
        s = source;
        document = new UiSourceNode(UiNodeKind.Document, new UiSpan(0, source.Length));
    }

    /// <summary>Parses any text; problems become diagnostics and the rest is kept verbatim.</summary>
    public static (UiSourceNode Document, List<UiToken> Tokens, List<(string Message, int Offset)> Problems) Parse(
        string source)
    {
        var parser = new UiSourceParser(source);
        parser.Run();
        return (parser.document, parser.tokens, parser.problems);
    }

    UiSourceNode Current => open.Count > 0 ? open[^1] : document;

    void Run()
    {
        while (pos < s.Length)
        {
            if (s[pos] == '<') { ReadMarkup(); }
            else { ReadText(); }
        }
        for (var i = open.Count - 1; i >= 0; i--) { Unclosed(open[i], s.Length); }
    }

    void ReadMarkup()
    {
        foreach (var (prefix, read) in Markup)
        {
            if (At(prefix))
            {
                read(this);
                return;
            }
        }
        if (pos + 1 < s.Length && UiXmlText.IsNameStart(s[pos + 1])) { ReadStartTag(); return; }
        Problem("Unexpected '<'", pos);
        AddLeaf(UiNodeKind.Error, UiTokenKind.Error, pos, pos + 1);
    }

    bool At(string text) => string.CompareOrdinal(s, pos, text, 0, text.Length) == 0;

    void Problem(string message, int offset) => problems.Add((message, offset));

    void Token(UiTokenKind kind, int start, int end)
    {
        if (end > start) { tokens.Add(new UiToken(kind, new UiSpan(start, end))); }
    }

    void AddLeaf(UiNodeKind kind, UiTokenKind tokenKind, int start, int end)
    {
        Token(tokenKind, start, end);
        Current.Add(new UiSourceNode(kind, new UiSpan(start, end)));
        pos = end;
    }

    int SkipSpace(int from)
    {
        while (from < s.Length && UiXmlText.IsSpace(s[from])) { from++; }
        return from;
    }

    void SkipSpaceToken()
    {
        var end = SkipSpace(pos);
        Token(UiTokenKind.Whitespace, pos, end);
        pos = end;
    }

    int ScanName(int from)
    {
        var length = s.AsSpan(from).IndexOfAny(NameBreaks);
        return length < 0 ? s.Length : from + length;
    }

    void ReadText()
    {
        var start = pos;
        var next = s.IndexOf('<', pos);
        var end = next < 0 ? s.Length : next;
        var blank = UiXmlText.IsBlank(s.AsSpan(start, end - start));
        if (!blank && open.Count == 0) { Problem("Text outside the root element", start); }
        ScanEntities(start, end);
        AddLeaf(UiNodeKind.Text, blank ? UiTokenKind.Whitespace : UiTokenKind.Text, start, end);
    }

    void ScanEntities(int start, int end)
    {
        for (var i = s.IndexOf('&', start, end - start); i >= 0; i = s.IndexOf('&', i + 1, end - i - 1))
        {
            var semicolon = s.IndexOf(';', i + 1, end - i - 1);
            if (semicolon < 0 || !UiXmlText.IsValidReference(s.AsSpan(i + 1, semicolon - i - 1)))
            {
                Problem("Malformed or unknown entity reference", i);
            }
        }
    }

    void ReadDelimited(UiNodeKind kind, UiTokenKind tokenKind, int openLength, string close, string message)
    {
        var index = s.IndexOf(close, pos + openLength, StringComparison.Ordinal);
        if (index < 0) { Problem(message, pos); }
        AddLeaf(kind, tokenKind, pos, index < 0 ? s.Length : index + close.Length);
    }

    void ReadProcessingInstruction()
    {
        var index = s.IndexOf("?>", pos + 2, StringComparison.Ordinal);
        if (index < 0) { Problem("Unterminated processing instruction", pos); }
        var declaration = IsDeclarationTarget();
        if (declaration && pos != 0) { Problem("The XML declaration must be the first node", pos); }
        AddLeaf(declaration ? UiNodeKind.Declaration : UiNodeKind.ProcessingInstruction,
            declaration ? UiTokenKind.Declaration : UiTokenKind.ProcessingInstruction, pos,
            index < 0 ? s.Length : index + 2);
    }

    // True when the target right after "<?" is exactly "xml".
    bool IsDeclarationTarget()
    {
        var target = s.AsSpan(pos + 2);
        return target.StartsWith("xml") && (target.Length == 3 || UiXmlText.IsSpace(target[3]) || target[3] == '?');
    }

    void ReadDocType()
    {
        var depth = 0;
        var quote = '\0';
        var i = pos + 9;
        while (i < s.Length && !DocTypeEnds(s[i], ref depth, ref quote)) { i++; }
        if (i >= s.Length) { Problem("Unterminated document type declaration", pos); }
        AddLeaf(UiNodeKind.DocType, UiTokenKind.DocType, pos, Math.Min(i + 1, s.Length));
    }

    // Tracks quotes and the internal subset so only the declaration's own '>' ends it.
    static bool DocTypeEnds(char c, ref int depth, ref char quote)
    {
        if (quote != '\0')
        {
            quote = c == quote ? '\0' : quote;
            return false;
        }
        if (c is '"' or '\'')
        {
            quote = c;
            return false;
        }
        depth += c == '[' ? 1 : c == ']' ? -1 : 0;
        return c == '>' && depth <= 0;
    }

    void ReadEndTag()
    {
        var start = pos;
        Token(UiTokenKind.Punctuation, pos, pos + 2);
        var nameStart = pos + 2;
        var nameEnd = ScanName(nameStart);
        Token(UiTokenKind.Name, nameStart, nameEnd);
        var spaceEnd = SkipSpace(nameEnd);
        Token(UiTokenKind.Whitespace, nameEnd, spaceEnd);
        int end;
        if (spaceEnd < s.Length && s[spaceEnd] == '>')
        {
            Token(UiTokenKind.Punctuation, spaceEnd, spaceEnd + 1);
            end = spaceEnd + 1;
        }
        else
        {
            Problem("Unterminated end tag", start);
            end = RecoverTagEnd(spaceEnd);
        }
        pos = end;
        CloseElement(s[nameStart..nameEnd], start, end);
    }

    int RecoverTagEnd(int from)
    {
        var found = s.IndexOfAny(TagBreaks, from);
        var junkEnd = found < 0 ? s.Length : found;
        Token(UiTokenKind.Error, from, junkEnd);
        if (found < 0 || s[found] != '>') { return junkEnd; }
        Token(UiTokenKind.Punctuation, found, found + 1);
        return found + 1;
    }

    void CloseElement(string name, int tagStart, int tagEnd)
    {
        var index = open.FindLastIndex(e => e.Name == name);
        if (index < 0)
        {
            Problem($"Unexpected end tag </{name}>", tagStart);
            Current.Add(new UiSourceNode(UiNodeKind.Error, new UiSpan(tagStart, tagEnd)));
            return;
        }
        for (var i = open.Count - 1; i > index; i--) { Unclosed(open[i], tagStart); }
        var element = open[index];
        element.EndTag = new UiSpan(tagStart, tagEnd);
        element.Span = new UiSpan(element.Span.Start, tagEnd);
        open.RemoveRange(index, open.Count - index);
    }

    void Unclosed(UiSourceElement element, int end)
    {
        element.Span = new UiSpan(element.Span.Start, end);
        Problem($"Element '{element.Name}' is not closed", element.Span.Start);
    }

    void ReadStartTag()
    {
        var start = pos;
        Token(UiTokenKind.Punctuation, pos, pos + 1);
        var nameStart = pos + 1;
        var nameEnd = ScanName(nameStart);
        Token(UiTokenKind.Name, nameStart, nameEnd);
        var name = s[nameStart..nameEnd];
        if (!UiXmlText.IsName(name)) { Problem($"Invalid element name '{name}'", nameStart); }
        var element = new UiSourceElement(name, new UiSpan(nameStart, nameEnd), start);
        pos = nameEnd;
        ReadTagBody(element);
        element.StartTag = new UiSpan(start, pos);
        element.Span = element.StartTag;
        if (open.Count == 0 && hasRoot) { Problem("Multiple root elements", start); }
        hasRoot |= open.Count == 0;
        Current.Add(element);
        if (!element.IsSelfClosing) { open.Add(element); }
    }

    void ReadTagBody(UiSourceElement element)
    {
        while (true)
        {
            SkipSpaceToken();
            if (pos >= s.Length || s[pos] == '<')
            {
                Problem("Unterminated start tag", element.Span.Start);
                return;
            }
            if (s[pos] == '>')
            {
                Token(UiTokenKind.Punctuation, pos, pos + 1);
                pos++;
                element.HasCompleteStartTag = true;
                return;
            }
            if (s[pos] == '/' && pos + 1 < s.Length && s[pos + 1] == '>')
            {
                Token(UiTokenKind.Punctuation, pos, pos + 2);
                pos += 2;
                element.IsSelfClosing = element.HasCompleteStartTag = true;
                return;
            }
            ReadAttribute(element);
        }
    }

    void ReadAttribute(UiSourceElement element)
    {
        var nameStart = pos;
        var nameEnd = ScanName(pos);
        if (nameEnd == nameStart)
        {
            Problem($"Unexpected character '{s[pos]}' in tag", pos);
            Token(UiTokenKind.Error, pos, pos + 1);
            pos++;
            return;
        }
        Token(UiTokenKind.Name, nameStart, nameEnd);
        var name = s[nameStart..nameEnd];
        if (!UiXmlText.IsName(name)) { Problem($"Invalid attribute name '{name}'", nameStart); }
        if (element.Attribute(name) is not null) { Problem($"Duplicate attribute '{name}'", nameStart); }
        var equals = SkipSpace(nameEnd);
        pos = nameEnd;
        if (equals >= s.Length || s[equals] != '=')
        {
            Problem($"Attribute '{name}' has no value", nameStart);
            element.AddAttribute(new UiSourceAttribute(name, new UiSpan(nameStart, nameEnd),
                new UiSpan(nameStart, nameEnd), new UiSpan(nameEnd, nameEnd), '\0', string.Empty));
            return;
        }
        Token(UiTokenKind.Whitespace, nameEnd, equals);
        Token(UiTokenKind.Punctuation, equals, equals + 1);
        pos = equals + 1;
        SkipSpaceToken();
        ReadAttributeValue(element, name, new UiSpan(nameStart, nameEnd));
    }

    void ReadAttributeValue(UiSourceElement element, string name, UiSpan nameSpan)
    {
        var quote = pos < s.Length && s[pos] is '"' or '\'' ? s[pos] : '\0';
        int valueStart;
        int valueEnd;
        int tokenEnd;
        if (quote != '\0')
        {
            valueStart = pos + 1;
            valueEnd = s.IndexOf(quote, valueStart);
            if (valueEnd < 0)
            {
                Problem("Unterminated attribute value", pos);
                valueEnd = tokenEnd = LineEnd(valueStart);
            }
            else { tokenEnd = valueEnd + 1; }
        }
        else
        {
            valueStart = pos;
            valueEnd = tokenEnd = ScanUnquoted(pos);
            Problem(valueEnd == pos ? "Missing attribute value" : "Attribute value must be quoted", pos);
        }
        if (s.IndexOf('<', valueStart, valueEnd - valueStart) >= 0)
        {
            Problem("'<' is not allowed in attribute values", valueStart);
        }
        ScanEntities(valueStart, valueEnd);
        Token(UiTokenKind.AttributeValue, pos, tokenEnd);
        element.AddAttribute(new UiSourceAttribute(name, nameSpan, new UiSpan(nameSpan.Start, tokenEnd),
            new UiSpan(valueStart, valueEnd), quote, s[valueStart..valueEnd]));
        pos = tokenEnd;
    }

    int LineEnd(int from)
    {
        var index = s.IndexOfAny(['\r', '\n'], from);
        return index < 0 ? s.Length : index;
    }

    int ScanUnquoted(int from)
    {
        while (from < s.Length && !UiXmlText.IsSpace(s[from]) && s[from] is not ('<' or '>')
               && !(s[from] == '/' && from + 1 < s.Length && s[from + 1] == '>'))
        {
            from++;
        }
        return from;
    }
}
