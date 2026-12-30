namespace Turian.Tests;

/// <summary>Changes of variants and instances, slots, parameter defaults and what a tool learns about them.</summary>
public sealed class UiNestingTests : IDisposable
{
    readonly string project = Path.Combine(Path.GetTempPath(), $"ui-nesting-{Guid.NewGuid():N}");

    /// <summary>Creates the throwaway project.</summary>
    public UiNestingTests() => Directory.CreateDirectory(Path.Combine(project, "Assets"));

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(project, recursive: true);

    string Write(string name, string body, string attributes = "")
    {
        var path = Path.Combine(project, "Assets", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"<UI{attributes}>{body}</UI>");
        return path;
    }

    UiRenderer Renderer(string path) => new(UiDocumentAsset.LoadContent(path))
    {
        DocumentResolver = UiDocumentResolvers.ForFiles(Path.GetDirectoryName(path)!, project),
    };

    static UiRenderer Parsed(string body) => new(UiXmlParser.Parse($"<UI>{body}</UI>"));

    static List<(UiElement Element, Rect Rect)> Draw(UiRenderer renderer)
    {
        var drawn = new List<(UiElement, Rect)>();
        renderer.ElementBoundsSink = (element, rect, _) => drawn.Add((element, rect));
        UiImageRenderer.RenderPng(renderer.Render, 400, 300);
        return [.. drawn.Skip(drawn.Count / 2)];
    }

    static string TextOf(UiElement element) => element.Attributes.GetValueOrDefault("text") ?? element.Text!;

    static string[] Texts(UiRenderer renderer) =>
        [.. Draw(renderer).Where(static d => d.Element.Tag == "Label").Select(static d => TextOf(d.Element))];

    static UiElement Label(UiRenderer renderer, string text) =>
        Draw(renderer).First(d => d.Element.Tag == "Label" && TextOf(d.Element) == text).Element;

    const string list = """
                        <VisualElement name="root">
                          <Label name="a">a</Label>
                          <Label name="b">b</Label>
                          <VisualElement name="box"/>
                        </VisualElement>
                        """;

    /// <summary>Inserts, removals and moves apply in order, later ones reaching what earlier ones added.</summary>
    [Fact]
    public void Variant_RestructuresItsBase()
    {
        Write("base.ui", list);
        var renderer = Renderer(Write("v.ui", """
                                              <Insert before="a"><Label name="first">first</Label></Insert>
                                              <Insert after="a"><Label name="after">after</Label></Insert>
                                              <Insert into="box"><Label name="in">in</Label><Label>in2</Label></Insert>
                                              <Override target="in" text="changed"/>
                                              <Remove target="b"/>
                                              <Move target="after" into="box"/>
                                              <Move target="a" before="first"/>
                                              """, " base=\"Assets/base.ui\""));

        Assert.Equal(["a", "first", "changed", "in2", "after"], Texts(renderer));
        Assert.Empty(renderer.Composition.Diagnostics);
    }

    /// <summary>A change that cannot be made is reported and the rest still applies.</summary>
    [Theory]
    [InlineData("""<Remove target="root"/>""")]
    [InlineData("""<Move target="root" into="box"/>""")]
    [InlineData("""<Move target="box" into="box"/>""")]
    [InlineData("""<Insert before="root"><Label>x</Label></Insert>""")]
    [InlineData("""<Remove target="nope"/>""")]
    [InlineData("""<Move target="a" into="nope"/>""")]
    [InlineData("""<Override target="a/b" text="x"/>""")]
    public void Variant_ReportsWhatItCannotDo(string change)
    {
        Write("base.ui", list);
        var renderer = Renderer(Write("v.ui", change + """<Override target="b" text="B"/>""",
            " base=\"Assets/base.ui\""));

        Assert.Equal(["a", "B"], Texts(renderer));
        Assert.Single(renderer.Composition.Diagnostics.Concat(renderer.TemplateDiagnostics));
    }

    const string card = """
                        <Template name="Card"><VisualElement>
                          <Label name="title">title</Label>
                          <Label name="body">body</Label>
                        </VisualElement></Template>
                        """;

