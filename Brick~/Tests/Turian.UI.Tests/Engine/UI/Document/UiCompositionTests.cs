namespace Turian.Tests;

/// <summary>Templates taken from other documents and variants, read from files as tools read them.</summary>
public sealed class UiCompositionTests : IDisposable
{
    readonly string project = Path.Combine(Path.GetTempPath(), $"ui-compose-{Guid.NewGuid():N}");

    /// <summary>Creates the throwaway project.</summary>
    public UiCompositionTests() => Directory.CreateDirectory(Path.Combine(project, "Assets"));

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(project, recursive: true);

    string Write(string name, string body, string attributes = "")
    {
        var path = Path.Combine(project, "Assets", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"<UI{attributes}>{body}</UI>");
        return path;
    }

    void Meta(string path, Guid id) => File.WriteAllText(path + ".meta", $$"""{ "Id": "{{id}}" }""");

    UiRenderer Renderer(string path) => new(UiDocumentAsset.LoadContent(path))
    {
        DocumentResolver = UiDocumentResolvers.ForFiles(Path.GetDirectoryName(path)!, project),
    };

    static List<(UiElement Element, Rect Rect)> Draw(UiRenderer renderer)
    {
        var drawn = new List<(UiElement, Rect)>();
        renderer.ElementBoundsSink = (element, rect, _) => drawn.Add((element, rect));
        UiImageRenderer.RenderPng(renderer.Render, 400, 300);
        return [.. drawn.Skip(drawn.Count / 2)];
    }

    static string[] Texts(List<(UiElement Element, Rect Rect)> drawn) =>
        [.. drawn.Where(static d => d.Element.Tag == "Label")
            .Select(static d => d.Element.Attributes.GetValueOrDefault("text") ?? d.Element.Text!)];

    const string card = """<Template name="Card"><Label>$title</Label></Template>""";

    /// <summary>A template of another document draws with the instance's parameters, and an edit of it shows.</summary>
    [Fact]
    public void Instance_FromAnotherDocument()
    {
        Write("cards.ui", card);
        var host = Write("a.ui", """<Instance src="Assets/cards.ui" template="Card" title="Hello"/>""");
        var renderer = Renderer(host);

        Assert.Equal(["Hello"], Texts(Draw(renderer)));
        Assert.DoesNotContain("src",
            UiDocumentAsset.LoadContent(host).Root.Instance!.Parameters.Keys);
        Assert.Single(renderer.Composition.References);

        Write("cards.ui", """<Template name="Card"><Label>$title!</Label></Template>""");
        Assert.Equal(["Hello!"], Texts(Draw(Renderer(host))));
    }

    /// <summary>Elements of another document are located at the instance that drew them.</summary>
    [Fact]
    public void Instance_FromAnotherDocument_ReportsTheInstance()
    {
        Write("cards.ui", """<Template name="Card"><VisualElement><Label>x</Label></VisualElement></Template>""");
        var host = Write("a.ui", """
                                 <VisualElement>
                                   <Instance src="Assets/cards.ui" template="Card"/>
                                   <Instance src="Assets/cards.ui" template="Card"/>
                                 </VisualElement>
                                 """);
        var instances = UiDocumentAsset.LoadContent(host).Root.Children;

        var lines = Draw(Renderer(host)).Select(static d => d.Element.SourceElement.Line).ToList();

        Assert.Equal(2, lines.Count(l => l == instances[0].Line));
        Assert.Equal(2, lines.Count(l => l == instances[1].Line));
    }

    /// <summary>A nested instance resolves in the document that declares its template, two documents deep.</summary>
    [Fact]
    public void Instance_Nested()
    {
        Write("deep/leaf.ui", """<Template name="Leaf"><Label>leaf $n</Label></Template>""");
        Write("deep/mid.ui", """
                             <Template name="Card"><VisualElement>
                               <Instance template="Own"/><Instance src="leaf.ui" template="Leaf" n="2"/>
                             </VisualElement></Template>
                             <Template name="Own"><Label>own</Label></Template>
                             """);
        var host = Write("a.ui", """<Instance src="Assets/deep/mid.ui" template="Card"/>""");
        var renderer = Renderer(host);

        Assert.Equal(["own", "leaf 2"], Texts(Draw(renderer)));
        Assert.Equal(2, renderer.Composition.References.Count);
    }

