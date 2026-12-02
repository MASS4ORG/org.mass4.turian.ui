using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Turian.Tests;

/// <summary>Compiles widget assemblies in memory and loads them into collectible contexts, as a second brick or a reloaded game would be.</summary>
sealed class WidgetAssemblies : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), $"turian-widgets-{Guid.NewGuid():N}");
    readonly List<AssemblyLoadContext> contexts = [];

    /// <summary>A unique suffix for tags and assembly names, so tests sharing the process never see each other's widgets.</summary>
    public static string Unique() => Guid.NewGuid().ToString("N")[..8];

    /// <summary>Source of a widget that reports <c>probe &lt;tag&gt; size=…</c> as a diagnostic each time it renders.</summary>
    public static string ProbeSource(string tag, string type, int size, bool withMode = false) =>
        "using Turian.Engine.UI;\n" + ProbeType(tag, type, size, withMode);

    /// <summary>The widget class of <see cref="ProbeSource"/> alone, to combine several in one assembly.</summary>
    public static string ProbeType(string tag, string type, int size, bool withMode = false)
    {
        var mode = withMode ? "public string Mode { get; set; } = \"fast\";" : string.Empty;
        var report = withMode ? "\" size=\" + Size + \" mode=\" + Mode" : "\" size=\" + Size";
        return $$"""
            [UiWidget(Tag = "{{tag}}")]
            public sealed class {{type}} : UiWidget
            {
                public int Size { get; set; } = {{size}};
                {{mode}}
                protected override void Render(UiWidgetContext ui)
                {
                    ui.Diagnostic("probe {{tag}}" + {{report}});
                    var node = ui.Node();
                    using (node.Enter()) { ui.ReportBounds(node); }
                }
            }
            """;
    }

    /// <summary>Compiles <paramref name="source"/> into <paramref name="assemblyName"/> inside <paramref name="directory"/>.</summary>
    public string Compile(string directory, string assemblyName, string source, params string[] referenced)
    {
        directory = Path.Combine(root, directory);
        Directory.CreateDirectory(directory);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(referenced)
            .Append(typeof(UiWidget).Assembly.Location)
            .Append(typeof(Gui).Assembly.Location)
            .Select(static p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
        var path = Path.Combine(directory, $"{assemblyName}.dll");
        var result = compilation.Emit(path);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return path;
    }

    /// <summary>Loads an assembly into its own collectible context that also resolves its siblings in the same folder.</summary>
    public (Assembly Assembly, AssemblyLoadContext Context) Load(string path)
    {
        var context = new ProbeContext(Path.GetDirectoryName(path)!);
        contexts.Add(context);
        return (context.LoadFromAssemblyPath(path), context);
    }

    /// <summary>Loads assemblies, which may reference each other, into one collectible context, in the order given.</summary>
    public Assembly[] LoadTogether(params string[] paths)
    {
        var context = new ProbeContext(Path.GetDirectoryName(paths[0])!);
        contexts.Add(context);
        return [.. paths.Select(context.LoadFromAssemblyPath)];
    }

    /// <summary>
    /// Releases the caches that know the types of every loaded context and unloads them, as a code reload does. The
    /// contexts stay loaded, and strongly held, until this runs.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UnloadAll()
    {
        foreach (var context in contexts)
        {
            CollectibleAssemblies.Release(context.Assemblies.ToArray());
            context.Unload();
        }

        contexts.Clear();
    }

    /// <summary>Whether the garbage collector reclaims what <paramref name="reference"/> points at.</summary>
    public static bool IsCollected(WeakReference reference)
    {
        for (var attempt = 0; reference.IsAlive && attempt < 40; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(10);
        }

        return !reference.IsAlive;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        UnloadAll();
        try { Directory.Delete(root, recursive: true); }
        catch (IOException) { /* an assembly file can stay mapped until the context is finalized */ }
        catch (UnauthorizedAccessException) { /* same, on Windows */ }
    }

    sealed class ProbeContext(string directory) : AssemblyLoadContext($"probe-{Guid.NewGuid():N}", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = Path.Combine(directory, $"{assemblyName.Name}.dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
