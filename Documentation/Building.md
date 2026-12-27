# Build IE Mod: Definitive Edition on Windows

For a player installation, [use the prebuilt mod](../INSTALL.md). Developers can build **5.1.0** from either source ZIP. One BepInEx build serves the [supported GOG and Steam profiles](COMPATIBILITY.md#supported-profiles).

## Gather the inputs

Extract the entire source tree, including the eight PNG resources under `Bootstrap/Art` and all eight `Localization` XML files. The optional UMM generator is only in the full GitHub source. It is unnecessary for compilation.

| Input | What to use |
| --- | --- |
| Compiler | Visual Studio MSBuild and the .NET Framework **4.7.2 targeting pack**. The reference rebuild used MSBuild **18.13.2.60702**. |
| `GameRoot` | The folder containing `PillarsOfEternity.exe` in a standalone GOG or Steam **3.10.0.90434** installation. The reference build used the original game assemblies in `PillarsOfEternity_Data/Managed`. |
| `BepInExCorePath` | The `BepInEx/core` directory from [BepInEx 5.4.23.6 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6). It supplies `BepInEx.dll` and `0Harmony.dll`. |

Keep game and loader files outside the source tree. If you also run Unity Mod Manager, use the original game references from before you applied its overlay. The [optional coexistence setup](UMM-COEXISTENCE.md) uses the same BepInEx plugin.

## Compile

Open Developer PowerShell for Visual Studio in the extracted folder containing `Build.Common.props`, `Bootstrap` and `Core`. Enter the full game folder path without quotation marks when prompted. This example assumes the specified BepInEx version is installed there. If you keep the loader separately, set `$loaderCore` to its full core directory instead.

```powershell
$gameRoot = Read-Host "Pillars of Eternity game folder"
$loaderCore = Join-Path $gameRoot "BepInEx/core"
MSBuild .\Bootstrap\NewIEMod.csproj /t:Rebuild /p:Configuration=Release /p:NewIEModLoader=BepInEx "/p:GameRoot=$gameRoot" "/p:BepInExCorePath=$loaderCore" /p:UseSharedCompilation=false /nologo /verbosity:minimal /nodeReuse:false
```

The bootstrap project also builds `Core/NewIEMod.Core.csproj`. Keep `/p:NewIEModLoader=BepInEx` in the command even when you use both loaders. The project selects different references and source files if you omit it.

If MSBuild reports a missing framework, check the targeting pack. For missing Unity or game references, check that you supplied the game root one level above `PillarsOfEternity_Data`. For missing Harmony or BepInEx references, check the two files in `$loaderCore`.

## Build the standard configuration

Keep the standard project defaults for a player build. Encounter recovery starts off. Players can [configure it in Items](User-Guide.md#loot-recovery). Build against the original, supported game assemblies. Leave local game files, test logs, saves and build intermediates out of any distribution. The game libraries and loaders are prerequisites supplied separately.

## Check the result

The assembly and file versions are `5.1.0.0`. The informational and BepInEx versions are `5.1.0`. Check the [reference DLL pair](Release-Version.md) before installing. Only compare checksums with a manifest for the same build. Different compiler inputs or switches can change the result.

## Assemble a local plugin folder

The compiler writes the DLLs to `artifacts/BepInEx/Release`. To assemble a local build, place both DLLs under `BepInEx/plugins/NewIEMod.Diagnostics` and copy these items from the extracted source root into that same folder.

- `ATTRIBUTION.md` with the project and historical credits
- `Data/` with its `Names` and `Examples` subfolders intact
- `Localization/` with all eight XML files, including the external English catalog

IE Mod embeds the toolkit artwork in `NewIEMod.dll`. You do not need a separate art folder beside the plugin. The core library also embeds English for fallback. Keep the external catalogs alongside it. Compare your layout with the [installation guide](../INSTALL.md#install) and follow the [upgrade precautions](../INSTALL.md#update-or-reinstall) before replacing an installed copy.

[What the tests covered](Verification.md) · [Language packs](Localization.md) · [Credits and licensing](../ATTRIBUTION.md) · [Home](../README.md)
