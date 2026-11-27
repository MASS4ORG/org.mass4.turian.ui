namespace Turian.Tests;

/// <summary>Protects the lossless syntax tree: byte-exact round trips, spans, diagnostics and decoding.</summary>
public sealed class UiSourceTreeTests
{
    static void AssertLossless(string source)
    {
        var tree = UiSourceTree.Parse(source);
        Assert.Equal(source, tree.ToString());
        var cursor = 0;
        foreach (var token in tree.Tokens)
        {
            Assert.Equal(cursor, token.Span.Start);
            Assert.True(token.Span.Length > 0);
            cursor = token.Span.End;
        }
        Assert.Equal(source.Length, cursor);
        AssertNesting(tree.Document, source.Length);
    }

    static void AssertNesting(UiSourceNode node, int limit)
    {
        var cursor = node.Span.Start;
        foreach (var child in node.Children)
        {
            Assert.True(child.Span.Start >= cursor, "children are ordered and disjoint");
            Assert.True(child.Span.End <= Math.Min(node.Span.End, limit));
            cursor = child.Span.End;
            AssertNesting(child, limit);
        }
    }

    /// <summary>Every corpus document, well-formed or not, round-trips byte for byte.</summary>
    [Fact]
    public void Corpus_RoundTripsByteForByte()
    {
        foreach (var source in BuilderCorpus.Documents) { AssertLossless(source); }
    }

    /// <summary>Every truncation of the corpus round-trips.</summary>
    [Fact]
    public void EveryPrefixOfTheCorpus_RoundTrips()
    {
        foreach (var source in BuilderCorpus.Documents)
        {
            for (var length = 0; length <= source.Length; length++) { AssertLossless(source[..length]); }
        }
    }

    /// <summary>Random corruption of the corpus never throws and round-trips.</summary>
    [Fact]
    public void RandomMutationsOfTheCorpus_NeverThrowAndRoundTrip()
    {
        var random = new Random(20261124);
        const string alphabet = "<>/&;\"'=!-?[]\n\r\t a:#x";
        for (var round = 0; round < 600; round++)
        {
            var source = BuilderCorpus.Documents[random.Next(BuilderCorpus.Documents.Length)];
            for (var edit = random.Next(1, 4); edit > 0; edit--)
            {
                var at = random.Next(source.Length + 1);
                source = random.Next(3) == 0 && at < source.Length
                    ? source.Remove(at, 1)
                    : source.Insert(at, alphabet[random.Next(alphabet.Length)].ToString());
            }
            AssertLossless(source);
        }
    }

    /// <summary>A well-formed source has no diagnostics and exposes names, namespaces and spans.</summary>
    [Fact]
    public void WellFormedSource_HasNoDiagnosticsAndExposesStructure()
    {
        var tree = UiSourceTree.Parse(
            "<?xml version=\"1.0\"?>\n<UI xmlns=\"urn:a\" xmlns:x=\"urn:b\">\n  <x:Item id='1' name = \"two\"/>\n</UI>\n");
        Assert.True(tree.IsWellFormed);
        Assert.Equal("UI", tree.Root!.Name);
        Assert.Equal(2, tree.Elements.Count);
        var item = tree.Elements[1];
        Assert.Equal("x", item.Prefix);
        Assert.Equal("Item", item.LocalName);
        Assert.Equal("urn:b", tree.ResolveNamespace(item, "x"));
        Assert.Equal("urn:a", tree.ResolveNamespace(item, string.Empty));
        Assert.Null(tree.ResolveNamespace(item, "nope"));
        Assert.Equal('\'', item.Attribute("id")!.Quote);
        Assert.Equal("two", item.Attribute("name")!.Value);
        Assert.True(item.IsSelfClosing);
        Assert.Equal(UiNodeKind.Declaration, tree.Document.Children[0].Kind);
        Assert.Equal(1, item.Index);
        Assert.Equal(1, item.SubtreeSize);
        Assert.Equal(2, tree.Root.SubtreeSize);
        Assert.Same(item, tree.Find(item.Id));
        Assert.Null(tree.Find(new UiNodeId(-1)));
    }

    /// <summary>Entities and CDATA decode into attribute values and element text.</summary>
    [Fact]
    public void Entities_AreDecodedAndCdataIsRead()
    {
        var tree = UiSourceTree.Parse("<A t=\"a &amp; &lt;b&gt; &#65;&#x42; &bogus; &#xD800;\">x &amp; y<![CDATA[<z>]]></A>");
        Assert.Equal("a & <b> AB &bogus; &#xD800;", tree.Root!.Attribute("t")!.Value);
        Assert.Equal("x & y<z>", tree.GetText(tree.Root));
        var open = UiSourceTree.Parse("<A><![CDATA[open");
        Assert.Equal("open", open.GetText(open.Root!));
    }

