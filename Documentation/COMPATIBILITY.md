# Compatibility and verification

IE Mod 1.2.0 Universal supports **Pillars of Eternity 3.10.0.90434 on Windows x64 with Unity Mono**. The same IE Mod files serve the two verified storefront profiles. [Standard installation](../INSTALL.md)

| Game installation | Standard loader | Optional coexistence |
| --- | --- | --- |
| Standalone GOG 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the GOG overlay |
| Steam app `291650`, build `26435298`, game 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the Steam overlay |

The optional generator selects the profile from the local game files. Both loaders share the audited HarmonyX 2.9.0.0 assembly from BepInEx. IE Mod runs under BepInEx in either setup. At the title screen or in the game's Options window, the IE Mod keyboard shortcut is **Ctrl+F10** in the standard setup and **Ctrl+F11** when UMM coexists. UMM retains its default **Ctrl+F10** shortcut in the coexistence profile. [Generate an overlay](UMM-COEXISTENCE.md)

## What was tested

- The Steam coexistence configuration passed native real-time-with-pause and turn-based encounters, save and reload, IE Mod options, and catalog selection and fallback. The qualification ran the isolated Steam game executable directly.
- The final GOG coexistence check opened each mod interface independently, saved and reset preferences, saved and reloaded a disposable game, and confirmed that the other mods kept their patches after IE Mod was disabled. Earlier GOG coexistence qualification covered both combat modes.
- Coexistence testing used **Gather Your Party 2.0.3** and **Turn-Based Mode Overhaul 1.2.2**, obtained separately. IE Mod defers Spiritshift duration and manual return when Overhaul owns elapsed initiative in turn-based combat. The preference is retained so it can take effect again when the restriction clears.
- Earlier standard BepInEx releases were also tested with physical keyboard, mouse, and controller on both storefronts. Coexistence and localization automation used game input and a virtual controller.

Steam and GOG Galaxy client services, storefront overlays, cloud saves, achievement delivery, and separately opening the UMM window on Steam are outside these checks. Different game builds, loader versions, UMM install modes, operating systems, and additional mod combinations need their own qualification.

The game version shown at the title screen is one check. IE Mod also verifies the game and loader files, the selected storefront profile, and the loaded HarmonyX assembly. If the log reports a mismatch, restart after restoring the specified game and loader files. For coexistence, generate a fresh overlay from a clean game copy.
