# Check your download

| Filename | Purpose |
| --- | --- |
| `IE-Mod-Definitive-Edition-5.0.0-PoE-3.10.zip` | Player installation for BepInEx on Steam and standalone GOG. No scripts required. |
| `IE-Mod-Definitive-Edition-5.0.0-Source.zip` | Developer tree including the optional loader preparation tool. |
| `IE-Mod-Definitive-Edition-5.0.0-Nexus-Source.zip` | Source without the optional PowerShell utility. |

## Choose the player package

Use the **PoE-3.10** ZIP from [Nexus Mods → Main files](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). The two source ZIPs require a build. Only the [GitHub source package](https://github.com/TheMadEngineer01/Project-Aeternum/releases) includes the optional preparation tool for a second loader. IE Mod itself always uses BepInEx.

## Verify the ZIP

Run `certutil -hashfile "filename.zip" SHA256` in the folder containing the file. Replace the filename and compare the full digest against the accompanying checksum manifest. Stop on a mismatch. Avoid mixing archives from different builds.

## Check an installed copy

Check both DLLs under `BepInEx/plugins/NewIEMod.Diagnostics`. Their file version is `5.0.0.0`. The menu shows `5.0.0`. The game has a separate version number, `3.10.0.90434`.

[Installation](../INSTALL.md) · [Building](Building.md) · [Verification](Verification.md)
