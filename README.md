# IE Mod: Definitive Edition — The Watcher's Toolkit

**IE Mod 5.1.0** · **Pillars of Eternity 3.10.0.90434** · Windows x64 · Steam and standalone GOG · **The Mad Engineer**

Find a weapon by name, send spare equipment to your stash, or take all eleven companions along. Choose individual tools and keep the game's rules for everything else.

## Choose your download

| Goal | Start here |
| --- | --- |
| Play on Steam or standalone GOG | Get the **5.1.0 PoE-3.10** installation ZIP from [Nexus Mods · Main files](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). Install [BepInEx 5.4.23.6 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) separately. |
| Update an existing installation | [Back up your preferences and custom data](INSTALL.md#update-or-reinstall), [check the package](Documentation/Release-Version.md) and install the new DLLs and language packs together. |
| Build or inspect IE Mod | [GitHub 5.1.0 source](https://github.com/TheMadEngineer01/Project-Aeternum/releases/tag/v5.1.0) · [Build instructions](Documentation/Building.md). Source downloads require compilation. |
| Run another mod that requires Unity Mod Manager | IE Mod runs under BepInEx. Follow the [optional coexistence guide](Documentation/UMM-COEXISTENCE.md) only if you need both loaders. |

## What's new in 5.1.0

- **Walk or run without the long pause.** Use **Controls → Walk outside combat** or assign a key under **Shortcuts → Toggle walking**. Changes reuse the movement hooks prepared when you enable IE Mod. [Walking and scouting](Documentation/User-Guide.md#gameplay-keys)
- **Make the toolkit fit your screen.** Minimize, maximize or restore the window. Open **Window settings** to adjust text size independently from the controls. [Window controls](FEATURES.md#configuration-window)
- **Find the right page.** Search the sidebar, pin favorites and get help as you hover or move focus. All nineteen categories remain available.
- **Visit Caed Nua.** Open **Stronghold** for an illustrated overview of Prestige, Security, funds and the current turn. Reach all eight [management pages](FEATURES.md#caed-nua) from there.

[Changelog](CHANGELOG.md) · [What was tested](Documentation/Verification.md) · [Shared design standard](Documentation/Toolkit-Suite-UI-Standard.md)

![The Caed Nua overview in the 5.1.0 toolkit, with sidebar navigation, window controls and contextual help](Documentation/Images/06-Stronghold.png)

*Stronghold at the main menu. Load a save to see the current state of Caed Nua.*

## Set your own difficulty

In a loaded game, open **Party editor → Session tools and party resources → Custom difficulty**. For a tougher fight, try 150% enemy Health and Endurance while keeping enemy damage at 100%. The game keeps your chosen difficulty. Restore both sides without resetting movement or inventory settings.

[How the fourteen sliders work](Documentation/User-Guide.md#custom-difficulty) · [What happens on reload](Documentation/Save-Recovery.md#combat-settings) · [Other difficulty mods](Documentation/COMPATIBILITY.md#custom-difficulty)

## More ways to use the toolkit

- Change a companion’s class and use the game’s paid retraining on supported builds. Save first. See the [retraining limits](Documentation/User-Guide.md#paid-retraining).
- Search the item catalogue, review recipients and quantities, and inspect special equipment before making changes.
- Keep sold equipment in the shop by default. Optional cleanup removes eligible sales permanently. Leave **Keep Uniques** enabled to protect unique gear.
- [Recover a lost menu shortcut](Documentation/User-Guide.md#recover-or-change-the-menu-key) without resetting gameplay preferences.
- See current Deflection, Fortitude, Reflex, Will and Damage Reduction in the enemy tooltip with **Interface → Always reveal enemy defenses**.
- [Review encounter drops or send eligible loot to the stash](Documentation/User-Guide.md#loot-recovery). Automatic transfers start off. Set up recovery before combat if a cutscene may take you away.
- Check the [feature guide](FEATURES.md#the-watchers-toolkit) before applying changes that can affect a save.

## First session

1. **Keep a separate manual save.** Loading an earlier save can undo campaign changes. Back up your settings and game preferences separately. [What you can recover](Documentation/Save-Recovery.md)
2. At the title screen, choose **IE Mod options** in the upper right and check the version in the footer. Select **Enable IE Mod** each session. Under **Controls**, choose a language or keep the game's language. Select **Save preferences** to remember your choices.
3. Load a copy of a save and open the game's **Options** screen. Open **IE Mod options** again. Try **Items** and search by name or category. You can inspect a variant without adding it.

**Shortcuts** · On the title screen or in the game's Options window, press **Ctrl+F10** or click the controller's **right stick**. With both loaders, **Ctrl+F11** opens IE Mod and **Ctrl+F10** opens UMM. [Keyboard and controller navigation](INSTALL.md#open-and-navigate-the-options)

## Bring the whole party

![Grieving Mother taking a turn at Stormwall Gorge with twelve portraits visible along the bottom and End Turn on the right](Documentation/Images/01-Twelve-in-combat.png)

*IE Mod 2.0.0 with Turn-Based Mode Overhaul 1.2.2 at Stormwall Gorge. IE Mod controls the twelve-member roster in this encounter.*

Keep a separate save with **six or fewer active characters**. Set the party limit at the title screen before loading. If Gather Your Party is active, let it handle the roster. Move extra companions to reserve and save in a new slot before removing expansion. [Party setup and banter](Documentation/User-Guide.md#party-size-and-banter) · [Removal checklist](INSTALL.md#before-disabling-or-removing-the-mod)

## Find a tool

| I want to… | Guide |
| --- | --- |
| Find an item or leave one on the ground | [Item catalogue](Documentation/User-Guide.md#find-and-add-an-item) · [Drop Items in mouse inventory](FEATURES.md#drop-items) |
| Review party members or import attributes | [Character attributes](Documentation/User-Guide.md#character-attributes) · [Custom data](FEATURES.md#using-custom-data) |
| Change text size, adjust the HUD or switch language | [Profiles](Documentation/User-Guide.md#profiles-and-text-size) · [HUD layouts](FEATURES.md#using-custom-hud-assets) · [Eight language packs](Documentation/Localization.md) |
| Explore, travel or inspect a quest | [World](Documentation/User-Guide.md#world-and-travel) · [Journal](Documentation/User-Guide.md#journal-and-quests) |
| Manage the stronghold or prioritize Azzuro | [Caed Nua](Documentation/User-Guide.md#caed-nua) · [Visitor priority](FEATURES.md#visitor-priority) |
| Look up another option or resolve a problem | [All nineteen categories](FEATURES.md#options-by-category) · [FAQ](Documentation/FAQ.md) · [Troubleshooting](Documentation/Troubleshooting.md) |

[Supported configurations](Documentation/COMPATIBILITY.md) · [What was tested](Documentation/Verification.md) · [Save recovery](Documentation/Save-Recovery.md)

## Source and credits

The Mad Engineer maintains this independent continuation of **Bester and the original IE Mod team's** work, the **GregRos** and **BluesKutya** continuations and **SiliconMage's IE Mod Rewrite**. OpenAI Codex assisted with development, verification and documentation under the maintainer's supervision.

Original Definitive Edition contributions use [CC BY-SA 4.0](LICENSE). Inherited material retains its [credits and terms](ATTRIBUTION.md). Screenshots illustrate play and include game content belonging to the respective rights holders. Obsidian Entertainment has not endorsed this fan project.
