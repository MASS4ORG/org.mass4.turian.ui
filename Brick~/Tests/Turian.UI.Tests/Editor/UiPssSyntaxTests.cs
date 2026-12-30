namespace Turian.Tests;

/// <summary>The colors of <c>.pss</c> text.</summary>
public sealed class UiPssSyntaxTests
{
    /// <summary>Selectors, properties, tokens, at-rules and values each get their kind.</summary>
    [Fact]
    public void ANestedSheetIsColored()
    {
        var (tokens, state) = Read(
            """
            @const theme-id = "a.b";
            $accent = #ff8800; // seed
            #add.primary > Button[focusable="false"] {
                &:hover { padding = 4px -.5em 50%; color = alpha($accent, true); }
                src = url(https://x/y.svg);
                icon#scene\.move { tint = dark; }
            }
            """);

        Assert.Equal(0, state);
        Assert.Equal(
            [
                "@const:Preprocessor theme-id:Keyword =:Punctuation \"a.b\":String ;:Punctuation",
                "$accent:Constant =:Punctuation #ff8800:Number ;:Punctuation // seed:Comment",
                "#add:Type .primary:Type >:Operator Button:Type [:Punctuation focusable:Type =:Punctuation "
                + "\"false\":String ]:Punctuation {:Punctuation",
                "&:Operator :hover:Keyword {:Punctuation padding:Keyword =:Punctuation 4px:Number -.5em:Number "
                + "50%:Number ;:Punctuation color:Keyword =:Punctuation alpha:Function (:Punctuation $accent:Constant "
                + ",:Punctuation true:Constant ):Punctuation ;:Punctuation }:Punctuation",
                "src:Keyword =:Punctuation url:Function (:Punctuation https://x/y.svg:String ):Punctuation "
                + ";:Punctuation",
                "icon:Type #scene\\.move:Type {:Punctuation tint:Keyword =:Punctuation ;:Punctuation }:Punctuation",
                "}:Punctuation",
            ],
            tokens);
    }

    /// <summary>What a line leaves open colors the next one.</summary>
    [Fact]
    public void BlockCommentsAndOpenValuesGoOverLines()
    {
        var (tokens, state) = Read(
            """
            a { /* one
            two
            three */ color = rgb(1,
            /* four */ 2);
            #add { }
            """);

        Assert.Equal(0, state);
        Assert.Equal("/* one:Comment", tokens[0].Split("{:Punctuation ")[1]);
        Assert.Equal("two:Comment", tokens[1]);
        Assert.StartsWith("three */:Comment color:Keyword", tokens[2]);
        Assert.Equal("/* four */:Comment 2:Number ):Punctuation ;:Punctuation", tokens[3]);
        Assert.StartsWith("#add:Type", tokens[4]);
    }

    /// <summary>Text that is still being typed never gives a token outside the line.</summary>
    [Theory]
    [InlineData("color = \"abc")]
    [InlineData("color = 'a\\")]
    [InlineData("#a\\")]
    [InlineData("a { color = #")]
    [InlineData("x = url(")]
    [InlineData("x = url(a")]
    [InlineData("$")]
    [InlineData("@")]
    [InlineData(": . - / ] = !")]
    [InlineData("/*/")]
    public void HalfTypedTextStaysInsideTheLine(string text)
    {
        for (var length = 0; length <= text.Length; length++)
        {
            var tokens = new List<SyntaxToken>();
            UiPssSyntax.Instance.Tokenize(text.AsSpan(0, length), 0, tokens);

            Assert.All(tokens, token => Assert.InRange(token.Start + token.Length, 1, length));
        }
    }

    /// <summary>A value ends with its line unless it visibly goes on.</summary>
    [Fact]
    public void AForgottenSemicolonDoesNotSwallowTheNextLine()
    {
        var (tokens, _) = Read("a { color = red\n.b { }");

        Assert.StartsWith(".b:Type", tokens[1]);
    }

    static (List<string> Lines, int State) Read(string sheet)
    {
        var lines = new List<string>();
        var state = 0;
        foreach (var line in sheet.ReplaceLineEndings("\n").Split('\n'))
        {
            var tokens = new List<SyntaxToken>();
            state = UiPssSyntax.Instance.Tokenize(line, state, tokens);
            lines.Add(string.Join(' ',
                tokens.Select(token => $"{line.Substring(token.Start, token.Length)}:{token.Kind}")));
        }

        return (lines, state);
    }
}
