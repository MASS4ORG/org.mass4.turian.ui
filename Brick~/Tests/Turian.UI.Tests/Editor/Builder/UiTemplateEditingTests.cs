namespace Turian.Tests;

/// <summary>Sharing templates between documents, opening them for editing, and variants of a document.</summary>
public sealed class UiTemplateEditingTests : IDisposable
{
    const string Library = """
        <UI>
          <Template name="Card">
            <VisualElement name="card" style="width: 200px; height: 80px">
              <Label name="caption" text="$title" style="width: 100px; height: 20px" />
              <Instance template="Badge" />
            </VisualElement>
          </Template>
          <Template name="Badge"><VisualElement name="badge" style="width: 40px; height: 20px" /></Template>
        </UI>
        """;

    const string Base = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Label name="title" text="Hello" style="width: 100px; height: 20px" />
            <Button name="go" text="Go" style="width: 120px; height: 40px" />
            <Label text="nameless" style="width: 100px; height: 20px" />
          </VisualElement>
        </UI>
        """;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    static string InstanceOf(Asset asset, string template) =>
        $"""
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Instance src="asset://{asset.Id:D}" template="{template}" title="Shop" />
          </VisualElement>
        </UI>
        """;

    static UiNodeId Tagged(UiWorkspaceDocument document, string tag) =>
        document.Session.Tree.Elements.First(element => element.LocalName == tag).Id;

    UiWorkspaceDocument Active => (UiWorkspaceDocument)project.Workspace.Active!.Document!;

    (AssetWrapper Tab, UiWorkspaceDocument Document, string BasePath) OpenVariant(string overrides = "")
    {
        var (path, asset) = project.Write("base.ui", Base);
        var (tab, document, _) = project.Open("skin.ui", $"<UI base=\"asset://{asset.Id:D}\">\n{overrides}</UI>\n");
        return (tab, document, path);
    }

    static UiOutlineNode Node(UiWorkspaceDocument document, string name) =>
        document.Outline.Nodes.Single(node => node.Drawn?.Name == name);

    static UiInheritedElement Inherited(UiWorkspaceDocument document, string name) => Node(document, name).Inherited!;

    static UiInspectorPropertyView Row(UiWorkspaceDocument document, UiNodeId id, string row) => new(
        new UiInspectorModel().Describe(document.SubjectOf(id))!.Properties.Single(property => property.Id == row));

    // The accessors of one Inspector row.
    sealed record UiInspectorPropertyView(InspectorProperty Property)
    {
        public object? Value
        {
            get => Property.Get();
            set => Property.Set(value);
        }
    }

    /// <summary>The palette offers the templates of other documents, and inserts them by asset id.</summary>
    [Fact]
    public void ThePaletteOffersTheTemplatesOfOtherDocuments()
    {
        var (_, library) = project.Write("library.ui", Library);
        var (tab, document, _) = project.Open("a.ui");
        var panel = new UiPalettePanel(project.Workspace, document.Id);
        document.Select([document.Session.Tree.Named("root")]);

        var entry = new UiPaletteModel(document.Session.Tree, document.SharedTemplates).Entries
            .Single(static e => e is { Name: "Card", Source: not null });
        Assert.Equal("Project Templates", entry.Category);
        UiPaletteModel.Insert(document.Session, entry, document.Session.Tree.SlotIn("root", 0));
        document.BeginFrame();
        driver.Draw(panel);

        Assert.Matches($"<Instance id=\"[0-9a-f-]{{36}}\" src=\"asset://{library.Id:D}\" template=\"Card\" />",
            document.Session.Source);
        Assert.NotEmpty(document.Preview.RectsOf(Tagged(document, "Instance")));
        Assert.Equal("Template 'Card' has no value for $title", Assert.Single(document.Diagnostics).Text);
        tab.History.Undo();
        Assert.Equal(UiDocumentProject.Source, document.Session.Source);
    }

    /// <summary>A document finds the templates it uses after their file was renamed and moved.</summary>
    [Fact]
    public void ReferencesSurviveARenameAndAMove()
    {
        var (path, library) = project.Write("library.ui", Library);
        var (_, document, _) = project.Open("a.ui", InstanceOf(library, "Card"));
        var source = document.Session.Source;
        var moved = Path.Combine(Path.GetDirectoryName(path)!, "Shared", "cards.ui");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(path, moved);
        File.Move(path + ".meta", moved + ".meta");

        document.Preview.SheetPollInterval = TimeSpan.Zero;
        document.BeginFrame();

        Assert.NotEmpty(document.Preview.RectsOf(Tagged(document, "Instance")));
        Assert.Empty(document.Diagnostics);
        Assert.Equal(source, document.Session.Source);
        Assert.True(document.OpenTemplate(Tagged(document, "Instance")));
        Assert.Equal(moved, Active.SourcePath);
    }

    /// <summary>An instance lists the parameters of its template, and a value typed there is drawn.</summary>
    [Fact]
    public void AnInstanceShowsTheParametersOfItsTemplate()
    {
        var (_, library) = project.Write("library.ui", Library);
        var (_, document, _) = project.Open("a.ui", InstanceOf(library, "Card").Replace(" title=\"Shop\"", string.Empty));
        var instance = Tagged(document, "Instance");

        var row = Row(document, instance, "title");
        Assert.Equal(string.Empty, row.Value);
        row.Value = "Shop";

        Assert.Equal("Shop", document.Session.Tree.Find(instance)!.Attribute("title")!.Value);
    }

    /// <summary>Extracting moves the element into a template and draws the same thing, as one step.</summary>
    [Fact]
    public void ExtractingATemplateKeepsWhatIsDrawn()
    {
        var (tab, document, _) = project.Open("a.ui", Base);
        var go = document.Session.Tree.Named("go");
        var before = document.Preview.RectsOf(go)[0];

        var instance = document.Session.ExtractTemplate(go);
        document.BeginFrame();

        Assert.Equal([instance!.Value], document.Session.Selection);
        Assert.Contains("<Template name=\"Go\">", document.Session.Source);
        Assert.Matches("<Instance id=\"[0-9a-f-]{36}\" template=\"Go\" />", document.Session.Source);
        Assert.Equal("Template", ((UiSourceElement)document.Session.Tree.Find(go)!.Parent!).LocalName);
        Assert.Equal(before, document.Preview.RectsOf(instance.Value)[0]);
        Assert.Empty(document.Diagnostics);
        tab.History.Undo();
        Assert.Equal(Base, document.Session.Source);
        Assert.False(tab.History.CanUndo);

        Assert.False(document.Session.CanExtractTemplate(document.Session.Tree.Root!.Id));
    }

    /// <summary>
    /// Opening an instance goes to the template it draws, in the document that declares it, one level at a time; edits
    /// are saved there, and the breadcrumb leads back.
    /// </summary>
    [Fact]
    public void OpeningNestedTemplatesEditsTheDocumentThatDeclaresThem()
    {
        var (path, library) = project.Write("library.ui", Library);
        var (_, first, _) = project.Open("a.ui", InstanceOf(library, "Card"));
        var canvas = new UiCanvasPanel(project.Workspace, first.Id);
        driver.Draw(canvas);
        driver.Draw(canvas);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / first.Preview.LayoutWidth;
        var rect = first.Preview.RectsOf(Tagged(first, "Instance"))[0];
        var over = new Vector2(surface.X + ((rect.X + (rect.W * 0.8f)) * scale), surface.Y + ((rect.Y + (rect.H * 0.8f)) * scale));

        driver.Click(canvas, over);
        driver.Click(canvas, over);

        var second = Active;
        Assert.Equal(path, second.SourcePath);
        Assert.Equal("Card", second.ShownTitle);
        Assert.Equal(["a"], second.Trail.Select(static step => step.Title));
        second.BeginFrame();
        Assert.NotEmpty(second.Preview.RectsOf(second.Session.Tree.Named("card")));
        Assert.Equal(["Template #Card", "VisualElement #card", "Label #caption", "Instance (Badge)", "VisualElement #badge"],
            second.Hierarchy.Rows.Select(static row => row.Label));

        Assert.True(second.OpenTemplate(Tagged(second, "Instance")));
        second.BeginFrame();
        Assert.Equal("Badge", second.ShownTitle);
        Assert.Equal(["a", "Card"], second.Trail.Select(static step => step.Title));
        var badge = second.Session.Tree.Named("badge");
        Assert.Equal([badge], second.Session.Selection);
        second.Session.SetStyleDeclaration(badge, "width", "90px");
        Assert.Equal(DocumentSaveResult.Saved, project.Workspace.Save(project.Workspace.Find(second.Id)!));
        Assert.Contains("width: 90px", File.ReadAllText(path));

        var trail = new UiCanvasPanel(project.Workspace, second.Id);
        driver.Draw(trail);
        driver.Click(trail, "ui/canvas/trail/1");
        Assert.Equal("Card", second.ShownTitle);
        driver.Click(trail, "ui/canvas/trail/0");
        Assert.Same(first, Active);
        Assert.Null(first.OpenedTemplate);

        first.Preview.SheetPollInterval = TimeSpan.Zero;
        var renders = first.Preview.RenderCount;
        first.BeginFrame();
        Assert.True(first.Preview.RenderCount > renders);
    }

    /// <summary>Removing the template that is open shows the document again.</summary>
    [Fact]
    public void AnOpenTemplateThatIsRemovedClosesItself()
    {
        var (_, document, _) = project.Open("a.ui", Base);
        var instance = document.Session.ExtractTemplate(document.Session.Tree.Named("go"))!.Value;
        document.BeginFrame();
        Assert.True(document.OpenTemplate(instance));

        document.Session.Undo();
        document.BeginFrame();

        Assert.Null(document.OpenedTemplate);
        Assert.Empty(document.Trail);
        Assert.NotEmpty(document.Preview.RectsOf(document.Session.Tree.Named("go")));
    }

    /// <summary>A variant refers to its base by asset id, draws it, and writes only what it changes.</summary>
    [Fact]
    public void AVariantHoldsOnlyOverrides()
    {
        var (tab, document, _) = project.Open("a.ui", Base);
        var path = document.CreateVariant()!;
        document.BeginFrame();
        var variant = Active;
        variant.BeginFrame();

        Assert.Equal(path, variant.SourcePath);
        Assert.Equal("a Variant", variant.Title);
        Assert.Contains($"base=\"asset://{tab.Id}\"", variant.Session.Source);
        Assert.Equal(5, variant.Hierarchy.Rows.Count + 1);
        Assert.Empty(variant.Diagnostics);
        var untouched = variant.Session.Source;

        var title = Inherited(variant, "title");
        variant.Select([title.Id]);
        Assert.Equal([title.Id], variant.Session.Selection);
        var text = Row(variant, title.Id, "text");
        Assert.Equal("Hello", text.Value);
        Assert.False(text.Property.IsSet!());
        text.Value = "Hi";
        text.Value = "Hi there";
        variant.BeginFrame();

        Assert.Contains("<Override target=\"title\" text=\"Hi there\" />", variant.Session.Source);
        Assert.Equal("Hi there", variant.Preview.Composition!.Document.Find("title")!.Attributes["text"]);
        Assert.True(text.Property.IsSet!());
        Assert.Equal([title.Id], variant.Session.Selection);

        text.Property.Reset!();
        variant.BeginFrame();
        Assert.Equal(untouched, variant.Session.Source);
        Assert.Equal("Hello", text.Value);
    }

    /// <summary>
    /// A style row of a variant keeps the base's other declarations, and its reset takes back only its own.
    /// </summary>
    [Fact]
    public void AVariantOverridesOneStyleDeclaration()
    {
        var (tab, document, _) = OpenVariant();
        var go = Inherited(document, "go");
        var before = document.Preview.RectsOf(go.Id)[0];
        var width = Row(document, go.Id, "style.width");

        width.Value = "300px";
        document.BeginFrame();

        Assert.True(width.Property.IsSet!());
        Assert.False(Row(document, go.Id, "style.height").Property.IsSet!());
        var after = document.Preview.RectsOf(go.Id)[0];
        Assert.Equal((300f, before.H), (after.W, after.H));

        width.Property.Reset!();
        Assert.DoesNotContain("Override", document.Session.Source);
        tab.History.Undo();
        document.BeginFrame();
        Assert.Contains("width: 300px", document.Session.Source);
        Assert.True(document.Session.RevertInherited([Inherited(document, "go")]));
        Assert.DoesNotContain("Override", document.Session.Source);
    }

    /// <summary>
    /// A variant adds, moves and takes out elements without touching its base, each as one undo step, and only what no
    /// change can name stays as it is.
    /// </summary>
    [Fact]
    public void AVariantChangesTheStructure()
    {
        var (tab, document, basePath) = OpenVariant();
        var untouched = document.Session.Source;
        string Order() => string.Join(' ', Node(document, "root").Children.Select(static node => node.Drawn!.Name ?? "-"));

        Assert.True(document.Session.MoveTo([Node(document, "go")], new UiOutlineSlot(Node(document, "root"), 0)));
        document.BeginFrame();
        Assert.Equal("go title -", Order());
        var added = Assert.Single(document.Session.InsertAt(new UiOutlineSlot(Node(document, "root"), 1),
            "<Label name=\"price\" text=\"5\" style=\"width: 30px; height: 20px\" />"));
        document.BeginFrame();
        Assert.Equal("go price title -", Order());
        Assert.Equal([added], document.Session.Selection);
        Assert.NotEmpty(document.Preview.RectsOf(added));
        Assert.NotNull(Node(document, "price").Source);

        Assert.True(document.Session.Delete([Node(document, "title")]));
        document.BeginFrame();
        Assert.Equal("go price -", Order());
        Assert.Empty(document.Diagnostics);
        Assert.True(document.Session.HasRemoved(document.Session.Tree.Root!.Id));
        Assert.True(document.Session.RestoreRemoved(document.Session.Tree.Root!.Id));
        document.BeginFrame();
        Assert.Equal("go price title -", Order());

        var nameless = Node(document, "root").Children[^1];
        Assert.True(Row(document, nameless.Id, "text").Property.IsReadOnly);
        Assert.False(document.Session.Delete([nameless]));
        Assert.False(document.Session.Delete([Node(document, "root")]));
        Assert.True(Row(document, Node(document, "go").Id, "name").Property.IsReadOnly);

        Assert.True(document.Session.Delete([Node(document, "price")]));
        Assert.DoesNotContain("Insert", document.Session.Source);
        Assert.True(document.Session.RevertInherited([Inherited(document, "go")]));
        document.BeginFrame();
        Assert.Equal("title go -", Order());
        while (tab.History.CanUndo)
        {
            tab.History.Undo();
        }

        Assert.Equal(untouched, document.Session.Source);
        Assert.Equal(Base, File.ReadAllText(basePath));
        Assert.True(document.OpenBase());
        Assert.Equal(["skin"], Active.Trail.Select(static step => step.Title));
    }

    /// <summary>The palette and the hierarchy act on a variant as on any other document.</summary>
    [Fact]
    public void ThePanelsEditAVariant()
    {
        var (_, document, _) = OpenVariant();
        var palette = new UiPalettePanel(project.Workspace, document.Id);
        var hierarchy = new UiHierarchyPanel(project.Workspace, document.Id);
        Assert.Equal(Node(document, "root").Id, document.InsertTarget);

        driver.Click(palette, "ui/palette/entry/Input/Button");
        document.BeginFrame();
        Assert.Contains("<Insert into=\"root\">", document.Session.Source);
        Assert.Equal("Button", Node(document, "root").Children[^1].Source!.LocalName);

        document.Select([Node(document, "title").Id]);
        driver.Draw(hierarchy);
        Assert.True(hierarchy.CanDelete);
        document.Select([Node(document, "root").Id]);
        driver.Draw(hierarchy);
        Assert.False(hierarchy.CanDelete);
    }

    /// <summary>
    /// One instance changes the template's content for itself: the other keeps what the template says, and so does the
    /// template.
    /// </summary>
    [Fact]
    public void AnInstanceChangesItsOwnContentOnly()
    {
        var (_, document, _) = project.Open("a.ui", """
            <UI>
              <Template name="Card">
                <VisualElement name="card"><Label name="caption" text="$title" /><Button name="buy" text="Buy" /></VisualElement>
              </Template>
              <VisualElement name="root">
                <Instance name="one" template="Card" title="One" />
                <Instance name="two" template="Card" title="Two" />
              </VisualElement>
            </UI>
            """);
        string Template() => document.Session.Source[..document.Session.Source.IndexOf("</Template>", StringComparison.Ordinal)];
        var template = Template();
        UiOutlineNode In(string instance, string name) =>
            Node(document, instance).Subtree().Single(node => node.Drawn?.Name == name && node.Inherited is not null);
        string Content(string instance) => string.Join(' ', In(instance, "card").Children.Select(static n => n.Drawn!.Name));

        var caption = Row(document, In("one", "caption").Id, "text");
        Assert.Equal("One", caption.Value);
        caption.Value = "First";
        document.BeginFrame();
        Assert.Contains("<Override target=\"caption\" text=\"First\" />", document.Session.Source);
        Assert.Equal(["First", "Two"],
            [In("one", "caption").Drawn!.Attributes["text"], In("two", "caption").Drawn!.Attributes["text"]]);

        Assert.True(document.Session.MoveTo([In("one", "buy")], new UiOutlineSlot(In("one", "card"), 0)));
        document.BeginFrame();
        Assert.Equal(("buy caption", "caption buy"), (Content("one"), Content("two")));
        Assert.True(document.Session.Delete([In("two", "buy")]));
        document.BeginFrame();
        Assert.Equal(("buy caption", "caption"), (Content("one"), Content("two")));
        Assert.False(document.Session.MoveTo([In("one", "buy")], new UiOutlineSlot(In("two", "card"), 0)));
        Assert.Equal(template, Template());
        Assert.Empty(document.Diagnostics);
    }

    /// <summary>
    /// A template with a slot takes content from its instances, and one without refuses it with a reason.
    /// </summary>
    [Fact]
    public void AnInstanceTakesContentWhereItsTemplateHasASlot()
    {
        var (_, document, _) = project.Open("a.ui", """
            <UI>
              <Template name="Frame"><VisualElement name="frame"><Slot /></VisualElement></Template>
              <Template name="Plain"><VisualElement name="plain" /></Template>
              <VisualElement name="root">
                <Instance name="open" template="Frame" />
                <Instance name="closed" template="Plain" />
              </VisualElement>
            </UI>
            """);
        var palette = new UiPalettePanel(project.Workspace, document.Id);
        document.Select([document.Session.Tree.Named("open")]);
        driver.Click(palette, "ui/palette/entry/Input/Button");
        document.BeginFrame();

        var button = Assert.Single(document.Session.Tree.Find(document.Session.Tree.Named("open"))!.Elements);
        Assert.Equal("Button", button.LocalName);
        Assert.NotEmpty(document.Preview.RectsOf(button.Id));
        Assert.Contains(UiPaletteEntries(document), static entry => entry.Name == "Slot");

        // Without a slot, or on any other element without room, a click inserts beside it.
        var closed = document.Session.Tree.Named("closed");
        document.Select([closed]);
        driver.Click(palette, "ui/palette/entry/Input/Button");
        document.BeginFrame();
        Assert.Empty(document.Session.Tree.Find(closed)!.Elements);
        Assert.Equal("Button", Node(document, "root").Children[^1].Tag);
        driver.Click(palette, "ui/palette/entry/Input/Toggle");
        document.BeginFrame();
        Assert.Equal(["Instance", "Instance", "Button", "Toggle"],
            Node(document, "root").Children.Select(static node => node.Tag));
    }

    static IReadOnlyList<UiPaletteEntry> UiPaletteEntries(UiWorkspaceDocument document) =>
        new UiPaletteModel(document.Session.Tree, document.SharedTemplates).Entries;

    /// <summary>
    /// A template opened from an instance shows that instance's parameters and the sheets around it; opened from the
    /// hierarchy it shows its own defaults.
    /// </summary>
    [Fact]
    public void AnOpenedTemplateKeepsTheContextOfItsInstance()
    {
        File.WriteAllText(Path.Combine(project.Root, "Assets", "theme.pss"), ".wide { width = 222px; }");
        var (_, library) = project.Write("library.ui", """
            <UI>
              <Template name="Tag" title="Default">
                <Label name="tag" class="wide" text="$title" style="height: 20px" />
              </Template>
            </UI>
            """);
        var (_, first, _) = project.Open("a.ui", $"""
            <UI>
              <Style src="theme.pss" />
              <VisualElement name="root"><Instance src="asset://{library.Id:D}" template="Tag" title="Shop" /></VisualElement>
            </UI>
            """);

        Assert.True(first.OpenTemplate(Tagged(first, "Instance")));
        var opened = Active;
        opened.BeginFrame();
        Assert.Equal("Shop", Node(opened, "tag").Drawn!.Attributes["text"]);
        Assert.Equal(222f, opened.Preview.RectsOf(opened.Session.Tree.Named("tag"))[0].W);

        opened.GoBack(0);
        var (_, alone, _) = project.Open("alone.ui", File.ReadAllText(Path.Combine(project.Root, "Assets", "library.ui")));
        Assert.True(alone.OpenTemplate(Tagged(alone, "Template")));
        alone.BeginFrame();
        Assert.Equal("Default", Node(alone, "tag").Drawn!.Attributes["text"]);
    }

    /// <summary>
    /// Two quick clicks on different elements select each of them; only two on the same one open a template.
    /// </summary>
    [Fact]
    public void ClicksOnDifferentElementsOpenNothing()
    {
        var (_, library) = project.Write("library.ui", Library);
        var (_, document, _) = project.Open("a.ui", InstanceOf(library, "Card")
            .Replace("  <Instance", "  <Label name=\"above\" text=\"x\" style=\"width: 200px; height: 60px\" />\n    <Instance"));
        var canvas = new UiCanvasPanel(project.Workspace, document.Id);
        driver.Draw(canvas);
        driver.Draw(canvas);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / document.Preview.LayoutWidth;
        Vector2 Over(UiNodeId id)
        {
            var rect = document.Preview.RectsOf(id)[0];
            return new Vector2(surface.X + ((rect.X + (rect.W * 0.8f)) * scale), surface.Y + ((rect.Y + (rect.H * 0.8f)) * scale));
        }

        driver.Click(canvas, Over(document.Session.Tree.Named("above")));
        driver.Click(canvas, Over(Tagged(document, "Instance")));

        Assert.Same(document, Active);
        Assert.Equal([Tagged(document, "Instance")], document.Session.Selection);
    }

    /// <summary>The canvas selects inherited elements, and the base's edits reach the variant once saved.</summary>
    [Fact]
    public void TheCanvasSelectsInheritedElementsAndFollowsTheBase()
    {
        var (_, document, basePath) = OpenVariant();
        var canvas = new UiCanvasPanel(project.Workspace, document.Id);
        driver.Draw(canvas);
        driver.Draw(canvas);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / document.Preview.LayoutWidth;
        var rect = document.Preview.RectsOf(Inherited(document, "go").Id)[0];

        driver.Click(canvas, new Vector2(surface.X + ((rect.X + (rect.W / 2)) * scale), surface.Y + ((rect.Y + (rect.H / 2)) * scale)));
        Assert.Equal([Inherited(document, "go").Id], document.Session.Selection);

        File.WriteAllText(basePath, Base.Replace("height: 40px", "height: 90px"));
        document.Preview.SheetPollInterval = TimeSpan.Zero;
        document.BeginFrame();
        Assert.Equal(90f, document.Preview.RectsOf(Inherited(document, "go").Id)[0].H);
    }

    /// <summary>
    /// A style row shows what a sheet sets, without counting as set, until the element says something itself.
    /// </summary>
    [Fact]
    public void StyleRowsShowWhatTheSheetsSet()
    {
        File.WriteAllText(Path.Combine(project.Root, "Assets", "theme.pss"),
            ".card { padding = 24; flex-direction = row; background-color = #ff0000; }");
        var (_, document, _) = project.Open("a.ui", """
            <UI><Style src="theme.pss" /><VisualElement name="root" class="card" style="width: 100px; height: 50px" /></UI>
            """);
        var root = document.Session.Tree.Named("root");
        var source = document.Session.Source;

        var padding = Row(document, root, "style.padding");
        Assert.Equal(("24", false), (padding.Value, padding.Property.IsSet!()));
        Assert.Equal(UiStyleDirection.Row, Row(document, root, "style.flex-direction").Value);
        Assert.Equal(new Color32(255, 0, 0, 255), Row(document, root, "style.background-color").Value);
        padding.Value = "24";
        Assert.Equal(source, document.Session.Source);

        padding.Value = "8";
        document.BeginFrame();
        Assert.Equal(("8", true), (padding.Value, padding.Property.IsSet!()));
        padding.Property.Reset!();
        document.BeginFrame();
        Assert.Equal(("24", source), (padding.Value, document.Session.Source));
    }

    /// <summary>The style rows of an ordinary element edit single declarations with the editor of their type.</summary>
    [Fact]
    public void StyleRowsEditSingleDeclarations()
    {
        var (tab, document, _) = project.Open("a.ui", Base);
        var go = document.Session.Tree.Named("go");
        var properties = new UiInspectorModel().Describe(document.SubjectOf(go))!.Properties;
        Assert.Equal(["Position", "Size", "Layout", "Spacing", "Text and Background"],
            properties.Select(static p => p.Category).Where(static c => c.Length > 0).Distinct());
        string? Written() => document.Session.Tree.Find(go)!.Attribute("style")?.Value;

        Row(document, go, "style.width").Value = "50%";
        Assert.Equal("width: 50%; height: 40px", Written());
        Row(document, go, "style.position").Value = UiStylePosition.Absolute;
        Row(document, go, "style.color").Value = new Color32(255, 0, 0, 255);
        Assert.Equal("width: 50%; height: 40px; position: absolute; color: #FF0000", Written());
        Assert.Equal(new Color32(255, 0, 0, 255), Row(document, go, "style.color").Value);

        var alignment = Row(document, go, "style.align-items");
        Assert.Equal(UiStyleAlign.Start, alignment.Value);
        Assert.False(alignment.Property.IsSet!());
        alignment.Value = UiStyleAlign.End;
        Assert.EndsWith("align-items: flex-end", Written());
        alignment.Property.Reset!();
        Row(document, go, "style.position").Value = UiStylePosition.Flow;
        Row(document, go, "style.width").Value = string.Empty;
        Assert.Equal("height: 40px; color: #FF0000", Written());

        while (tab.History.CanUndo)
        {
            tab.History.Undo();
        }

        Assert.Equal(Base, document.Session.Source);

        // A value the typed editor cannot read stays editable as text.
        document.Session.SetStyleDeclaration(go, "color", "tomato-ish");
        Assert.Equal("tomato-ish", Row(document, go, "style.color").Value);
    }
}
