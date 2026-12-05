# IE Mod: Definitive Edition 1.1.0 Universal

IE Mod: Definitive Edition builds for **Pillars of Eternity 3.10.0.90434** on Windows x64. The same plugin supports the standalone GOG release and Steam app `291650`, build `26435298`. Both use **BepInEx 5.4.23.6** for Windows x64. See the [installation guide](INSTALL.md), [feature list](FEATURES.md), and [changelog](CHANGELOG.md) for setup, controls, and compatibility details.

## Build on Windows

Install Visual Studio MSBuild with the .NET Framework 4.7.2 targeting pack. Install the game from either supported storefront and set up BepInEx as described in the installation guide. From the extracted source folder, open Developer PowerShell for Visual Studio and run these commands. Choose the folder containing `PillarsOfEternity.exe` when prompted.

```powershell
$gameRoot = Read-Host "Pillars of Eternity game folder"
$loaderCore = Join-Path $gameRoot "BepInEx/core"
MSBuild .\Bootstrap\NewIEMod.csproj /t:Rebuild /p:Configuration=Release /p:NewIEModLoader=BepInEx "/p:GameRoot=$gameRoot" "/p:BepInExCorePath=$loaderCore"
```

MSBuild reads the game and loader references from that installation. It writes `NewIEMod.dll` and `NewIEMod.Core.dll` to `artifacts/BepInEx/Release` in the source folder. To run your build, use the plugin directory layout in the [installation guide](INSTALL.md). Copy the entire `Data` directory and `ATTRIBUTION.md` from this snapshot alongside the two DLLs so the `Data/Names` and `Data/Examples` paths stay intact.

## License and credits

The [license and credits](ATTRIBUTION.md) cover the original Definitive Edition contributions under **CC BY-SA 4.0 International** and identify the contributions of the original IE Mod team and SiliconMage's IE Mod: Rewrite. The ten inherited fantasy-name lists in `Data/Names` carry **CC BY-SA 2.0 Generic**.
