namespace Turian.Tests;

/// <summary>Catalog entries, Inspector rows, round-trips and the authoring preview of the input widgets.</summary>
[Collection(SerialTests.Name)]
public sealed class UiInputAuthoringTests : IDisposable
{
    static readonly (string Tag, string[] Events, string[] Attributes)[] widgets =
    [
        ("Checkbox", ["value-changed"], ["checked", "mixed", "text"]),
        ("RadioGroup", ["value-changed"], ["value", "selected-index", "orientation"]),
        ("ButtonGroup", ["click", "value-changed"], ["selection", "selected-index", "selected-values", "orientation"]),
        ("TextArea", ["value-changed"], ["text", "placeholder"]),
        ("NumberField", ["value-changed"], ["value", "min", "max", "format", "mixed"]),
        ("PasswordInput", ["value-changed", "submit"], ["text", "placeholder", "mask-char"]),
        ("SearchField", ["value-changed", "submit"], ["text", "placeholder"]),
        ("ColorPicker", ["value-changed"], ["value", "alpha", "mode"]),
        ("MultiDropdown", ["value-changed"],
            ["selected-values", "placeholder", "display-member", "select-all-text", "clear-text"]),
    ];

    readonly UiDocumentProject project = new();

    /// <inheritdoc />
    public void Dispose() => project.Dispose();

    static string Source(string body) => $"""<UI><VisualElement name="root">{body}</VisualElement></UI>""";

    static InspectorProperty Row(InspectorSchema schema, string id) => schema.Properties.Single(row => row.Id == id);

    InspectorSchema Describe(string element, out UiWorkspaceDocument document)
    {
        var (_, opened, _) = project.Open($"{Guid.NewGuid():N}.ui", Source(element));
        document = opened;
        return new UiInspectorModel().Describe(opened.SubjectOf(opened.Session.Tree.Named("target")))!;
    }

    /// <summary>Every widget is discovered with its category, events and kebab-case attributes.</summary>
    [Fact]
    public void WidgetsAreDiscoveredWithTheirContract()
    {
        foreach (var (tag, events, attributes) in widgets)
        {
            var info = UiWidgetCatalog.Find(tag);

            Assert.NotNull(info);
            Assert.Equal("Input", info.Category);
            Assert.Equal(events, info.Events);
            foreach (var attribute in attributes)
            {
                Assert.Contains(info.Properties, p => p.Attribute == attribute);
            }
        }
    }

    /// <summary>The children of the groups belong to the document grammar, not to the palette.</summary>
    [Fact]
    public void GroupChildrenAreStructural()
    {
        Assert.Null(UiWidgetCatalog.Find("Radio"));
        Assert.Null(UiWidgetCatalog.Find("ButtonGroupItem"));
    }

    /// <summary>Parsing and printing a document of the widgets changes nothing.</summary>
    [Fact]
    public void DocumentsRoundTripByteIdentically()
    {
        var source = Source("""
            <Checkbox name="target" checked="{On, mode=TwoWay}" text="Sound" mixed="false" />
            <RadioGroup value="{Quality}" orientation="horizontal"><Radio text="Low" value="low" /></RadioGroup>
            <ButtonGroup selection="multiple" selected-values="a,b"><ButtonGroupItem text="A" value="a" /></ButtonGroup>
            <TextArea text="Hi" placeholder="Notes" />
            <NumberField value="1.50" min="0" max="10" format="0.00" />
            <PasswordInput mask-char="#" submit="OnSubmit" />
            <SearchField text="{Query, mode=TwoWay}" />
            <ColorPicker value="#FF8800CC" alpha="true" mode="hsv" />
            <MultiDropdown selected-values="{Picked, mode=TwoWay}"><Option text="A" /></MultiDropdown>
            """);

        Assert.Equal(source, UiSourceTree.Parse(source).ToString());
    }

    /// <summary>Inspector rows are typed and write back; an unchanged write leaves the source alone.</summary>
    [Fact]
    public void InspectorRowsAreTypedAndWriteBackUnchanged()
    {
        foreach (var (tag, _, attributes) in widgets)
        {
            var schema = Describe($"""<{tag} name="target" />""", out var document);
            var source = document.Session.Source;

            foreach (var attribute in attributes)
            {
                Assert.Contains(schema.Properties, row => row.Id == attribute);
            }

            foreach (var row in schema.Properties.Where(
                         static r => r.ValueType != typeof(DataAssetReference<DataAssetEvent>)))
            {
                row.Set(row.Get());
            }

            Assert.Equal(source, document.Session.Source);
        }
    }

