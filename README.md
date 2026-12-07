# IE Mod: Definitive Edition 1.2.0 Universal

IE Mod: Definitive Edition supports **Pillars of Eternity 3.10.0.90434** on Windows x64. The same plugin supports standalone GOG and Steam app `291650`, build `26435298`, through **BepInEx 5.4.23.6**. This release adds eight editable language packs and an optional setup for running BepInEx and Unity Mod Manager together.

## Downloads

| For | Download |
| --- | --- |
| Players | [Windows installation ZIP on Nexus Mods](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). On the Files tab, choose the Main file marked **1.2.0** when available. |
| Developers | [Universal Source ZIP on GitHub](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v1.2.0/IE-Mod-Definitive-Edition-1.2.0-Universal-Source.zip). It contains the source and build files. |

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
