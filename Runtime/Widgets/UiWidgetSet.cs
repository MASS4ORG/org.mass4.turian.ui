namespace Turian.Engine.UI;

/// <summary>One immutable discovery result of <see cref="UiWidgetCatalog"/>.</summary>
sealed class UiWidgetSet(IReadOnlyList<UiWidgetInfo> widgets, IReadOnlyList<string> diagnostics)
{
    readonly Dictionary<string, UiWidgetInfo> byTag = widgets.ToDictionary(static w => w.Tag, StringComparer.Ordinal);

    /// <summary>The widgets ordered by tag.</summary>
    public IReadOnlyList<UiWidgetInfo> Widgets { get; } = widgets;

    /// <summary>Messages about rejected widgets and contested tags.</summary>
    public IReadOnlyList<string> Diagnostics { get; } = diagnostics;

    /// <summary>The catalog's change count when this set was current.</summary>
    public int Revision { get; set; }

    public UiWidgetInfo? Find(string tag) => byTag.GetValueOrDefault(tag);

    /// <summary>Whether a widget's assembly was released for unloading or failed to initialize since the scan.</summary>
    public bool AnyReleased() =>
        Widgets.Any(static w => CollectibleAssemblies.IsReleased(w.Type.Assembly)
                                || BrokenAssemblies.IsBroken(w.Type.Assembly));

    /// <summary>Whether <paramref name="other"/> holds the same widget types, so nothing observable changed.</summary>
    public bool SameWidgets(UiWidgetSet other) =>
        Widgets.Count == other.Widgets.Count
        && Widgets.Zip(other.Widgets).All(static pair => pair.First.Type == pair.Second.Type);
}