    /// <summary>
    /// A template that instances itself, directly or through another document, ends with a diagnostic.
    /// </summary>
    [Theory]
    [InlineData("""<Template name="Card"><VisualElement><Instance template="Card"/></VisualElement></Template>""")]
    [InlineData("""
                <Template name="Card"><VisualElement>
                  <Instance src="Assets/other.ui" template="Back"/>
                </VisualElement></Template>
                """)]
    public void Instance_Recursion_Ends(string library)
    {
        Write("cards.ui", library);
        Write("other.ui", """
                          <Template name="Back"><VisualElement>
                            <Instance src="Assets/cards.ui" template="Card"/>
                          </VisualElement></Template>
                          """);
        var renderer = Renderer(Write("a.ui", """<Instance src="Assets/cards.ui" template="Card"/>"""));

        Draw(renderer);

        Assert.Contains(renderer.TemplateDiagnostics, static m => m.Contains("recursive", StringComparison.Ordinal));
    }

    /// <summary>A repeat does not end a recursion, so one over two items stops at once instead of branching.</summary>
    [Fact]
    public void Instance_RecursionThroughRepeat_Ends()
    {
        var renderer = Renderer(Write("a.ui", """
                                              <Template name="Node"><VisualElement>
                                                <Label>node</Label>
                                                <Repeat items="{roots}" as="node"><Instance template="Node"/></Repeat>
                                              </VisualElement></Template>
                                              <Instance template="Node"/>
                                              """));
        renderer.Bind(new Dictionary<string, object?> { ["roots"] = new[] { 1, 2 } });

        Assert.Single(Draw(renderer), static d => d.Element.Tag == "Label");
        Assert.NotEmpty(renderer.TemplateDiagnostics);
    }

    /// <summary>A missing document or template draws nothing and says so.</summary>
    [Theory]
    [InlineData("""<Instance src="Assets/none.ui" template="Card"/>""", "none.ui")]
    [InlineData("""<Instance src="Assets/cards.ui" template="None"/>""", "None")]
    [InlineData("""<Instance template="None"/>""", "None")]
    public void Instance_Missing(string instance, string named)
    {
        Write("cards.ui", card);
        var renderer = Renderer(Write("a.ui", instance));

        Assert.Empty(Draw(renderer));
        Assert.Contains(renderer.TemplateDiagnostics, m => m.Contains(named, StringComparison.Ordinal));
    }

    /// <summary>A document of templates alone parses and shows them stacked, each at its own source.</summary>
    [Fact]
    public void Library_ShowsItsTemplates()
    {
        var path = Write("cards.ui", """
                                     <Template name="A"><Label>a</Label></Template>
                                     <Template name="B"><Label>b</Label></Template>
                                     """);

        var drawn = Draw(Renderer(path));

        Assert.Equal(["a", "b"], Texts(drawn));
        Assert.All(drawn.Where(static d => d.Element.Tag == "Label"),
            static d => Assert.True(d.Element.SourceElement.Line > 0));
    }

    const string hud = """
                       <VisualElement name="root">
                         <Label name="title" class="big" text="Base"/>
                         <Label name="hp">10</Label>
                       </VisualElement>
                       """;

    /// <summary>A variant is its base with the named attributes replaced; without them it is the base again.</summary>
    [Fact]
    public void Variant_AppliesOverrides()
    {
        Write("hud.ui", hud, " controller=\"Base.Type\"");
        var variant = Write("red.ui", """<Override target="title" text="Red" class="small" style="width:80"/>""",
            " base=\"Assets/hud.ui\"");
        var renderer = Renderer(variant);

        var drawn = Draw(renderer);

        Assert.Equal(["Red", "10"], Texts(drawn));
        var composed = renderer.Composition;
        Assert.Equal("Base.Type", composed.Document.ControllerType);
        var title = composed.Document.Find("title")!;
        Assert.Equal(["small"], title.Classes);
        Assert.Equal("80", title.InlineStyle["width"]);
        Assert.Equal("Base", composed.BaseElementOf(title)!.Attributes["text"]);
        Assert.Equal("big", composed.BaseAttributesOf(title)["class"]);
        var overrideLine = UiDocumentAsset.LoadContent(variant).Changes![0].Line;
        Assert.Equal(overrideLine, title.SourceElement.Line);
        Assert.Equal(0, composed.Document.Find("hp")!.SourceElement.Line);
        Assert.Equal("Base", composed.Base!.Document.Find("title")!.Attributes["text"]);

        Write("red.ui", "", " base=\"Assets/hud.ui\"");
        Assert.Equal(["Base", "10"], Texts(Draw(Renderer(variant))));
    }

