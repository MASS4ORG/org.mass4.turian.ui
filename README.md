# Turian UI

In-game UI built on Guinevere: `.ui` documents, stylesheets, data binding, and screen or world-space panels.

Licensed under MPL-2.0. Version and engine compatibility are in `package.json`.

## Install

```sh
turian-cli brick add org.mass4.turian.ui
```

Or enable `org.mass4.turian.ui` from the Bricks panel.

## Use

Add a `UiDocumentComponent` to a node and point it at a `.ui` document. A document lists its elements, an optional controller type and its stylesheets (`<Style src="menu.pss" />`). Stylesheets are `.pss` files in PSS syntax (`property = value;`).

## Keyboard and gamepad navigation

Buttons, image buttons, toggles, sliders, dropdowns, text fields and tab headers receive focus. Disabled controls and elements with `focusable="false"` are skipped. Set `<UI initial-focus="play" cancel="OnBack">` to choose the initial control and an unclaimed Cancel handler; otherwise the first enabled control receives focus. Style the current control with `:focus` in PSS.

Arrow keys, D-pad and the left stick navigate spatially. Enter/Space or the south face button submits; Escape or the east face button cancels. Tab/Shift+Tab follows document order. Override neighbors by element name with `focus-left`, `focus-right`, `focus-up`, `focus-down`, `focus-next` and `focus-previous`; a missing or disabled neighbor falls back to automatic navigation. For example, `<Button name="play" focus-down="options" click="OnPlay">Play</Button>` links to the control named `options`.

Sliders use their own axis to change value and the perpendicular axis to leave the control. Dropdowns use up/down for selection and left/right to leave while closed; Cancel dismisses an open dropdown before the document handles it. Tab headers submit normally, and the shoulder buttons select the previous/next tab.

Assign `UiDocumentComponent.NavigationActions` to a custom `InputActionsAsset` to rebind navigation. Define a `UI` map with `Navigate` (Vector2, positive Y down), `Submit`, `Cancel`, `PreviousTab` and `NextTab` (Button). `UiNavigationActions.CreateDefault()` provides editable defaults. A composited overlay uses its highest-sort-order panel's map; world panels use their own. Each runtime copies the map's mutable action state, and `UiRuntime.Navigation.Actions` exposes its rebinding service. Text fields retain their editing keys while focused.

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

`Popup`, `ModalPopup` and `Dialog` hold their children as content; a `Dialog` places its `DialogButton` children in the footer, and a button's `result` fills the dialog's `result` as it closes (empty when dismissed). `MenuItem` nests to make a submenu, and a `checked` item toggles its bound value before raising `click`. `Flyout` opens at `anchor` (an element name) or at `x` and `y`; `ContextMenu` opens at a right press on its parent or the gamepad Context action while focus is inside it. A `Toast` queues a notification each time its `text` changes to a new non-empty value.

Excalibur properties left out on purpose:

- `Popup`, `ModalPopup`: `classes` and `id` (use the `class` and `name` attributes); the content builder delegate (children replace it); the fixed width and padding (PSS sets them).
- `Dialog`: the `footer` action (`DialogButton` children replace it); the title and footer heights (PSS); the icon glyph (`close-text` replaces it); `classes` and `id`.
- `Flyout`, `ContextMenu`: `position` (`anchor`, `x`, `y` or the pointer replace it); per-item `OnHover` and icon or widget content (items are text); item metrics (PSS `MenuItem` and `MenuSeparator` heights, `min-width`).
- `MenuItem`: icon and custom content (text, shortcut and check only).
- `MenuBar`: `Collapsible` and the published semantics tree.
- `Toast`: `FontSize` and `Classes` (PSS `font-size` and classes); the imperative `Gui.Toast` call and `ClearToasts` (the element is declarative, and the controller has no toast API); the stacking gap, which is fixed.

## Render from the command line

The brick adds `turian-cli ui`, which renders a `.ui` document to a PNG without a scene or GPU. Run it inside a project that installs the brick, or name the project with `--cli-project`:

```sh
turian-cli --cli-project path/to/game ui --file Assets/UI/menu.ui --out menu.png --width 1280 --height 720
```

Bind data with `--data '{"Score": 7}'` or `--data-file data.json`.
