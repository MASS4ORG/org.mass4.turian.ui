# Turian UI

In-game UI built on Guinevere: `.ui` documents, stylesheets, data binding, and screen or world-space panels.

## Screenshots

![Widget showcase: buttons, tabs, inputs, sliders and scrolling in the dark theme](Brick~/Presentation/screenshot-1.png)
![The same showcase with the light style sheet applied](Brick~/Presentation/screenshot-2.png)

Licensed under MPL-2.0. Version and engine compatibility are in `package.json`.

## Install

```sh
turian-cli brick add org.mass4.turian.ui
```

Or enable `org.mass4.turian.ui` from the Bricks panel.

## Use

Add a `UiDocumentComponent` to a node and point it at a `.ui` document. A document lists its elements, an optional controller type and its stylesheets (`<Style src="menu.pss" />`). Stylesheets are `.pss` files in PSS syntax (`property = value;`).

`width` and `height` attributes win over the stylesheets, and the inline `style` wins over both. An `Image` that nothing sizes takes its natural size.

## Layout and screen sizes

`position: absolute` with `left`, `top`, `right` and `bottom` (pixels or `%`) pins an element to its parent's edges, and `aspect-ratio: 16/9` derives the side that has no size. A panel in the `ScaleWithScreenSize` mode is laid out at its `ReferenceResolution`; `ScreenMatchMode` says how it follows other ratios: match the width or the height (`MatchWidthOrHeight` blends them), `Expand` or `Shrink`.

Each screen-space panel keeps its own `ScaleMode`, `ReferenceResolution`, `ScreenMatchMode` and `MatchWidthOrHeight`. For a health bar of constant size at the top right and a toolbar that grows with the screen along the bottom, use two panels:

| Panel | `ScaleMode` | `ReferenceResolution` | Root content |
|---|---|---|---|
| Health bar | `ConstantPixelSize` | not used | `position: absolute; right: 10; top: 10; width: 200; height: 20` |
| Toolbar | `ScaleWithScreenSize` | 1280 × 720 | `position: absolute; left: 0; right: 0; bottom: 0; height: 60` |

At 2560 × 1440 the health bar stays 200 × 20 pixels, and the toolbar is 120 pixels tall over the whole width.

`SortOrder` still decides what is on top. Panels next to each other in that order with the same scale settings share one canvas. The pointer goes to the top canvas under it, and a drag stays where it began. Keys, gamepad and text go to the canvas last pressed or holding the focus, else to the topmost one with controls, so a code-built panel reads no keys while another canvas has them. A modal blocks the canvases below it.

## Templates and variants

A `<Template name="Card">` in the document root is drawn by `<Instance template="Card" title="Shop" />`, where `$title` in the template takes the value. `src` takes the template from another document, and `base` makes a variant: a document that only holds what it changes on the elements of another. Both accept `asset://<guid>`, which survives renames, or a path.

```xml
<Instance src="asset://00000000-0000-0000-0000-000000000000" template="Card" title="Shop" />

<UI base="asset://00000000-0000-0000-0000-000000000000">
  <Override target="title" text="Welcome back" />
  <Insert into="actions"><Button name="credits" text="Credits" /></Insert>
  <Move target="quit" before="options" />
  <Remove target="news" />
</UI>
```

- An `<Override>` replaces whole attributes, `style` included. `<Insert>` and `<Move>` take `into`, `before` or `after`.
- Changes name their element by `name` or `id:<guid>`; `card/title` is the `title` inside the instance `card`. They apply in the order they are written.
- The same four elements inside an `<Instance>` change only that instance.
- Other attributes of a `<Template>` are the defaults of its parameters: `<Template name="Card" title="Untitled">`.
- A `<Slot />` in a template takes the other children of the instance; `<Slot name="footer">` takes those with `slot="footer"` and shows its own content when there are none.
- The style sheets of a referenced document style only the templates it holds.

A move cannot leave its instance, and changes do not reach the content an instance puts into a slot.

## Edit in the studio

A `.ui` file opens with a Hierarchy, a Palette and a Canvas.

