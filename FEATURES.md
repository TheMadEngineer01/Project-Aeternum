# IE Mod Definitive Edition 1.1.0 features

The Definitive Edition carries forward features from the original IE Mod, its BluesKutya continuation, and SiliconMage's IE Mod Rewrite. **IE Mod Options** groups the modern controls in thirteen categories. You can open it from the title screen or from the game's **Options** window with a save loaded. Most changes are opt-in, and fresh preferences use the game's defaults. [Installation](INSTALL.md) · [Changelog](CHANGELOG.md)

| Category | Features |
| --- | --- |
| **Controls** | Eligible selection-circle visibility, Original and Rewrite color options, custom circle width, background audio, cape visibility, camera shake and zoom, walking and fast scouting, optional removal of the non-stealth detection penalty, exploration speed, historical speed controls, and transition autosave policies. |
| **Shortcuts** | Assign keys to walking, scouting, and the exploration speed presets or cycle. Shortcut activation respects blocked input contexts and native input conflicts. |
| **Interface** | Hover and highlight tooltip options, world-model party tooltips, HUD orientation and placement, a live HUD layout editor, local button and portrait-frame imports, backer names and dialogue controls, tombstone and memorial handling, visual fog opacity, and weapon-effect visibility. |
| **Inventory** | Separate inventory and equipment-slot unlocks, combat access with modern or historical protections, an explicit Drop Items action, future loot randomization, camping capacity and consumption choices, and soulbound enchantment options. |
| **Characters** | Import character statistics in Rewrite JSON or Original XML. Choose the file and character scope, and apply when requested or after a level loads. Rewrite also supports temporary skill bonuses. |
| **Disposition** | Native, party, and historical all-NPC scopes for disposition bonuses. Pallegina's favored and disfavored axes can use native or custom selections. |
| **Progression** | Six XP threshold tables including both historical square or double variants, and native or expanded adventurer limits. |
| **Spells** | Original mastery schedules within native limits, BluesKutya tier recovery, Rewrite recovery or refunds, Cipher focus formulas, and Intellect-based bonus slots. |
| **Abilities** | Spell-bar grouping, Chanter phrase behavior, validated Rewrite ability/talent JSON, and BluesKutya attack-prefab XML for runtime edits, indexed effects and afflictions, nested areas, and exports. |
| **Wizard** | Four to seven preparations per grimoire chapter, with editor support for the extra slots. |
| **Combat** | Disengagement and indicator options, movement recovery, Original and Rewrite friendly-fire and turned-targeting variants, and combat-only ability restrictions. |
| **Console** | Retained commands and aliases, optional cheat shortcuts, cheat availability and achievement-eligibility policy, and time advancement with optional stronghold progression. |
| **Tools** | Scene browser, player appearance editor, HUD layout tools, independent party and enemy AI options, timer-free Spiritshift with manual return, and optional repeated bestiary XP after research completes. |

## Configuration window

**IE Mod Options** supports independent movement and resizing at the title screen and in a loaded save. The left category list and the settings on the right can scroll separately. The blue help panel follows mouse hover, keyboard focus, or controller focus. Mouse users can drag the title bar and resize handle. Keyboard and controller users can select **Move Window** or **Resize Window** and use arrows or D-pad.

Background opacity changes immediately in 5-point steps. The panel starts at 85% and supports 20% through 100%. Window settings are stored in `WindowLayout.xml`. **Reset Window Layout** affects the window position, size, and opacity.

## Settings that affect a save

- **Wizard preparations.** Remove excess grimoire preparations in the editor before returning to **Game default**. Loading a save with the option or mod disabled follows the game's four-slot rule and can discard extra preparations.
- **Character, inventory, progression, and console actions.** Deliberate edits to base attributes, items, time, XP, or levels can become part of later saves. Disable a feature to restore its native rules for future actions. Keep a backup if you want to undo saved changes.
- **Autosaves.** Modern transition choices preserve the game's Trial of Iron behavior. The separate historical blanket option also suppresses the automatic Iron branch of the game's autosave entry point. Manual saves, quicksaves, and explicit Iron save paths follow their own native rules.
- **Achievements.** The preservation option applies to future `IRoll20s` calls. The status and re-enable commands read or change the game's eligibility flag. Actual awards still depend on the underlying platform.
- **Loot.** Randomization applies when eligible loot is generated. Containers that already generated their inventory keep those contents, including unopened containers the game generated earlier.

## Using custom data

1. In **Characters** or **Abilities**, select the format and use a path relative to `BepInEx/plugins/NewIEMod.Diagnostics`. Keep file customization disabled while setting up a new ability file.
2. Use a file under the mod's `Custom` folder. Use the template button to create an empty file at a new path. Character defaults use `Custom/companionStats.json`. The two ability formats default to `Custom/abilityMods.json` and `Custom/abilitydata.xml`.
3. Edit the file, enable the relevant option, and use **Reload file and apply attributes now** in Characters or **Reload file and apply** in Abilities to validate and apply changes. Invalid ability input leaves the previous valid configuration active.

The original attack XML matches exact prefab names. Runtime edits reach owned scene instances, including secondary areas created during impact. The game previews the shared prefab's original values before that area is spawned. Named and all-attack exports go to the BepInEx log. Rewrite JSON applies to the ability and talent definitions handled by its runtime path.

## Using custom HUD assets

The release uses artwork from the installed game. You can move and reorient the native HUD in **Interface** regardless of which artwork you use. Open **Customize HUD** in a loaded game to position individual elements, then save the layout. Earlier preferences that reference bundled legacy artwork switch to the game's artwork and retain their layouts and unrelated HUD settings.

Use your own compatible button sheet or portrait frame to change the artwork. Place the files under `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png` or `frames/my-frame.png`. For a button sheet, select **Apply button path**, choose the matching packing, then enable **Use custom button texture**. **Current native** uses a 512 × 512 sheet. **Original legacy** and **Repacked legacy** use their respective 512 × 256 layouts. For a portrait frame, place a matching `.txt` beside the PNG with three lines giving the left, bottom, and right widths in pixels, then select **Apply frame path**.

## Compatibility and verification scope

The Universal release supports Pillars of Eternity **3.10.0.90434** on 64-bit Windows with Unity Mono and **BepInEx 5.4.23.6**. The Universal package targets standalone GOG and Steam app `291650`, build `26435298`. The project owner tested the pre-hardening Universal build on both installations with keyboard and mouse and with a physical controller. Steam was launched through the Steam client, and standalone GOG was launched from its game shortcut.

The springberry-bush wolf encounter passed on Path of the Damned in real-time with pause and turn-based mode on Steam. Earlier standalone GOG testing passed the same encounter in both modes. These checks included saving after combat and reloading. On Steam, automated checks passed title-screen and in-game IE Mod Options in both modes, including controller navigation, window position and size, opacity, and layout reset. The Universal build also passed a standalone GOG regression for opening and closing the panel at the title screen and in a loaded save, restoring native focus and pause state, and saving and reloading. Earlier GOG testing covered the native mode selector, physical-controller navigation, and switching between keyboard and mouse and controller on a loaded save.

The hardened build passed automated Options and the Path of the Damned encounter in both combat modes on both storefronts, including save and reload. The virtual input checks covered every settings category, contextual help, layout changes, and return of native input.

GOG Galaxy client and overlay behavior, other operating systems, combinations with other mods, a full campaign playthrough, every historical console side effect, and actual platform achievement awards remain outside the verified scope. Restart the game after replacing the mod files.
