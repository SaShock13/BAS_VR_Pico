# BAS VR localization

Unity Localization 1.5.14, locales `ru`, `en`, `zh-Hans`. Russian is the default.

`Translations.tsv` contains the source text and both translations. `\n` represents a newline. Keep numbered placeholders and TMP numeric format specifiers unchanged.

After editing translations, run **Tools → BAS VR → Localization → Configure tables and font**. The resulting `GameText` String Tables and locales are local Addressables included with the player build. New Chinese characters also need to be added to the static `ChineseFallback` font atlas using TMP's Font Asset Creator and the supplied Noto font (OFL license alongside it).

Static scene/prefab text is connected by **Configure menus and text bindings**. Runtime views use `LocalizedGameText.Set`, `Append`, or `SetFormat`. This keeps the original text so changing language refreshes visible labels. Domain identifiers and player-entered names remain unchanged. For dropdowns containing user presets, only the first option is localized.

The language buttons publish `SetLanguageRequest` through the existing EventBus. `LocalizationService` is bound in `EventBusInstaller`. The selection is saved as `BAS_VR.Language`; `BasSavedLocaleSelector` restores it at startup.

`LocalizationVerification.RunChecks()` checks tables, placeholders, glyph coverage, language buttons, persistence, dynamic text, subscription disposal, and the settings pages in all three core scenes without entering Play Mode.
