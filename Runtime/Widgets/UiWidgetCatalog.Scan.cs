using System.Runtime.Loader;
using System.Text;

namespace Turian.Engine.UI;

public static partial class UiWidgetCatalog
{
    static readonly Assembly ownAssembly = typeof(UiWidget).Assembly;

    static UiWidgetSet Scan()
    {
        var diagnostics = new List<string>();
        var claims = new Dictionary<string, List<UiWidgetInfo>>(StringComparer.Ordinal);
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        foreach (var assembly in assemblies.Where(IsCandidate))
        {
            Watch(AssemblyLoadContext.GetLoadContext(assembly));
            foreach (var info in TypesOf(assembly).Select(type => Describe(type, diagnostics)).OfType<UiWidgetInfo>())
            {
                if (!claims.TryGetValue(info.Tag, out var list))
                {
                    claims[info.Tag] = list = [];
                }

                list.Add(info);
            }
        }

        var winners = claims.Values.Select(list => list.Aggregate((a, b) => Contest(a, b, assemblies, diagnostics)));
        return new UiWidgetSet([.. winners.OrderBy(static w => w.Tag, StringComparer.Ordinal)], diagnostics);
    }

    static bool IsCandidate(Assembly assembly)
    {
        if (assembly.IsDynamic || CollectibleAssemblies.IsReleased(assembly) || BrokenAssemblies.IsBroken(assembly))
        {
            return false;
        }

        var context = AssemblyLoadContext.GetLoadContext(assembly);
        return (context is null || !unloading.TryGetValue(context, out _))
               && (assembly == ownAssembly || References(assembly, ownAssembly));
    }

    static bool References(Assembly assembly, Assembly target)
    {
        try
        {
            var name = target.GetName().Name;
            return assembly.GetReferencedAssemblies().Any(reference => reference.Name == name);
        }
        catch (Exception ex) when (BrokenAssemblies.IsLoadFailure(ex))
        {
            return false;
        }
    }

    static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
        catch (Exception ex) when (BrokenAssemblies.IsLoadFailure(ex))
        {
            return [];
        }
    }

    /// <summary>A reloaded copy wins over the older one, a referencing assembly over the one it builds on, else the name.</summary>
    static UiWidgetInfo Contest(UiWidgetInfo a, UiWidgetInfo b, Assembly[] loaded, List<string> diagnostics)
    {
        var first = a.Type.Assembly;
        var second = b.Type.Assembly;
        if (first != second && first.GetName().Name == second.GetName().Name)
        {
            return LoadedAfter(second, first, loaded) ? b : a;
        }

        if (first != second && References(second, first))
        {
            return b;
        }

        if (first != second && References(first, second))
        {
            return a;
        }

        var byAssembly = string.CompareOrdinal(first.GetName().Name, second.GetName().Name);
        var order = byAssembly != 0 ? byAssembly : string.CompareOrdinal(a.Type.FullName, b.Type.FullName);
        var winner = order <= 0 ? a : b;
        var loser = winner == a ? b : a;
        diagnostics.Add($"Widget tag '{a.Tag}' is defined by {a.Type.FullName} and {b.Type.FullName}; " +
                        $"using {winner.Type.FullName}, ignoring {loser.Type.FullName}");
        return winner;
    }

    /// <summary>
    /// Whether <paramref name="second"/> was loaded after <paramref name="first"/>: by stamp if both have one.
    /// </summary>
    internal static bool LoadedAfter(Assembly second, Assembly first, Assembly[] loaded)
    {
        var (secondStamp, firstStamp) = (StampOf(second), StampOf(first));
        return secondStamp != firstStamp
            ? secondStamp > firstStamp
            : Array.IndexOf(loaded, second) > Array.IndexOf(loaded, first);
    }

    /// <summary>The load order of an assembly; 0 when it was loaded before the catalog watched loads.</summary>
    static long StampOf(Assembly assembly) => loadOrder.TryGetValue(assembly, out var stamp) ? stamp.Value : 0;

    static UiWidgetInfo? Describe(Type type, List<string> diagnostics)
    {
        if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition || !typeof(UiWidget).IsAssignableFrom(type)
            || type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is not { } constructor)
        {
            return null;
        }

        UiWidget instance;
        try
        {
            instance = (UiWidget)constructor.Invoke(null);
        }
        catch (TargetInvocationException ex)
        {
            diagnostics.Add($"Widget {type.FullName} was skipped: its constructor threw {ex.InnerException?.Message}");
            return null;
        }

        var meta = type.GetCustomAttribute<UiWidgetAttribute>(inherit: false);
        var events = type.GetCustomAttributes<UiEventAttribute>(inherit: true).Select(static e => e.Name).Distinct();
        return new UiWidgetInfo(type, constructor, TagOf(type, meta), meta?.Category ?? DefaultCategory,
            meta?.Description ?? string.Empty, [.. events], Properties(type, instance, diagnostics));
    }

    static string TagOf(Type type, UiWidgetAttribute? meta)
    {
        if (!string.IsNullOrWhiteSpace(meta?.Tag))
        {
            return meta.Tag;
        }

        const string suffix = "Widget";
        return type.Name.EndsWith(suffix, StringComparison.Ordinal) && type.Name.Length > suffix.Length
            ? type.Name[..^suffix.Length]
            : type.Name;
    }

    static List<UiWidgetProperty> Properties(Type type, UiWidget instance, List<string> diagnostics)
    {
        var result = new List<UiWidgetProperty>();
        var attributes = new HashSet<string>(StringComparer.Ordinal);
        var candidates = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.GetIndexParameters().Length == 0 && p.GetMethod is { IsPublic: true }
                                                                   && p.SetMethod is { IsPublic: true }
                                                                   && !p.IsDefined(typeof(UiIgnoreAttribute), true))
            .OrderBy(static p => Depth(p.DeclaringType)).ThenBy(static p => p.MetadataToken);
        foreach (var property in candidates)
        {
            var attribute = property.GetCustomAttribute<UiAttributeAttribute>(inherit: true)?.Name
                            ?? KebabCase(property.Name);
            var problem = !UiAttributeValue.IsSupported(property.PropertyType)
                ? $"type {property.PropertyType.Name} is not a supported attribute type; mark it [UiIgnore]"
                : IsReserved(attribute) ? $"'{attribute}' is a reserved attribute name"
                : !attributes.Add(attribute) ? $"'{attribute}' is already taken by another property" : null;
            if (problem is not null)
            {
                diagnostics.Add($"{type.Name}.{property.Name} is not an attribute: {problem}");
                continue;
            }

            var isText = property.PropertyType == typeof(string) && property.IsDefined(typeof(UiTextAttribute), true);
            result.Add(new UiWidgetProperty(attribute, property, property.GetValue(instance), isText));
        }

        return result;
    }

    static int Depth(Type? type)
    {
        var depth = 0;
        for (; type?.BaseType is { } parent; type = parent)
        {
            depth++;
        }

        return depth;
    }

    static bool IsReserved(string attribute) =>
        attribute is "name" or "class" or "style" or "id"
        || attribute.StartsWith("binding-", StringComparison.Ordinal)
        || attribute.StartsWith("focus-", StringComparison.Ordinal)
        || attribute.EndsWith("-key", StringComparison.Ordinal)
        || UiXmlParser.IsEventAttribute(attribute);

    /// <summary>Turns <c>ImageNormal</c> into <c>image-normal</c> and <c>UIScale</c> into <c>ui-scale</c>.</summary>
    static string KebabCase(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (!char.IsUpper(name[i - 1])
                                             || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                text.Append('-');
            }

            text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }
}
