# Optional Unity Mod Manager coexistence

For IE Mod **5.1.0**, follow this guide only if a second mod requires Unity Mod Manager. The overlay generator is in the full GitHub source package. Keep it outside the game folder. The [verification record](Verification.md) distinguishes current BepInEx testing from earlier live coexistence tests.

IE Mod runs under BepInEx. This optional setup lets the verified Windows x64 GOG and Steam installations of Pillars of Eternity **3.10.0.90434** use **BepInEx 5.4.23.6** and **Unity Mod Manager 0.33.4** in Assembly mode together. The verified Steam build is **26435298**. Both storefronts use the same IE Mod files, including the XML language packs. [Supported profiles and verification](COMPATIBILITY.md)

**Only using BepInEx?** Skip this guide. The standard player ZIP requires no scripts. For coexistence, use `Tools/New-VerifiedUmmOverlay.ps1` from the matching [full developer source ZIP](Release-Version.md).

## Difficulty controls

Custom difficulty runs inside the IE Mod BepInEx plugin. Neither the optional overlay nor a second difficulty plugin is required. If you also run other UMM mods, keep overlapping difficulty patches off. See [compatibility](COMPATIBILITY.md#custom-difficulty).

## Check the shortcuts

These defaults apply when you have no custom menu shortcut. Keep the manager key free. To restore the default, close the game and move only `MenuKey.xml` out of the plugin directory.

| Where you are | IE Mod | Unity Mod Manager |
| --- | --- | --- |
| Title screen or the game’s Options screen with both loaders | **Ctrl+F11** | **Ctrl+F10** by default |
| Same screens with BepInEx alone | **Ctrl+F10** | Unavailable |

## Choosing a party-size mod

During 2.0.0 testing, both configurations below ran in the game on Steam and standalone GOG with BepInEx and UMM. Obtain any additional mods separately.

| If you want to use | Setup and tested scope |
|---|---|
| IE Mod’s expanded party | Start without Gather Your Party. Confirm the 12-member limit at the title screen before loading an expanded save. With Turn-Based Mode Overhaul 1.2.2, a party member beyond the sixth slot took a turn with all twelve portraits visible. |
| Gather Your Party 2.0.3 | Leave IE Mod expansion off. Gather Your Party controls the roster. In separate exploration sessions with Overhaul also active, the IE Mod and UMM menus opened independently and other mods retained their observed patches when IE Mod was disabled. |

Keep a separate six-member save. The twelve-member tests sampled part of an encounter. They did not test combat with all three mods together or every physical input device. [Tested combinations and diagnostics](COMPATIBILITY.md#200-verification-scope) · [Removing IE Mod](../INSTALL.md#before-disabling-or-removing-the-mod)

## Prepare a separate game copy

1. Make a separate copy of your GOG or Steam installation. Keep the original for normal play and rollback. Start with a clean game assembly and an empty UMM setup in the copy. Install Windows x64 BepInEx 5.4.23.6 and IE Mod there. [BepInEx and IE Mod installation](../INSTALL.md)
2. Download the exact UMM 0.33.4 ZIP from the official Nexus file listing. The required SHA-256 is `82e56d1bd935281f36796ef173160bfaf387ee3c361cd2922eb0009b1702e74a`. Keep the archive intact. [Unity Mod Manager files](https://www.nexusmods.com/site/mods/21?tab=files)
3. Open PowerShell 7.4 or later in the extracted source folder. Enter the full paths when prompted. The staging path must be a new folder outside the game installation, under a parent directory that already exists.

   ```powershell
   $gameCopy = Read-Host "Full path to your separate game copy"
   $ummZip = Read-Host "Full path to the UMM 0.33.4 ZIP"
   $newOverlayPath = Read-Host "Full path for the new overlay folder"
   $overlay = & .\Tools\New-VerifiedUmmOverlay.ps1 -GameRoot $gameCopy -UmmArchive $ummZip -Destination $newOverlayPath
   $overlay.Members | Format-Table -AutoSize
   ```

   The script identifies the storefront from the game files and stages a five-file overlay. It checks the ZIP and each output against the pinned profile. The game copy and vendor ZIP serve as read-only inputs during staging. This workflow uses the .NET ZIP reader and reads UMM startup metadata from the verified archive as data. [Desktop archive-library advisory](https://github.com/advisories/GHSA-7378-6268-4278)

4. Close the copied game if it is running. Merge the staged `PillarsOfEternity_Data` folder into the **separate game copy**. The one replacement is the copy's `PillarsOfEternity_Data/Managed/Assembly-CSharp.dll`. Keep the original installation available. UMM uses the shared HarmonyX library already supplied by BepInEx. Leave `0Harmony.dll` in `BepInEx/core` and keep a second `0Harmony.dll` out of `Managed/UnityModManager`.
5. Add separately obtained UMM mods using their own manual installation instructions. Launch the executable in the separate game copy and confirm that both loaders initialize. Open **IE Mod options** from the title screen or the game's **Options** window in a loaded save. Use **Ctrl+F11** for IE Mod and the UMM default **Ctrl+F10** for Unity Mod Manager. Keep the generated overlay and its game assembly private.

Let the title menu finish loading and focus the game window before using either shortcut. With a game in progress, open the game’s **Options** screen first. If another binding conflicts, use the **IE Mod options** button.

A profile or checksum refusal means at least one selected input differs from the verified setup. Retry with the specified archive and a clean copy of the supported game. To return to standard BepInEx, launch the clean installation you kept for rollback.

[Check a download](Release-Version.md) · [Troubleshooting](Troubleshooting.md) · [Home](../README.md)