- Canvas: drag an element to reorder it or to put it in another container; an absolute one moves freely and the arrow keys nudge it. Double-click text to type over it. The Hand tool, the middle button or Space pans, Ctrl+wheel zooms, and Alt turns snapping off.
- The toolbar picks a device size and shows how the document scales to it, without changing the document.
- Right-click an element for "Extract to Template", "Open Template" (or double-click an instance) and "Create Variant of This Document". The breadcrumb above the canvas leads back. A template of another document is edited and saved there.
- In a variant, and inside an instance, the Hierarchy shows the inherited elements. Editing, moving, adding and deleting them writes only the changes, shown in blue; "Revert" or resetting a row goes back to what is inherited.
- An `Image`, an `ImageButton` or an element with an inline `background-image` has a slices button in its tag on the canvas. It opens the image with four guides: the corners they mark keep their size when the image stretches. The value is `nine-slice` (left, top, right, bottom) on the two tags and `background-slice` (top, right, bottom, left) in a style.

## Data binding

`{Path}` reads a member of the controller, `{Path | converter}` passes it through a converter, and `mode=` picks the direction. Without a mode, an attribute a control writes back (`value`, `checked`, `text` of a `TextArea`, `PasswordInput` or `SearchField`, `selected-index`, `selected-item`, `selected-values`, `open`, `result`, `mixed`, `x`, `y`) stores the player's choice; every other attribute only reads. `mode=OneWay` or `mode=OneTime` never writes. A choice that cannot be stored (missing or read-only member, or the `percent` or `thousands` converter) is logged once per element and attribute; a custom `IValueConverter` that cannot convert back returns false from `CanConvertBack`.

```xml
<Slider value="{Volume}" />
<Toggle value="{IsMuted, mode=OneWay}" />
```

## Translated text

When the game registers an `ITextLocalizer` (the localization brick does), every text attribute, option label and tooltip is looked up each frame by its `<attribute>-key`, else by the text itself, so a locale change shows on the next frame. Bound text is looked up too, and text in no table is shown unchanged. A `Radio`, `Option` or `ButtonGroupItem` without a `value` stands for its authored text, not its translation. Without a localizer the authored text is shown.

## Taps and the game world

While playing, `UiPointerService.IsOverUi(screenPixels)` says whether the UI took a point in its last frame: on painted and interactive elements of screen-space panels, anywhere under a modal, and anywhere while a press that began on the UI is held. Code-built panels count their interactive and `BlockInput` nodes. World-space panels are not included.

```csharp
if (input.WasMouseButtonPressed(MouseButton.Left) && !pointer.IsOverUi(input.MousePosition)) { /* tap the world */ }
```

## Style sheets at runtime

Sheets apply in this order, so a later one wins: the document's `<Style>` entries, `UiDocumentComponent.StyleSheets`, then `UiController.StyleSheets`. Set or edit either list at any time, for example to switch a theme from a click handler:

```csharp
public sealed class MenuController : UiController
{
    // The asset id of the alternative theme, from its .meta file.
    static readonly Guid highContrast = new("00000000-0000-0000-0000-000000000000");

    public void OnHighContrast() => StyleSheets = [new(highContrast)];

    public void OnDefaultTheme() => StyleSheets = [];
}
```

The panel restyles on its next frame (the same frame when set in `OnUpdate`) without being rebuilt: the controller stays bound, and control values, focus and scroll positions are kept.

## Keyboard and gamepad navigation

Buttons, image buttons, toggles, sliders, dropdowns, text fields and tab headers receive focus. Disabled controls and elements with `focusable="false"` are skipped. Set `<UI initial-focus="play" cancel="OnBack">` to choose the initial control and an unclaimed Cancel handler; otherwise the first enabled control receives focus. Style the current control with `:focus` in PSS.

Arrow keys, D-pad and the left stick navigate spatially. Enter/Space or the south face button submits; Escape or the east face button cancels. Tab/Shift+Tab follows document order. Override neighbors by element name with `focus-left`, `focus-right`, `focus-up`, `focus-down`, `focus-next` and `focus-previous`; a missing or disabled neighbor falls back to automatic navigation. For example, `<Button name="play" focus-down="options" click="OnPlay">Play</Button>` links to the control named `options`.

Sliders use their own axis to change value and the perpendicular axis to leave the control. Dropdowns use up/down for selection and left/right to leave while closed; Cancel dismisses an open dropdown before the document handles it. Tab headers submit normally, and the shoulder buttons select the previous/next tab.

