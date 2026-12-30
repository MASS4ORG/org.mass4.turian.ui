using Microsoft.Extensions.DependencyInjection;

namespace Turian.Tests;

/// <summary>Screen-space panels that each keep their own scale in one overlay.</summary>
[Collection(SerialTests.Name)]
public sealed class UiOverlayScaleTests(VulkanFixture fixture) : IClassFixture<VulkanFixture>
{
    static readonly GuiColor red = GuiColor.FromArgb(255, 255, 0, 0);
    static readonly GuiColor green = GuiColor.FromArgb(255, 0, 255, 0);

    /// <summary>A code-built control that records what reaches it.</summary>
    sealed class Probe
    {
        public bool Hover { get; set; }
        public bool Dragging { get; set; }
        public bool Focused { get; set; }
        public int Clicks { get; set; }
        public string Text { get; set; } = string.Empty;
        public Vector2 Pointer { get; set; }
        public Gui? Gui { get; set; }
    }

    static Action<Gui> Control(Probe probe, Func<Vector2, Rect> place, GuiColor color, bool field = false) => gui =>
    {
        var r = place(new Vector2(gui.ScreenRect.W, gui.ScreenRect.H));
        var node = gui.Node(r.W, r.H).Absolute(r.X, r.Y);
        using (node.Enter())
        {
            if (field)
            {
                gui.RegisterFocusable();
                gui.Focus.RegisterTextInput(node.Id);
            }

            if (gui.Pass != Pass.Pass2Render)
            {
                return;
            }

            gui.DrawBackgroundRect(color);
            var interactable = gui.GetInteractable();
            probe.Gui = gui;
            probe.Pointer = gui.Input.MousePosition;
            probe.Hover = interactable.OnHover();
            probe.Dragging = !field && interactable.OnDrag(out _);
            if (interactable.OnClick())
            {
                probe.Clicks++;
                if (field) { gui.RequestFocus(FocusReason.Mouse); }
            }

            probe.Focused = field && gui.HasFocus();
            if (probe.Focused)
            {
                probe.Text += gui.Input.GetTypedCharacters();
            }
        }
    };

    static UiDocumentComponent Fixed(Action<Gui> build, int order = 0) => new() { OnBuild = build, SortOrder = order };

    static UiDocumentComponent Scaled(Action<Gui> build, int order = 1) => new()
    {
        OnBuild = build,
        SortOrder = order,
        ScaleMode = UiScaleMode.ScaleWithScreenSize,
        ReferenceResolution = new Int2(100, 100),
    };

    static Node Scene(params UiDocumentComponent[] panels)
    {
        var root = new Node { Name = "Root" };
        foreach (var panel in panels)
        {
            var child = new Node { Name = "Panel", Parent = root };
            child.AddComponent(panel);
            root.Children.Add(child);
        }

        root.Awake(null);
        return root;
    }

    static void Frame(UiManager manager, Node root, BufferedInputSource input, int size = 200)
    {
        Assert.NotNull(manager.RenderOverlay(root, size, size, 0.016f));
        input.NewFrame();
    }

    static void Move(UiManager manager, Node root, BufferedInputSource input, float x, float y)
    {
        input.PushMouseMove(new Vector2(x, y));
        Frame(manager, root, input);
        Frame(manager, root, input);
    }

    static void Click(UiManager manager, Node root, BufferedInputSource input, float x, float y)
    {
        Move(manager, root, input, x, y);
        input.PushMouseDown(SilkMouseButton.Left);
        Frame(manager, root, input);
        input.PushMouseUp(SilkMouseButton.Left);
        Frame(manager, root, input);
        Frame(manager, root, input);
        Frame(manager, root, input);
    }

    // The overlay as the viewport composites it, in BGRA.
    byte[] Pixels(UiManager manager, Node root, int width, int height)
    {
        using var viewer = new SceneViewerService(fixture.Vulkan, new AssetDatabase(), (uint)width, (uint)height);
        viewer.OverlayTexture = manager.RenderOverlay(root, width, height, 0.016f);
        viewer.Render(new Node(), 0.016);
        var pixels = new byte[width * height * 4];
        viewer.CopyPixels(pixels);
        return pixels;
    }

    static Rect Bounds(byte[] pixels, int width, byte r, byte g, byte b)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (Math.Abs(pixels[i] - b) > 40 || Math.Abs(pixels[i + 1] - g) > 40 || Math.Abs(pixels[i + 2] - r) > 40)
            {
                continue;
            }

