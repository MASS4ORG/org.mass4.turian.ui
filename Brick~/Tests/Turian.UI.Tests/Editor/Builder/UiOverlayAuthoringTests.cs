namespace Turian.Tests;

/// <summary>Catalog entries, Inspector rows, round-trips and the authoring preview of the popup, menu and toast widgets.</summary>
[Collection(SerialTests.Name)]
public sealed class UiOverlayAuthoringTests : IDisposable
{
    static readonly (string Tag, string Category, string[] Events, string[] Attributes)[] widgets =
    [
        ("Popup", "Overlays", ["close"],
            ["open", "x", "y", "modal", "close-on-outside-press", "close-on-cancel", "title"]),
        ("ModalPopup", "Overlays", ["close"], ["open", "x", "y", "close-on-outside-press", "close-on-cancel", "title"]),
        ("Dialog", "Overlays", ["close"],
            ["open", "title", "show-close-button", "close-text", "draggable", "close-on-cancel",
                "close-on-outside-press", "result"]),
        ("DialogButton", "Overlays", ["click"], ["text", "result"]),
        ("Flyout", "Menus", ["close"], ["open", "anchor", "x", "y"]),
        ("ContextMenu", "Menus", ["close"], ["open"]),
        ("MenuItem", "Menus", ["click"], ["text", "shortcut", "enabled", "checked"]),
        ("MenuSeparator", "Menus", [], []),
        ("Menu", "Menus", [], ["title"]),
        ("MenuBar", "Menus", [], []),
        ("Toast", "Overlays", [],
            ["text", "corner", "duration", "fade-in-seconds", "fade-out-seconds", "max-width", "padding", "margin",
                "dismiss-on-click"]),
    ];

    readonly UiDocumentProject project = new();

    /// <inheritdoc />
    public void Dispose() => project.Dispose();

    /// <summary>Every new widget is discovered with its category, events and kebab-case attributes.</summary>
    [Fact]
    public void WidgetsAreDiscoveredWithTheirContract()
    {
        foreach (var (tag, category, events, attributes) in widgets)
        {
            var info = UiWidgetCatalog.Find(tag);

            Assert.NotNull(info);
            Assert.Equal(category, info.Category);
            Assert.Equal(events, info.Events);
            foreach (var attribute in attributes)
            {
                Assert.Contains(info.Properties, p => p.Attribute == attribute);
            }
        }
    }

    static string Source(string body) => $"""<UI><VisualElement name="root">{body}</VisualElement></UI>""";

    /// <summary>Parsing and printing a document of the new widgets changes nothing.</summary>
    [Fact]
    public void DocumentsRoundTripByteIdentically()
    {
        var source = Source("""
            <Popup name="target" x="10" y="20" open="true"><Label text="Hi" /></Popup>
            <ModalPopup open="false" />
            <Dialog title="Sure?" result="{Answer, mode=TwoWay}"><DialogButton text="Ok" result="ok" /></Dialog>
            <Flyout anchor="target" open="{Show}"><MenuItem text="A" shortcut="Ctrl+A" /><MenuSeparator /></Flyout>
            <ContextMenu><MenuItem text="B" checked="true" click="OnB" /></ContextMenu>
            <MenuBar><Menu title="File"><MenuItem text="New" /></Menu></MenuBar>
            <Toast text="{Message}" corner="TopLeft" duration="2.50" />
            """);

        Assert.Equal(source, UiSourceTree.Parse(source).ToString());
    }

    /// <summary>Inspector rows are typed, write back to the attribute, and an unchanged write leaves the source alone.</summary>
    [Fact]
    public void InspectorRowsAreTypedAndWriteBackUnchanged()
    {
        var model = new UiInspectorModel();
        foreach (var (tag, _, _, attributes) in widgets.Where(static w => w.Attributes.Length > 0))
        {
            var (_, document, _) = project.Open($"{Guid.NewGuid():N}.ui", Source($"""<{tag} name="target" />"""));
            var subject = document.SubjectOf(document.Session.Tree.Named("target"));
            var source = document.Session.Source;

            var schema = model.Describe(subject)!;
            foreach (var attribute in attributes)
            {
                Assert.Contains(schema.Properties, row => row.Id == attribute);
            }

            var written = schema.Properties.Where(
                static r => r.ValueType != typeof(DataAssetReference<DataAssetEvent>));
            foreach (var row in written)
            {
                row.Set(row.Get());
            }

            Assert.Equal(source, document.Session.Source);
        }
    }

    /// <summary>Inspector rows have the property types of the widget.</summary>
    [Fact]
    public void InspectorRowsCarryPropertyTypes()
    {
        var model = new UiInspectorModel();
        var source = Source("""<Toast name="target" duration="5" />""");
        var (_, document, _) = project.Open($"{Guid.NewGuid():N}.ui", source);
        var schema = model.Describe(document.SubjectOf(document.Session.Tree.Named("target")))!;

        var duration = schema.Properties.Single(static row => row.Id == "duration");
        Assert.Equal(typeof(float), duration.ValueType);
        Assert.Equal(5f, duration.Get());
        Assert.Equal(3f, duration.Default);
        Assert.Equal(typeof(UiToastCorner), schema.Properties.Single(static row => row.Id == "corner").ValueType);
        Assert.Equal(typeof(bool), schema.Properties.Single(static row => row.Id == "dismiss-on-click").ValueType);
    }

    const string hidden = """
        <UI>
          <VisualElement name="root" style="flex-grow: 1">
            <Popup name="popup" x="10" y="10"><Label name="inpopup" text="Hi" /></Popup>
            <ModalPopup name="modal" />
            <Dialog name="dialog" title="Hi" />
            <Flyout name="flyout" x="20" y="20"><MenuItem name="item" text="One" /></Flyout>
            <ContextMenu name="context"><MenuItem name="citem" text="Two" /></ContextMenu>
            <MenuBar name="bar"><Menu name="menu" title="File"><MenuItem name="mitem" text="New" /></Menu></MenuBar>
            <Toast name="toast" text="Saved" />
          </VisualElement>
        </UI>
        """;

    /// <summary>Revealing an item inside a closed overlay opens it in the preview, never in the source.</summary>
    [Fact]
    public void RevealOpensOverlaysInThePreviewOnly()
    {
        var session = UiBuilderSession.CreateInMemory(hidden);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        var source = session.Source;

        foreach (var name in new[] { "inpopup", "modal", "dialog", "item", "citem", "mitem", "toast" })
        {
            var id = session.Tree.Named(name);
            if (preview.RectsOf(id).Count == 0)
            {
                Assert.True(preview.Reveal(id), name);
                preview.Update();
            }

            Assert.NotEmpty(preview.RectsOf(id));
        }

        Assert.Equal(source, session.Source);
        Assert.False(session.IsDirty);
    }

    /// <summary>A dirty preview renders the overlays without wiring or errors.</summary>
    [Fact]
    public void DirtyPreviewRendersWithoutWiring()
    {
        var session = UiBuilderSession.CreateInMemory(hidden);
        using var preview = new UiPreviewSession(session);
        preview.Resize(400, 300);
        preview.Update();
        foreach (var name in new[] { "popup", "item" })
        {
            preview.Reveal(session.Tree.Named(name));
        }

        preview.Update();

        Assert.DoesNotContain(preview.Diagnostics, static d => d.Severity == UiPreviewSeverity.Error);
    }
}
