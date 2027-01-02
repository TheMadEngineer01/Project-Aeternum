# Credits and license notices

**IE Mod: Definitive Edition** is developed and maintained by **The Mad Engineer** (TheMadEngineer01), with Codex-assisted development under the project maintainer's supervision.

## Definitive Edition license

Copyright © 2026 The Mad Engineer for original Definitive Edition contributions. The maintainer licenses the project's original implementation, build configuration and documentation under **Creative Commons Attribution-ShareAlike 4.0 International**. This grant covers the original expression in source and its compiled form in `NewIEMod.dll` and `NewIEMod.Core.dll`. The sections below identify inherited material within those same components and in the accompanying files. Preserve the applicable credits and license notices when sharing covered material, identify your changes and apply ShareAlike to shared adaptations. [CC BY-SA 4.0 International legal code](https://creativecommons.org/licenses/by-sa/4.0/legalcode)

## Original IE Mod

Definitive Edition builds on **Bester and the original IE Mod contributors**, the **GregRos Patchwork fork**, and the **BluesKutya 5.2.4.0** maintenance line. The original release credits Bester, Sensuki, Karkarov, Bman654, Pacman7654, jcoerin, Dan Chieffallo, zero29, Springwight, tjayharvey, and Alakabon. The Rewrite listing also credits original contributor Brandon Wallace (bwallace). The preserved source histories record additional work by GregRos (also credited as GregRoss), Marc-Olivier Moreau, llerelol, Bigtuna00, SiliconMage, and tariel36. [Original IE Mod](https://www.nexusmods.com/pillarsofeternity/mods/1) · [IE Mod source history](https://github.com/IEMod/IEMod.pw) · [GregRos fork](https://github.com/GregRos/IEMod.pw) · [BluesKutya source baseline](https://github.com/BluesKutya/IEMod.pw/tree/c69bf7e0c7b7a574cf039d38376a404c67e0c5d9)

The original IE Mod and BluesKutya source READMEs declare **Creative Commons Attribution-ShareAlike 2.0 Generic**. The ten unchanged fantasy-name lists under `Data/Names` are distributed under that license. Some package layouts place the folder under `BepInEx/plugins/NewIEMod.Diagnostics`. The original Nexus listing identifies **MIT** as the license of the historical Patchwork framework. [CC BY-SA 2.0 Generic legal code](https://creativecommons.org/licenses/by-sa/2.0/legalcode) · [Original IE Mod permissions](https://www.nexusmods.com/pillarsofeternity/mods/1)

The table identifies material from the original IE Mod and BluesKutya and how Definitive Edition integrates it. Definitive Edition applies **CC BY-SA 4.0 International** to its contributions to these adaptations under §4(b) of the upstream license. The underlying material carries its original **CC BY-SA 2.0 Generic** license and credits. [Upstream CC BY-SA 2.0 Generic legal code](https://creativecommons.org/licenses/by-sa/2.0/legalcode) · [CC BY-SA 4.0 International legal code](https://creativecommons.org/licenses/by-sa/4.0/legalcode)

| Compiled into | Adapted material |
| --- | --- |
| `NewIEMod.dll` | `CombatFeatures.MarkMiss` retains the original friendly-fire miss assignments, integrated into Definitive Edition's targeting and interception code. |
| `NewIEMod.dll` | `InventoryFeatures.legacyTemporaryNames` retains the original selection and order of the 13 temporary equipment names, represented as a set for the mod's inventory checks. |
| `NewIEMod.dll` | `CheatFeatures.AdvanceCheatTime` retains the BluesKutya eight-hour and stronghold turn operation, integrated into a guarded clock update. |
| `NewIEMod.Core.dll` | `SpellPolicy.EncounterLevels` adapts the original and BluesKutya recovery schedules, including the 256 sentinel, into the mod's spell policy. |

The original HUD customization is credited to **Karkarov and Bester**. `UIFeatures.LegacyButtonRects` identifies historical atlas packing for use with player-supplied images. The 4.0 grant covers Definitive Edition's original renderer and editor around those mappings. Definitive Edition uses the installed game's HUD artwork by default. The legacy spell and progression rules and BluesKutya attack XML vocabulary are credited as compatibility references.

## IE Mod Rewrite

**SiliconMage** authored **IE Mod Rewrite** and granted direct permission for this successor project's analysis, adaptation, AI-assisted modernization, distribution through Nexus Mods, and publication of the modernized source subject to applicable licensing requirements. The Rewrite history also credits contributions from jruo. Definitive Edition draws on Rewrite 1.4.4 for feature behavior and compatibility, including its ability and talent data format. The documented grant is specific to this project. [IE Mod Rewrite](https://www.nexusmods.com/pillarsofeternity/mods/347) · [Rewrite source history](https://github.com/SiliconMage/IEModRewrite)

Version 1.1.0 revisits the setting descriptions introduced by Rewrite. The contextual help credits its tooltip topics and updates the explanations to match current Definitive Edition behavior.

The applicable Rewrite permissions govern the inherited portions below. The 4.0 license covers Definitive Edition's original implementation around them. [Rewrite 1.4.4 source](https://github.com/SiliconMage/IEModRewrite/tree/v1.4.4) · [Rewrite permissions and credits](https://www.nexusmods.com/pillarsofeternity/mods/347)

| Compiled into | Rewrite material credited for compatibility |
| --- | --- |
| `NewIEMod.dll` | The palette order, labels and retained colors in the `ModMain` friendly-circle color selector, `RewriteCircleColor` and `AppearanceFeatures.RewritePaletteColor`. `AbilityFeatures.ApplyAbility` and `ApplyTalent` preserve Rewrite duration and talent compatibility through the mod's runtime implementation. |
| `NewIEMod.Core.dll` | The ordered ability and talent JSON schema in `AbilityModFile.cs` and the starting-focus calculation in `SpellPolicy.RewriteStartingFocus`. `CharacterStatFile` follows the inherited character-stat format and fallback behavior. |

The empty character-stat samples in `Data/Examples` illustrate the original IE Mod and Rewrite input formats. Credit for those formats follows their source projects.

## Custom difficulty references

[Catward’s Custom Difficulty 1.1.0 for Pillars of Eternity](https://www.nexusmods.com/pillarsofeternity/mods/368) informed the comparison of difficulty parameters. Project Imperium’s Fatebinder’s Toolkit informed the separate party and enemy controls and reset tests. The Watcher’s Toolkit implements its own Pillars-specific controls. No third-party difficulty DLL is bundled. Reference credit implies no endorsement.

## Interface artwork in 5.1.0

The Mad Engineer supplied the Caed Nua interface concept for the Watcher's Toolkit. IE Mod uses AI-assisted artwork derived from that reference and original, procedurally drawn interface icons. The plugin embeds these interface resources in `NewIEMod.dll`. It uses available system or game fonts at runtime. The plugin ships no extracted Pillars of Eternity artwork, fonts or game assemblies. Illustrative gameplay screenshots in the documentation remain subject to their owners’ rights.

The toolkit suite UI standard is in the package’s `Documentation/Toolkit-Suite-UI-Standard.md` file.

## Runtime dependencies and game credits

The 3.10 Windows build uses **BepInEx 5.4.23.6** and its **HarmonyX** runtime, installed separately. The game supplies its own assemblies, HUD sprites, textures, fonts, and other assets at runtime. [BepInEx](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) · [HarmonyX](https://github.com/BepInEx/HarmonyX)

The optional coexistence tool uses the Assembly-mode startup metadata from **Unity Mod Manager 0.33.4**, credited to **newman55 and the Unity Mod Manager contributors** under the MIT license. It uses **dnlib** from the separately downloaded UMM archive to read those records and generate an overlay from the player's local game. The UMM archive, dnlib, and generated game assembly are separate from the IE Mod distribution. The portrait row and party management layout take visual inspiration from **Gather Your Party** by Fyonlecg. **Gather Your Party** and **Turn-Based Mode Overhaul** are independently distributed mods by their respective authors. [Unity Mod Manager](https://github.com/newman55/unity-mod-manager) · [UMM MIT license](https://github.com/newman55/unity-mod-manager/blob/master/LICENSE) · [dnlib](https://github.com/0xd4d/dnlib)

The Definitive Edition project claims ownership only over its original contributions. Historical material remains subject to its applicable license and contributor permissions. Proprietary game code, artwork, and assets remain the property of their respective owners.

IE Mod: Definitive Edition is a free, independent fan project. Its developers speak for themselves, independently of Obsidian Entertainment, Inc. and anyone officially involved in making Pillars of Eternity. Obsidian Entertainment, Inc. has given no endorsement. Pillars of Eternity, Obsidian Entertainment, and their related logos are trademarks or registered trademarks of Obsidian Entertainment, Inc. Pillars of Eternity © 2015 Obsidian Entertainment, Inc. Use of the game's intellectual property follows the rights holders' separate terms. [Obsidian community IP guidelines](https://www.obsidian.net/legal/ip-use)
