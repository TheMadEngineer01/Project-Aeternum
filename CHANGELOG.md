# IE Mod: Definitive Edition changelog

## 5.1.0 · Window controls and faster walking switches

- Fixed the long pause when switching between walking and running from **Controls** or the **Toggle walking** shortcut. Fast scouting uses the same movement controls.
- IE Mod prepares movement hooks at activation and checks the game, loader, protected files and patch ownership on each switch. Disabling IE Mod releases its hooks and file handles. The game still controls combat movement.
- Restyled the toolkit with flat controls, a midnight-blue panel, gold selection marks, a Watcher emblem and help that follows pointer or navigation focus.
- Added minimize, maximize and restore controls. Double-click the title bar to switch sizes. Drag a maximized window by its title bar to restore and move it.
- Grouped window position, resizing, opacity and the existing profile scales under **Window settings**. The layout file remembers maximization separately from the restored size and position.
- Kept all nineteen categories and existing settings and shortcuts. The **Stronghold** page opens an illustrated Caed Nua overview with links to its eight management pages.
- Extended all eight bundled language packs with window controls, scale guidance and stronghold overview labels.

[How to update](INSTALL.md#update-or-reinstall) · [Verification and limits](Documentation/Verification.md)

## 5.0.0 · The Watcher's Toolkit

This version brings the combat, inventory, equipment and interface changes from the 3.x and 4.x development checkpoints together in one release.

- Added **Always reveal enemy defenses** under **Interface**. The optional display setting applies across encounters and uses current enemy values.
- Fixed a local map timing issue that could discard a walking order just as the map closed. Input and route checks still apply.
- Added fourteen session-only custom difficulty sliders. The game’s difficulty remains the baseline. Enemies and party members have separate controls, with individual and combined resets.
- Added a check for overlapping damage and recovery settings and for other mods controlling the same difficulty methods.
- Preserved eligible combatants’ wounded Health and Endurance percentages when their maximums change. Combat level changes affect combat calculations only.
- Fixed paid retraining on supported class-converted companions and allowed a matching empty talent selection for eligible hired adventurers. Existing signature, identity and payment checks remain in place.
- Updated difficulty labels and help in all eight languages. English fallback ships in the core assembly.

- Added removable [local companion records](Documentation/Save-Recovery.md#companion-edits) for confirmed base scores. Matching checks use the exact save and companion. Existing name-based imports remain available.
- Gave known requirements priority when the eight-line dialogue preview fills up. Optional consequence hints use the remaining space.
- Preserved both startup and cleanup diagnostics if both operations fail.

- Added optional [encounter loot recovery](Documentation/User-Guide.md#loot-recovery), including source review, filters and direct stash delivery. Automatic transfers start off.
- Added a separate list of eligible keys and quest items with a manual backup acknowledgement and review.
- Added recipient and capacity reviews, optional stash overflow, item provenance checks and more precise removal rules.
- Added optional cleanup of eligible newly sold equipment. Keep Uniques starts enabled. Removing a sale ends buyback for that item.
- Added a review for advancing an equipped, eligible soulbound item by one stage. Keep a checkpoint and close item inspection before reloading.
- Added menu shortcut recovery, category search and pinning, compact presentation and reversible display controls.
- Repositioned the action panel when enlarged game panels leave too little room for the native portrait row.
- Fixed unified search selection when the previous category showed only equipment. Results now recheck their target before navigation.
- Added filters and safeguards for exploratory movement, dialogue checks and party tools. Unsupported conditions stay with the game.
- Excluded marked developer items and unreliable equipment copies from inventory orders. They remain available for inspection.
- Added single Watcher deity and order checks under the optional identity setting. Movement bindings also reserve their keys against new shortcuts and cheat presets.
- Expanded the eight language catalogs with the corresponding English fallback.
- Strengthened roster checks and loader verification. Keep your save from before expansion and reduce to six with the mod enabled before removal.

Keep a separate save before changing equipment, quest items or party membership. Check [verification limits](Documentation/Verification.md) before relying on automatic recovery during travel.

## 2.0.1 for Pillars of Eternity 3.10.0.90434

- Preview and cancel manual character imports. A changed file or party can invalidate a pending review. Check automatic import rules before enabling them.
- Confirm selected commands and shortcuts by repeating the same request within 30 seconds. Use `IECancelReview` to cancel a pending request. [Review and recovery](FEATURES.md#reviewing-changes)
- Recheck spell tiers and ownership before replenishment. Recheck soulbound item targets between increments and require the game clock to advance before awarding a dependent stronghold turn.
- Update all eight bundled language packs from 1,018 to 1,062 entries each. [Merge custom translations by key](Documentation/Localization.md).
- Added [player walkthroughs](Documentation/User-Guide.md), a [FAQ](Documentation/FAQ.md), [troubleshooting](Documentation/Troubleshooting.md) and a [recovery checklist](Documentation/Save-Recovery.md) for saves and external preferences.

## 2.0.0 for Pillars of Eternity 3.10.0.90434

- Added Profiles, Items, Party editor, World, Journal and Caed Nua to the existing options window. See [how to use them](FEATURES.md#work-safely-with-the-new-pages).
- Added review and confirmation for consequential editor actions, with checks for stale selections and saved-state recovery guidance.
- Added editable profiles, independent scaling, automatic healing and a party XP multiplier. Extended each of the eight localization packs by 297 entries.
- Added an optional 12-member active party limit at the title screen and an independent setting that lets eligible companion banter wait for a quiet moment.
- Added separate exploration options for trap detection, nearby loot grouping and the distance for opening eligible loot. All start off. [Party and exploration controls](FEATURES.md#party-and-exploration-options)
- Added individual choices for Azzuro’s nine possible return offers alongside the general return rule. Visitor priority respects the game’s preference for unresolved dilemmas and rotates after a matching arrival.
- Moved the optional UMM overlay generator to the developer source package. The player ZIP installs by copying files. [Compatibility and limitations](Documentation/COMPATIBILITY.md)

### Included maintenance fixes

- Fixed early adventure completion when a negative turn bonus pays nothing. Positive bonuses still block early completion to prevent duplicate income.
- Clarified the automatic turn schedule in **Caed Nua → Pending events** and removed the manual turn button. The Treasury shows zero bonus income when the game pays none.
- Fixed a failure when enabling expanded parties with Unity Mod Manager 0.33.4 in Assembly mode on Steam and standalone GOG.
- Corrected the portrait layout check when switching to turn-based mode so it accepts positions inside the camera’s visible range.
- Fixed the **Drop Items** mouse click and restored the button after switching from controller back to keyboard and mouse. Enable the option in IE Mod, then click the button below **Craft** when exploring with keyboard and mouse. [Drop Items instructions](FEATURES.md#drop-items)

### Compatibility and recovery

- Steam and standalone GOG tests covered part of a twelve-member encounter with Turn-Based Mode Overhaul. In separate exploration checks, Gather Your Party controlled the roster. See [tested combinations and diagnostics](Documentation/COMPATIBILITY.md#200-verification-scope).
- Before disabling expansion, move extra companions to reserve and save separately with six or fewer active members. Both storefronts passed the tested reduction from seven to six and a subsequent reserve exchange and reload without IE Mod. [Removal steps](INSTALL.md#before-disabling-or-removing-the-mod)

## 1.2.0 Universal for Pillars of Eternity 3.10.0.90434

### Language packs

- Added editable XML catalogs for English, French, Italian, German, Spanish for Spain, Polish, Russian, and Korean.
- IE Mod follows the game's language by default. Choose a different language under **Controls → IE Mod language** and save your preferences to keep it.
- Individual translations fall back through the available parent locale and English. An embedded English catalog keeps the menu usable when the external English catalog is unavailable. [Language packs](Documentation/Localization.md)

### Optional Unity Mod Manager coexistence

- Added a supported setup for **BepInEx 5.4.23.6** and **Unity Mod Manager 0.33.4** in Assembly mode on the verified Windows x64 builds of standalone GOG and Steam.
- Added an overlay generation tool that verifies the game files and pinned UMM archive before staging a storefront-specific overlay from local files. Both loaders use the same qualified HarmonyX assembly.
- In coexistence mode, IE Mod uses **Ctrl+F11** and UMM retains its **Ctrl+F10** default. IE Mod still uses **Ctrl+F10** with the standard BepInEx setup.
- Verified the coexistence configuration with Gather Your Party 2.0.3 and Turn-Based Mode Overhaul 1.2.2. IE Mod defers Spiritshift duration and manual return to the native or Overhaul implementation when the Overhaul owns elapsed initiative in turn-based combat. [Setup guide](Documentation/UMM-COEXISTENCE.md) · [Verification scope](Documentation/COMPATIBILITY.md)

### Runtime safeguards

- Kept activation checks in the settings-reset and rollback paths. IE Mod removes its own patches while retaining the observed patches from other mods.
- List and verify eligible catalog files through the same pinned directory handle. The log records stable failure event identifiers and single-line reasons alongside translated in-game messages.

## 1.1.0 Universal for Pillars of Eternity 3.10.0.90434

- Added a Steam runtime profile for app `291650`, build `26435298`. The same package supports standalone GOG and Steam on Windows x64 with Unity Mono and separately installed BepInEx 5.4.23.6.
- The pre-hardening Universal build passed hands-on keyboard and mouse and physical-controller testing on both storefronts. Automated Steam tests passed IE Mod Options and the Path of the Damned wolf encounter in both combat modes. The Universal build passed a standalone GOG regression for IE Mod Options and save and reload. [Verification scope](FEATURES.md#compatibility-and-verification-scope)
- The hardened build passed automated title and in-game Options, both combat modes, and save and reload on Steam and standalone GOG.

### Import and preference hardening

- Confined custom stat imports, ability files, HUD assets, and memorial files to their intended mod folders. Template creation preserves existing files.
- Check custom PNG dimensions and file sizes before decoding, bound frame metadata and fantasy-name lists, and reuse the validated frame borders when rendering.
- Migrate legacy preferences from the same size-limited XML document used to load them. Preference and layout saves stage the complete XML and retain a recovery copy of the verified previous file during the commit.
- Keep preferences and window layout in editable XML. A concurrent editor's saved file is preserved if it claims the destination before IE Mod commits. Interrupted-save recovery also preserves an occupied destination.
- Limit XML nesting in custom memorial and original-format character-stat imports.

### Options window

- Reorganized the thirteen settings categories into a scrolling left pane and an independently scrollable settings pane.
- Added contextual setting help for mouse hover and keyboard or controller focus, including descriptions drawn from the original Rewrite and updated for current behavior.
- Added title-bar dragging and bottom-right resizing at the title screen and over the game’s Options screen. Keyboard and controller can adjust both through dedicated controls.
- Added background opacity from 20% to 100% in 5-point steps, defaulting to 85%.
- Saved window geometry and opacity independently in `WindowLayout.xml`. Reset Window Layout restores the window defaults. Older installations start with the default layout and retain their gameplay preferences.

## 1.0.0 for Pillars of Eternity 3.10.0.90434

### Compatibility and controls

- Retargeted the Definitive Edition to the standalone GOG Windows x64 build of Pillars of Eternity 3.10.0.90434 and BepInEx 5.4.23.6 with its matching HarmonyX assembly.
- Grouped the thirteen option tabs in **IE Mod options**. The title-screen launcher shows the mod and game versions. During play, open the game's **Options** window to reach the same mod panel with the top-right button, **Ctrl+F10**, or right-stick click.
- Added controller tab switching, scrolling, dropdown and slider navigation, native on-screen keyboard support where available, and restored native focus on close at the title screen and in the game's Options window.
- Preserved existing compatible settings and neutral defaults. The title menu enables the mod for the current session and saves player preferences separately.
- Uses the game's own artwork for the default HUD. The release package omits the legacy button and portrait-frame PNGs and their bundled frame configuration files. Existing selections for bundled artwork migrate to the game's artwork and keep unrelated HUD settings.
- Retained HUD placement, orientation changes, the layout editor, and local frame and button-sheet imports. Button imports support the native packing and both historical layouts.

### Historical behavior

- Restored BluesKutya attack-prefab XML alongside Rewrite ability and talent JSON. The XML supports fractional parameters, indexed effects and afflictions, nested areas, and attack exports.
- Applied nested edits to owned live attacks, including secondary areas the game creates at impact. Shared prefab references stay in the native game path, and pre-impact previews display their original values.
- Updated retained console guidance to point to the current **Save preferences** control.
- Retained the controls, HUD, inventory, character, disposition, progression, spells, abilities, grimoire, combat, console, and tools work from the earlier recreation. [Feature guide and limitations](FEATURES.md)

### 3.10 verification

- Verified nineteen desktop test groups and the exact supported runtime.
- Checked native real-time-with-pause and turn-based selection, save and reload, and targeted gameplay regressions on the 3.10 build.
- Passed the complete springberry-bush wolf encounter on Path of the Damned in both modes, with post-fight save and reload.
- Passed hands-on controller navigation, in-session input switching, and the in-game IE Mod Options check. Automated checks verified that closing the panels restores native input focus and pause state in both combat modes.

## Earlier private development milestones

| Milestone | Main work carried forward |
| --- | --- |
| **0.5** | Early selection-circle, audio, appearance, movement, camera, autosave, and time utilities. |
| **0.6** | Configurable shortcuts and tooltip behavior. |
| **0.7** | Interface layout, presentation, and HUD customization. |
| **0.8** | Inventory access, equipment, loot, camping, and enchanting. |
| **0.9.0** | Historical circle palette, zoom, speed, timed autosave, and inventory compatibility modes. |
| **0.9.1** | Character imports, disposition and Pallegina rules, XP tables, and adventurer limits. |
| **0.9.2** | Spell schedules, resource recovery, focus, Intellect bonus slots, ability and effect editing, and grimoire preparations. |
| **0.9.3** | Engagement, moving recovery, friendly fire, turned targeting, detection, scouting, and outside-combat abilities. |
| **0.9.4** | Console commands and aliases, optional cheats, achievement eligibility, and game/stronghold time controls. |
| **0.9.5** | Live inspection and appearance tools, selection-circle width, optional party and enemy AI, timer-free Spiritshift, and repeated bestiary XP. |
| **Private 1.0 baseline** | Consolidated the recreated features and verification on GOG 3.9.5.89801 with Unity Mod Manager before the 3.10 retarget. |
