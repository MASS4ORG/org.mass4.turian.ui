namespace Turian.Tests;

/// <summary>Discovery of widgets in the loaded assemblies and the metadata the catalog derives from them.</summary>
public sealed class UiWidgetCatalogTests
{
    static readonly string[] builtInTags =
    [
        "VisualElement", "Label", "Button", "Image", "ImageButton", "TextField", "Toggle", "Slider", "Dropdown",
        "EnumDropdown", "ScrollView", "Tabs", "ProgressBar", "List", "Grid", "Window",
        "Popup", "ModalPopup", "Dialog", "DialogButton", "Flyout", "ContextMenu", "MenuItem", "MenuSeparator", "Menu",
        "MenuBar", "Toast", "Checkbox", "RadioGroup", "ButtonGroup", "TextArea", "NumberField", "PasswordInput",
        "SearchField", "ColorPicker", "MultiDropdown",
    ];

    /// <summary>Every built-in is a widget of this assembly, found by tag.</summary>
    [Fact]
    public void BuiltInsAreDiscovered()
    {
        foreach (var tag in builtInTags)
        {
            var info = UiWidgetCatalog.Find(tag);
            Assert.NotNull(info);
            Assert.Same(typeof(UiRenderer).Assembly, info.Type.Assembly);
        }
    }

    /// <summary>A widget in the test assembly needs no registration and carries its metadata.</summary>
    [Fact]
    public void GameWidgetIsDiscoveredWithMetadata()
    {
        var info = UiWidgetCatalog.Find("TestMeter");

        Assert.NotNull(info);
        Assert.Same(typeof(MeterWidget), info.Type);
        Assert.Equal("Test", info.Category);
        Assert.Equal("Records the attributes it was given.", info.Description);
        Assert.Equal(["pinged"], info.Events);
        Assert.Contains(info, UiWidgetCatalog.Widgets);
    }

    /// <summary>The tag defaults to the type name without a trailing <c>Widget</c>.</summary>
    [Fact]
    public void TagDefaultsToTheTypeNameWithoutWidget()
    {
        var info = UiWidgetCatalog.Find("Plain");

        Assert.NotNull(info);
        Assert.Same(typeof(PlainWidget), info.Type);
        Assert.Equal("Other", info.Category);
        Assert.Null(UiWidgetCatalog.Find("PlainWidget"));
    }

    /// <summary>Properties become typed, kebab-cased attributes with their defaults; ignored ones do not.</summary>
    [Fact]
    public void PropertiesBecomeTypedAttributes()
    {
        var properties = UiWidgetCatalog.Find("TestMeter")!.Properties;

        Assert.Equal(
            ["count", "ratio", "tint", "shape", "target", "limit", "caption", "custom-name", "active"],
            properties.Select(static p => p.Attribute));
        var byAttribute = properties.ToDictionary(static p => p.Attribute);
        Assert.Equal(typeof(int), byAttribute["count"].ValueType);
        Assert.Equal(3, byAttribute["count"].Default);
        Assert.Equal(typeof(int?), byAttribute["limit"].ValueType);
        Assert.Null(byAttribute["limit"].Default);
        Assert.Equal(MeterShape.Round, byAttribute["shape"].Default);
        Assert.True(byAttribute["caption"].IsText);
        Assert.False(byAttribute["count"].IsText);
        Assert.Equal(nameof(MeterWidget.Renamed), byAttribute["custom-name"].Name);
        Assert.Same(typeof(MeterWidget).GetProperty(nameof(MeterWidget.Count)), byAttribute["count"].Property);
    }

    /// <summary>Reserved names and unsupported types are skipped and explained.</summary>
    [Fact]
    public void RejectedPropertiesAreReported()
    {
        var diagnostics = UiWidgetCatalog.Diagnostics;

        Assert.Contains(diagnostics, static d => d.Contains("MeterWidget.Class") && d.Contains("reserved"));
        Assert.Contains(diagnostics, static d => d.Contains("MeterWidget.Payload") && d.Contains("not a supported"));
        Assert.DoesNotContain(diagnostics, static d => d.Contains("MeterWidget.Hidden"));
    }

    /// <summary>Structural tags belong to the document grammar, not to widgets.</summary>
    [Fact]
    public void StructuralTagsAreNotWidgets()
    {
        foreach (var tag in new[] { "Style", "Template", "Instance", "Repeat", "Bindings", "Tooltip", "Tab", "Option" })
        {
            Assert.True(UiWidgetCatalog.IsStructural(tag));
            Assert.Null(UiWidgetCatalog.Find(tag));
        }

        Assert.False(UiWidgetCatalog.IsStructural("Button"));
    }

    /// <summary>The converter round-trips every supported type through attribute text.</summary>
    [Theory]
    [InlineData(typeof(string), "hello")]
    [InlineData(typeof(bool), "true")]
    [InlineData(typeof(int), "-12")]
    [InlineData(typeof(float), "0.25")]
    [InlineData(typeof(double), "1.5")]
    [InlineData(typeof(MeterShape), "Square")]
    [InlineData(typeof(UiOrientation), "Vertical")]
    [InlineData(typeof(Guid), "0d1f2b6e-4c1a-4b34-9b0d-0f6f2d7c1a11")]
    [InlineData(typeof(int?), "7")]
    [InlineData(typeof(float?), "0.5")]
    public void ValuesRoundTripThroughText(Type type, string text)
    {
        Assert.True(UiAttributeValue.TryParse(text, type, out var value));
        Assert.Equal(text, UiAttributeValue.Format(value, type));
    }

    /// <summary>Colors keep their alpha, and the invariant culture decides the decimal separator.</summary>
    [Fact]
    public void ColorsAndNumbersAreCultureInvariant()
    {
        Assert.True(UiAttributeValue.TryParse("#11223344", typeof(GuiColor), out var color));
        Assert.Equal("#11223344", UiAttributeValue.Format(color, typeof(GuiColor)));
        Assert.True(UiAttributeValue.TryParse("#ff0000", typeof(GuiColor), out var red));
        Assert.Equal("#ff0000", UiAttributeValue.Format(red, typeof(GuiColor)));

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.True(UiAttributeValue.TryParse("1.5", typeof(float), out var number));
            Assert.Equal("1.5", UiAttributeValue.Format(number, typeof(float)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Text that is not a value of the type does not parse; an empty nullable is null.</summary>
    [Fact]
    public void InvalidTextDoesNotParse()
    {
        Assert.False(UiAttributeValue.TryParse("many", typeof(int), out _));
        Assert.False(UiAttributeValue.TryParse("Triangle", typeof(MeterShape), out _));
        Assert.False(UiAttributeValue.TryParse("42", typeof(MeterShape), out _));
        Assert.False(UiAttributeValue.TryParse("not-a-guid", typeof(Guid), out _));
        Assert.False(UiAttributeValue.TryParse(null, typeof(string), out _));
        Assert.True(UiAttributeValue.TryParse(string.Empty, typeof(int?), out var none));
        Assert.Null(none);
        Assert.False(UiAttributeValue.IsSupported(typeof(object)));
        Assert.True(UiAttributeValue.IsSupported(typeof(MeterShape?)));
    }
}
