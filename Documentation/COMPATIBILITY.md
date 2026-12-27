# Compatibility and verification

## IE Mod 5.1.0

The same BepInEx plugin supports **Pillars of Eternity 3.10.0.90434 on Windows x64 with Unity Mono** on Steam and standalone GOG. Install BepInEx 5.4.23.6 separately. [Standard installation](../INSTALL.md)

IE Mod prepares movement hooks when enabled and checks the active game profile, protected files and patch ownership when you change walking or fast scouting. The fast file check requires stable file identities on a local fixed NTFS drive. Unsupported paths, including junctions and mount points detected during setup, still require full hashing and may take longer. XML files remain editable. Close the game before updating the mod or game.

[Supported builds](#supported-profiles) · [Party size](#choosing-a-party-size-mod) · [What was tested](Verification.md) · [If startup fails](Troubleshooting.md)

## Custom difficulty

The standard Windows build runs these controls through BepInEx. A separate difficulty mod is unnecessary. If another plugin already controls any required difficulty method, the toolkit can refuse the change. Keep just one difficulty implementation active. No coexistence claim covers Catward’s Custom Difficulty. An optional Unity Mod Manager setup for a different mod does not remove this restriction.

Native difficulty, including Story Time and Path of the Damned, remains the baseline. Real-time recovery timing does not change turn costs. Special scripted effects may bypass normal attack damage. Leave [comparable combat factors](User-Guide.md#custom-difficulty) at their defaults. Read the [test scope](Verification.md) before applying a setting to a campaign.

## 2.0.1 verification scope

On Steam and standalone GOG, the 2.0.1 release checks covered BepInEx registration, the options window, loading a copied real-time save and changing the mod language. Both games exited normally. The final documentation update retained all 23 installed files byte for byte. The earlier combat and controller checks have their own scope below.

During development, real-time tests on both storefronts covered character import and recovery, clock changes and language switching. In a separate setup with both loaders, Gather Your Party 2.0.3 controlled the roster alongside Turn-Based Mode Overhaul 1.2.2. Both mod interfaces and the empty Drop Items window opened. The earlier turn-based combat sample below belongs to 2.0.0.

With IE Mod controlling the party, pre-release tests reduced twelve members to six on both storefronts. New sessions without IE Mod reopened the reduced saves and recalled all six reserves in groups. Reduce the party before removal. Loading more than six active members without a compatible party-size mod remains unverified.

### Known game diagnostics

On both storefronts, the game logged character cleanup exceptions and stored companion asset warnings even without BepInEx or IE Mod. The comparison used a late-game save with prior mod history and an earlier save. It did not establish the exact cause, rule out a change in frequency or establish that every symptom is harmless. If a companion disappears or you see a failure during play, keep your earlier save and report the area, party size and steps to reproduce.

## Supported profiles

| Game installation | Standard loader | Optional coexistence |
| --- | --- | --- |
| Standalone GOG 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the GOG overlay |
| Steam app `291650`, build `26435298`, game 3.10.0.90434 | BepInEx 5.4.23.6 for Windows x64 | Unity Mod Manager 0.33.4 in Assembly mode with the Steam overlay |

The optional generator selects the profile from the local game files. Both loaders share the audited HarmonyX 2.9.0.0 assembly from BepInEx. IE Mod runs under BepInEx in either setup. At the title screen or in the game's Options window, the IE Mod keyboard shortcut is **Ctrl+F10** in the standard setup and **Ctrl+F11** when UMM coexists. UMM retains its default **Ctrl+F10** shortcut in the coexistence profile. [Generate an overlay](UMM-COEXISTENCE.md)

## Choosing a party-size mod

Use one mod to control the active roster. If **Gather Your Party** is loaded, leave IE Mod expansion off. IE Mod skips its own expansion when it detects Gather Your Party or a conflicting patch on a roster method it checks. To use IE Mod for expansion, start without another party-size mod and confirm the twelve-member limit at the title screen before opening an expanded save. [Setup instructions](../INSTALL.md#optional-party-and-exploration-settings)

**Keep a separate manual save with six or fewer active characters.** Before removing expansion, reduce the party while its current party-size mod is still active. [Follow the removal steps](../INSTALL.md#before-disabling-or-removing-the-mod) before disabling IE Mod.

The [banter, trap and loot options](../FEATURES.md#party-and-exploration-options) work independently of party size. Bringing a companion along makes that character eligible for their own scripted comments. The game still decides which conversations play.

## 2.0.0 verification scope

The following checks used the 2.0.0 plugin on **Steam and standalone GOG** with isolated settings and copies of saves. The combat and exploration checks used different combinations of mods.

| Setup | Observed in the game on both storefronts | Limits |
|---|---|---|
| BepInEx and UMM with Turn-Based Mode Overhaul 1.2.2, IE Mod handling party size | A twelve-member party switched from real-time exploration to turn-based mode and entered combat at Stormwall Gorge. All twelve portraits stayed visible. Eight different party members acted, including companions beyond slot six. All 32 observed Overhaul patches remained in place. | A sample of one encounter per storefront. Gather Your Party was absent. The sample did not cover a full battle or a turn by every companion. |
| Both loaders with Overhaul and Gather Your Party 2.0.3 | The two mod interfaces opened separately during real-time exploration. Gather Your Party retained control of the roster. All 97 observed third-party patches remained after IE Mod was disabled. | Exploration only. Combat with all three mods together was outside this check. |
| Drop Items with both loaders, Overhaul and Gather Your Party | On Normal difficulty, a mouse click opened one empty drop window before and after switching back from simulated controller input. The controller inventory kept the desktop action hidden. | Open and close only. The test left no items on the ground. [Using Drop Items](../FEATURES.md#drop-items) |
| Standard BepInEx with IE Mod expansion, followed by sessions without IE Mod | With IE Mod active, testers reduced the party from seven to six and saved separately. They reopened that save with both IE Mod DLLs excluded from the session. Hiravias rejoined from reserve in exchange for Kana. A fresh launch retained the exchange, all 36 recorded base attributes and Sagani’s link to Itumaak. | The test used a previously edited save. It covered one exchange after a seven-to-six reduction. Neither direct removal above six nor a full twelve-to-six sequence was tested. |

The menu checks used automation. They did not exercise physical controller navigation with twelve characters or manually press each shortcut. Two Steam menu attempts stopped before loading a save. A subsequent run passed with the same files after the game had focus and the menu was ready. If a shortcut does nothing, let the title screen finish loading, focus the game window and try the **IE Mod options** button.

### Save changes and diagnostics

- **Removing the plugin leaves saved changes in place.** The Steam checks included profile exchange, rejection of five invalid profiles, and reloading changes to an item, Might, XP, reputation, a global and a journal note. An earlier GOG save check also reopened a modified file without IE Mod. Loading the separate pre-edit checkpoint restored the original sampled values.
- **Returning to the title screen.** On each storefront, the same reduced save produced two status-effect exceptions with IE Mod absent and with it enabled at the default party size. The counts matched. The save had previously been edited, so the cause remains unresolved.
- **Shutdown and asset lookups.** Both twelve-member combat samples recorded exceptions during shutdown. Other sessions also logged shutdown exceptions without IE Mod. There was no equivalent twelve-member comparison without a party-size mod. Reserve-companion asset lookups produced errors even when the companion exchange and reload succeeded. These checks cannot establish the cause or rule out visual issues.
- **Scope.** The tests used the game executables directly. Storefront services, cloud saves, achievement delivery and other game or loader versions were outside these checks.

### Earlier tests during 2.0.0 development

These results come from earlier builds. They describe selected game states and routes.

- In real-time play on GOG, the twelve-member layout kept portraits and action controls visible at 1280 × 720. Checks included party changes, movement, travel, combat and a reload. Other resolutions, formations, scripted scenes and combinations of pets and summons may behave differently.
- The Valewood to Ruin Exterior route and return to the original checkpoint succeeded on GOG with IE Mod absent, disabled and enabled. The same three status-effect exceptions occurred on reload in each run. Their cause remains unresolved. Keep an earlier manual save and restart the game before restoring it if you encounter trouble.
- After unlocking Caed Nua through the story on GOG, checks included 25 upgrades, ten paid hires, a Craft Hall purchase, a Training Grounds rest, automatic defense, one prisoner release and early settlement of Major and Grand adventures. The game processed a stronghold turn automatically with the menu open. Separate scheduling checks used simulated turn credits.
- All 32 individual visitor priority controls were checked, including Azzuro’s initial request and return in a selected scenario. Eligibility still depends on story and stronghold state. Testing did not cover more than ten paid hires, retraining or all possible visitor and reward outcomes.

## Earlier Drop Items maintenance

The Drop Items change was tested in Standard BepInEx on Steam and standalone GOG. On Normal difficulty, the native inventory click opened the drop window during exploration with both real-time-with-pause and turn-based combat selected. The desktop button is hidden while a controller is active. Input switching was checked with automated game input. The compatibility checks below were run for 1.2.0 and its qualification candidates.

## Final 1.2.0 smoke tests

On December 7, 2026, the exact Universal 1.2.0 installation ZIP passed focused tests on standalone GOG and on the pinned Steam game build. Both used BepInEx 5.4.23.6 and launched the game executable directly.

- The loaded IE Mod DLLs matched the release SHA-256 fingerprints. Both runs reached the native title screen and displayed the expected IE Mod and game versions.
- IE Mod Options opened, rendered, and closed. The XML checks sampled bundled French, a partial external Brazilian Portuguese catalog, per-key English fallback, and the embedded English fallback.
- Both profiles shut down cleanly. Gameplay features stayed disabled, and the checks ran without opening or writing a save.

## Earlier 1.2.0 qualification

- The earlier GOG coexistence title smoke used the exact 1.2.0 package with the UMM overlay. Separate GOG coexistence qualification opened both mod interfaces, checked preference and save behavior, and verified that other mods kept their patches when IE Mod was disabled. Earlier GOG coexistence testing also covered both combat modes.
- On Steam, the preceding qualification candidate ran with the UMM overlay and exercised real-time-with-pause and turn-based encounters, save and reload, IE Mod Options, and sampled localization. The Steam executable ran directly in the isolated test setup. The Steam UMM window was outside those 1.2.0 interface checks. The 2.0.0 exploration checks above covered both interfaces on Steam and GOG.
- Coexistence testing used **Gather Your Party 2.0.3** and **Turn-Based Mode Overhaul 1.2.2**, each obtained separately. IE Mod defers Spiritshift duration and manual return when Overhaul owns elapsed initiative in turn-based combat. The preference is retained so it can take effect again when the restriction clears.
- Earlier standard BepInEx releases were tested with physical keyboard, mouse, and controller on both storefronts. Coexistence and localization automation used game input and a virtual controller.

The final 1.2.0 smoke tests covered the standard BepInEx setup, title and menu behavior, and the localization samples above. Coexistence, combat, save round trips, and physical controller input are covered by the earlier evidence described above. Steam and GOG Galaxy client services, storefront overlays, cloud saves, and achievement delivery are outside the recorded verification. Other game builds, loader versions, UMM install modes, operating systems, and mod combinations need their own qualification.

## If a profile check fails

The game version shown at the title screen is one check. IE Mod also verifies the game and loader files, the selected storefront profile, and the loaded HarmonyX assembly. If the log reports a mismatch, restart after restoring the specified game and loader files. For coexistence, generate a fresh overlay from a clean game copy.

[Save and recovery guide](Save-Recovery.md) · [Home](../README.md)
