namespace Turian.Tests;

/// <summary>Preview rendering of unsaved source, element bounds, hit testing and re-render caching.</summary>
public sealed class UiPreviewSessionTests : IDisposable
{
    const string NestedFlex = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1; flex-direction: column; background-color: #102030">
            <VisualElement name="top" style="height: 100; background-color: #ff0000">
              <VisualElement name="inner" style="width: 50; height: 40; background-color: #00ff00" />
            </VisualElement>
            <VisualElement name="bottom" style="flex-grow: 1; background-color: #0000ff" />
          </VisualElement>
        </UI>
        """;

    readonly BuilderTempDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    static UiPreviewSession Preview(string source, int width = 400, int height = 300)
    {
        var preview = new UiPreviewSession(UiBuilderSession.CreateInMemory(source));
        preview.Resize(width, height);
        preview.Update();
        return preview;
    }

    static Rect Only(UiPreviewSession preview, UiSourceTree tree, string name)
    {
        var rects = preview.RectsOf(tree.Named(name));
        return Assert.Single(rects);
    }

    /// <summary>Each nested flex element maps to one rect that nests inside its parent's.</summary>
    [Fact]
    public void Bounds_MapNestedFlexElementsToSourceIds()
    {
        var session = UiBuilderSession.CreateInMemory(NestedFlex);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var tree = session.Tree;

        var root = Only(preview, tree, "root");
        var top = Only(preview, tree, "top");
        var inner = Only(preview, tree, "inner");
        var bottom = Only(preview, tree, "bottom");

        Assert.InRange(root.W, 396, 404);
        Assert.InRange(root.H, 296, 304);
        Assert.Equal(100, top.H, 0.5);
        Assert.Equal(50, inner.W, 0.5);
        Assert.Equal(40, inner.H, 0.5);
        Assert.True(inner.X >= top.X && inner.Y >= top.Y && inner.X + inner.W <= top.X + top.W + 0.5f);
        Assert.True(bottom.Y >= top.Y + top.H - 0.5f);
        Assert.Equal(root.Y + root.H, bottom.Y + bottom.H, 0.5);
    }

    /// <summary>A point resolves to the deepest element drawn there.</summary>
    [Fact]
    public void HitTest_ReturnsTheDeepestElement()
    {
        var session = UiBuilderSession.CreateInMemory(NestedFlex);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var tree = session.Tree;
        var inner = Only(preview, tree, "inner");
        var top = Only(preview, tree, "top");
        var bottom = Only(preview, tree, "bottom");

        Assert.Equal(tree.Named("inner"), preview.HitTest(inner.X + 5, inner.Y + 5));
        Assert.Equal(tree.Named("top"), preview.HitTest(top.X + top.W - 5, top.Y + 5));
        Assert.Equal(tree.Named("bottom"), preview.HitTest(bottom.X + 5, bottom.Y + 5));
        Assert.Null(preview.HitTest(-1, -1));
        Assert.Null(preview.HitTest(1000, 1000));
    }

    /// <summary>Every row of a Repeat is drawn from one source element, so it owns one rect per row.</summary>
    [Fact]
    public void Bounds_RepeatMapsEveryRowToItsSourceElement()
    {
        var session = UiBuilderSession.CreateInMemory("""
            <UI>
              <VisualElement name="list">
                <Repeat items="{Rows}" as="row"><Label name="row" text="{row}" /></Repeat>
              </VisualElement>
            </UI>
            """);
        using var preview = new UiPreviewSession(session)
        {
            Data = new Dictionary<string, object?> { ["Rows"] = new List<object?> { "a", "b", "c" } },
        };
        preview.Update();

        var rects = preview.RectsOf(session.Tree.Named("row"));
        Assert.Equal(3, rects.Count);
        Assert.Equal(3, rects.Select(static r => (r.X, r.Y)).Distinct().Count());
        Assert.Equal(session.Tree.Named("row"), preview.HitTest(rects[1].X + 1, rects[1].Y + 1));
    }

    /// <summary>
    /// What an instance draws has an id of its own per instance, and a click picks the instance until something in it
    /// is
    /// selected.
    /// </summary>
    [Fact]
    public void Bounds_TheContentOfAnInstanceBelongsToThatInstance()
    {
        var session = UiBuilderSession.CreateInMemory("""
            <UI>
              <Template name="Badge"><VisualElement class="badge" style="width: 30; height: 20; background-color: #ffffff" /></Template>
              <VisualElement name="row" style="flex-direction: row">
                <Instance template="Badge" />
                <Instance template="Badge" />
              </VisualElement>
            </UI>
            """);
        using var preview = new UiPreviewSession(session);
        preview.Update();
        var tree = session.Tree;

        Assert.Empty(preview.Diagnostics);
        Assert.Empty(preview.RectsOf(tree.Elements.Single(static e => e.Attribute("class")?.Value == "badge").Id));
        var instances = preview.Outline.Nodes.Where(static node => node.Drawn?.Instance is not null).ToList();
        Assert.Equal(2, instances.Count);
        var badges = instances.Select(instance => Assert.Single(instance.Children)).ToList();
        Assert.NotEqual(badges[0].Id, badges[1].Id);
        var rects = badges.Select(badge => Assert.Single(preview.RectsOf(badge.Id))).ToList();
        Assert.Equal(rects, instances.Select(instance => Assert.Single(preview.RectsOf(instance.Id))));
        Assert.NotEqual(rects[0].X, rects[1].X);

        Assert.Equal(badges[0].Id, preview.HitTest(rects[0].X + 1, rects[0].Y + 1));
        Assert.Equal(instances[0].Id, preview.Pick(rects[0].X + 1, rects[0].Y + 1));
        session.Select([badges[0].Id]);
        Assert.Equal(badges[0].Id, preview.Pick(rects[0].X + 1, rects[0].Y + 1));
        Assert.Equal(instances[1].Id, preview.Pick(rects[1].X + 1, rects[1].Y + 1));
    }

    /// <summary>Source elements that draw nothing have no bounds.</summary>
    [Fact]
    public void Bounds_OmitElementsWithoutVisualOutput()
    {
        var session = UiBuilderSession.CreateInMemory("""
            <UI>
              <Style src="missing.pss" />
              <Template name="T"><Label text="x" /></Template>
              <Bindings><Binding element="v" property="text" path="P" /></Bindings>
              <VisualElement name="v" style="width: 50; height: 20">
                <Repeat items="{Nothing}" as="i"><Label name="never" text="{i}" /></Repeat>
                <VisualElement name="empty" style="width: 0; height: 0" />
              </VisualElement>
            </UI>
            """);
        using var preview = new UiPreviewSession(session);
        preview.Update();
        var tree = session.Tree;

        foreach (var name in new[] { "UI", "Style", "Template", "Bindings", "Binding", "Repeat", "never", "empty" })
        {
            var id = tree.Elements.First(e => e.Name == name || e.Attribute("name")?.Value == name).Id;
            Assert.Empty(preview.RectsOf(id));
        }

        Assert.NotEmpty(preview.RectsOf(tree.Named("v")));
        Assert.All(preview.Bounds, static b => Assert.True(b.Rect.W > 0 && b.Rect.H > 0));
    }

    /// <summary>Labels, images and tab headers have their own rects.</summary>
    [Fact]
    public void Bounds_IncludeLeafElements()
    {
        var session = UiBuilderSession.CreateInMemory("""
            <UI>
              <VisualElement style="flex-direction: row; gap: 4">
                <Label name="text" text="Hello" />
                <Image name="img" src="nothing.png" style="width: 24; height: 16" />
                <Button name="btn" text="Go" />
              </VisualElement>
            </UI>
            """);
        using var preview = new UiPreviewSession(session);
        preview.Update();

        foreach (var name in new[] { "text", "img", "btn" })
        {
            Assert.Single(preview.RectsOf(session.Tree.Named(name)));
        }

        Assert.Equal(24, preview.RectsOf(session.Tree.Named("img"))[0].W, 0.5);
    }

    /// <summary>The preview renders again only when its inputs change.</summary>
    [Fact]
    public void Update_RendersOnlyWhenTheTreeSizeOrBackgroundChanges()
    {
        var session = UiBuilderSession.CreateInMemory(NestedFlex);
        using var preview = new UiPreviewSession(session);

        Assert.True(preview.Update());
        Assert.False(preview.Update());
        session.Select(session.Tree.Named("top"));
        Assert.False(preview.Update());
        Assert.Equal(1, preview.RenderCount);

        Assert.True(session.SetAttribute(session.Tree.Named("top"), "class", "x"));
        Assert.True(preview.Update());
        preview.Resize(200, 100);
        Assert.True(preview.Update());
        preview.Background = SKColors.Black;
        Assert.True(preview.Update());
        Assert.False(preview.Update());
        Assert.Equal(4, preview.RenderCount);
        Assert.Equal(200, preview.Image!.Width);
        Assert.Equal(100, preview.Image.Height);
    }

    /// <summary>The preview shows unsaved edits and undo brings the old drawing back.</summary>
    [Fact]
    public void Update_FollowsUnsavedEditsAndUndo()
    {
        var session = UiBuilderSession.CreateInMemory(NestedFlex);
        using var preview = new UiPreviewSession(session);
        preview.Update();
        var inner = session.Tree.Named("inner");
        Assert.Equal(50, preview.RectsOf(inner).Single().W, 0.5);

        session.SetAttribute(inner, "style", "width: 80; height: 40; background-color: #00ff00");
        preview.Update();
        Assert.Equal(80, preview.RectsOf(inner).Single().W, 0.5);

        session.Undo();
        preview.Update();
        Assert.Equal(50, preview.RectsOf(session.Tree.Named("inner")).Single().W, 0.5);
    }

    /// <summary>
    /// A source that does not parse keeps the last picture, drops stale bounds and reports line and column.
    /// </summary>
    [Fact]
    public void Update_MalformedSourceKeepsThePictureAndReportsTheError()
    {
        var session = UiBuilderSession.CreateInMemory(NestedFlex);
        using var preview = new UiPreviewSession(session);
        preview.Update();
        var image = preview.Image;
        Assert.NotNull(image);
        Assert.False(preview.IsStale);

        session.SetSource("<UI>\n  <VisualElement>\n</UI>");
        preview.Update();

        Assert.True(preview.IsStale);
        Assert.Same(image, preview.Image);
        Assert.Empty(preview.Bounds);
        var error = Assert.Single(preview.Diagnostics);
        Assert.Equal(UiPreviewSeverity.Error, error.Severity);
        Assert.True(error.Line > 0 && error.Column > 0);
        Assert.DoesNotContain("(line", error.Message, StringComparison.Ordinal);

        session.SetSource(NestedFlex);
        preview.Update();
        Assert.False(preview.IsStale);
        Assert.Empty(preview.Diagnostics);
    }

    /// <summary>An empty document is reported instead of throwing.</summary>
    [Fact]
    public void Update_EmptySourceIsADiagnostic()
    {
        using var preview = new UiPreviewSession(UiBuilderSession.CreateInMemory(string.Empty));
        preview.Update();

        Assert.Null(preview.Image);
        Assert.False(preview.IsStale);
        Assert.Equal(UiPreviewSeverity.Error, Assert.Single(preview.Diagnostics).Severity);
    }

    /// <summary>Missing sheets, images and fonts become warnings; the preview is still drawn.</summary>
    [Fact]
    public void Diagnostics_ReportMissingReferences()
    {
        var path = directory.Write("a.ui", """
            <UI>
              <Style src="gone.pss" />
              <VisualElement style="flex-grow: 1">
                <Image src="gone.png" />
                <Label text="x" font="gone.ttf" />
              </VisualElement>
            </UI>
            """);
        using var preview = new UiPreviewSession(UiBuilderSession.Open(path));
        preview.Update();

        Assert.NotNull(preview.Image);
        var messages = preview.Diagnostics.Select(static d => d.Message).ToList();
        Assert.Contains("Stylesheet not found: gone.pss", messages);
        Assert.Contains("Image not found: gone.png", messages);
        Assert.Contains("Font not found: gone.ttf", messages);
        Assert.All(preview.Diagnostics, static d => Assert.Equal(UiPreviewSeverity.Warning, d.Severity));
    }

    /// <summary>
    /// A sheet named with different case resolves like the runtime lookup but is reported, not silently fixed.
    /// </summary>
    [Fact]
    public void Diagnostics_SheetCaseMismatchResolvesAndWarns()
    {
        directory.Write("theme.pss", "Label { color = #ff0000; }");
        var path = directory.Write("a.ui", "<UI><Style src=\"Theme.pss\" /><VisualElement /></UI>");
        using var preview = new UiPreviewSession(UiBuilderSession.Open(path));
        preview.Update();

        var warning = Assert.Single(preview.Diagnostics);
        Assert.Equal(UiPreviewSeverity.Warning, warning.Severity);
        Assert.Contains("only by case", warning.Message, StringComparison.Ordinal);
        Assert.Contains("theme.pss", warning.Message, StringComparison.Ordinal);
    }

    /// <summary>An invalid sheet is reported as an error and the rest of the document still renders.</summary>
    [Fact]
    public void Diagnostics_InvalidSheetIsReported()
    {
        directory.Write("bad.pss", "Label { color = ; ??? ");
        var path = directory.Write("a.ui", "<UI><Style src=\"bad.pss\" /><VisualElement /></UI>");
        using var preview = new UiPreviewSession(UiBuilderSession.Open(path));
        preview.Update();

        Assert.NotNull(preview.Image);
        Assert.Contains(preview.Diagnostics, static d => d.Severity == UiPreviewSeverity.Error
                                                         && d.Message.StartsWith("Stylesheet 'bad.pss' is invalid", StringComparison.Ordinal));
    }

    /// <summary>A referenced sheet changing on disk renders again once the poll interval passed.</summary>
    [Fact]
    public void Update_RendersAgainWhenAReferencedSheetChanges()
    {
        var sheet = directory.Write("theme.pss", "VisualElement { background-color = #ff0000; }");
        var path = directory.Write("a.ui", "<UI><Style src=\"theme.pss\" /><VisualElement style=\"flex-grow: 1\" /></UI>");
        using var preview = new UiPreviewSession(UiBuilderSession.Open(path)) { SheetPollInterval = TimeSpan.Zero };
        preview.Resize(32, 32);
        preview.Update();
        Assert.False(preview.Update());

        File.WriteAllText(sheet, "VisualElement { background-color = #00ff00; }");
        File.SetLastWriteTimeUtc(sheet, DateTime.UtcNow.AddMinutes(1));

        Assert.True(preview.Update());
        using var bitmap = SKBitmap.FromImage(preview.Image);
        Assert.Equal(SKColors.Lime, bitmap.GetPixel(16, 16));
    }

    /// <summary>Sheets resolve beside the document and from the project root, like the runtime asset lookup.</summary>
    [Fact]
    public void Locate_ResolvesRelativeAndProjectRootForms()
    {
        var folder = Path.Combine(directory.FilePath("project"), "Assets", "UI");
        Directory.CreateDirectory(folder);
        var sheet = Path.Combine(folder, "Theme.pss");
        File.WriteAllText(sheet, "Label { }");
        var root = UiProjectPaths.ProjectRoot(folder);

        Assert.Equal(directory.FilePath("project"), root);
        Assert.Equal(sheet, UiSheetLocator.Locate(root, folder, "Theme.pss").Path);
        Assert.Equal(sheet, UiSheetLocator.Locate(root, folder, "Assets/UI/Theme.pss").Path);
        Assert.Equal(sheet, UiSheetLocator.Locate(root, folder, "Assets\\UI\\Theme.pss").Path);

        var folded = UiSheetLocator.Locate(root, folder, "assets/ui/theme.PSS");
        Assert.Equal(sheet, folded.Path);
        Assert.True(folded.CaseDiffers);
        Assert.False(UiSheetLocator.Locate(root, folder, "Theme.pss").CaseDiffers);
        Assert.False(UiSheetLocator.Locate(root, folder, "../UI/Theme.pss").Found);
        Assert.False(UiSheetLocator.Locate(root, folder, "Nope.pss").Found);
    }

    /// <summary>The position index agrees with System.Xml for every line-ending style, tabs and unicode.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void SourcePositions_MatchSystemXmlLineInfo(string newLine)
    {
        var source = string.Join(newLine, "<?xml version=\"1.0\"?>", "<!-- c -->", "<UI>", "\t<A x=\"é中\">", "  <B/>  <C/>",
            "\t</A><D>", "<E/></D>", "</UI>", "");
        var tree = UiSourceTree.Parse(source);
        var xml = System.Xml.Linq.XDocument.Parse(source, System.Xml.Linq.LoadOptions.SetLineInfo);
        var index = UiSourcePositions.Index(tree);

        var expected = xml.Descendants().Select(static e => (Info: (System.Xml.IXmlLineInfo)e, e.Name.LocalName)).ToList();
        Assert.Equal(expected.Count, tree.Elements.Count);
        Assert.Equal(tree.Elements.Count, index.Count);
        foreach (var (info, name) in expected)
        {
            Assert.Equal(name, index[(info.LineNumber, info.LinePosition)].Name);
        }
    }

    /// <summary>Depth counts element ancestors including the element itself.</summary>
    [Fact]
    public void SourcePositions_DepthCountsElementAncestors()
    {
        var tree = UiSourceTree.Parse("<UI><A><B/></A></UI>");

        Assert.Equal([1, 2, 3], tree.Elements.Select(UiSourcePositions.Depth));
    }

    /// <summary>Sizes outside the supported range are clamped.</summary>
    [Fact]
    public void Resize_ClampsToTheSupportedRange()
    {
        using var preview = new UiPreviewSession(UiBuilderSession.CreateInMemory("<UI/>"));
        preview.Resize(1, 100_000);

        Assert.Equal(16, preview.Width);
        Assert.Equal(8192, preview.Height);
    }
}
