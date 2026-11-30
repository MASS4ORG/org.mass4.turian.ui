namespace Turian.Tests;

/// <summary>Pointer routing between overlapping screen-space layers drawn by <see cref="UiManager"/> (#422).</summary>
[Collection(SerialTests.Name)]
public sealed class UiOverlayLayerTests(VulkanFixture fixture) : IClassFixture<VulkanFixture>
{
    static Node Scene(params (int Order, Action<Gui> Build)[] layers)
    {
        var root = new Node { Name = "Root" };
        foreach (var (order, build) in layers)
        {
            var child = new Node { Name = $"Layer{order}" };
            child.AddComponent(new UiDocumentComponent { SortOrder = order, OnBuild = build });
            child.Parent = root;
            root.Children.Add(child);
        }

        root.Awake(null);
        return root;
    }

    static IInputSource Pointer(float x, float y)
    {
        var input = Substitute.For<IInputSource>();
        input.MousePosition.Returns(new Vector2(x, y));
        return input;
    }

    static Action<Gui> Probe(string id, float width, float height, Action<bool> sink) => gui =>
    {
        var node = gui.Node(width, height, id);
        if (gui.Pass == Pass.Pass2Render)
        {
            sink(node.GetInteractable().OnHover());
        }
    };

    /// <summary>A transparent upper layer lets the pointer reach the interactive element of the layer below.</summary>
    [Fact]
    public void ATransparentUpperLayerLetsThePointerReachTheLowerOne()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        bool lower = false, upper = false;
        var root = Scene(
            (0, Probe("lower", 100, 100, hover => lower = hover)),
            (1, gui => gui.Node(200, 200, "blank").HitTestVisible(false)),
            (2, Probe("upper", 10, 10, hover => upper = hover)));
        using var manager = new UiManager(fixture.Vulkan, Pointer(50, 50));

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));

        Assert.True(lower);
        Assert.False(upper);
    }

    /// <summary>
    /// An interactive element of the upper layer is hoverable over a lower layer's area. (Guinevere's polled hover is
    /// not exclusive: where two interactive elements overlap, both report hover.)
    /// </summary>
    [Fact]
    public void AnUpperInteractiveElementIsHoverableOverALowerLayer()
    {
        Assert.SkipUnless(fixture.Available, fixture.SkipReason);
        var upper = false;
        var root = Scene(
            (0, gui => gui.Node(200, 200, "wide")),
            (1, Probe("upper", 100, 100, hover => upper = hover)));
        using var manager = new UiManager(fixture.Vulkan, Pointer(50, 50));

        Assert.NotNull(manager.RenderOverlay(root, 200, 200, 0.016f));
        Assert.True(upper);
    }
}