    /// <summary>An instance changes its own copy of the template only.</summary>
    [Fact]
    public void Instance_ChangesItsOwnCopy()
    {
        var renderer = Parsed(card + """
                                     <VisualElement>
                                       <Instance template="Card" name="one">
                                         <Override target="title" text="One"/>
                                         <Remove target="body"/>
                                       </Instance>
                                       <Instance template="Card" name="two">
                                         <Insert before="title"><Label name="extra">extra</Label></Insert>
                                         <Move target="body" before="extra"/>
                                       </Instance>
                                       <Instance template="Card" name="three"/>
                                     </VisualElement>
                                     """);

        Assert.Equal(["One", "body", "extra", "title", "title", "body"], Texts(renderer));
        Assert.Empty(renderer.TemplateDiagnostics);
    }

    const string nested = """
                          <Template name="Card"><VisualElement>
                            <Label name="title">title</Label>
                          </VisualElement></Template>
                          <Template name="Panel"><VisualElement>
                            <Instance template="Card" name="card"><Override target="title" text="inner"/></Instance>
                          </VisualElement></Template>
                          <Template name="Page"><VisualElement>
                            <Instance template="Panel" name="panel"/>
                          </VisualElement></Template>
                          """;

    /// <summary>A target reaches through nested instances, and the outer change wins.</summary>
    [Fact]
    public void Targets_ReachThroughInstances()
    {
        var renderer = Parsed(nested + """
                                       <Instance template="Page" name="page">
                                         <Override target="panel/card/title" text="outer"/>
                                       </Instance>
                                       """);

        var title = Label(renderer, "outer");

        Assert.Equal("page", title.Host!.Name);
        Assert.Equal("page/panel/card/title", title.TargetPath);
        Assert.Equal(UiLocalChange.Overridden, title.LocalChange);
        Assert.Empty(renderer.TemplateDiagnostics);
    }

    /// <summary>A variant of a variant reaches into a template that instances another.</summary>
    [Fact]
    public void Chain_ThreeLevels()
    {
        Write("parts.ui", nested);
        Write("hud.ui", """
                        <VisualElement>
                          <Instance src="Assets/parts.ui" template="Page" name="page"/>
                        </VisualElement>
                        """);
        Write("red.ui", """
                        <Override target="page/panel/card/title" text="red"/>
                        <Insert into="page/panel/card/title"><Label>unused</Label></Insert>
                        <Insert before="page/panel/card/title"><Label name="added">added</Label></Insert>
                        """, " base=\"Assets/hud.ui\"");
        var dark = Write("dark.ui", """
                                    <Override target="page/panel/card/added" text="dark added"/>
                                    <Insert after="page/panel/card/added"><Label name="mine">mine</Label></Insert>
                                    """, " base=\"Assets/red.ui\"");
        var renderer = Renderer(dark);

        Assert.Equal(["dark added", "mine", "red"], Texts(renderer));
        var composed = renderer.Composition;
        var added = Label(renderer, "dark added");
        var mine = Label(renderer, "mine");
        var title = Label(renderer, "red");

        Assert.Equal(UiLocalChange.Overridden, added.LocalChange);
        Assert.NotNull(composed.BaseElementOf(added));
        Assert.Equal(UiLocalChange.Inserted, mine.LocalChange);
        Assert.Null(composed.BaseElementOf(mine));
        Assert.Null(mine.WrittenIn);
        Assert.Equal(UiLocalChange.None, title.LocalChange);
        Assert.NotNull(composed.BaseElementOf(title));
        Assert.Equal("parts.ui", Path.GetFileName(title.WrittenIn!.Path));
        Assert.Equal("page/panel/card/title", title.TargetPath);
        Assert.Empty(renderer.TemplateDiagnostics);
    }