    /// <summary>A variant of a variant applies both, the nearer to the drawn document winning.</summary>
    [Fact]
    public void Variant_Chains()
    {
        Write("hud.ui", hud);
        Write("red.ui", """<Override target="title" text="Red"/><Override target="hp" text="20"/>""",
            " base=\"Assets/hud.ui\"");
        var dark = Write("dark.ui", """<Override target="title" text="Dark"/>""", " base=\"Assets/red.ui\"");
        var renderer = Renderer(dark);

        Assert.Equal(["Dark", "20"], Texts(Draw(renderer)));
        Assert.Equal(2, renderer.Composition.References.Count);
    }

    /// <summary>Cycles, a missing base and an unknown target are diagnostics, not failures.</summary>
    [Fact]
    public void Variant_Diagnostics()
    {
        Write("hud.ui", hud);
        Write("x.ui", "", " base=\"Assets/y.ui\"");
        var loop = Write("y.ui", "", " base=\"Assets/x.ui\"");
        var lost = Write("lost.ui", "", " base=\"Assets/none.ui\"");
        var wrong = Write("wrong.ui", """<Override target="nope" text="x"/>""", " base=\"Assets/hud.ui\"");

        Assert.Contains(Renderer(loop).Composition.Diagnostics,
            static m => m.Contains("cycle", StringComparison.Ordinal));
        Assert.Contains(Renderer(lost).Composition.Diagnostics,
            static m => m.Contains("none.ui", StringComparison.Ordinal));
        var renderer = Renderer(wrong);
        Assert.Equal(["Base", "10"], Texts(Draw(renderer)));
        Assert.Contains(renderer.Composition.Diagnostics, static m => m.Contains("nope", StringComparison.Ordinal));
    }

    /// <summary>A variant takes no elements of its own.</summary>
    [Theory]
    [InlineData("""<Label/>""")]
    [InlineData("""<Override text="x"/>""")]
    [InlineData("""<Insert into="a" after="b"><Label/></Insert>""")]
    [InlineData("""<Insert into="a"/>""")]
    [InlineData("""<Move target="a"/>""")]
    [InlineData("""<Remove/>""")]
    [InlineData("""<Override target="a" name="b"/>""")]
    public void Variant_RejectsChanges(string body) =>
        Assert.Throws<UiParseException>(() => UiXmlParser.Parse($"<UI base=\"b.ui\">{body}</UI>"));

    /// <summary>An id reference is found through meta files, so it survives a rename.</summary>
    [Fact]
    public void AssetReference_SurvivesRename()
    {
        var id = Guid.NewGuid();
        var cards = Write("cards.ui", card);
        Meta(cards, id);
        var host = Write("a.ui", $"""<Instance src="asset://{id}" template="Card" title="Id"/>""");
        Assert.Equal(["Id"], Texts(Draw(Renderer(host))));

        var moved = Path.Combine(project, "Assets", "moved.ui");
        File.Move(cards, moved);
        File.Move(cards + ".meta", moved + ".meta");

        Assert.Equal(["Id"], Texts(Draw(Renderer(host))));
    }

    /// <summary>Sheets of a template's document and of a base load below the drawn document's own.</summary>
    [Fact]
    public void StyleSheets_OrderedByPriority()
    {
        Write("cards.ui", """<Style src="cards.pss"/><Template name="Card"><Label/></Template>""");
        Write("hud.ui", """<Style src="hud.pss"/><Instance src="Assets/cards.ui" template="Card"/>""");
        var variant = Write("red.ui", """<Style src="red.pss"/>""", " base=\"Assets/hud.ui\"");

        var sheets = Renderer(variant).Composition.StyleSheets.Select(static s => s.Source);

        Assert.Equal(["cards.pss", "hud.pss", "red.pss"], sheets);
    }

    /// <summary>A document that refers to nothing is passed through, and bakes without the new fields.</summary>
    [Fact]
    public void PlainDocument_IsUntouched()
    {
        var document = UiXmlParser.Parse("""<UI><Template name="T"><Label/></Template><Instance template="T"/></UI>""");

        Assert.Same(document, UiComposition.Compose(document, null).Document);
        var json = document.ToJson();
        Assert.DoesNotContain("\"Base\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Changes\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Source\"", json, StringComparison.Ordinal);
    }

    /// <summary>The headless render resolves other documents.</summary>
    [Fact]
    public void HeadlessRender_ResolvesDocuments()
    {
        Write("cards.ui",
            """
            <Template name="Card">
              <VisualElement style="width:100; height:100; background-color:#ff0000"/>
            </Template>
            """);
        var host = Write("a.ui", """<Instance src="Assets/cards.ui" template="Card"/>""");

        using var image = SKBitmap.Decode(new UiManagerFactory().RenderPng(host, 200, 200, null, project));

        Assert.Equal(SKColors.Red, image.GetPixel(50, 50));
    }
}
