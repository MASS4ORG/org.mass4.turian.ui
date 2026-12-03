namespace Turian.Tests;

/// <summary>The <c>&lt;Flyout&gt;</c>, <c>&lt;ContextMenu&gt;</c> and <c>&lt;MenuBar&gt;</c> menus and their items.</summary>
public sealed class UiMenuTests
{
    const string sheet = """
        Flyout, ContextMenu { background-color = #0000ff; min-width = 100; }
        Menu { background-color = #0000ff; }
        MenuItem { height = 20; color = transparent; }
        MenuItem:hover, MenuItem:highlighted { background-color = #ffff00; }
        MenuSeparator { height = 9; }
        MenuShortcut { color = transparent; }
        MenuBar { height = 20; background-color = #333333; }
        MenuTitle { color = transparent; width = 40; }
        MenuTitle:open { background-color = #ff0000; }
        Button { width = 40; height = 16; }
        """;

    static IInputHandler Idle => UiFrameHarness.Pointer(-1, -1);

    static IInputHandler Press(float x, float y, bool right = false)
    {
        var input = UiFrameHarness.Pointer(x, y, pressed: true);
        if (right)
        {
            input.IsMouseButtonPressed(GMouseButton.Right).Returns(true);
            input.IsMouseButtonPressed(GMouseButton.Left).Returns(false);
            input.IsMouseButtonDown(GMouseButton.Right).Returns(true);
        }

        return input;
    }

    static IInputHandler Key(GKey key) => UiFrameHarness.Keys(-1, -1, key);

    sealed class Model
    {
        public bool Open { get; set; } = true;

        public bool? Checked { get; set; } = false;

        public List<string> Rows { get; } = ["A", "B"];
    }

    sealed class Counts
    {
        public int Clicks { get; set; }

        public int Closes { get; set; }

        public int Other { get; set; }
    }

    static (UiFrameHarness Ui, Model Model, Counts Counts) Show(string xml, string extraSheet = "")
    {
        var model = new Model();
        var counts = new Counts();
        var ui = new UiFrameHarness($"<UI>{xml}</UI>", sheet + extraSheet);
        ui.Renderer.Bind(model);
        ui.Renderer.Handlers["OnClick"] = () => counts.Clicks++;
        ui.Renderer.Handlers["OnOther"] = () => counts.Other++;
        ui.Renderer.Handlers["OnClose"] = () => counts.Closes++;
        return (ui, model, counts);
    }

    const string flyout = """
        <Flyout x="10" y="10" open="{Open, mode=TwoWay}" close="OnClose">
          <MenuItem text="One" click="OnClick" />
          <MenuSeparator />
          <MenuItem text="Two" shortcut="Ctrl+2" click="OnOther" />
          <MenuItem text="Off" enabled="false" click="OnOther" />
        </Flyout>
        """;

    /// <summary>An open flyout draws its panel; a closed one draws nothing.</summary>
    [Fact]
    public void FlyoutDrawsOnlyWhileOpen()
    {
        var (ui, model, _) = Show(flyout);

        Assert.True(ui.IsColor(ui.Frames(Idle, Idle, Idle), 60, 60, 0, 0, 255));
        model.Open = false;
        Assert.False(ui.IsColor(ui.Frames(Idle, Idle), 60, 60, 0, 0, 255));
    }

    /// <summary>Hovering a row highlights it.</summary>
    [Fact]
    public void HoverHighlightsARow()
    {
        var (ui, _, _) = Show(flyout);

        var pixels = ui.Frames(Idle, Idle, UiFrameHarness.Pointer(30, 20), UiFrameHarness.Pointer(30, 20));

        Assert.True(ui.IsColor(pixels, 90, 20, 255, 255, 0));
    }

    /// <summary>Clicking a row raises its click, closes the flyout and raises close; a disabled row does nothing.</summary>
    [Fact]
    public void ClickingARowActivatesItAndCloses()
    {
        var (ui, model, counts) = Show(flyout);

        ui.Frames(Idle, Idle, Idle, Press(30, 20), Idle, Idle);

        Assert.Equal(1, counts.Clicks);
        Assert.False(model.Open);
        Assert.Equal(1, counts.Closes);
    }

    /// <summary>A disabled row ignores a click and the flyout stays open.</summary>
    [Fact]
    public void DisabledRowsDoNothing()
    {
        var (ui, model, counts) = Show(flyout);

        ui.Frames(Idle, Idle, Idle, Press(30, 68), Idle, Idle);

        Assert.Equal(0, counts.Other);
        Assert.True(model.Open);
    }

