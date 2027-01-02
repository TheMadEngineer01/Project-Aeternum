# The Watcher’s Toolkit

**Infinity Toolkit 6.0.0** · Pillars of Eternity · Windows x64 Mono · The Mad Engineer

Manage saves, profiles, character progression, party members and equipment. Inspect digital rewards and use the shared narration, history and catalog pages. Save Management now uses consistent time references for displayed times and elapsed ages.

Reference builds include GOG 3.10.0.90434 · Steam 3.10.0.90434. Builds.json includes the exact reference hashes. Other storefronts with compatible game code may work locally. Store services, Linux, Proton, Steam Deck and other untested environments have no release qualification.

## Before installing

1. Make an independent manual save before closing the game. Exit fully before modifying any files. Back up the current mod files, loader configuration, root proxy, settings, language overrides, profiles and any recovery ledger outside the game. Keep a list of existing files and their hashes. Do not copy an entire retail installation.
2. Compare the original ZIP with the release checksum list using Get-FileHash -Algorithm SHA256. Extract it to a separate folder. **Never copy the flat download directly into the game.** Choose one loader layout. Supply the matching external loaders separately. Use x64 Mono and one startup proxy. BepInEx uses HarmonyX 2.9.0.0. Avoid UMM Assembly mode. Leave Assembly-CSharp.dll intact.
3. Choose the instructions below for your game. On upgrade, move the old Toolkit files and its pairing marker to your backup first. Keep files belonging to other mods. Preserve custom settings and merge only the new values you want. Stop if you cannot identify the previous host or a conflicting file.

## Select one installation

Use the folder containing PillarsOfEternity.exe. The manager directory is PillarsOfEternity_Data/Managed/UnityModManager. For either UMM layout, back up your existing profile and use SETUP-Config.xml as Config.xml there. Keep its exact bytes for the coexistence check. For standalone UMM only, use the UMM x64 proxy and rename SETUP-doorstop_config.ini to doorstop_config.ini at the game root. Keep the BepInEx proxy and startup configuration in coexistence. These templates are separate from staged files.

- **BepInEx** 5.4.23.6 loads the Watcher and its Core together from BepInEx/plugins/NewIEMod.Diagnostics. Keep the accompanying translation and data folders.
- **UMM** 0.33.4 uses DoorstopProxy pointing to UnityModManager.dll, dnlib, the Pillars Config.xml and stock 2.2.2.0 Harmony. Install the standalone host and its matching Core under Mods/InfinityWatcher. Remove the earlier inspection plug-in and stale mod cache to the backup first.
- **Coexistence** uses the BepInEx proxy and Watcher plus InfinityWatcher.Manager.dll. Keep the manager, dnlib and game configuration in the manager directory. Move the manager's separate Harmony to backup. The starter launches UMM for other mods. Leave Mods/InfinityWatcher out. Never interchange the two Core DLLs.

## Restore the directory structure

**Manual method.** Open Install.tsv, filter Layout to your single choice and include all rows marked All. Torment also needs the four Standard rows. For a new Torment profile you can substitute First for Standard. In a new staging folder create the Destination folders and copy each listed File to its exact Destination including the final name. Verify the file hash in each row. Standalone setup templates require the separate steps above where supplied. SHA256SUMS.txt covers every root file except itself.

**Optional GitHub helper.** With Python 3.10 or newer and the matching Stage-Infinity.py beside the original ZIP, run the following from that directory. Replace BepInEx with UMM or Coexistence as appropriate. Use a new output folder each time.

    python Stage-Infinity.py Infinity-Toolkit-6.0.0-Pillars-of-Eternity.zip BepInEx Stage-Pillars-of-Eternity

Add --game-root followed by your quoted game folder to compare reference hashes without modifying it. This checks game identity only. The helper stages the Toolkit files. Supply the loader and merge any required setup templates separately.

Copy the selected staged tree relative to the game launch directory. Install any .enabled marker last. Review every conflict, especially edited configuration and translated XML. Keep LocalVoice.exe with the InfinityToolkit files. It uses Windows speech for optional narration. Never run an unidentified replacement.

## First launch

Press Ctrl + F7 or use the Watcher launcher. At the main menu or in-game Options, click the right stick if the binding is free. Use Select and Back for actions. Use D-pad Up or Down to browse through Infinity features. Right enters the highlighted page and Left returns. Confirm only one window appears. Test on a separate save. Stop if the loader reports duplicate providers or an unexpected game version. Local rewards and inventory tools do not change account ownership.

## Removal and recovery

Exit the game. Remove any selected pairing marker first. Compare the Install.tsv rows with your recorded staging list. Remove only files added for this layout that still match their installed hashes. Preserve edits separately. Restore the previous files, loader proxy, settings, language packs, profiles and matching backups together. Verify the original hashes and reopen the pre-edit save. Removing a mod cannot undo changes already written to a save.

## Compatibility and credits

The Watcher preserves local save timestamps and calculates elapsed time from the same instant. Its two standalone loader paths require their respective matching Core DLLs. The Windows GOG and Steam builds in Builds.json are the reference versions. Individual account services, hardware and late-game scenarios depend on your installation. Keep the included credits, licenses and notices. Historical 5.1.0 notices identify the components adapted for this release.
