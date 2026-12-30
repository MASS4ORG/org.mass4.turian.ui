namespace Turian.Editor.UI;

/// <summary>
/// Line-incremental highlighting for PSS style sheets, which the built-in C-like rules leave mostly plain.
/// </summary>
sealed class UiPssSyntax : ISyntaxHighlighter
{
    const int InComment = 1;
    const int InValue = 2;

    /// <summary>The shared highlighter.</summary>
    public static UiPssSyntax Instance { get; } = new();

    /// <summary>Makes every editor of the studio color <c>.pss</c> files with this highlighter.</summary>
    /// <returns>The action that gives the language back the highlighter it had.</returns>
    public static Action Register()
    {
        const string language = "pss";
        var previous = SyntaxHighlighting.ForLanguage(language);
        SyntaxHighlighting.Register(language, Instance);
        return () =>
        {
            if (previous is not null && SyntaxHighlighting.ForLanguage(language) == Instance)
            {
                SyntaxHighlighting.Register(language, previous);
            }
        };
    }

    /// <inheritdoc />
    public int Tokenize(ReadOnlySpan<char> line, int state, List<SyntaxToken> tokens)
    {
        var value = (state & InValue) != 0;
        var brackets = 0;
        // A line of blanks and comments leaves an open value open.
        var last = value ? ',' : '\0';
        var i = 0;
        if ((state & InComment) != 0)
        {
            var close = line.IndexOf("*/");
            i = close < 0 ? line.Length : close + 2;
            Emit(tokens, 0, i, SyntaxKind.Comment);
            if (close < 0)
            {
                return state;
            }
        }

        while (i < line.Length)
        {
            var start = i;
            var c = line[i];
            var next = i + 1 < line.Length ? line[i + 1] : '\0';
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/' && next == '/')
            {
                Emit(tokens, i, line.Length, SyntaxKind.Comment);
                break;
            }

            if (c == '/' && next == '*')
            {
                var close = line[(i + 2)..].IndexOf("*/");
                i = close < 0 ? line.Length : i + close + 4;
                Emit(tokens, start, i, SyntaxKind.Comment);
                if (close < 0)
                {
                    return InComment | Carried(value, last);
                }

                continue;
            }

            if (c is '"' or '\'')
            {
                i = StringEnd(line, i);
                Emit(tokens, start, i, SyntaxKind.String);
            }
            else if (c is '$' or '@')
            {
                i = NameEnd(line, i + 1);
                Emit(tokens, start, i, c == '$' ? SyntaxKind.Constant : SyntaxKind.Preprocessor);
            }
            else if (value)
            {
                i = Value(line, i, tokens);
            }
            else
            {
                i = Selector(line, i, brackets, tokens);
            }

            if (c is '[')
            {
                brackets++;
            }
            else if (c is ']')
            {
                brackets--;
            }
            else if (c == '=' && brackets <= 0)
            {
                value = true;
            }
            else if (c is ';' or '{' or '}')
            {
                value = false;
            }

            last = line[i - 1];
        }

        return Carried(value, last);
    }

    // A value goes on to the next line only when it visibly does, so a forgotten ';' does not repaint the sheet.
    static int Carried(bool value, char last) => value && last is '=' or ',' or '(' ? InValue : 0;

    static int Value(ReadOnlySpan<char> line, int i, List<SyntaxToken> tokens)
    {
        var c = line[i];
        if (c == '#')
        {
            return Emit(tokens, i, NameEnd(line, i + 1), SyntaxKind.Number);
        }

        if (IsNumber(line, i))
        {
            return Number(line, i, tokens);
        }

        if (!IsNameChar(c))
        {
            return Emit(tokens, i, i + 1, SyntaxKind.Punctuation);
        }

        var end = NameEnd(line, i);
        var name = line[i..end];
        if (end >= line.Length || line[end] != '(')
        {
            return name is "true" or "false" ? Emit(tokens, i, end, SyntaxKind.Constant) : end;
        }

        Emit(tokens, i, end, SyntaxKind.Function);
        if (name is not "url" || end + 1 >= line.Length || line[end + 1] is '"' or '\'')
        {
            return end;
        }

        // An unquoted address may hold "//", which is not a comment there.
        var close = line[end..].IndexOf(')');
        Emit(tokens, end, end + 1, SyntaxKind.Punctuation);
        return Emit(tokens, end + 1, close < 0 ? line.Length : end + close, SyntaxKind.String);
    }

    static int Selector(ReadOnlySpan<char> line, int i, int brackets, List<SyntaxToken> tokens)
    {
        var c = line[i];
        var next = i + 1 < line.Length ? line[i + 1] : '\0';
        if (c == ':' && (next == ':' || IsNameChar(next)))
        {
            return Emit(tokens, i, NameEnd(line, i + (next == ':' ? 2 : 1)), SyntaxKind.Keyword);
        }

        if (IsNumber(line, i))
        {
            return Number(line, i, tokens);
        }

        if (c is '.' or '#' or '*' || IsNameChar(c))
        {
            var end = NameEnd(line, i + 1);
            // Outside an attribute test, only a property name is followed by '='.
            var property = brackets <= 0 && IsNameChar(c) && line[end..].TrimStart().StartsWith("=");
            return Emit(tokens, i, end, property ? SyntaxKind.Keyword : SyntaxKind.Type);
        }

        return Emit(tokens, i, i + 1, c is '&' or '>' or '+' or '~' ? SyntaxKind.Operator : SyntaxKind.Punctuation);
    }

    static bool IsNumber(ReadOnlySpan<char> line, int i)
    {
        if (line[i] is '-' or '+')
        {
            i++;
        }

        if (i < line.Length && line[i] == '.')
        {
            i++;
        }

        return i < line.Length && char.IsAsciiDigit(line[i]);
    }

    static int Number(ReadOnlySpan<char> line, int i, List<SyntaxToken> tokens)
    {
        var end = i + 1;
        while (end < line.Length && (char.IsAsciiLetterOrDigit(line[end]) || line[end] is '.' or '%'))
        {
            end++;
        }

        return Emit(tokens, i, end, SyntaxKind.Number);
    }

    static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' or '\\';

    // A backslash escapes the next character, as in the id "#scene\.move".
    static int NameEnd(ReadOnlySpan<char> line, int i)
    {
        while (i < line.Length && IsNameChar(line[i]))
        {
            i += line[i] == '\\' ? 2 : 1;
        }

        return Math.Min(i, line.Length);
    }

    static int StringEnd(ReadOnlySpan<char> line, int i)
    {
        var quote = line[i++];
        while (i < line.Length && line[i] != quote)
        {
            i += line[i] == '\\' ? 2 : 1;
        }

        return Math.Min(i + 1, line.Length);
    }

    static int Emit(List<SyntaxToken> tokens, int start, int end, SyntaxKind kind)
    {
        if (end > start)
        {
            tokens.Add(new SyntaxToken(start, end - start, kind));
        }

        return end;
    }
}