    /// <summary>Down and Enter move through the rows and activate one.</summary>
    [Fact]
    public void KeyboardNavigatesAndActivates()
    {
        var (ui, model, counts) = Show(flyout);

        ui.Frames(Idle, Idle, Idle, Key(GKey.Down), Idle, Key(GKey.Enter), Idle, Idle);

        Assert.Equal(1, counts.Clicks + counts.Other);
        Assert.False(model.Open);
    }

    /// <summary>A gamepad navigates and accepts the same way.</summary>
    [Fact]
    public void GamepadNavigatesAndActivates()
    {
        var (ui, model, counts) = Show(flyout);
        var pad = ui.UseGamepad();
        ui.Frames(Idle, Idle, Idle);

        pad.Press(SemanticAction.Down);
        ui.Frame(Idle);
        pad.Release();
        ui.Frame(Idle);
        pad.Press(SemanticAction.Accept);
        ui.Frame(Idle);
        pad.Release();
        ui.Frames(Idle, Idle);

        Assert.Equal(1, counts.Clicks + counts.Other);
        Assert.False(model.Open);
    }

    /// <summary>Cancel closes the flyout, from the keyboard and a gamepad.</summary>
    [Fact]
    public void CancelClosesTheFlyout()
    {
        var (ui, model, counts) = Show(flyout);
        ui.Frames(Idle, Idle, Idle, Key(GKey.Escape), Idle);
        Assert.False(model.Open);
        Assert.Equal(1, counts.Closes);

        var (padUi, padModel, _) = Show(flyout);
        var pad = padUi.UseGamepad();
        padUi.Frames(Idle, Idle, Idle);
        pad.Press(SemanticAction.Cancel);
        padUi.Frame(Idle);
        pad.Release();
        padUi.Frame(Idle);
        Assert.False(padModel.Open);
    }

    /// <summary>A press outside closes the flyout.</summary>
    [Fact]
    public void PressOutsideClosesTheFlyout()
    {
        var (ui, model, _) = Show(flyout);

        ui.Frames(Idle, Idle, Idle, Press(190, 110), Idle);

        Assert.False(model.Open);
    }

