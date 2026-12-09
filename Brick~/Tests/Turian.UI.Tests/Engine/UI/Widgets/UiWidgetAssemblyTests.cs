using System.Runtime.CompilerServices;

namespace Turian.Tests;

/// <summary>Widgets from other assemblies: a second brick, a reloaded game, and the precedence between claims on a tag.</summary>
[Collection(SerialTests.Name)]
public sealed class UiWidgetAssemblyTests : IDisposable
{
    readonly WidgetAssemblies assemblies = new();

    /// <inheritdoc/>
    public void Dispose() => assemblies.Dispose();

    /// <summary>A widget compiled into another assembly is discovered and renders with typed properties.</summary>
    [Fact]
    public void WidgetFromSecondAssemblyIsDiscoveredAndRendered()
    {
        var id = WidgetAssemblies.Unique();
        var tag = $"Second{id}";
        var path = assemblies.Compile("second", $"SecondBrick{id}",
            WidgetAssemblies.ProbeSource(tag, "SecondWidget", 1));
        var (assembly, _) = assemblies.Load(path);

        var info = UiWidgetCatalog.Find(tag);

        Assert.NotNull(info);
        Assert.Same(assembly, info.Type.Assembly);
        var size = Assert.Single(info.Properties);
        Assert.Equal("size", size.Attribute);
        Assert.Equal(typeof(int), size.ValueType);
        Assert.Equal(1, size.Default);
        var renderer = Frame($"""<{tag} size="4" />""");
        Assert.Equal([$"probe {tag} size=4"], renderer.Diagnostics);
    }

    /// <summary>
    /// A reloaded assembly replaces the old one: its changed and added properties and its new widget appear, and
    /// once both versions are unloaded the tags fall back to containers and nothing keeps the contexts alive.
    /// </summary>
    [Fact]
    public void ReloadFollowsTheNewVersionAndReleasesTheOldOnes()
    {
        var id = WidgetAssemblies.Unique();
        var changes = 0;
        void OnChanged() => changes++;
        UiWidgetCatalog.Changed += OnChanged;
        try
        {
            var document = UiXmlParser.Parse($"""
                <UI xmlns="https://turian.mass4.org/ui"><VisualElement><Probe{id} /><Extra{id} /></VisualElement></UI>
                """);
            var frames = new UiFrameHarness(document);
            var renderer = frames.Renderer;

            var first = LoadVersion(id, version: 1, renderer, frames);
            var revision = UiWidgetCatalog.Revision;
            var second = LoadVersion(id, version: 2, renderer, frames);

            Assert.True(UiWidgetCatalog.Revision > revision);
            Assert.True(changes >= 2);
            Assert.Contains($"probe Probe{id} size=1", renderer.Diagnostics);
            Assert.Contains($"probe Probe{id} size=5 mode=fast", renderer.Diagnostics);
            Assert.Contains($"probe Extra{id} size=7", renderer.Diagnostics);
            Assert.DoesNotContain(UiWidgetCatalog.Diagnostics, d => d.Contains($"Probe{id}"));

            assemblies.UnloadAll();
            frames.Frame();

            Assert.Null(UiWidgetCatalog.Find($"Probe{id}"));
            Assert.Null(UiWidgetCatalog.Find($"Extra{id}"));
            Assert.Contains(renderer.Diagnostics, d => d.Contains($"Unknown element <Probe{id}>"));
            Assert.Equal($"Probe{id}", document.Root.Children[0].Tag);
            Assert.True(WidgetAssemblies.IsCollected(first), "The first version's load context is still referenced.");
            Assert.True(WidgetAssemblies.IsCollected(second), "The second version's load context is still referenced.");
        }
        finally
        {
            UiWidgetCatalog.Changed -= OnChanged;
        }
    }

