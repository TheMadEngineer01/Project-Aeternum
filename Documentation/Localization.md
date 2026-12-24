# IE Mod language packs

Keep each translation in UTF-8 and preserve its keys and numbered arguments. Text review by native speakers and visual inspection at every scale remain pending.

> **Version 5.0.0** includes revised review, cancellation and recovery prompts. UI fallback uses the embedded English catalog. The game controls its own menus and content.

IE Mod follows the game’s text language by default. In **IE Mod options → Controls → IE Mod language**, select a language to override the game for IE Mod’s menus, help, and feedback. Use **Save preferences** to keep that choice. **Use game language** restores automatic selection.

The included languages are English (`en`), French (`fr`), Italian (`it`), German (`de`), Spanish for Spain (`es-ES`), Polish (`pl`), Russian (`ru`), and Korean (`ko`). Korean menus use an available Windows font with Hangul glyphs. English is the fallback when the required glyphs are unavailable.

Version 5.0.0 contains 1,555 entries per bundled language, 493 more than 2.0.1. Merge earlier edits by key. Keep numbered formatting arguments intact. The game supplies native item names, quest content and some descriptions. An internal identifier can appear when display text is unavailable. Automated key and formatting checks do not establish translation quality.

## Keep a translation when updating

1. With the game closed, keep your edited pack outside the plugin folder.
2. Start from the new pack and merge your translations by `id`. Keep the new prompts and numbered arguments.
3. Restart, select the language and check a familiar label and a review prompt. If a line falls back to English, check that entry’s ID and placeholders before replacing the entire pack.

## Add a locale

1. Copy `en.xml` from `BepInEx/plugins/NewIEMod.Diagnostics/Localization` into the same directory using a language tag as the new name, such as `pt-BR.xml`.
2. Update the root `language` attribute to match the filename and save the document as UTF-8. Keep each `id` intact and translate only its text.
3. Preserve every numbered placeholder, including any format or alignment specifier. A translation may reorder placeholders. Write literal XML characters with standard escapes such as `&amp;`.
4. Restart the game and select the new choice under **IE Mod language**.

```xml
<?xml version="1.0" encoding="utf-8"?>
<localization language="pt-BR">
  <text id="ui.close">Fechar</text>
</localization>
```

A partial pack can override individual entries. Missing or incompatible entries fall back through the available parent locale and English. If a pack is malformed, IE Mod uses the next valid catalog. Embedded English keeps the menus usable when the external English file is unavailable. The mod lists and checks eligible files through the verified localization directory. Catalogs accept plain text and reject DTDs, external entities, duplicate IDs, and linked files.

The BepInEx log records language fallback and validation results. For failures shown by the mod's compatibility, activation, and settings handlers, the menu shows a translated message and the log records a stable event identifier with a single-line reason.

The catalogs cover IE Mod text. The game supplies its dialogue, character and item names, native game text, and voice tracks. Technical checks covered all eight bundled catalogs and in-game fallback. A native-speaker review of every entry and every screen layout is outside that scope.

Before upgrading, back up packs you added or edited. Apply edits to a new copy of any bundled pack so you keep the release's current keys and numbered arguments. [Install or update](../INSTALL.md)

[Settings and backups](Save-Recovery.md) · [Troubleshooting](Troubleshooting.md) · [Home](../README.md)