    /// <summary>The base values are those without the drawn document's overrides, parameters filled in.</summary>
    [Fact]
    public void BaseAttributes_LeaveOutTheDrawnOverrides()
    {
        var instance = Parsed("""
                              <Template name="T">
                                <VisualElement><Label name="l" text="$word"/></VisualElement>
                              </Template>
                              <Instance template="T" word="given"><Override target="l" text="mine"/></Instance>
                              """);
        var expanded = Label(instance, "mine");

        Assert.Equal("given", instance.Composition.BaseAttributesOf(expanded)["text"]);

        Write("base.ui", """
                         <VisualElement><Label name="a" text="base"/><Label name="b" text="base"/></VisualElement>
                         """);
        Write("mid.ui", """<Override target="a" text="mid"/>""", " base=\"Assets/base.ui\"");
        var variant = Renderer(Write("top.ui", """<Override target="a" text="top"/>""", " base=\"Assets/mid.ui\""));
        var composed = variant.Composition;

        Assert.Equal("mid", composed.BaseAttributesOf(Label(variant, "top"))["text"]);
        Assert.Equal("base", composed.BaseAttributesOf(Label(variant, "base"))["text"]);
    }

    /// <summary>Content fills its slot, a slot without content shows its fallback.</summary>
    [Fact]
    public void Slots_TakeContentOrFallback()
    {
        var renderer = Parsed("""
                              <Template name="Frame"><VisualElement>
                                <Slot name="head"><Label>no head</Label></Slot>
                                <Slot/>
                                <Slot name="foot"><Label>no foot</Label></Slot>
                              </VisualElement></Template>
                              <Instance template="Frame" name="frame">
                                <Label name="x">x</Label>
                                <Label slot="foot">bye</Label>
                                <Label>y</Label>
                              </Instance>
                              """);

        Assert.Equal(["no head", "x", "y", "bye"], Texts(renderer));
        var content = Label(renderer, "x");
        Assert.Null(content.Host);
        Assert.Null(content.WrittenIn);
        Assert.Empty(renderer.TemplateDiagnostics);
    }

    /// <summary>Content with no slot to go to is reported, and a slot can hand content to an inner instance.</summary>
    [Fact]
    public void Slots_PassOnAndReport()
    {
        var renderer = Parsed("""
                              <Template name="Inner"><VisualElement>
                                <Label>[</Label><Slot name="in"><Label>empty</Label></Slot><Label>]</Label>
                              </VisualElement></Template>
                              <Template name="Outer"><VisualElement>
                                <Instance template="Inner"><Slot name="mid" slot="in"/></Instance>
                              </VisualElement></Template>
                              <VisualElement>
                                <Instance template="Outer"><Label slot="mid">given</Label></Instance>
                                <Instance template="Outer"><Label slot="nowhere">lost</Label></Instance>
                              </VisualElement>
                              """);

        Assert.Equal(["[", "given", "]", "[", "empty", "]"], Texts(renderer));
        Assert.Contains("nowhere", Assert.Single(renderer.TemplateDiagnostics), StringComparison.Ordinal);
    }

    /// <summary>A name may occur in the content and in the template under one parent.</summary>
    [Fact]
    public void Slots_ContentNamedLikeTheTemplate()
    {
        var renderer = Parsed("""
                              <Template name="T"><VisualElement>
                                <VisualElement name="same"/><Slot/>
                              </VisualElement></Template>
                              <Instance template="T">
                                <VisualElement name="same"><Label>ok</Label></VisualElement>
                              </Instance>
                              """);

        Assert.Equal(["ok"], Texts(renderer));
    }

    /// <summary>Defaults fill what is left out, names match whole and values may hold XML characters.</summary>
    [Fact]
    public void Parameters_DefaultsWholeNamesAndEscaping()
    {
        var renderer = Parsed("""
                              <Template name="Card" title="Untitled" a="A">
                                <VisualElement>
                                  <Label text="$title"/><Label text="$a-$ab"/><Label text="$gone $gone"/>
                                </VisualElement>
                              </Template>
                              <VisualElement>
                                <Instance template="Card" ab="AB"/>
                                <Instance template="Card" title="a &amp; b &lt; &quot;c&quot;" ab="2"/>
                              </VisualElement>
                              """);

        Assert.Equal(["Untitled", "A-AB", "$gone $gone", "a & b < \"c\"", "A-2", "$gone $gone"], Texts(renderer));
        Assert.Contains("$gone", Assert.Single(renderer.TemplateDiagnostics), StringComparison.Ordinal);
        var template = UiXmlParser.Parse("""<UI><Template name="T" x="1"><Slot name="s"/></Template></UI>""")
            .Templates["T"];
        Assert.Equal("1", template.Defaults["x"]);
        Assert.Equal(["s"], template.Slots);
    }