    /// <summary>A checkable item toggles its bound state and raises click.</summary>
    [Fact]
    public void CheckableItemTogglesItsBinding()
    {
        var (ui, model, counts) = Show("""
            <Flyout x="10" y="10" open="true">
              <MenuItem text="Grid" checked="{Checked, mode=TwoWay}" click="OnClick" />
            </Flyout>
            """);

        ui.Frames(Idle, Idle, Idle, Press(30, 20), Idle, Idle);

        Assert.True(model.Checked);
        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>A flyout attached to an anchor element opens beside it.</summary>
    [Fact]
    public void FlyoutOpensAtItsAnchor()
    {
        var (ui, _, _) = Show("""
            <Button name="host" />
            <Flyout anchor="host" open="true"><MenuItem text="One" /></Flyout>
            """);

        var pixels = ui.Frames(Idle, Idle, Idle, Idle);

        Assert.True(ui.IsColor(pixels, 40, 26, 0, 0, 255));
    }

    /// <summary>A checked item draws its check mark in the check column.</summary>
    [Fact]
    public void CheckedItemDrawsACheckMark()
    {
        var (ui, _, _) = Show("""
            <Flyout x="10" y="10" open="true">
              <MenuItem text="" checked="true" />
              <MenuItem text="" checked="false" />
            </Flyout>
            """, "MenuItem { color = #00ff00; }");

        var pixels = ui.Frames(Idle, Idle, Idle);

        Assert.True(UiFrameHarness.Contains(pixels, 0, 255, 0), "the check is drawn in the item's color");
    }

    /// <summary>A Repeat of items fills the menu, other children are reported and tooltips are skipped.</summary>
    [Fact]
    public void RepeatedItemsFillTheMenuAndStrayChildrenAreReported()
    {
        var (ui, _, _) = Show("""
            <Flyout x="10" y="10" open="true">
              <Repeat items="{Rows}" as="row"><MenuItem text="{row}" /></Repeat>
              <Tooltip><Label text="tip" /></Tooltip>
              <Label text="stray" />
            </Flyout>
            <MenuBar><Button name="stray" /></MenuBar>
            """);

        var pixels = ui.Frames(Idle, Idle, UiFrameHarness.Pointer(30, 30), UiFrameHarness.Pointer(30, 30));

        Assert.True(ui.IsColor(pixels, 90, 30, 255, 255, 0), "the second repeated row highlights");
        Assert.Equal(2, ui.Renderer.Diagnostics.Count(static d => d.Contains("holds")));
    }

    /// <summary>A flyout anchors to an element named by its authored id.</summary>
    [Fact]
    public void FlyoutAnchorsToAnAuthoredId()
    {
        var (ui, _, _) = Show("""
            <Button id="3f2504e0-4f89-41d3-9a0c-0305e82c3301" />
            <Flyout anchor="id:3f2504e0-4f89-41d3-9a0c-0305e82c3301" open="true"><MenuItem text="One" /></Flyout>
            """);

        var pixels = ui.Frames(Idle, Idle, Idle, Idle);

        Assert.True(ui.IsColor(pixels, 40, 26, 0, 0, 255));
    }

    /// <summary>A flyout waits one frame for its anchor's rect rather than painting at the origin.</summary>
    [Fact]
    public void FlyoutWaitsForItsAnchorBeforePainting()
    {
        var (ui, _, _) = Show("""
            <Button name="host" />
            <Flyout anchor="host" open="true"><MenuItem text="One" /></Flyout>
            """);

        var first = ui.Frame(Idle);
        Assert.False(UiFrameHarness.Contains(first, 0, 0, 255), "nothing paints before the anchor is known");

        var second = ui.Frames(Idle, Idle);
        Assert.True(ui.IsColor(second, 40, 26, 0, 0, 255));
        Assert.False(ui.IsColor(second, 5, 5, 0, 0, 255), "and it never paints at the origin");
    }

    /// <summary>A menu opened by the pointer selects no row; one opened after a key press selects its first row.</summary>
    [Fact]
    public void KeyboardOpenedMenuFocusesTheFirstRowAndPointerOpenedNone()
    {
        var (pointer, _, _) = Show(flyout);
        pointer.Frames(Idle, Idle, UiFrameHarness.Pointer(30, 20), UiFrameHarness.Pointer(30, 20));
        Assert.Null(pointer.FocusedId);

        var (ui, model, _) = Show(flyout);
        model.Open = false;
        ui.Frames(Idle, Key(GKey.Down), Idle);
        Assert.Null(ui.FocusedId);

        model.Open = true;
        ui.Frames(Idle, Idle, Idle);
        Assert.NotNull(ui.FocusedId);
    }

    /// <summary>A menu opened from the gamepad focuses its first row as it opens.</summary>
    [Fact]
    public void GamepadOpenedMenuFocusesTheFirstRowOnOpen()
    {
        var (ui, model, _) = Show(flyout);
        model.Open = false;
        var pad = ui.UseGamepad();
        ui.Frames(Idle, Idle);

        pad.Press(SemanticAction.Down);
        ui.Frame(Idle);
        pad.Release();
        model.Open = true;
        ui.Frames(Idle, Idle);

        Assert.NotNull(ui.FocusedId);
    }

    const string contextArea = """
        <VisualElement name="area">
          <Button name="b" />
          <ContextMenu><MenuItem text="One" click="OnClick" /><MenuItem text="Two" click="OnOther" /></ContextMenu>
        </VisualElement>
        """;

    static (UiFrameHarness Ui, FakeGamepad Pad, Counts Counts) OpenContextMenuWithGamepad()
    {
        var (ui, _, counts) = Show(contextArea);
        var pad = ui.UseGamepad();
        ui.Frames(Idle, Idle);
        Assert.Equal("b", ui.FocusedId);
        UiInputKit.Pad(ui, pad, SemanticAction.Context);
        ui.Frames(Idle, Idle);
        return (ui, pad, counts);
    }

    /// <summary>A right press opens a context menu with no row selected, so Enter runs no row.</summary>
    [Fact]
    public void PointerOpenedContextMenuSelectsNoRow()
    {
        var (ui, _, counts) = Show(contextArea);

        ui.Frames(Idle, Idle, Press(20, 8, right: true), Idle, Idle, Key(GKey.Enter), Idle, Idle);

        Assert.Equal(0, counts.Clicks);
        Assert.Equal(0, counts.Other);
    }

    /// <summary>The context action focuses the first row and Accept runs it.</summary>
    [Fact]
    public void GamepadOpenedContextMenuRunsTheFirstItemOnAccept()
    {
        var (ui, pad, counts) = OpenContextMenuWithGamepad();

        Assert.NotEqual("b", ui.FocusedId);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);

        Assert.Equal(1, counts.Clicks);
        Assert.Equal(0, counts.Other);
    }

    /// <summary>Down and Up move between the rows of a context menu, wrapping.</summary>
    [Fact]
    public void ContextMenuRowsMoveWithDownAndUp()
    {
        var (ui, pad, counts) = OpenContextMenuWithGamepad();

        UiInputKit.Pad(ui, pad, SemanticAction.Down);
        UiInputKit.Pad(ui, pad, SemanticAction.Down);
        UiInputKit.Pad(ui, pad, SemanticAction.Up);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);

