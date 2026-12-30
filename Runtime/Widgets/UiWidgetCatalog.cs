using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Threading;

namespace Turian.Engine.UI;

/// <summary>
/// Every <see cref="UiWidget"/> the loaded assemblies define: this one, and each assembly that references it, such as
/// a game or another brick. Discovery is lazy and follows assemblies loading and unloading, so a widget needs no
/// registration anywhere.
/// </summary>
[PublicAPI]
public static partial class UiWidgetCatalog
{
    /// <summary>
    /// Tags the document grammar owns: they are not widgets, and the renderer never reports them as unknown.
    /// </summary>
    static readonly HashSet<string> structuralTags = new(StringComparer.Ordinal)
    {
        "Style", "Template", "Slot", "Instance", "Override", "Insert", "Move", "Remove", "Repeat", "Bindings",
        "Tooltip", "Tab", "Option", "Radio", "ButtonGroupItem",
    };

    static readonly object gate = new();
    static readonly ConditionalWeakTable<AssemblyLoadContext, object> unloading = [];
    static readonly ConditionalWeakTable<AssemblyLoadContext, object> watched = [];
    static readonly object marker = new();
    // GetAssemblies is not in load order, so loads are stamped here to order same-named reloads.
    static readonly ConditionalWeakTable<Assembly, StrongBox<long>> loadOrder = [];
    static volatile bool dirty = true;
    static UiWidgetSet? current;
    static int revision;
    static long loadCount;

    static UiWidgetCatalog()
    {
        AppDomain.CurrentDomain.AssemblyLoad += static (_, args) =>
        {
            loadOrder.AddOrUpdate(args.LoadedAssembly, new StrongBox<long>(Interlocked.Increment(ref loadCount)));
            dirty = true;
        };
    }

    /// <summary>The category of a widget whose <see cref="UiWidgetAttribute"/> names none.</summary>
    public const string DefaultCategory = "Other";

    /// <summary>Raised when the discovered widgets or their metadata change, e.g. after a code reload.</summary>
    public static event Action? Changed;

    /// <summary>Counts the changes of the discovered set; it grows each time <see cref="Changed"/> is raised.</summary>
    public static int Revision => Acquire().Revision;

    /// <summary>Messages about widgets the scan rejected or tags more than one assembly claims.</summary>
    public static IReadOnlyList<string> Diagnostics => Acquire().Diagnostics;

    /// <summary>The discovered widgets, ordered by tag.</summary>
    public static IReadOnlyList<UiWidgetInfo> Widgets => Acquire().Widgets;

    /// <summary>Looks a widget up by element tag.</summary>
    /// <param name="tag">The tag, e.g. <c>Button</c>.</param>
    /// <returns>The widget, or null when no loaded assembly defines the tag.</returns>
    public static UiWidgetInfo? Find(string tag) => Acquire().Find(tag);

    /// <summary>
    /// Whether <paramref name="tag"/> belongs to the document grammar (templates, repeats, tabs) rather than a widget.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>True for a structural tag.</returns>
    public static bool IsStructural(string tag) => structuralTags.Contains(tag);

    /// <summary>The current discovery result; a renderer takes one per frame so the whole frame sees one set.</summary>
    internal static UiWidgetSet Acquire()
    {
        var set = current;
        if (set is not null && !dirty && !set.AnyReleased())
        {
            return set;
        }

        var changed = false;
        lock (gate)
        {
            set = current;
            if (set is null || dirty || set.AnyReleased())
            {
                dirty = false;
                var scanned = Scan();
                changed = set is null || !scanned.SameWidgets(set);
                if (changed)
                {
                    scanned.Revision = ++revision;
                    current = scanned;
                    set = scanned;
                }
            }
        }

        if (changed)
        {
            Changed?.Invoke();
        }

        return set!;
    }

    static void OnUnloading(AssemblyLoadContext context)
    {
        unloading.AddOrUpdate(context, marker);
        lock (gate)
        {
            current = null;
            dirty = true;
        }

        // Rescan now so nothing keeps the unloading types and listeners see the set without them.
        Acquire();
    }

    static void Watch(AssemblyLoadContext? context)
    {
        if (context is { IsCollectible: true } && !watched.TryGetValue(context, out _))
        {
            watched.Add(context, marker);
            context.Unloading += OnUnloading;
        }
    }
}