    /// <summary>The expansion an instance was drawn from holds substituted parameters, at every level.</summary>
    [Fact]
    public void ExpansionOf_IsWhatTheSinksReport()
    {
        var renderer = Parsed("""
                              <Template name="Leaf"><Label>$text</Label></Template>
                              <Template name="Mid" word="hi">
                                <VisualElement><Instance template="Leaf" name="leaf" text="$word"/></VisualElement>
                              </Template>
                              <Instance template="Mid" name="mid"/>
                              """);
        var label = Label(renderer, "hi");

        var mid = renderer.ExpansionOf(renderer.Composition.Document.Root)!;
        var inner = Assert.Single(mid.Children);

        Assert.Equal("hi", inner.Instance!.Parameters["text"]);
        Assert.Same(label, renderer.ExpansionOf(inner));
        Assert.Null(renderer.ExpansionOf(label));
    }

    /// <summary>A document of templates alone draws all of them, with the defaults of their parameters.</summary>
    [Fact]
    public void Library_ShowsItsTemplatesWithTheirDefaults()
    {
        var document = UiXmlParser.Parse("""
            <UI>
              <Template name="A" title="Untitled"><Label name="a" text="$title" /></Template>
              <Template name="B"><Label name="b" text="$title" /></Template>
            </UI>
            """);

        Assert.Equal(["Untitled", "$title"], document.Root.Children.Select(static e => e.Attributes["text"]));
        Assert.Equal([2, 3], document.Root.Children.Select(static e => e.Line));
    }

    /// <summary>A template shown alone keeps the positions of its source and draws fallbacks.</summary>
    [Fact]
    public void ShowTemplate_DrawsTheBodyInPlace()
    {
        var document = UiXmlParser.Parse("""
                                         <UI>
                                           <Style src="a.pss"/>
                                           <Template name="T" a="A">
                                             <VisualElement>
                                               <Label text="$a"/><Label text="$b"/><Label text="$c"/>
                                               <Slot><Label text="fallback"/></Slot>
                                             </VisualElement>
                                           </Template>
                                           <Label/>
                                         </UI>
                                         """);

        var shown = document.ShowTemplate("T", new Dictionary<string, string> { ["b"] = "B" })!;
        var renderer = new UiRenderer(shown);

        Assert.Equal(["A", "B", "$c", "fallback"], Texts(renderer));
        Assert.Equal(["a.pss"], shown.StyleSheets);
        var written = document.Templates["T"].Root.DescendantsAndSelf().Select(static e => (e.Line, e.Column));
        Assert.Equal(written,
            shown.Root.DescendantsAndSelf().Select(static e => (e.SourceElement.Line, e.SourceElement.Column)));
        Assert.All(shown.Root.DescendantsAndSelf(), static e => Assert.Null(e.Host));
        Assert.Null(document.ShowTemplate("None"));
    }

    /// <summary>A template that puts itself into its own copy ends.</summary>
    [Fact]
    public void Recursion_ThroughChangesEnds()
    {
        var renderer = Parsed("""
                              <Template name="T"><VisualElement>
                                <Instance template="U"><Insert into="box"><Instance template="T"/></Insert></Instance>
                              </VisualElement></Template>
                              <Template name="U"><VisualElement name="box"/></Template>
                              <Instance template="T"/>
                              """);

        Draw(renderer);

        Assert.Contains("recursive", Assert.Single(renderer.TemplateDiagnostics), StringComparison.Ordinal);
    }

