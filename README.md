# IE Mod: Definitive Edition 2.0.0

IE Mod: Definitive Edition supports **Pillars of Eternity 3.10.0.90434** on Windows x64. The same plugin supports standalone GOG and Steam app `291650`, build `26435298`, through **BepInEx 5.4.23.6**. The mod includes eight editable language packs and supports an optional setup for running BepInEx and Unity Mod Manager together. Version 2.0.0 adds six pages for gameplay profiles, items, party members, the world, the journal and Caed Nua. It also restores the inventory click for Drop Items.

Developed by **The Mad Engineer**. [Credits and licensing](ATTRIBUTION.md)

## Downloads

| For | Download |
| --- | --- |
| Players | [Nexus Mods · Windows installer](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files) — choose the **2.0.0** Main file. Copy the `BepInEx` folder into your game folder. No script is required. |
| Developers | [GitHub releases · Developer source](https://github.com/TheMadEngineer01/Project-Aeternum/releases) — choose the **2.0.0 source ZIP** for source, build files and the optional UMM overlay tool. Building the plugin requires local game and loader files. |

## Before loading a save

**Keep a separate manual save.** Removing IE Mod leaves saved changes in place. To undo changes to a character, a quest or the stronghold, reload the checkpoint you made before editing.

**Bringing all 11 companions?** Use one party-size mod. If Gather Your Party is loaded, it controls the roster. To use IE Mod’s expansion, start without Gather Your Party and confirm the limit of 12 at the title screen before loading an expanded save. [Setup](INSTALL.md#optional-party-and-exploration-settings) · [Reduce the party before removal](INSTALL.md#before-disabling-or-removing-the-mod)

On Steam and standalone GOG, live testing covered part of a twelve-member turn-based battle with Turn-Based Mode Overhaul and a separate exploration session with Gather Your Party. On both storefronts, testers reduced the party from seven to six with IE Mod active, then exchanged a reserve companion and reloaded the save without IE Mod. [Tested combinations and remaining issues](Documentation/COMPATIBILITY.md#200-verification-scope)

## Guides

- [Installation](INSTALL.md) · [Features](FEATURES.md) · [Changelog](CHANGELOG.md)
- [Supported game and loader profiles](Documentation/COMPATIBILITY.md)
- [Optional Unity Mod Manager setup](Documentation/UMM-COEXISTENCE.md) · [Edit or add language packs](Documentation/Localization.md)

## Build on Windows

Install Visual Studio MSBuild with the .NET Framework 4.7.2 targeting pack. Use a clean standalone GOG 3.10.0.90434 game copy and the Windows x64 BepInEx version from the installation guide as build references. Open Developer PowerShell for Visual Studio in the extracted source folder and run these commands. Choose the folder containing `PillarsOfEternity.exe` when prompted.

```powershell
$gameRoot = Read-Host "Pillars of Eternity game folder"
$loaderCore = Join-Path $gameRoot "BepInEx/core"
MSBuild .\Bootstrap\NewIEMod.csproj /t:Rebuild /p:Configuration=Release /p:NewIEModLoader=BepInEx "/p:GameRoot=$gameRoot" "/p:BepInExCorePath=$loaderCore"
```

MSBuild reads the game and loader references from that installation. It writes `NewIEMod.dll` and `NewIEMod.Core.dll` to `artifacts/BepInEx/Release` in the source folder. Install the two DLLs with `ATTRIBUTION.md`, `Data`, and `Localization` beside them under `BepInEx/plugins/NewIEMod.Diagnostics`, preserving the directory structure. [Installation guide](INSTALL.md)

## License and credits

The project's original contributions use [CC BY-SA 4.0 International](LICENSE). The ten inherited fantasy-name lists carry CC BY-SA 2.0 Generic. See [attribution](ATTRIBUTION.md) for the original IE Mod team, the BluesKutya continuation, SiliconMage's IE Mod Rewrite, dependency credits, and the applicable terms.