        Assert.Equal(1, counts.Other);
        Assert.Equal(0, counts.Clicks);
    }

    /// <summary>Cancel closes the context menu and focus returns to the element that had it.</summary>
    [Fact]
    public void CancelClosesTheContextMenuAndReturnsFocus()
    {
        var (ui, pad, counts) = OpenContextMenuWithGamepad();

        UiInputKit.Pad(ui, pad, SemanticAction.Cancel);
        ui.Frames(Idle, Idle);

        Assert.Equal("b", ui.FocusedId);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);
        Assert.Equal(0, counts.Clicks);
    }

    /// <summary>A key-opened flyout focuses its first row, and Enter or Accept runs it.</summary>
    [Fact]
    public void KeyboardAndGamepadOpenedFlyoutRunTheFirstItemOnAccept()
    {
        var (keys, keysModel, keysCounts) = Show(flyout);
        keysModel.Open = false;
        keys.Frames(Idle, Key(GKey.Down), Idle);
        keysModel.Open = true;
        keys.Frames(Idle, Idle, Key(GKey.Enter), Idle, Idle);
        Assert.Equal(1, keysCounts.Clicks);

        var (ui, model, counts) = Show(flyout);
        model.Open = false;
        var pad = ui.UseGamepad();
        ui.Frames(Idle, Idle);
        UiInputKit.Pad(ui, pad, SemanticAction.Down);
        model.Open = true;
        ui.Frames(Idle, Idle);
        UiInputKit.Pad(ui, pad, SemanticAction.Accept);
        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>A key-opened menu bar title selects its first row; a click selects none.</summary>
    [Fact]
    public void MenuBarTitleOpenedByKeySelectsTheFirstRow()
    {
        var (clicked, _, clickedCounts) = Show(bar);
        clicked.Frames(Idle, Idle, Press(20, 10), Idle, Idle, Key(GKey.Enter), Idle, Idle);
        Assert.Equal(0, clickedCounts.Clicks);

        var (ui, _, counts) = Show(bar);
        ui.Frames(Idle, Idle, Press(20, 10), Idle, Idle, Key(GKey.Escape), Idle);
        ui.Frames(Key(GKey.Enter), Idle, Idle, Key(GKey.Enter), Idle, Idle);

        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>
    /// Entering a submenu by click then Enter works while the pointer stays put; moving it over the menu leaves
    /// keyboard mode, while moving it off the menu keeps it.
    /// </summary>
    [Fact]
    public void ClickingASubmenuRowThenEnterActivatesItsFirstItem()
    {
        const string xml = """
            <Flyout x="10" y="10" open="true">
              <MenuItem text="More"><MenuItem text="Deep" click="OnClick" /></MenuItem>
            </Flyout>
            """;
        var (ui, _, counts) = Show(xml);
        var at = UiFrameHarness.Pointer(30, 20);
        ui.Frames(at, at, Press(30, 20), at, at, UiFrameHarness.Keys(30, 20, GKey.Enter), at, at);
        Assert.Equal(1, counts.Clicks);

        var (moved, _, movedCounts) = Show(xml);
        var over = UiFrameHarness.Pointer(60, 20);
        moved.Frames(at, at, Press(30, 20), at, over, Key(GKey.Enter), over, over);
        Assert.Equal(0, movedCounts.Clicks);

        var (off, _, offCounts) = Show(xml);
        off.Frames(at, at, Press(30, 20), at, Idle, Key(GKey.Enter), Idle, Idle);
        Assert.Equal(1, offCounts.Clicks);
    }

    /// <summary>A submenu opens beside its parent row on hover and activates its own item.</summary>
    [Fact]
    public void SubmenuOpensAndActivates()
    {
        var (ui, _, counts) = Show("""
            <Flyout x="10" y="10" open="true">
              <MenuItem text="More">
                <MenuItem text="Deep" click="OnClick" />
              </MenuItem>
            </Flyout>
            """);

        var hovered = ui.Frames(Idle, Idle, UiFrameHarness.Pointer(30, 20), UiFrameHarness.Pointer(30, 20),
            UiFrameHarness.Pointer(30, 20), UiFrameHarness.Pointer(30, 20));
        Assert.True(ui.IsColor(hovered, 130, 20, 0, 0, 255), "hovering the row opens its submenu beside it");

        ui.Frames(Key(GKey.Down), Idle, Key(GKey.Right), Idle);
        ui.Frames(Key(GKey.Enter), Idle, Idle);

        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>A context menu opens at a right press on its parent and activates items.</summary>
    [Fact]
    public void ContextMenuOpensOnRightPress()
    {
        var (ui, _, counts) = Show("""
            <VisualElement name="area" style="width: 200; height: 120">
              <ContextMenu close="OnClose"><MenuItem text="One" click="OnClick" /></ContextMenu>
            </VisualElement>
            """);

        Assert.False(ui.IsColor(ui.Frames(Idle, Idle), 60, 20, 0, 0, 255));
        var open = ui.Frames(Press(50, 10, right: true), Idle, Idle);
        Assert.True(ui.IsColor(open, 80, 20, 0, 0, 255));

        ui.Frames(Press(60, 20), Idle, Idle);
        Assert.Equal(1, counts.Clicks);
        Assert.Equal(1, counts.Closes);
    }

    /// <summary>A context action from a gamepad opens the context menu of the focused element.</summary>
    [Fact]
    public void ContextActionOpensTheContextMenu()
    {
        var (ui, _, _) = Show("""
            <VisualElement name="area">
              <Button name="b" />
              <ContextMenu><MenuItem text="One" click="OnClick" /></ContextMenu>
            </VisualElement>
            """);
        var pad = ui.UseGamepad();
        var focused = ui.Frames(Idle, Idle, Press(20, 8), Idle, Idle);
        Assert.False(ui.IsColor(focused, 50, 30, 0, 0, 255));

        pad.Press(SemanticAction.Context);
        ui.Frame(Idle);
        pad.Release();
        var pixels = ui.Frames(Idle, Idle);

        Assert.True(ui.IsColor(pixels, 50, 30, 0, 0, 255), "the menu opens below the focused parent");
    }

    const string bar = """
        <MenuBar>
          <Menu title="File">
            <MenuItem text="New" click="OnClick" />
          </Menu>
          <Menu title="Edit">
            <MenuItem text="Undo" click="OnOther" />
          </Menu>
        </MenuBar>
        """;

    /// <summary>The bar draws its titles; a click opens a menu, and its item activates and closes it.</summary>
    [Fact]
    public void MenuBarOpensAMenuAndActivates()
    {
        var (ui, _, counts) = Show(bar);

        var closed = ui.Frames(Idle, Idle, Idle);
        Assert.True(ui.IsColor(closed, 100, 10, 51, 51, 51));

        var open = ui.Frames(Press(20, 10), Idle, Idle);
        Assert.True(ui.IsColor(open, 20, 10, 255, 0, 0), "the title matches :open");
        Assert.True(ui.IsColor(open, 40, 30, 0, 0, 255), "the menu panel shows below");

        ui.Frames(Press(30, 30), Idle, Idle);
        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>With a menu open, hovering another title switches to it.</summary>
    [Fact]
    public void HoveringAnotherTitleSwitchesMenus()
    {
        var (ui, _, _) = Show(bar);
        ui.Frames(Idle, Idle, Press(20, 10), Idle, Idle);

        var pixels = ui.Frames(UiFrameHarness.Pointer(60, 10), UiFrameHarness.Pointer(60, 10), Idle);

        Assert.True(ui.IsColor(pixels, 60, 10, 255, 0, 0));
        Assert.False(ui.IsColor(pixels, 20, 10, 255, 0, 0));
    }

    /// <summary>Cancel and an outside press close the open menu; Down and Enter activate an item.</summary>
    [Fact]
    public void MenuBarClosesAndNavigates()
    {
        var (ui, _, counts) = Show(bar);
        ui.Frames(Idle, Idle, Press(20, 10), Idle, Idle);

        var closed = ui.Frames(Key(GKey.Escape), Idle, Idle);
        Assert.False(ui.IsColor(closed, 20, 10, 255, 0, 0));

        ui.Frames(Press(20, 10), Idle, Idle, Key(GKey.Down), Idle, Key(GKey.Enter), Idle, Idle);
        Assert.Equal(1, counts.Clicks);

        ui.Frames(Press(20, 10), Idle, Idle);
        ui.Frames(Press(190, 110), Idle, Idle);
        Assert.False(ui.IsColor(ui.Frames(Idle), 20, 10, 255, 0, 0));
        Assert.Equal(1, counts.Clicks);
    }

    /// <summary>Items outside a menu report a diagnostic instead of drawing.</summary>
    [Fact]
    public void ItemsOutsideAMenuReportDiagnostics()
    {
        var (ui, _, _) = Show("""<MenuItem text="Lost" /><MenuSeparator /><Menu title="Lost" />""");

        ui.Frames(Idle, Idle);

        Assert.True(ui.Renderer.Diagnostics.Count >= 3);
    }
}
