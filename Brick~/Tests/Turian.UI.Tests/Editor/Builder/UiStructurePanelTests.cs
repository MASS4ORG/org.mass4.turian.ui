using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>The palette, the hierarchy's structure editing and the structure shortcuts, drawn headlessly.</summary>
public sealed class UiStructurePanelTests : IDisposable
{
    const string Boxes = """
        <UI>
          <VisualElement name="root">
            <Label name="a" text="A" />
            <Label name="b" text="B" />
            <VisualElement name="box" />
          </VisualElement>
        </UI>
        """;

    readonly UiDocumentProject project = new();
    readonly PanelDriver driver = new();

    AssetWorkspace Workspace => project.Workspace;

    /// <inheritdoc />
    public void Dispose()
    {
        driver.Dispose();
        project.Dispose();
    }

    static Vector2 Center(Rect rect) => new(rect.X + rect.W / 2, rect.Y + rect.H / 2);

    static string Names(UiBuilderSession session, string name) =>
        string.Join(',', session.Tree.Find(session.Tree.Named(name))!.Elements.Select(static e => e.Attribute("name")?.Value ?? e.LocalName));

    static string Labels(UiWorkspaceDocument document) =>
        string.Join('|', document.Hierarchy.Rows.Select(static row => row.Label));

    /// <summary>Types a search into the palette, so the entry asked for is inside the list's visible part.</summary>
    void FilterPalette(UiPalettePanel palette, string text)
    {
        driver.Click(palette, "ui/palette/search");
        driver.Input.GetTypedCharacters().Returns(text);
        driver.Draw(palette);
        driver.Input.GetTypedCharacters().Returns(string.Empty);
        driver.Draw(palette);
    }

    /// <summary>A click on an entry inserts it into the selection, or the first visual top-level element without one.</summary>
    [Fact]
    public void PaletteClickInsertsIntoTheFirstVisualElementWithoutASelection()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiPalettePanel(Workspace, document.Id);
        FilterPalette(panel, "label");

        driver.Click(panel, "/Label");