    /// <summary>The value rows have the property types and write the values the widgets read.</summary>
    [Fact]
    public void InspectorRowsCarryPropertyTypes()
    {
        var number = Describe("""<NumberField name="target" value="2.5" max="9" />""", out var numberDocument);
        Assert.Equal(typeof(double), Row(number, "value").ValueType);
        Assert.Equal(2.5, Row(number, "value").Get());
        Assert.Equal(typeof(double?), Row(number, "max").ValueType);
        Assert.Equal(9d, Row(number, "max").Get());
        Row(number, "value").Set(4d);
        Assert.Equal("4", numberDocument.Session.Tree.Find(numberDocument.Session.Tree.Named("target"))!
            .Attribute("value")!.Value);

        var group = Describe("""<ButtonGroup name="target" selection="single" />""", out _);
        Assert.Equal(typeof(UiSelectionMode), Row(group, "selection").ValueType);
        Assert.Equal(UiSelectionMode.Single, Row(group, "selection").Get());
        Assert.Equal(typeof(UiOrientation), Row(Describe("""<RadioGroup name="target" />""", out _),
            "orientation").ValueType);
    }

    /// <summary>A color attribute gets a color row that reads every hex spelling and writes hex back.</summary>
    [Fact]
    public void ColorPickerGetsAColorRow()
    {
        var schema = Describe("""<ColorPicker name="target" value="#f80" />""", out var document);

        var value = Row(schema, "value");
        Assert.Equal(typeof(Color32), value.ValueType);
        Assert.Equal(new Color32(255, 136, 0, 255), value.Get());
        value.Set(new Color32(1, 2, 3, 128));
        var element = document.Session.Tree.Find(document.Session.Tree.Named("target"))!;
        Assert.Equal("#01020380", element.Attribute("value")!.Value, ignoreCase: true);
        value.Set(new Color32(1, 2, 3, 255));
        element = document.Session.Tree.Find(document.Session.Tree.Named("target"))!;
        Assert.Equal("#010203", element.Attribute("value")!.Value, ignoreCase: true);
    }

    /// <summary>The secret of a password input is never read back into the Inspector.</summary>
    [Fact]
    public void PasswordRowHidesTheSecret()
    {
        var schema = Describe("""<PasswordInput name="target" text="hunter2" />""", out _);

        Assert.Equal(string.Empty, Row(schema, "text").Get());
    }

    const string everything = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Checkbox text="Sound" checked="true" />
            <RadioGroup value="b"><Radio text="A" value="a" /><Radio text="B" value="b" /></RadioGroup>
            <ButtonGroup selection="single" selected-index="0"><ButtonGroupItem text="A" /></ButtonGroup>
            <TextArea text="Hi" />
            <NumberField value="3" />
            <PasswordInput text="secret" />
            <SearchField text="query" />
            <ColorPicker value="#336699" />
            <MultiDropdown selected-values="a"><Option text="A" value="a" /></MultiDropdown>
          </VisualElement>
        </UI>
        """;

    /// <summary>Every input widget reports itself as painted, so the viewport can select it.</summary>
    [Fact]
    public void EveryInputWidgetIsPainted()
    {
        var ui = new UiFrameHarness(everything, width: 400, height: 600);
        var painted = new HashSet<string>();
        ui.Renderer.PaintedBoundsSink = (element, _, _) => painted.Add(element.Tag);

        ui.Frames(UiFrameHarness.Pointer(0, 0), UiFrameHarness.Pointer(0, 0));

        foreach (var tag in widgets.Select(static w => w.Tag))
        {
            Assert.Contains(tag, painted);
        }
    }

    /// <summary>A dirty preview renders every input widget without wiring, errors or a change to the source.</summary>
    [Fact]
    public void DirtyPreviewRendersWithoutWiring()
    {
        var session = UiBuilderSession.CreateInMemory(everything);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 600);
        preview.Update();
        preview.Update();

        Assert.DoesNotContain(preview.Diagnostics, static d => d.Severity == UiPreviewSeverity.Error);
        Assert.Equal(everything, session.Source);
        Assert.False(session.IsDirty);
        foreach (var tag in widgets.Select(static w => w.Tag))
        {
            var id = session.Tree.Elements.First(e => e.LocalName == tag).Id;
            Assert.NotEmpty(preview.RectsOf(id));
        }
    }
}