    /// <summary>A template document's sheets style only its templates, below the drawn document's.</summary>
    [Fact]
    public void StyleSheets_StayWithTheirTemplates()
    {
        File.WriteAllText(Path.Combine(project, "Assets", "cards.pss"),
            ".box { width = 100; height = 20; }\n.wide { width = 120; height = 20; }");
        File.WriteAllText(Path.Combine(project, "Assets", "host.pss"), ".wide { width = 60; }");
        Write("cards.ui", """
                          <Style src="cards.pss"/>
                          <Template name="Card"><VisualElement>
                            <VisualElement name="in" class="box"/><VisualElement name="top" class="wide"/><Slot/>
                          </VisualElement></Template>
                          """);
        var renderer = Renderer(Write("a.ui", """
                                              <Style src="host.pss"/>
                                              <VisualElement>
                                                <Instance src="Assets/cards.ui" template="Card">
                                                  <VisualElement name="content" class="box"/>
                                                </Instance>
                                                <VisualElement name="out" class="box"/>
                                              </VisualElement>
                                              """));
        foreach (var reference in renderer.Composition.StyleSheets)
        {
            renderer.AddStyleSheet(reference, UiStyleSheetAsset.LoadContent(
                Path.Combine(project, "Assets", reference.Source)));
        }

        var widths = Draw(renderer).Where(static d => d.Element.Name is not null)
            .ToDictionary(static d => d.Element.Name!, static d => d.Rect.W);

        Assert.Equal(100f, widths["in"], 0.5f);
        Assert.Equal(60f, widths["top"], 0.5f);
        Assert.NotInRange(widths["content"], 99.5f, 100.5f);
        Assert.NotInRange(widths["out"], 99.5f, 100.5f);
    }

    /// <summary>A relative image path means the file beside the document that wrote it.</summary>
    [Fact]
    public void Paths_ResolveBesideTheirWriter()
    {
        var folder = Path.Combine(project, "Assets", "lib");
        Directory.CreateDirectory(folder);
        foreach (var file in new[] { "own.png", "base.png", "over.png" })
        {
            File.WriteAllText(Path.Combine(folder, file), "");
        }

        Write("lib/cards.ui", """
                              <Template name="Card" icon="own.png"><VisualElement>
                                <Image src="$icon" style="width:8; height:8"/>
                              </VisualElement></Template>
                              """);
        Write("lib/base.ui", """<Image name="b" src="base.png" style="width:8; height:8"/>""");
        var asked = new List<string>();
        var renderer = Renderer(Write("a.ui", """
                                              <VisualElement>
                                                <Instance src="Assets/lib/cards.ui" template="Card"/>
                                                <Instance src="Assets/lib/cards.ui" template="Card" icon="own.png"/>
                                              </VisualElement>
                                              """));
        var variant = Renderer(Write("v.ui", "", " base=\"Assets/lib/base.ui\""));
        var overridden = Renderer(Write("w.ui", """<Override target="b" src="over.png"/>""",
            " base=\"Assets/lib/base.ui\""));
        foreach (var each in new[] { renderer, variant, overridden })
        {
            each.ImageResolver = src =>
            {
                asked.Add(src);
                return null;
            };
            Draw(each);
        }

        Assert.Equal(
            [Path.Combine(folder, "base.png"), Path.Combine(folder, "own.png"), "over.png", "own.png"],
            asked.Distinct().Order(StringComparer.Ordinal));
    }

    /// <summary>Changes, content, defaults and slots survive the baked JSON.</summary>
    [Fact]
    public void Json_RoundTrips()
    {
        var source = """
                     <UI>
                       <Template name="T" a="1"><VisualElement name="root"><Slot/></VisualElement></Template>
                       <Instance template="T">
                         <Insert into="root"><Label name="in">in $a</Label></Insert>
                         <Override target="in" text="over"/>
                         <Move target="in" into="root"/>
                         <Label>content</Label>
                       </Instance>
                     </UI>
                     """;

        var loaded = UiDocument.FromJson(UiXmlParser.Parse(source).ToJson());

        Assert.Equal(["content", "over"], Texts(new UiRenderer(loaded)));
        var variant = UiDocument.FromJson(UiXmlParser.Parse(
            """<UI base="b.ui"><Remove target="x"/><Insert after="y"><Label/></Insert></UI>""").ToJson());
        Assert.Equal([UiChangeKind.Remove, UiChangeKind.Insert], variant.Changes!.Select(static c => c.Kind));
        Assert.Equal(UiChangePlace.After, variant.Changes![1].Place);
    }
}