        Assert.Null(document.Session.LastError);
        Assert.Equal("a,b,box,Label", Names(document.Session, "root"));
        Assert.Equal("Label", document.Session.Selection.Select(id => document.Session.Tree.Find(id)!.LocalName).Single());
    }

    /// <summary>Every entry shows its icon and its name, which take room only when both passes lay them out.</summary>
    [Fact]
    public void PaletteEntriesShowAnIconAndAName()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiPalettePanel(Workspace, document.Id);
        driver.Draw(panel);
        driver.Draw(panel);

        var entries = driver.Nodes().Where(static node => node.Id.Contains("ui/palette/entry/", StringComparison.Ordinal)
            && node.Children.Count > 0).ToList();

        Assert.Equal(UiWidgetCatalog.Widgets.Count, entries.Count);
        Assert.All(entries, static entry => Assert.True(entry.Children.Count(static child =>
            child.Rect is { W: > 4, H: > 4 }) >= 2, entry.Id));
        Assert.All(UiWidgetCatalog.Widgets.Where(static widget => widget.Type.Assembly == typeof(UiWidget).Assembly),
            static widget => Assert.True(UiWidgetIcons.Has(widget.Tag), widget.Tag));
    }

    /// <summary>A click on a group title folds its entries away and another brings them back.</summary>
    [Fact]
    public void PaletteGroupsFold()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiPalettePanel(Workspace, document.Id);

        driver.Click(panel, "ui/palette/group/Display");
        Assert.False(driver.Shows("ui/palette/entry/Display/Image"));

        driver.Click(panel, "ui/palette/group/Display");
        Assert.True(driver.Shows("ui/palette/entry/Display/Image"));
    }

    /// <summary>A click inserts into the primary selected element as its last child.</summary>
    [Fact]
    public void PaletteClickInsertsIntoTheSelectedElement()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiPalettePanel(Workspace, document.Id);
        document.Session.Select(document.Session.Tree.Named("box"));
        FilterPalette(panel, "label");

        driver.Click(panel, "/Label");

        Assert.Equal("Label", document.Session.Tree.Find(document.Session.Tree.Named("box"))!.Elements.Single().LocalName);
    }

    /// <summary>The search field narrows the entries, and an empty search lists them all again.</summary>
    [Fact]
    public void PaletteSearchFiltersTheEntries()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiPalettePanel(Workspace, document.Id);
        driver.Click(panel, "ui/palette/search");
        driver.Input.GetTypedCharacters().Returns("button");
        driver.Draw(panel);
        driver.Input.GetTypedCharacters().Returns(string.Empty);
        driver.Draw(panel);

        Assert.True(driver.Shows("/Button"));
        Assert.False(driver.Shows("/Label"));
    }

    /// <summary>Dropping a palette entry on the top of a row inserts it before that row.</summary>
    [Fact]
    public void DroppingAPaletteEntryInsertsBeforeTheRow()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var palette = new UiPalettePanel(Workspace, document.Id);
        var hierarchy = new UiHierarchyPanel(Workspace, document.Id);
        FilterPalette(palette, "label");
        driver.Draw(palette, hierarchy);
        driver.Draw(palette, hierarchy);
        var row = driver.Node("treeview/row2").Rect;

        driver.Drag([palette, hierarchy], Center(driver.Node("/Label").Rect),
            new Vector2(row.X + row.W / 2, row.Y + row.H * 0.1f));

        Assert.Equal("Label,a,b,box", Names(document.Session, "root"));
    }

    /// <summary>Dragging a selected row moves every selected element, in document order.</summary>
    [Fact]
    public void DraggingASelectedRowMovesTheWholeSelection()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        var (a, b) = (document.Session.Tree.Named("a"), document.Session.Tree.Named("b"));
        document.Session.Select([b, a]);
        driver.Draw(panel);
        var from = driver.Node("treeview/row2").Rect;
        var box = driver.Node("treeview/row4").Rect;

        driver.Drag(panel, Center(from), Center(box));

        Assert.Equal("a,b", Names(document.Session, "box"));
        Assert.Equal("box", Names(document.Session, "root"));
    }

    /// <summary>Dragging a row outside the selection moves only that row and leaves the selection alone.</summary>
    [Fact]
    public void DraggingAnUnselectedRowMovesOnlyIt()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        document.Session.Select([document.Session.Tree.Named("a"), document.Session.Tree.Named("b")]);
        driver.Draw(panel);
        var box = driver.Node("treeview/row4").Rect;
        var above = driver.Node("treeview/row2").Rect;

        driver.Drag(panel, Center(box), new Vector2(above.X + above.W / 2, above.Y + above.H * 0.1f));

        Assert.Equal("box,a,b", Names(document.Session, "root"));
    }

    /// <summary>An element cannot be dropped into its own descendant, and the layout keeps its tree as it was.</summary>
    [Fact]
    public void AnElementCannotMoveIntoItsOwnDescendant()
    {
        var (_, document, _) = project.Open("a.ui",
            """
            <UI>
              <VisualElement name="only">
                <VisualElement name="inner" />
              </VisualElement>
            </UI>
            """);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        var only = driver.Node("treeview/row1").Rect;
        var inner = driver.Node("treeview/row2").Rect;

        driver.Drag(panel, Center(only), Center(inner));

        var onlyElement = document.Session.Tree.Find(document.Session.Tree.Named("only"))!;
        Assert.Equal("inner", onlyElement.Elements.Single().Attribute("name")?.Value);
        Assert.Same(document.Session.Tree.Root, onlyElement.Parent);
    }

    /// <summary>Cut takes the elements out as one undo step and paste puts the clipboard's copy after the selection.</summary>
    [Fact]
    public void CutAndPasteMoveAnElementThroughTheClipboard()
    {
        var (tab, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        document.Session.Select(document.Session.Tree.Named("a"));

        panel.CutSelection();
        driver.Draw(panel);

        Assert.Contains("name=\"a\"", driver.Clipboard.Text, StringComparison.Ordinal);
        Assert.Equal("b,box", Names(document.Session, "root"));
        tab.History.Undo();
        Assert.Equal("a,b,box", Names(document.Session, "root"));

        document.Session.Select(document.Session.Tree.Named("b"));
        panel.PasteSelection(asSibling: true);
        driver.Draw(panel);

        var root = document.Session.Tree.Find(document.Session.Tree.Named("root"))!;
        Assert.Equal(4, root.Elements.Count());
        Assert.Equal("A", root.Elements.ElementAt(2).Attribute("text")?.Value);
        Assert.Equal("box", root.Elements.Last().Attribute("name")?.Value);
    }

    /// <summary>Copy and duplicate work on every selected element, and delete removes the selection again.</summary>
    [Fact]
    public void CopyDuplicateAndDeleteActOnTheWholeSelection()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        document.Session.Select([document.Session.Tree.Named("a"), document.Session.Tree.Named("b")]);

        panel.CopySelection();
        driver.Draw(panel);
        Assert.Contains("name=\"b\"", driver.Clipboard.Text, StringComparison.Ordinal);
        Assert.True(panel.CanPaste);

        panel.DuplicateSelection();
        driver.Draw(panel);
        Assert.Equal(5, document.Session.Tree.Find(document.Session.Tree.Named("root"))!.Elements.Count());

        panel.DeleteSelection();
        driver.Draw(panel);
        Assert.Equal("a,b,box", Names(document.Session, "root"));
    }

    /// <summary>The last visual top-level element of a layout cannot be deleted.</summary>
    [Fact]
    public void TheLastVisualTopLevelElementIsKept()
    {
        var (_, document, _) = project.Open("a.ui", "<UI>\n<VisualElement name=\"only\" />\n</UI>");
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        document.Session.Select(document.Session.Tree.Named("only"));

        Assert.False(panel.CanDelete);
        panel.DeleteSelection();
        driver.Draw(panel);

        Assert.Equal("only", document.Session.Tree.Elements.Last().Attribute("name")?.Value);
    }

    /// <summary>Rename opens the inline field, and its name reaches the document through RenameName.</summary>
    [Fact]
    public void RenameUsesTheInlineField()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        document.Session.Select(document.Session.Tree.Named("a"));
        panel.BeginRename();
        driver.Draw(panel);

        driver.Input.GetTypedCharacters().Returns("X");
        driver.Draw(panel);
        driver.Input.GetTypedCharacters().Returns(string.Empty);
        driver.Input.IsKeyPressed(GKey.Enter).Returns(true);
        driver.Draw(panel);
        driver.Input.IsKeyPressed(GKey.Enter).Returns(false);
        driver.Draw(panel);

        // The field opens with the name selected, so the typed text replaces it, as F2 rename does.
        Assert.Equal("X,b,box", Names(document.Session, "root"));
    }

    /// <summary>The hierarchy search narrows the rows to the matches and their ancestors.</summary>
    [Fact]
    public void TheHierarchySearchFiltersTheRows()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Click(panel, "ui/hierarchy/search");
        driver.Input.GetTypedCharacters().Returns("box");
        driver.Draw(panel);
        driver.Input.GetTypedCharacters().Returns(string.Empty);
        driver.Draw(panel);
        driver.Draw(panel);

        Assert.Contains("VisualElement #box", Labels(document), StringComparison.Ordinal);
        Assert.DoesNotContain("Label #a", Labels(document), StringComparison.Ordinal);
        Assert.Equal("box", document.Hierarchy.Filter);
    }

    /// <summary>Enabled states follow the selection, the clipboard and read-only documents.</summary>
    [Fact]
    public void EnabledStatesFollowSelectionClipboardAndReadOnly()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        Assert.False(panel.CanCut);
        Assert.False(panel.CanPaste);
        Assert.False(panel.CanRename);

        document.Session.Select(document.Session.Tree.Named("a"));
        driver.Draw(panel);
        Assert.True(panel.CanCut && panel.CanRename);
        Assert.False(panel.CanPaste);

        panel.CopySelection();
        driver.Draw(panel);
        Assert.True(panel.CanPaste);

        using var locked = new UiDocumentProject(static _ => true);
        var (_, readOnly, _) = locked.Open("b.ui", Boxes);
        var lockedPanel = new UiHierarchyPanel(locked.Workspace, readOnly.Id);
        readOnly.Session.Select(readOnly.Session.Tree.Named("a"));
        driver.Draw(lockedPanel);
        Assert.True(lockedPanel.CanCopy);
        Assert.False(lockedPanel.CanCut);
        Assert.False(lockedPanel.CanRename);
        Assert.False(lockedPanel.CanPaste);
    }

    /// <summary>Dropping a palette entry on an element in the Canvas inserts it as that element's last child.</summary>
    [Fact]
    public void DroppingAPaletteEntryOnTheCanvasInsertsUnderThePointer()
    {
        var (_, document, _) = project.Open("a.ui",
            """
            <UI>
              <VisualElement name="one" style="width: 300px; height: 80px" />
              <VisualElement name="two" style="width: 300px; height: 80px" />
            </UI>
            """);
        var palette = new UiPalettePanel(Workspace, document.Id);
        var canvas = new UiCanvasPanel(Workspace, document.Id);
        FilterPalette(palette, "label");
        driver.Draw(palette, canvas);
        driver.Draw(palette, canvas);
        var surface = driver.Node("ui/canvas/surface").Rect;
        var scale = surface.W / document.Preview.Width;
        var rect = document.Preview.RectsOf(document.Session.Tree.Named("two"))[0];
        var over = new Vector2(surface.X + (rect.X + rect.W / 2) * scale, surface.Y + (rect.Y + rect.H / 2) * scale);

        driver.Drag([palette, canvas], Center(driver.Node("/Label").Rect), over);

        var two = document.Session.Tree.Find(document.Session.Tree.Named("two"))!;
        Assert.Equal("Label", two.Elements.Single().LocalName);
        Assert.Empty(document.Session.Tree.Find(document.Session.Tree.Named("one"))!.Elements);
    }

    /// <summary>The structure commands are bound in the Hierarchy and the Canvas and act on the Hierarchy's document.</summary>
    [Fact]
    public void TheStructureShortcutsAreBoundInBothPanelsAndRunTheirCommands()
    {
        var (_, document, _) = project.Open("a.ui", Boxes);
        var panel = new UiHierarchyPanel(Workspace, document.Id);
        driver.Draw(panel);
        var shortcuts = Substitute.For<IShortcutService>();
        var commands = Substitute.For<ICommandRegistry>();
        var descriptors = new Dictionary<string, CommandDescriptor>(StringComparer.Ordinal);
        commands.When(registry => registry.Register(Arg.Any<CommandDescriptor>()))
            .Do(call => descriptors[call.Arg<CommandDescriptor>().Id] = call.Arg<CommandDescriptor>());
        var accessor = Substitute.For<IPanelAccessor>();
        accessor.Panel(UiHierarchyPanel.PanelId).Returns(panel);
        using var services = new ServiceCollection().AddSingleton(shortcuts).AddSingleton(accessor).BuildServiceProvider();
        var context = new LivePluginContext(services, Substitute.For<IPanelRegistry>(), commands,
            Substitute.For<IMenuRegistry>())
        { DocumentKinds = Substitute.For<IDocumentKindRegistry>() };

        var withdraw = UiStructureShortcuts.Register(context);

        var cut = new KeyStroke(KeyboardKey.X, KeyModifiers.Ctrl);
        shortcuts.Received().Add(Arg.Is<KeyBinding>(b => b.CommandId == UiStructureShortcuts.CutId && b.Stroke == cut
            && b.Context == UiHierarchyPanel.PanelId));
        shortcuts.Received().Add(Arg.Is<KeyBinding>(b => b.CommandId == UiStructureShortcuts.CutId && b.Stroke == cut
            && b.Context == UiCanvasPanel.PanelId));
        shortcuts.Received().Add(Arg.Is<KeyBinding>(b => b.CommandId == UiStructureShortcuts.PasteSiblingId
            && b.Stroke == new KeyStroke(KeyboardKey.V, KeyModifiers.Ctrl | KeyModifiers.Shift)));
        Assert.False(descriptors[UiStructureShortcuts.CutId].CanExecute!(services));

        document.Session.Select(document.Session.Tree.Named("a"));
        Assert.True(descriptors[UiStructureShortcuts.CutId].CanExecute!(services));
        descriptors[UiStructureShortcuts.DuplicateId].Execute(services);
        driver.Draw(panel);
        Assert.Equal(4, document.Session.Tree.Find(document.Session.Tree.Named("root"))!.Elements.Count());

        withdraw();
        shortcuts.Received().Remove(UiStructureShortcuts.CutId);
        commands.Received().Remove(UiStructureShortcuts.CutId);
    }
}
