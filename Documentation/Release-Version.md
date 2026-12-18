# Check your download

**IE Mod: Definitive Edition 2.0.1** · [Installation](../INSTALL.md) · [Changes since 2.0.0](../CHANGELOG.md)

Check the category and version before extracting. A Windows player needs the **Main file** and [BepInEx for Windows x64](../INSTALL.md#requirements). Both supported storefronts use the same plugin.

| Filename | Where to find it | What to look for inside |
| --- | --- | --- |
| `IE-Mod-Definitive-Edition-2.0.1-PoE-3.10.zip` | [Nexus Mods · Main files](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files) | A `BepInEx` folder containing the compiled plugin, its data and eight language packs. Copy this folder into the game folder. |
| `IE-Mod-Definitive-Edition-2.0.1-Source.zip` | [GitHub Releases](https://github.com/TheMadEngineer01/Project-Aeternum/releases) or Nexus Mods · Optional files | Source projects, XML, data and the optional coexistence tool. [Build locally](Building.md) if you need compiled plugins from source. |
| `SHA256SUMS.sha256` | GitHub release assets for 2.0.1 | The SHA-256 of the named developer ZIP. GitHub's automatic source snapshots have different packaging. |

## Verify the ZIP

Open a terminal in the download folder. Run the command for your file, replacing the filename if the site renamed the download.

```text
certutil -hashfile "IE-Mod-Definitive-Edition-2.0.1-PoE-3.10.zip" SHA256
certutil -hashfile "IE-Mod-Definitive-Edition-2.0.1-Source.zip" SHA256
```

Compare all 64 hexadecimal digits with the corresponding digest in the [2.0.1 release notes](https://github.com/TheMadEngineer01/Project-Aeternum/releases) or the attached source checksum for the developer ZIP. Case does not matter. If no digest is available for that exact file, wait for confirmation before treating it as verified. If the values differ, check the version and download the file again before installing.

## Check an installed copy

Under `BepInEx/plugins/NewIEMod.Diagnostics`, both DLLs have file version **2.0.1.0**. To check a DLL's contents, use the command above with its filename from that folder.

| File | SHA-256 |
| --- | --- |
| `NewIEMod.dll` | `bd0d15d08be0b694d5894897645fb3ef6ad78d6067520d07d287b7e34487cd1b` |
| `NewIEMod.Core.dll` | `fef80b353f743b2a0ff13ee717d34493456a0b3e3a77afc30dc206fd8dec9527` |

The loader and options footer use **2.0.1**. The title screen shows the separate game version **3.10.0.90434**. If an older mod version appears, confirm which installation you launched and check for a second plugin folder. [Troubleshooting](Troubleshooting.md) · [Verification scope](Verification.md) · [Home](../README.md)
