# Compatibility and verification

IE Mod 1.2.0 Universal supports **Pillars of Eternity 3.10.0.90434 on Windows x64 with Unity Mono**. The same IE Mod files serve the two verified storefront profiles. [Standard installation](../INSTALL.md)

| Game installation | Standard loader | Optional coexistence |
| --- | --- | --- |
| Standalone GOG 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the GOG overlay |
| Steam app `291650`, build `26435298`, game 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the Steam overlay |

The optional generator selects the profile from the local game files. Both loaders share the audited HarmonyX 2.9.0.0 assembly from BepInEx. IE Mod runs under BepInEx in either setup. At the title screen or in the game's Options window, the IE Mod keyboard shortcut is **Ctrl+F10** in the standard setup and **Ctrl+F11** when UMM coexists. UMM retains its default **Ctrl+F10** shortcut in the coexistence profile. [Generate an overlay](UMM-COEXISTENCE.md)

## Final 1.2.0 smoke tests

On December 7, 2026, the exact Universal 1.2.0 installation ZIP passed focused tests on standalone GOG and on the pinned Steam game build. Both used BepInEx 5.4.23.6 and launched the game executable directly.

- The loaded IE Mod DLLs matched the release SHA-256 fingerprints. Both runs reached the native title screen and displayed the expected IE Mod and game versions.
- IE Mod Options opened, rendered, and closed. The XML checks sampled bundled French, a partial external Brazilian Portuguese catalog, per-key English fallback, and the embedded English fallback.
- Both profiles shut down cleanly. Gameplay features stayed disabled, and the checks ran without opening or writing a save.

## Earlier qualification

- The earlier GOG coexistence title smoke used the exact 1.2.0 package with the UMM overlay. Separate GOG coexistence qualification opened both mod interfaces, checked preference and save behavior, and verified that other mods kept their patches when IE Mod was disabled. Earlier GOG coexistence testing also covered both combat modes.
- On Steam, the preceding qualification candidate ran with the UMM overlay and exercised real-time-with-pause and turn-based encounters, save and reload, IE Mod Options, and sampled localization. The Steam executable ran directly in the isolated test setup. The Steam UMM window was outside the independent interface checks.
- Coexistence testing used **Gather Your Party 2.0.3** and **Turn-Based Mode Overhaul 1.2.2**, each obtained separately. IE Mod defers Spiritshift duration and manual return when Overhaul owns elapsed initiative in turn-based combat. The preference is retained so it can take effect again when the restriction clears.
- Earlier standard BepInEx releases were tested with physical keyboard, mouse, and controller on both storefronts. Coexistence and localization automation used game input and a virtual controller.

The final smoke tests covered the standard BepInEx setup, title and menu behavior, and the localization samples above. Coexistence, combat, save round trips, and physical controller input are covered by the earlier evidence described above. Steam and GOG Galaxy client services, storefront overlays, cloud saves, and achievement delivery are outside the recorded verification. Other game builds, loader versions, UMM install modes, operating systems, and mod combinations need their own qualification.

The game version shown at the title screen is one check. IE Mod also verifies the game and loader files, the selected storefront profile, and the loaded HarmonyX assembly. If the log reports a mismatch, restart after restoring the specified game and loader files. For coexistence, generate a fresh overlay from a clean game copy.
