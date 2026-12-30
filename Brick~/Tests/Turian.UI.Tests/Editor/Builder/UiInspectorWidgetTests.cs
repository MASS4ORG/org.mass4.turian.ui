namespace Turian.Tests;

/// <summary>
/// What the Inspector, the hierarchy menu and the diagnostics know about widgets from any loaded assembly.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class UiInspectorWidgetTests : IDisposable
{
    readonly UiDocumentProject project = new();
    readonly WidgetAssemblies assemblies = new();
    readonly UiInspectorModel model = new();

    /// <inheritdoc />
    public void Dispose()
    {
        assemblies.Dispose();
        project.Dispose();
    }

    static InspectorProperty Row(InspectorSchema schema, string id) => schema.Properties.Single(row => row.Id == id);

    // The rows of the element itself; the style rows below them sit in a category.
    static string[] Labels(InspectorSchema schema) =>
        [.. schema.Properties.Where(static row => string.IsNullOrEmpty(row.Category)).Select(static row => row.Label)];

    static string? Attribute(UiWorkspaceDocument document, string element, string name) =>
        document.Session.Tree.Find(document.Session.Tree.Named(element))!.Attribute(name)?.Value;

    // Compiles and loads a widget assembly whose tag, category and defaults the caller picks.
    string GaugeAssembly(string id, string tag, string category, int size, bool extended, string folder)
    {
        var extra = extended ? "public float Ratio { get; set; } = 0.25f;" : string.Empty;
        var path = assemblies.Compile(folder, $"Gauge{id}", $$"""
            using Turian.Engine.UI;
            [UiWidget(Tag = "{{tag}}", Category = "{{category}}", Description = "A gauge.")]
            [UiEvent("opened")]
            public sealed class GaugeWidget : UiWidget
            {
                public int Size { get; set; } = {{size}};
                public string Mode { get; set; } = "fast";
                public bool Glow { get; set; }
                {{extra}}
                protected override void Render(UiWidgetContext ui)
                {
                    var node = ui.Node();
                    using (node.Enter()) { ui.ReportBounds(node); }
                }
            }
            """);
        assemblies.Load(path);
        return tag;
    }

    (UiWorkspaceDocument Document, UiElementSubject Subject) Open(string body, UiDocumentProject? owner = null)
    {
        var (_, document, _) = (owner ?? project).Open($"{Guid.NewGuid():N}.ui",
            $"""<UI><VisualElement name="root">{body}</VisualElement></UI>""");
        return (document, document.SubjectOf(document.Session.Tree.Named("target")));
    }

    /// <summary>Property and attribute names read as capitalized words, with acronyms kept together.</summary>
    [Theory]
    [InlineData("SelectedIndex", "Selected Index")]
    [InlineData("value-changed", "Value Changed")]
    [InlineData("nine_slice", "Nine Slice")]
    [InlineData("ShowHSV", "Show HSV")]
    [InlineData("-x-", "X")]
    [InlineData("", "")]
    public void HumanizeSplitsAndCapitalizesWords(string name, string label) =>
        Assert.Equal(label, UiInspectorModel.Humanize(name));

    /// <summary>
    /// A widget of the test assembly gets one typed row per property that reads, writes and resets its attribute.
    /// </summary>
    [Fact]
    public void TestAssemblyWidgetHasTypedRows()
    {
        var (document, subject) = Open("""<TestMeter name="target" count="7" shape="Square" mystery="x" />""");

        var schema = model.Describe(subject)!;

        Assert.Equal(["name", "class", "text", "Count", "Ratio", "Tint", "Shape", "Target", "Limit", "Caption",
            "Renamed", "Active", "Pinged", "mystery", "New Attribute"], Labels(schema));
        Assert.Equal(["count", "ratio", "tint", "shape", "target", "limit", "caption", "custom-name", "active"],
            schema.Properties.Skip(3).Take(9).Select(static row => row.Id));
        var count = Row(schema, "count");
        Assert.Equal(typeof(int), count.ValueType);
        Assert.Equal(7, count.Get());
        Assert.Equal(3, count.Default);
        Assert.True(count.IsSet!());
        Assert.Equal(MeterShape.Square, Row(schema, "shape").Get());
        Assert.Equal(typeof(int?), Row(schema, "limit").ValueType);
        Assert.Equal(typeof(MeterShape), Row(schema, "shape").ValueType);

        var ratio = Row(schema, "ratio");
        Assert.Equal(0.5f, ratio.Get());
        Assert.False(ratio.IsSet!());
        Assert.Null(Attribute(document, "target", "ratio"));

        count.Set(9);
        ratio.Set(0.75f);
        // Colors are shown as the engine's Color32, which the Studio Inspector edits with its color picker.
        var tint = Row(schema, "tint");
        Assert.Equal(typeof(Color32), tint.ValueType);
        Assert.IsType<Color32>(tint.Get());
        tint.Set(new Color32(0, 0, 255, 128));
        Assert.Equal("#0000ff80", Attribute(document, "target", "tint"));
        Assert.Equal(new Color32(0, 0, 255, 128), tint.Get());
        tint.Set(new Color32(255, 0, 0, 255));
        Row(schema, "limit").Set(4);
        Row(schema, "active").Set(true);

        Assert.Equal("9", Attribute(document, "target", "count"));
        Assert.Equal("0.75", Attribute(document, "target", "ratio"));
        Assert.Equal("#ff0000", Attribute(document, "target", "tint"));
        Assert.Equal("4", Attribute(document, "target", "limit"));
        Assert.Equal("true", Attribute(document, "target", "active"));
        Assert.Equal(9, count.Get());
        Assert.True(ratio.IsSet!());

        Row(schema, "limit").Set(null);
        count.Reset!();
        ratio.Reset!();

        Assert.Null(Attribute(document, "target", "limit"));
        Assert.Null(Attribute(document, "target", "count"));
        Assert.Null(Attribute(document, "target", "ratio"));
        Assert.Equal(3, count.Get());
        Assert.False(count.IsSet!());
        Assert.Equal("Square", Attribute(document, "target", "shape"));
        Assert.Equal("x", Attribute(document, "target", "mystery"));
        Assert.True(document.Session.History.CanUndo);
    }

    /// <summary>
    /// A value the property cannot read stays visible as text and is not replaced until someone edits it.
    /// </summary>
    [Fact]
    public void UnreadableValueStaysAsRawText()
    {
        var (document, subject) = Open("""<TestMeter name="target" count="many" ratio="0.5" />""");
        var source = document.Session.Source;
        var invalidated = 0;
        subject.Invalidated += () => invalidated++;

        var schema = model.Describe(subject)!;
        var count = Row(schema, "count");

        Assert.Equal(typeof(string), count.ValueType);
        Assert.Equal("many", count.Get());
        Assert.True(count.IsSet!());
        Assert.Equal(typeof(float), Row(schema, "ratio").ValueType);
        Assert.Equal(source, document.Session.Source);

        count.Set("12");

        Assert.Equal("12", Attribute(document, "target", "count"));
        Assert.Equal(1, invalidated);
        Assert.Equal(typeof(int), Row(model.Describe(subject)!, "count").ValueType);
        document.Session.Undo();
        Assert.Equal(source, document.Session.Source);
        Assert.Equal(typeof(string), Row(model.Describe(subject)!, "count").ValueType);
    }

    /// <summary>Opening a document and writing every shown value back as it is never changes a byte.</summary>
    [Fact]
    public void WritingValuesBackIsByteIdentical()
    {
        var (document, subject) = Open(
            """<TestMeter name="target" count="07" tint="#FF0000" ratio="0.50" limit="" mystery="  x " />""");
        var source = document.Session.Source;
        var schema = model.Describe(subject)!;

        var written = schema.Properties.Where(static row => row.ValueType != typeof(DataAssetReference<DataAssetEvent>));
        foreach (var row in written)
        {
            row.Set(row.Get());
        }

        Assert.Equal(source, document.Session.Source);
        Assert.False(document.Session.IsDirty);
        Assert.False(document.Session.History.CanUndo);
    }

    /// <summary>A widget of a second assembly gets the same rows, with its own defaults.</summary>
    [Fact]
    public void SecondAssemblyWidgetHasTypedRows()
    {
        var id = WidgetAssemblies.Unique();
        var tag = GaugeAssembly(id, $"Gauge{id}", "Other", 4, extended: false, "gauge");
        var (document, subject) = Open($"""<{tag} name="target" size="12" />""");

        var schema = model.Describe(subject)!;

        Assert.Equal(["name", "class", "text", "Size", "Mode", "Glow", "Opened", "New Attribute"], Labels(schema));
        var size = Row(schema, "size");
        Assert.Equal(12, size.Get());
        Assert.Equal(4, size.Default);
        Assert.Equal("fast", Row(schema, "mode").Get());
        size.Set(3);
        Row(schema, "mode").Set("slow");
        Assert.Equal("3", Attribute(document, "target", "size"));
        Assert.Equal("slow", Attribute(document, "target", "mode"));
        Row(schema, "mode").Reset!();
        Assert.Null(Attribute(document, "target", "mode"));
        Assert.Equal("fast", Row(schema, "mode").Get());
    }

    /// <summary>Each event a widget declares gets a DataAsset picker that writes the asset reference.</summary>
    [Fact]
    public void DeclaredEventsGetAPicker()
    {
        var (document, subject) = Open("""<TestMeter name="target" pinged="OnPing" />""");
        var pinged = Row(model.Describe(subject)!, "pinged");
        var asset = Guid.NewGuid();

        Assert.Equal(typeof(DataAssetReference<DataAssetEvent>), pinged.ValueType);
        Assert.True(((DataAssetReference<DataAssetEvent>)pinged.Get()!).IsEmpty);
        Assert.Contains("OnPing", pinged.Tooltip, StringComparison.Ordinal);
        Assert.True(pinged.IsSet!());

        pinged.Set(new DataAssetReference<DataAssetEvent>(asset));
        Assert.Equal($"asset://{asset:D}", Attribute(document, "target", "pinged"));
        Assert.Equal(asset, ((DataAssetReference<DataAssetEvent>)pinged.Get()!).AssetId);

        pinged.Reset!();
        Assert.Null(Attribute(document, "target", "pinged"));
        Assert.DoesNotContain("OnPing", Row(model.Describe(subject)!, "pinged").Tooltip, StringComparison.Ordinal);

        var (_, label) = Open("""<Label name="target" click="x" />""");
        Assert.Equal(typeof(string), Row(model.Describe(label)!, "click").ValueType);
    }

    /// <summary>A document that cannot be written offers the same rows without a way to change them.</summary>
    [Fact]
    public void ReadOnlyDocumentsKeepTypedRowsReadOnly()
    {
        using var locked = new UiDocumentProject(static _ => true);
        var (_, subject) = Open("""<TestMeter name="target" count="5" />""", locked);

        var schema = model.Describe(subject)!;

        Assert.Equal(["name", "class", "text", "Count", "Ratio", "Tint", "Shape", "Target", "Limit", "Caption",
            "Renamed", "Active", "Pinged"], Labels(schema));
        Assert.All(schema.Properties, static row => Assert.True(row.IsReadOnly));
        Assert.Null(schema.Actions);
    }

    /// <summary>
    /// A reload changes the rows: the Inspector is asked to describe again, and an unloaded widget leaves text rows.
    /// </summary>
    [Fact]
    public void ReloadRefreshesTheRowsAndUnloadFallsBackToText()
    {
        var id = WidgetAssemblies.Unique();
        var tag = $"Gauge{id}";
        var (document, subject) = Open($"""<{tag} name="target" size="4" ratio="0.75" />""");
        var source = document.Session.Source;
        var invalidated = 0;
        subject.Invalidated += () => Interlocked.Increment(ref invalidated);
        Assert.Equal(["name", "class", "text", "size", "ratio", "New Attribute"], Labels(model.Describe(subject)!));

        GaugeAssembly(id, tag, "Other", 4, extended: false, "v1");
        _ = UiWidgetCatalog.Revision;
        var first = model.Describe(subject)!;
        Assert.True(invalidated >= 1);
        Assert.Equal(["name", "class", "text", "Size", "Mode", "Glow", "Opened", "ratio", "New Attribute"], Labels(first));

        var before = invalidated;
        GaugeAssembly(id, tag, "Other", 5, extended: true, "v2");
        _ = UiWidgetCatalog.Revision;
        var second = model.Describe(subject)!;
        Assert.True(invalidated > before);
        Assert.Equal(["name", "class", "text", "Size", "Mode", "Glow", "Ratio", "Opened", "New Attribute"],
            Labels(second));
        Assert.Equal(5, Row(second, "size").Default);
        Assert.Equal(0.75f, Row(second, "ratio").Get());
        Assert.Equal(typeof(float), Row(second, "ratio").ValueType);

        before = invalidated;
        assemblies.UnloadAll();
        _ = UiWidgetCatalog.Revision;
        var unloaded = model.Describe(subject)!;

        Assert.True(invalidated > before);
        Assert.Equal(["name", "class", "text", "size", "ratio", "New Attribute"], Labels(unloaded));
        Assert.All(unloaded.Properties.Skip(3).Take(2), static row => Assert.Equal(typeof(string), row.ValueType));
        Assert.Equal("4", Row(unloaded, "size").Get());
        Assert.Equal(source, document.Session.Source);
    }

    /// <summary>A subject of a closed document no longer reports catalog changes.</summary>
    [Fact]
    public void ClosedDocumentsIgnoreTheCatalog()
    {
        var id = WidgetAssemblies.Unique();
        var (document, subject) = Open($"""<Gone{id} name="target" />""");
        var invalidated = 0;
        subject.Invalidated += () => invalidated++;

        document.Dispose();
        GaugeAssembly(id, $"Gone{id}", "Other", 1, extended: false, "gone");
        _ = UiWidgetCatalog.Revision;

        Assert.Equal(0, invalidated);
    }

    /// <summary>The Add child menu lists the discovered widgets by category, from every loaded assembly.</summary>
    [Fact]
    public void AddChildListsDiscoveredWidgetsByCategory()
    {
        var id = WidgetAssemblies.Unique();
        var category = $"Zoo{id}";
        var tag = $"Gauge{id}";

        var groups = UiHierarchyModel.AddChildGroups();

        Assert.Contains(groups, group => group.Tags.Contains("Button"));
        Assert.Contains(groups, static group => group.Category == "Test" && group.Tags.Contains("TestMeter"));
        Assert.DoesNotContain(groups, group => group.Category == category);
        Assert.DoesNotContain(groups, static group => group.Tags.Contains("Style") || group.Tags.Contains("Template"));
        var named = groups.Select(static group => group.Category).Where(static name => name != "Other").ToList();
        Assert.Equal(named.Order(StringComparer.Ordinal), named);

        GaugeAssembly(id, tag, category, 1, extended: false, "zoo");
        var loaded = UiHierarchyModel.AddChildGroups();

        Assert.Equal([tag], Assert.Single(loaded, group => group.Category == category).Tags);
        var (document, _) = Open("""<Label name="target" />""");
        var root = document.Session.Tree.Named("root");
        UiPaletteModel.Insert(document.Session, new UiPaletteEntry(tag, "", ""), document.Session.Tree.SlotIn("root", 0));
        var added = document.Session.Tree.Elements.Single(element => element.LocalName == tag);
        Assert.Equal(root, ((UiSourceElement)added.Parent!).Id);
        Assert.True(Guid.TryParse(added.Attribute("id")?.Value, out _));

        assemblies.UnloadAll();
        _ = UiWidgetCatalog.Revision;

        Assert.DoesNotContain(UiHierarchyModel.AddChildGroups(), group => group.Category == category);
    }

    /// <summary>
    /// An element no widget claims is warned about, follows loaded widgets, and never changes the source.
    /// </summary>
    [Fact]
    public void UnknownTagsGetAWarning()
    {
        var id = WidgetAssemblies.Unique();
        var tag = $"Gauge{id}";
        var (document, _) = Open($"""
            <Label name="known" />
            <{tag} name="target" />
            <Template name="t"><Label /></Template>
            """);
        var session = document.Session;
        var source = session.Source;

        var warning = Assert.Single(session.Warnings);
        Assert.Contains($"<{tag}>", warning.Message, StringComparison.Ordinal);
        Assert.Equal(session.Tree.GetLineColumn(source.IndexOf($"<{tag}", StringComparison.Ordinal) + 1),
            (warning.Line, warning.Column));
        Assert.Empty(session.Diagnostics);
        var line = Assert.Single(UiDiagnosticsList.Collect(session, null));
        Assert.Equal(UiPreviewSeverity.Warning, line.Severity);

        GaugeAssembly(id, tag, "Other", 1, extended: false, "known");
        Assert.Empty(session.Warnings);
        assemblies.UnloadAll();
        Assert.Single(session.Warnings);
        Assert.Equal(source, session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>Style and Bindings hold rules and declarations, so what they contain is not a widget tag.</summary>
    [Fact]
    public void GrammarSectionsAreNotWarnedAbout()
    {
        var (_, document, _) = project.Open("grammar.ui", """
            <UI>
              <Style><Rule /></Style>
              <Bindings><Binding name="x" /></Bindings>
              <VisualElement name="root"><Tab /><Option /><Repeat items="{x}" /><Instance template="t" /></VisualElement>
            </UI>
            """);

        Assert.Empty(document.Session.Warnings);
    }
}