    /// <summary>A malformed source reports line and column and still yields a tree.</summary>
    [Fact]
    public void Malformed_ReportsLineAndColumnWithBestEffortTree()
    {
        var tree = UiSourceTree.Parse("<UI>\n  <A>\n  <B/>\n</UI>");
        var diagnostic = Assert.Single(tree.Diagnostics);
        Assert.Equal((2, 3), (diagnostic.Line, diagnostic.Column));
        Assert.Contains("'A'", diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal("2:3: " + diagnostic.Message, diagnostic.ToString());
        Assert.Equal(["UI", "A", "B"], tree.Elements.Select(static e => e.Name));
        Assert.False(tree.Elements[1].IsClosed);
    }

    /// <summary>Each kind of malformed input yields its diagnostic and round-trips.</summary>
    [Theory]
    [InlineData("<UI a=\"1\" a=\"2\"/>", "Duplicate attribute")]
    [InlineData("<UI a=1/>", "must be quoted")]
    [InlineData("<UI a=>", "Missing attribute value")]
    [InlineData("<UI a>", "has no value")]
    [InlineData("<UI a=\"x\n/>", "Unterminated attribute value")]
    [InlineData("<UI a='<'/>", "'<' is not allowed")]
    [InlineData("<UI a=\"&x;\"/>", "entity")]
    [InlineData("<UI", "Unterminated start tag")]
    [InlineData("<UI/><UI/>", "Multiple root")]
    [InlineData("a<UI/>", "outside the root")]
    [InlineData("<UI></X></UI>", "Unexpected end tag")]
    [InlineData("<UI></UI", "Unterminated end tag")]
    [InlineData("<UI><</UI>", "Unexpected '<'")]
    [InlineData("<b$d/>", "Invalid element name")]
    [InlineData("<UI b$d='1'/>", "Invalid attribute name")]
    [InlineData("<UI ='1'/>", "Unexpected character")]
    [InlineData("<UI><!--", "Unterminated comment")]
    [InlineData("<UI><![CDATA[", "Unterminated CDATA")]
    [InlineData("<UI><?pi", "Unterminated processing")]
    [InlineData("<!DOCTYPE UI [", "Unterminated document type")]
    [InlineData("<UI/><?xml version='1.0'?>", "must be the first")]
    public void Malformed_ProducesTheExpectedDiagnostic(string source, string expected)
    {
        var tree = UiSourceTree.Parse(source);
        Assert.Contains(tree.Diagnostics, d => d.Message.Contains(expected, StringComparison.Ordinal));
        Assert.Equal(source, tree.ToString());
    }

    /// <summary>Declarations, instructions, doctype, comments, CDATA and stray markup get their own node kinds.</summary>
    [Fact]
    public void NodeKinds_CoverCommentsInstructionsDoctypeAndErrors()
    {
        var tree = UiSourceTree.Parse("<?xml version='1.0'?><?pi x?><!DOCTYPE UI><!-- c --><UI><![CDATA[x]]></UI>");
        Assert.Equal([UiNodeKind.Declaration, UiNodeKind.ProcessingInstruction, UiNodeKind.DocType, UiNodeKind.Comment,
            UiNodeKind.Element], tree.Document.Children.Select(static n => n.Kind));
        Assert.Equal(UiNodeKind.CData, tree.Root!.Children[0].Kind);
        Assert.Contains(UiSourceTree.Parse("</x>").Document.Children, static n => n.Kind == UiNodeKind.Error);
        Assert.Equal("#3", new UiNodeId(3).ToString());
    }

    /// <summary>Line and column counting works across CRLF.</summary>
    [Fact]
    public void LineColumn_CountsLinesAcrossCrLf()
    {
        var tree = UiSourceTree.Parse("<A>\r\n  <B/>\r\n</A>");
        Assert.Equal((1, 1), tree.GetLineColumn(0));
        Assert.Equal((2, 3), tree.GetLineColumn(tree.Elements[1].Span.Start));
        Assert.Equal((3, 1), tree.GetLineColumn(tree.Elements[0].EndTag!.Value.Start));
    }

    /// <summary>Very deep nesting parses without recursion.</summary>
    [Fact]
    public void DeepNesting_DoesNotOverflowTheStack()
    {
        var source = string.Concat(Enumerable.Repeat("<A>", 20000)) + string.Concat(Enumerable.Repeat("</A>", 20000));
        var tree = UiSourceTree.Parse(source);
        Assert.Equal(20000, tree.Elements.Count);
        Assert.Equal(20000, tree.Root!.SubtreeSize);
        Assert.Equal(source, tree.ToString());
    }

    /// <summary>A null source is a programming error.</summary>
    [Fact]
    public void ParseNull_Throws() => Assert.Throws<ArgumentNullException>(static () => UiSourceTree.Parse(null!));
}
