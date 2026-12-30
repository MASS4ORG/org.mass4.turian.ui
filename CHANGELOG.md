# Changelog

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this brick adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

- Change: take sizes from the theme
- Added: each screen-space panel keeps its own scale
- Added: templates shared between documents #429
- Added: canvas toolbar #431
- Added: style rows in the Inspector #430
- Added: `.ui` preview in the Inspector and the asset browser
- Added: 9-slice eidtor #431
- Added: `.pss` highlighting
- Fixed: palette rows without icons and names #430
- Fixed: `gap`, `border-radius` and `font-size` ignored a value with `px`
- Fixed: a popup opened by selecting it stayed open in the preview

## [3.0.0]

- Changed: assets found by path in games without a shipped `assetCatalog.json`
- Fixed: imported documents no longer store their absolute path
- Removed: `UiDocument.SourcePath`

## [2.5.0]

- Added: palette panel #430 #431
- Added: UI text translated through `ITextLocalizer`
- Added: `UiPointerService` hit test
- Added: UI documents can fit the safe area.
- Changed: controls write back bindings that have no mode
- Changed: .NET 11 #465
- Fixed: text input and clipboard #505
- Fixed: picking locked UI panels in the Scene view

## [2.4.0] - 2026-12-03

- Added: runtime style sheets with `UiController.StyleSheets`.
- Added: starter text and items.
- Added: CLI ui --data mocks `asset://` #440.
- Added: several Guinevere widgets #425.
- Added: popup, dialog, menu and toast widgets #426.
- Added: public widget contract #423.
- Fixed: skip world UI when its scene camera is detached.

## [2.3.0] - 2026-12-01

- Added: Scene and Game preview of every open UI document and viewport selection of painted elements #422.
- Fixed: reload UI panels when an image is reimported #422.
- Added: UI hierarchy editing, Canvas settings, typed click events and GUID focus links #70.
- Fixed: UI edit history coalescing #421.
- Added: UI builder panel #70.
- Changed: Guinevere 7.0.0.
- Added: changes in .ui, .pss and font refresh panels #422.
- Added: UI documents open as workspace tabs #420.

## [2.2.2] - 2026-11-08

- Fixed: lifecycle and service metadata.

## [2.2.1]

- Added: keyboard/gamepad UI navigation #71.
- Changed: UI document previews.
- Fixed: lifecycle and service metadata.

## [2.0.0] - 2026-11-08

- Added: Tooltip element #353.
- Added: ProgressBar element #354.
- Added: Slider, Dropdown and EnumDropdown #342.
- Added: List and Grid elements #355.
- Added: Window element #356.
- Changed: stylesheets are `.pss` files in strict PSS; `.uss` files and the CSS syntax are no longer read #357.
- Added: `turian-cli ui` renders a `.ui` document to a PNG.
- Removed: localization and `UiManager.Locale`.
- Fixed: bricks on Windows.

## [1.3.1] - 2026-11-04

- Fixed: type manifest test with a source checkout of the DataAsset-Driven dependency.

## [1.3.0] - 2026-11-04

- Changed: localized document text from MASS4.Localization #344.
- Fixed: prebuilt assemblies compile against the pinned Guinevere version.
- Fixed: document renderers rebind when switching between editor and Play scenes.

## [1.2.0] - 2026-10-28

- Added: DataAsset button events #55.
- Changed: brick workflows and publisher secret setup.
- Changed: cached UI component discovery.

## [1.1.0] - 2026-10-22

- Fixed: sources and tests build in CI.

## [1.0.1] - 2026-10-22

- Added: Bricks v2 roles and baked twin.

## [1.0.0]

- Added: first release.