            var (x, y) = (i / 4 % width, i / 4 / width);
            (left, top) = (Math.Min(left, x), Math.Min(top, y));
            (right, bottom) = (Math.Max(right, x), Math.Max(bottom, y));
        }

        return right < 0 ? default : new Rect(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>The health bar keeps its pixels while the toolbar stretches over the width and scales.</summary>
    [Theory]
    [InlineData(1280, 720, 60)]
    [InlineData(2560, 1440, 120)]
    public void AHealthBarAndAToolbarKeepTheirOwnScale(int width, int height, int toolbar)
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var health = Fixed(Control(new Probe(), static screen => new Rect(screen.X - 210, 10, 200, 20), red));
        var bar = Scaled(Control(new Probe(), static screen => new Rect(0, screen.Y - 60, screen.X, 60), green));
        bar.ReferenceResolution = new Int2(1280, 720);
        using var manager = new UiManager(fixture.Vulkan);

        var pixels = Pixels(manager, Scene(health, bar), width, height);

        Assert.Equal(new Rect(width - 210, 10, 200, 20), Bounds(pixels, width, 255, 0, 0));
        Assert.Equal(new Rect(0, height - toolbar, width, toolbar), Bounds(pixels, width, 0, 255, 0));
    }

    /// <summary>Each canvas rasterises its text at its own scale.</summary>
    [Fact]
    public void TextIsSizedByItsCanvasScale()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        static Action<Gui> Label(float x, GuiColor color) => gui =>
        {
            using (gui.Node(80, 40).Absolute(x, 0).Enter())
            {
                gui.DrawText("HHH", 20, color);
            }
        };
        using var manager = new UiManager(fixture.Vulkan);

        var pixels = Pixels(manager, Scene(Fixed(Label(100, red)), Scaled(Label(0, green))), 200, 200);

        var plain = Bounds(pixels, 200, 255, 0, 0);
        var doubled = Bounds(pixels, 200, 0, 255, 0);
        Assert.InRange(plain.H, 10, 20);
        Assert.InRange(doubled.H / plain.H, 1.8f, 2.2f);
        Assert.InRange(doubled.W / plain.W, 1.8f, 2.2f);
    }

    /// <summary>
    /// A higher canvas blocks the one below where they overlap, and each canvas reads the pointer in its own units.
    /// </summary>
    [Fact]
    public void TheTopCanvasUnderThePointerTakesIt()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe lower = new(), upper = new();
        var root = Scene(
            Fixed(Control(lower, static _ => new Rect(0, 0, 150, 150), red)),
            Scaled(Control(upper, static _ => new Rect(0, 0, 40, 40), green)));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };

        Click(manager, root, input, 60, 60);
        Assert.Equal((false, true), (lower.Hover, upper.Hover));
        Assert.Equal((0, 1), (lower.Clicks, upper.Clicks));
        Assert.Equal(new Vector2(30, 30), upper.Pointer);

        Click(manager, root, input, 120, 120);
        Assert.Equal((true, false), (lower.Hover, upper.Hover));
        Assert.Equal((1, 1), (lower.Clicks, upper.Clicks));
        Assert.Equal(new Vector2(120, 120), lower.Pointer);
    }

    /// <summary>A drag stays with its canvas while it crosses a higher one.</summary>
    [Fact]
    public void ADragStaysWithItsCanvas()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe lower = new(), upper = new();
        var root = Scene(
            Fixed(Control(lower, static _ => new Rect(100, 100, 50, 50), red)),
            Scaled(Control(upper, static _ => new Rect(0, 0, 40, 40), green)));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };

        Move(manager, root, input, 120, 120);
        input.PushMouseDown(SilkMouseButton.Left);
        Frame(manager, root, input);
        Move(manager, root, input, 40, 40);

        Assert.True(lower.Dragging);
        Assert.False(upper.Hover);

        input.PushMouseUp(SilkMouseButton.Left);
        Frame(manager, root, input);
        Frame(manager, root, input);
        Assert.True(upper.Hover);
        Assert.Equal(0, upper.Clicks);
    }

    /// <summary>Text goes to the canvas last pressed, and only that one keeps the text focus.</summary>
    [Fact]
    public void FocusAndTextMoveBetweenCanvases()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe left = new(), right = new();
        var root = Scene(
            Fixed(Control(left, static _ => new Rect(100, 100, 50, 50), red, field: true)),
            Scaled(Control(right, static _ => new Rect(0, 0, 30, 30), green, field: true)));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };

        Click(manager, root, input, 120, 120);
        input.TypeText("a");
        Frame(manager, root, input);
        Assert.Equal((true, false), (left.Focused, right.Focused));

        Click(manager, root, input, 20, 20);
        input.TypeText("b");
        Frame(manager, root, input);
        Assert.Equal((false, true), (left.Focused, right.Focused));
        Assert.Equal(("a", "b"), (left.Text, right.Text));
    }

    /// <summary>A canvas is kept by its panels, so resizing or toggling another panel keeps focus and state.</summary>
    [Fact]
    public void StateSurvivesResizeAndOtherPanelsToggling()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe low = new(), high = new();
        var middle = Scaled(static _ => { }, order: 1);
        var root = Scene(
            Fixed(Control(low, static _ => new Rect(100, 100, 50, 50), red, field: true)),
            middle,
            Fixed(Control(high, static _ => new Rect(160, 0, 30, 30), green, field: true), order: 2));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };
        Click(manager, root, input, 170, 10);
        var gui = high.Gui;

        Frame(manager, root, input, 300);
        middle.Node!.IsActive = false;
        Frame(manager, root, input);
        Frame(manager, root, input);
        middle.Node.IsActive = true;
        Frame(manager, root, input);

        Assert.True(high.Focused);
        Assert.Same(gui, high.Gui);
        Assert.NotSame(low.Gui, high.Gui);
    }

    /// <summary>Panels that share a scale share one context, whatever their settings' unused values.</summary>
    [Fact]
    public void EqualScalesShareOneCanvas()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe first = new(), second = new();
        var other = Fixed(Control(second, static _ => new Rect(50, 0, 20, 20), green), order: 1);
        other.ReferenceResolution = new Int2(10, 10);
        var root = Scene(Fixed(Control(first, static _ => new Rect(0, 0, 20, 20), red)), other);
        using var manager = new UiManager(fixture.Vulkan);

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.Same(first.Gui, second.Gui);
    }

    /// <summary>Keys and Tab reach the topmost canvas that has controls when none has the focus.</summary>
    [Fact]
    public void TabFocusesTheTopmostCanvasWithControls()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        Probe field = new(), label = new();
        var root = Scene(
            Fixed(Control(field, static _ => new Rect(100, 100, 50, 50), red, field: true)),
            Scaled(Control(label, static _ => new Rect(0, 0, 30, 30), green)));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };
        Frame(manager, root, input);

        input.PushKeyDown(Key.Tab);
        Frame(manager, root, input);
        input.PushKeyUp(Key.Tab);
        Frame(manager, root, input);
        Frame(manager, root, input);

        Assert.True(field.Focused);
    }

    /// <summary>A modal in a higher canvas blocks the whole canvas below.</summary>
    [Fact]
    public void AModalBlocksLowerCanvases()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var lower = new Probe();
        var root = Scene(
            Fixed(Control(lower, static _ => new Rect(100, 100, 50, 50), red)),
            Scaled(static gui =>
            {
                using (gui.Node(gui.ScreenRect.W, gui.ScreenRect.H).Absolute(0, 0).BlockInput().Enter()) { }
            }));
        var input = new BufferedInputSource();
        using var manager = new UiManager(fixture.Vulkan, input) { IsPlaying = true };

        Click(manager, root, input, 120, 120);

        Assert.False(lower.Hover);
        Assert.Equal(0, lower.Clicks);
    }

    /// <summary>Gameplay's pointer test and picking use each panel's scale.</summary>
    [Fact]
    public void PointerAreasAndPickingFollowEachScale()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var pointer = new UiPointerService();
        using var services = new ServiceCollection().AddSingleton(pointer).BuildServiceProvider();
        var root = Scene(
            Fixed(static gui =>
            {
                using (gui.Node(20, 20).Absolute(150, 150).BlockInput().Enter()) { }
            }),
            Scaled(static gui =>
            {
                using (gui.Node(30, 30).Absolute(10, 10).BlockInput().Enter()) { }
            }));
        using var manager = new UiManager(fixture.Vulkan, services: services) { IsPlaying = true };

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.True(pointer.IsOverUi(new Vector2(160, 160)));
        Assert.True(pointer.IsOverUi(new Vector2(70, 70)));
        Assert.False(pointer.IsOverUi(new Vector2(100, 100)));
    }
}