    /// <summary>An assembly that references the other one wins a tag, as game code wins over the brick it builds on.</summary>
    [Fact]
    public void ReferencingAssemblyWinsAContestedTag()
    {
        var id = WidgetAssemblies.Unique();
        var tag = $"Contested{id}";
        var baseName = $"Base{id}";
        var basePath = assemblies.Compile("both", baseName, WidgetAssemblies.ProbeSource(tag, "BaseWidget", 1));
        var gamePath = assemblies.Compile("both", $"Game{id}", WidgetAssemblies.ProbeSource(tag, "GameWidget", 2)
            + "\npublic sealed class UsesBase { public BaseWidget? Widget; }", basePath);

        var (@base, game) = assemblies.LoadTogether(basePath, gamePath) is [var first, var second]
            ? (first, second)
            : throw new InvalidOperationException();

        var info = UiWidgetCatalog.Find(tag);
        Assert.NotNull(info);
        Assert.Same(game, info.Type.Assembly);
        Assert.NotSame(@base, info.Type.Assembly);
        Assert.DoesNotContain(UiWidgetCatalog.Diagnostics, d => d.Contains(tag));
    }

    /// <summary>Unrelated assemblies claiming one tag: the smaller assembly name wins and the clash is reported.</summary>
    [Fact]
    public void UnrelatedAssembliesAreOrderedByNameAndReported()
    {
        var id = WidgetAssemblies.Unique();
        var tag = $"Clash{id}";
        var bPath = assemblies.Compile("b", $"UnrelatedB{id}", WidgetAssemblies.ProbeSource(tag, "BWidget", 2));
        var aPath = assemblies.Compile("a", $"UnrelatedA{id}", WidgetAssemblies.ProbeSource(tag, "AWidget", 1));
        assemblies.Load(bPath);
        var (a, _) = assemblies.Load(aPath);

        var info = UiWidgetCatalog.Find(tag);

        Assert.NotNull(info);
        Assert.Same(a, info.Type.Assembly);
        Assert.Contains(UiWidgetCatalog.Diagnostics, d => d.Contains(tag) && d.Contains("AWidget"));
    }

    /// <summary>A reload is newer by its load, whatever order the runtime lists the assemblies in.</summary>
    [Fact]
    public void ReloadOrderIgnoresTheListingOrder()
    {
        var id = WidgetAssemblies.Unique();
        // The catalog stamps the loads it sees from its own initialization on, so it must start first.
        _ = UiWidgetCatalog.Revision;
        var olderPath = assemblies.Compile("v1", $"Listed{id}", WidgetAssemblies.ProbeSource($"Tag{id}", "Old", 1));
        var newerPath = assemblies.Compile("v2", $"Listed{id}", WidgetAssemblies.ProbeSource($"Tag{id}", "New", 2));
        var (older, _) = assemblies.Load(olderPath);
        var (newer, _) = assemblies.Load(newerPath);
        var listed = new[] { newer, older };

        Assert.True(UiWidgetCatalog.LoadedAfter(newer, older, listed));
        Assert.False(UiWidgetCatalog.LoadedAfter(older, newer, listed));
    }

    static UiRenderer Frame(string body)
    {
        var frames = new UiFrameHarness(
            $"""<UI xmlns="https://turian.mass4.org/ui"><VisualElement>{body}</VisualElement></UI>""");
        frames.Frame();
        return frames.Renderer;
    }

    /// <summary>Compiles and loads one version of the probe assembly and renders a frame with it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    WeakReference LoadVersion(string id, int version, UiRenderer renderer, UiFrameHarness frames)
    {
        var source = version == 1
            ? WidgetAssemblies.ProbeSource($"Probe{id}", "ProbeWidget", 1)
            : WidgetAssemblies.ProbeSource($"Probe{id}", "ProbeWidget", 5, withMode: true)
              + "\n" + WidgetAssemblies.ProbeType($"Extra{id}", "ExtraWidget", 7);
        var path = assemblies.Compile($"v{version}", $"Reloadable{id}", source);
        var (assembly, context) = assemblies.Load(path);

        var probe = UiWidgetCatalog.Find($"Probe{id}");
        Assert.NotNull(probe);
        Assert.Same(assembly, probe.Type.Assembly);
        string[] expected = version == 1 ? ["size"] : ["size", "mode"];
        Assert.Equal(expected, probe.Properties.Select(static p => p.Attribute));
        frames.Frame();
        Assert.NotEmpty(renderer.Diagnostics);
        return new WeakReference(context);
    }
}