Assign `UiDocumentComponent.NavigationActions` to a custom `InputActionsAsset` to rebind navigation. Define a `UI` map with `Navigate` (Vector2, positive Y down), `Submit`, `Cancel`, `Context`, `PreviousTab` and `NextTab` (Button). `Context` (Menu key or gamepad West) opens a `ContextMenu`. `UiNavigationActions.CreateDefault()` provides editable defaults. A composited overlay uses its highest-sort-order panel's map; world panels use their own. Each runtime copies the map's mutable action state, and `UiRuntime.Navigation.Actions` exposes its rebinding service. Text fields retain their editing keys while focused.

## Popups, menus and toasts

Overlay widgets draw above `Window` (z-index 1000) and below tooltips (11000) by default; set `z-index` in PSS to move one. The headless behavior (open, dismissal, placement, menu navigation, toast queue) comes from Guinevere, and each widget renders through PSS parts. Cancel closes an overlay unless a child (an open dropdown, a text field) claims it first. The authoring preview opens a hidden overlay when you select an element inside it, without changing the document.

| Tag | Attributes | Events | PSS parts |
| --- | --- | --- | --- |
| `Popup` | `open`, `x`, `y`, `modal`, `close-on-outside-press`, `close-on-cancel`, `title` | `close` | `Popup`, `Overlay` (modal), `TitleBar`, `Title`, `Content` |
| `ModalPopup` | as `Popup` without `modal`; always centered and modal | `close` | `ModalPopup`, `Overlay`, `TitleBar`, `Title`, `Content` |
| `Dialog` | `open`, `title`, `show-close-button`, `close-text`, `draggable`, `close-on-cancel`, `close-on-outside-press`, `result` | `close` | `Dialog`, `Overlay`, `TitleBar`, `Title`, `CloseButton`, `Content`, `Footer` |
| `DialogButton` | `text`, `result` | `click` | `DialogButton` |
| `Flyout` | `open`, `anchor`, `x`, `y` | `close` | `Flyout`, `Menu`, `MenuItem`, `MenuSeparator`, `MenuShortcut` |
| `ContextMenu` | `open` | `close` | as `Flyout` |
| `MenuItem` | `text`, `shortcut`, `enabled`, `checked` | `click` | `MenuItem` (`:hover`, `:focus`, `:highlighted`, `:checked`, `:disabled`) |
| `MenuSeparator` | none | none | `MenuSeparator` |
| `MenuBar` / `Menu` | `title` on `Menu` | none | `MenuBar`, `MenuTitle` (`:open`), `Menu`, `MenuItem` |
| `Toast` | `text`, `corner`, `duration`, `fade-in-seconds`, `fade-out-seconds`, `max-width`, `padding`, `margin`, `dismiss-on-click` | none | `Toast`, `Accent` |

`Popup`, `ModalPopup` and `Dialog` hold their children as content; a `Dialog` places its `DialogButton` children in the footer, and a button's `result` fills the dialog's `result` as it closes (empty when dismissed). `MenuItem` nests to make a submenu, and a `checked` item toggles its bound value before raising `click`. `Flyout` opens at `anchor` (an element name) or at `x` and `y`; `ContextMenu` opens at a right press on its parent or on the `Context` action (Menu key or gamepad West) while focus is inside it. A `Toast` queues a notification each time its `text` changes to a new non-empty value.

Excalibur properties left out on purpose:

- `Popup`, `ModalPopup`: `classes` and `id` (use the `class` and `name` attributes); the content builder delegate (children replace it); the fixed width and padding (PSS sets them).
- `Dialog`: the `footer` action (`DialogButton` children replace it); the title and footer heights (PSS); the icon glyph (`close-text` replaces it); `classes` and `id`.
- `Flyout`, `ContextMenu`: `position` (`anchor`, `x`, `y` or the pointer replace it); per-item `OnHover` and icon or widget content (items are text); item metrics (PSS `MenuItem` and `MenuSeparator` heights, `min-width`).
- `MenuItem`: icon and custom content (text, shortcut and check only).
- `MenuBar`: `Collapsible` and the published semantics tree.
- `Toast`: `FontSize` and `Classes` (PSS `font-size` and classes); the imperative `Gui.Toast` call and `ClearToasts` (the element is declarative, and the controller has no toast API); the stacking gap, which is fixed.

