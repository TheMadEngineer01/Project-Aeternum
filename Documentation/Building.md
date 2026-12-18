# Build IE Mod: Definitive Edition 2.0.1 on Windows

To play, [install the prebuilt mod](../INSTALL.md). These instructions build both managed libraries from source. One BepInEx build serves the [supported GOG and Steam profiles](COMPATIBILITY.md#supported-profiles).

## Gather the inputs

Download `IE-Mod-Definitive-Edition-2.0.1-Source.zip` from [GitHub Releases](https://github.com/TheMadEngineer01/Project-Aeternum/releases). [Check the download](Release-Version.md) and extract it to a fresh directory. Use the named release attachment to compare builds. The default branch can change after a release.

| Input | What to use |
| --- | --- |
| Compiler | Visual Studio MSBuild and the .NET Framework **4.7.2 targeting pack**. The reference rebuild used MSBuild **18.13.1.56102**. |
| `GameRoot` | The folder containing `PillarsOfEternity.exe` in a standalone GOG **3.10.0.90434** installation. The reference build used the original game assemblies in `PillarsOfEternity_Data/Managed`. |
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

## Check the result

After a successful build, compare each output with the corresponding DLL inside the 2.0.1 player ZIP. These are **DLL hashes**. Repacking documentation can change a ZIP checksum while leaving both libraries identical.

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\artifacts\BepInEx\Release\NewIEMod.dll, .\artifacts\BepInEx\Release\NewIEMod.Core.dll
```

| Library | Expected SHA-256 |
| --- | --- |
| `NewIEMod.dll` | `bd0d15d08be0b694d5894897645fb3ef6ad78d6067520d07d287b7e34487cd1b` |
| `NewIEMod.Core.dll` | `fef80b353f743b2a0ff13ee717d34493456a0b3e3a77afc30dc206fd8dec9527` |

Both libraries use file and assembly version `2.0.1.0`. If a hash differs, check the source attachment, compiler version and local references before treating that output as equivalent to the release.

## Assemble a local plugin folder

The compiler writes the DLLs to `artifacts/BepInEx/Release`. To assemble a local build, place both DLLs under `BepInEx/plugins/NewIEMod.Diagnostics` and copy these items from the extracted source root into that same folder.

- `ATTRIBUTION.md` with the project and historical credits
- `Data/` with its `Names` and `Examples` subfolders intact
- `Localization/` with all eight XML files, including the external English catalog

The core library also embeds English for fallback. Keep the external catalogs alongside it. Compare your layout with the [installation guide](../INSTALL.md#install) and follow the [upgrade precautions](../INSTALL.md#update-or-reinstall) before replacing an installed copy.

[What the tests covered](Verification.md) · [Language packs](Localization.md) · [Credits and licensing](../ATTRIBUTION.md) · [Home](../README.md)
