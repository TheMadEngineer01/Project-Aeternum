# Check your download

## IE Mod 5.1.0

Use the same player package for Steam and standalone GOG on Windows x64. The menu displays **5.1.0**. If it shows a preview suffix, the preview is still installed. The game's own version remains **3.10.0.90434**.

## Release files

| Filename | Purpose |
| --- | --- |
| `IE-Mod-Definitive-Edition-5.1.0-PoE-3.10.zip` | Player installation for BepInEx on Steam and standalone GOG. No scripts required. |
| `IE-Mod-Definitive-Edition-5.1.0-Source.zip` | Developer tree including the optional loader preparation tool. |
| `IE-Mod-Definitive-Edition-5.1.0-Nexus-Source.zip` | Source without the optional PowerShell utility. |

## Choose the player package

Use the **PoE-3.10** ZIP from [Nexus Mods → Main files](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). The two source ZIPs require a build. Only the [GitHub source package](https://github.com/TheMadEngineer01/Project-Aeternum/releases/tag/v5.1.0) includes the optional preparation tool for a second loader. IE Mod itself always uses BepInEx.

## Verify the ZIP

Run `certutil -hashfile "filename.zip" SHA256` in the folder containing the file. Replace the filename and compare the full digest against the accompanying checksum manifest. Stop on a mismatch. Avoid mixing archives from different builds.

## Check an installed 5.1.0 copy

Check both DLLs under `BepInEx/plugins/NewIEMod.Diagnostics`. Their file version is `5.1.0.0`. The menu shows `5.1.0`. Use this exact pair from the player archive. A local compilation can have different fingerprints.

| File | SHA-256 |
| --- | --- |
| NewIEMod.dll | ECD05FEBCE51FF4755104DDAFE7F3548508985CE1AC9D4256F40371E0F610F69 |
| NewIEMod.Core.dll | 2745B05086EA793F0EDF767B13D0A25A7FF003A773F13D5DD4083919333C0DEF |

[Installation](../INSTALL.md) · [Building](Building.md) · [Verification](Verification.md)
