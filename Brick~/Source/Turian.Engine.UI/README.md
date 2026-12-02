# Turian UI runtime

UI documents, stylesheets, binding and Skia rendering for screen and world panels. Implements the engine's UI presenter contract through Guinevere.

Building this project updates the UI brick's `Brick~/Precast/lib/` payload. Consumers install the brick instead of compiling this source folder.

## Custom widgets

A widget is an element type of a `.ui` document. Any assembly that references `Turian.Engine.UI`, such as a game or another brick, can add one by subclassing `UiWidget`. There is no registration: `UiWidgetCatalog` scans the loaded assemblies for concrete, non-generic `UiWidget` subclasses with a public parameterless constructor, and the editor lists them.

The element tag is the class name without a trailing `Widget`. `[UiWidget(Tag = "...", Category = "...", Description = "...")]` overrides it and groups the widget in the editor's Add child menu and gives it a tooltip.

Every public instance property with a public getter and setter is an attribute, named in kebab-case (`ImageNormal` is `image-normal`), or by `[UiAttribute("name")]`. The renderer assigns each property before every `Render`: the bound value (`binding-<attribute>`), else the authored attribute, else the default a fresh instance has. An attribute that does not parse keeps the default and reports a diagnostic once. The supported types are `string`, `bool`, `int`, `float`, `double`, enums, `Guinevere.Color`, `Guid` and the nullable forms of these; `UiAttributeValue` converts them. `[UiIgnore]` keeps a property out. The names `name`, `class`, `style`, `id`, `binding-*`, `*-key`, `focus-*` and the standard event names are reserved, so a property that clashes is skipped with a diagnostic.

`[UiText]` marks a string property as player-facing text: it receives the localized value, honouring `<attribute>-key`, and the attribute named `text` falls back to the element's inner text. `[UiEvent("name")]` declares an event the widget raises with `ui.Raise("name")`; the editor offers a DataAsset event picker for it and the handler resolves like a button's `click`.

`Render(UiWidgetContext ui)` is the only door to the renderer. The context gives the `Gui`, the element, `Node()` for a styled layout node, `ReportBounds`, `DrawBackground`, `DrawLabel`, `Style`, `Font`, `Image`, `Activate`, `RegisterNavigation`, `Clip`, `RenderChildren` and `Diagnostic`. A widget instance lives per element occurrence, so keep state that must outlive a reload or a rebuilt panel in `ui.GetState` and `ui.SetState`. `ui.Value(attribute, authored)` returns the bound value, else the kept value, else the authored one, and `ui.SetValue(attribute, value)` stores it and writes a two-way binding.

Widgets follow code reload. When an assembly loads or unloads the catalog rescans, the renderer swaps instances whose type changed, and the Inspector describes the element again. A tag whose assembly is gone renders as a plain container with a diagnostic and the source is never changed. When two assemblies claim a tag, a reloaded copy of the same assembly replaces the older one, an assembly that references the other wins (game code over a brick), and unrelated assemblies are ordered by assembly name with a diagnostic.

```csharp
using Guinevere;
using Turian.Engine.UI;

[UiWidget(Category = "Game", Description = "A health bar.")]
[UiEvent("emptied")]
public sealed class HealthBarWidget : UiWidget
{
    public float? Value { get; set; }

    public float Max { get; set; } = 100f;

    [UiText]
    public string Caption { get; set; } = string.Empty;

    protected override void Render(UiWidgetContext ui)
    {
        var value = ui.Value("value", Value) ?? Max;
        var node = ui.Node();
        using (node.Enter())
        {
            ui.DrawBackground();
            ui.DrawLabel($"{Caption} {value:0}/{Max:0}");
            ui.ReportBounds(node);
        }

        if (ui.Gui.Pass != Pass.Pass2Render)
        {
            return;
        }

        var empty = value <= 0f;
        if (empty && !ui.GetState("empty", false))
        {
            ui.Raise("emptied");
        }

        ui.SetState("empty", empty);
    }
}
```

The widget above is written as `<HealthBar value="40" max="100" caption="HP" emptied="asset://..." />`.
