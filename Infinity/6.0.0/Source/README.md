# The Watcher’s Toolkit • Infinity Toolkit 6.0.0

Pillars of Eternity I • Windows x64 • The Mad Engineer

This source tree builds the game-specific portion of the Watcher’s Toolkit. It includes the final generated gameplay sources, loader-specific changes, embedded art, eight translations and user data examples. The shared Infinity catalogues and speech worker are separate distribution components.

## Build from source

Use a short directory on Windows. Supply these local references.

- An unmodified GOG or Steam installation of Pillars of Eternity **3.10.0.90434**. Pass the directory containing PillarsOfEternity.exe to the game option.
- The **BepInEx 5.4.23.6** core directory with BepInEx.dll, HarmonyX 2.9.0.0 as 0Harmony.dll and Mono.Cecil.dll.
- The **Unity Mod Manager 0.33.4** reference directory with UnityModManager.dll, dnlib.dll and stock Harmony 2.2.2.0 as 0Harmony.dll. Keep these references separate from the BepInEx core directory.
- Python 3.12 with its standard library, Visual Studio MSBuild with the .NET Framework 4.7.2 targeting pack and the adjacent Roslyn C# compiler. The reference build used MSBuild 18.13.2.60702 and C# compiler 5.12.0-1.26569.104.

Run this in PowerShell from the directory containing build.py. Replace the example paths with your local paths. Choose a new output directory outside the game and the source tree.

~~~powershell
python -B .\build.py --game 'D:\Games\PillarsOfEternity' --bepinex 'D:\Refs\BepInEx\core' --manager 'D:\Refs\UnityModManager' --msbuild 'C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe' --output 'D:\Build\Watcher' --verify
~~~

The optional verification switch compares all 74 game files against ReferenceHashes.json. Toolchain and source changes can affect binary hashes. Omit the switch for a modified build. The script writes files only to the output directory and temporary compiler locations. It never launches a game or installs a loader.

## How the three outputs fit together

| Layout | Source | Result |
| --- | --- | --- |
| BepInEx | Watcher | The paired NewIEMod and NewIEMod.Core libraries in BepInEx/plugins/NewIEMod.Diagnostics, with their data and translations. |
| UMM | Watcher with the UMM project and source files overlaid | A separate host and Core under Mods/InfinityWatcher, compiled against stock Harmony and Unity Mod Manager. The historical MSBuild configuration name BepInEx enables the full gameplay code in both projects. |
| Coexistence | Watcher plus Coexistence/ManagerStarter.cs | The BepInEx host owns the toolkit. InfinityWatcher.Manager starts UMM for other mods. Use only the BepInEx HarmonyX provider in this runtime layout. |

Use one layout per installation. Keep each host together with the Core built for it. The host embeds its paired Core fingerprint. For play, follow the complete distribution instructions for shared files, loader setup and migration. Leave the game’s managed assemblies intact.

## Credits and changes

Keep [LICENSE](LICENSE) and [ATTRIBUTION.md](ATTRIBUTION.md) with the code and game files. The attribution file preserves the inherited IE Mod history, including references to prior setup tools and documentation. The build and loader instructions above describe this version.

This release integrates the 5.1.0 Watcher interface with Infinity features, updates controls and localization, corrects cached save times, and supplies full standalone Unity Mod Manager gameplay and a separate coexistence starter. The base IE Mod revision is 32c527fa0f65c7e42e7e495cf27fab85980910af. All game and loader libraries are external dependencies.