## Input widgets

Each input has a bindable value that the player's choice is written back to, a `value-changed` event raised once per change, `enabled`, focus and gamepad support, and PSS parts and pseudo-classes; code defaults are only fallbacks where no rule gives a box. The Inspector gets a typed row per attribute, and the authoring preview never changes the document or fires events.

| Tag | Attributes | Events | PSS parts |
| --- | --- | --- | --- |
| `Checkbox` | `checked`, `mixed`, `text` | `value-changed` | `indicator` (`:checked`, `:mixed`) |
| `RadioGroup` | `value`, `selected-index`, `orientation`; `Radio` children with `text`, `value`, `enabled` | `value-changed` | `Radio` (`:checked`), `indicator`, `dot` |
| `ButtonGroup` | `selection` (`none`, `single`, `multiple`), `selected-index`, `selected-values` (comma-separated), `orientation`; `ButtonGroupItem` children with `text`, `value`, `enabled` | `click`, `value-changed` | `ButtonGroupItem` (`:checked`, `:hover`, `:focus`, `:disabled`) |
| `TextArea` | `text`, `placeholder` | `value-changed` | `TextArea` (`selection-color`, `placeholder-color` properties) |
| `PasswordInput` | `text`, `placeholder`, `mask-char` | `value-changed`, `submit` | `PasswordInput` (as `TextArea`) |
| `NumberField` | `value`, `min`, `max`, `format`, `mixed` | `value-changed` | `NumberField` (as `TextArea`) |
| `SearchField` | `text`, `placeholder` | `value-changed`, `submit` | `SearchField`, `SearchIcon`, `ClearButton` |
| `ColorPicker` | `value` (hex), `alpha`, `mode` (`rgb`, `hsv`, `hsl`) | `value-changed` | `ColorPicker`, `ColorPopup`, `ColorArea`, `HueStrip`, `AlphaStrip`, `ColorField`, `ColorHex` |
| `MultiDropdown` | `selected-values` (comma-separated), `placeholder`, `display-member`, `select-all-text`, `clear-text`; `items` binding or `Option` children | `value-changed` | as `Dropdown`, plus selected rows matching `:checked` |

`SearchField` is a single-line text field with a leading search icon and a clear button that shows only while there is text. Cancel clears non-empty text and is claimed; with empty text it passes to the document, and Enter raises `submit`. `RadioGroup` and `ButtonGroup` are one tab stop: arrows along `orientation` move between items, and arrows across it leave the group. `NumberField` commits on Enter or focus loss and reverts text that is not a number; while `mixed` is set it shows a dash until a value is entered. A `PasswordInput` shows only its mask, and the Inspector never reads its text back. `ColorPicker` reads and writes `#rgb`, `#rgba`, `#rrggbb` and `#rrggbbaa`.

Excalibur properties left out on purpose:

- `Checkbox`: none.
- `RadioGroup`: per-item content widgets and `classes`/`id` (items are text; use `class` and `name`).
- `ButtonGroup`: per-item `Content` and the control-role semantics (items are text); `classes` and `id`.
- `TextArea`, `PasswordInput`: `classes` and `id`; the brick adds `placeholder`, and `PasswordInput` adds `mask-char` and `submit`.
- `NumberField`: `step` and `drag-sensitivity`; Excalibur accepts them but does not apply them.
- `SearchField`: none beyond `classes` and `id`.
- `ColorPicker`: `ColorPickerOptions`, the wheel and linear layouts, switching mode in the popup and HDR (one fixed area and strips, `mode` picks the channels).
- `MultiDropdown`: `chips`, `mixed`, `comparer` and `maxVisibleItems` (the list scrolls by PSS; bound items compare by label).

## Render from the command line

The brick adds `turian-cli ui`, which renders a `.ui` document to a PNG without a scene or GPU. Run it inside a project that installs the brick, or name the project with `--cli-project`:

```sh
turian-cli --cli-project path/to/game ui --file Assets/UI/menu.ui --out menu.png --width 1280 --height 720
```

Bind data with `--data '{"Score": 7}'` or `--data-file data.json`.
