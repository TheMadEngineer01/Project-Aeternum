# What the tests covered

## 5.1.0 release checks

The same two DLLs ran on the Steam and standalone GOG editions of **Pillars of Eternity 3.10.0.90434** with BepInEx 5.4.23.6 on Windows x64. The tests used each game's files in sequence with isolated settings, test hooks and a copy of a two-character real-time Encampment save. Both game clients were closed.

### Walking and running

Each request changed the mode once. The checks covered one selected character and the whole party, Fast scouting on and off, entering and leaving stealth, changing speed on a live path, respecting a later custom speed and restoring native speed when IE Mod was disabled. A simulated combat state checked the handoff to combat movement.

| Edition | Simulated shortcut presses | Settings commands | Median command time | Slowest command |
| --- | ---: | ---: | ---: | ---: |
| Standalone GOG | 21 | 21 | 11.49 ms | 18.80 ms |
| Steam | 21 | 21 | 11.32 ms | 12.90 ms |

These times include the first request on each input path. They measure work inside the command on one PC. Input delivery, drawing the next frame, loading a save and enabling IE Mod take additional time. Storage, other mods and hardware can affect results. See [compatibility](COMPATIBILITY.md) for the circumstances that require a full file check.

Both sessions exited normally with the test saves and protected preferences intact. The game logged the two known Tier1Backer and Tier2Backer bundle messages also seen in earlier game-only runs. Standalone GOG reported Galaxy signed out. See [known diagnostics](COMPATIBILITY.md#known-game-diagnostics).

### Interface and files

The standalone GOG title screen displayed 5.1.0 at 2560 × 1440. Automated menu commands visited all 19 categories, opened Caed Nua, exercised search and pinning, changed both scales independently, tested the window controls and returned from a dropdown. A test confirmation opened with Cancel focused. Gameplay remained disabled for that check. The game quit normally.

Offline checks covered window geometry, layout settings, UTF-8 XML, key and placeholder agreement across eight languages, embedded resources and file integrity. The checks exercised rejection of writes and renames to protected files, handling of lost file handles and detection of changed contents while keeping XML editable. The two DLLs built against the Steam and standalone GOG references matched byte for byte.

### Earlier evidence and limits

The maintainer tested the interface and walking controls on both editions with 5.1.0-preview.2. Compiled method bodies and embedded resources match the release. The final automated runs exercised the release binaries. They did not repeat physical controller, mouse or keyboard testing, a full battle, turn-based combat, a live stronghold change, every translated screen or the optional Unity Mod Manager setup.

In an earlier standalone GOG title-screen comparison, the median command time for switching to walking fell from 1,284.5 ms on 5.0.0 to 11.3 ms on 5.1.0-preview.2. The preview also refused a conflicting movement patch and a lost file handle. That title-screen comparison used different conditions from the loaded-save tests above.

[Toolkit interface standard](Toolkit-Suite-UI-Standard.md) · [Troubleshooting](Troubleshooting.md)

## 5.0.0 verification scope

These observations come from specific Windows development builds leading to 5.0.0. The storefront and conditions apply to each example separately. Historical results below retain their original version numbers.

### Encounter loot

On standalone GOG, combat-end recovery moved 14 eligible pieces of equipment from 22 rows into the stash. Repeating collection added nothing. The disabled comparison left all 22 rows intact. A separate container check refused eight unopened containers. After interaction and explicit approval, eligible currency was collected once.

In a prologue encounter, a cutscene led to an irreversible trip to the ruins. With combat-end collection off, the cinematic trigger sent eight items from three ambushers directly to the stash. All eight remained there after arrival. The departure trigger added no duplicates. With direct stash delivery off, unassigned pack slots blocked the transfer and all eight stayed behind. Both tests exited normally with game asset and component errors logged. This sample covers one scripted sequence with time between the final kill and unloading. Same-frame departures, all quest routes and every possible drop remain unverified.

### Shops and campaign length

The merchant checks used controlled Act II saves. Repeated sales and buybacks exercised active shop stock. Separate forced travel checks used an earlier encounter. These examples cannot predict performance on a naturally accumulated late-game save or establish that removing sold items speeds up saving. Keep a checkpoint before enabling permanent sale cleanup.

### Input and enemy information

On standalone GOG the physical right stick opened the panel. Mouse drag and resize and physical D-pad adjustments were observed at two panel and text scales. The observer selected adjustment modes. Mouse and controller camera checks combined two scenes. These samples do not establish full controller traversal.

Two visible enemies on standalone GOG supplied live defense and Damage Reduction values for the native target panel. Switching the setting off restored normal knowledge behavior. Comparing selected game methods between Steam and GOG does not constitute a Steam replay.

### Custom difficulty

On standalone GOG and Steam, real-time combat on Path of the Damned put an eligible enemy at 270 Health and 45 Endurance. Setting the enemy pools to 150% raised them to 405 and 67.5. Reapplying the same factors did not stack them. Reset preserved the enemy's wound percentages. The Steam run used a later revision that checks for competing mods before changing timing settings. With that revision on GOG, a deliberate test conflict prevented the new profile from applying. The previous timing settings stayed intact.

On GOG, a first reload check stopped because the test expected the old save name after saving in a new slot. The corrected test verified the new name and both file hashes. On reload the same enemy started at 270 and 45. Reapplying the sliders gave 405 and 67.5 again. A separate real-time test interrupted a firearm reload and observed one completed ammunition cycle.

A turn-based save on GOG exercised all fourteen sliders, individual resets and the two-sided reset using automated keyboard events outside combat. During a separate turn-based fight on Normal, enemy pools rose from 216 and 36 to 324 and 54 at 150%. Party pools rose from 158.4 and 39.6 to 198 and 49.5 at 125%. Recovery stayed at the game's multiplier on both sides. Two cleanup exceptions occurred during travel before custom difficulty was active. The same call stack occurred in an earlier game-only test. We have not established the effect on frequency. These checks do not measure critical hit frequency or cover every attack, enemy template or controller.

### Menu size

GOG opened a real 1024 × 768 window, the smallest eligible mode listed on the test system. A 1024 × 720 request had returned 1024 × 768, so the smaller size remains unverified. At 125% panel scale and 130% text size, automated navigation reached Party editor, Caed Nua and the difficulty controls. Reset restored the original 2560 × 1440 display and settings. Five short samples covered 450 frames. These measurements do not predict performance on other displays.

### Conversations and party changes

At the Black Hound, both six- and seven-member parties included a hired adventurer. Aloth stayed silent in reserve, spoke once after recall and did not repeat his line after reloading with him still active. The English line matched the game text. That result applies to one conversation. It cannot guarantee all banter or every translation.

### Other checks

A standalone GOG test with automatic imports off confirmed one story companion’s base Might change from 12 to 13. A new save, a warm reload, a fresh process and a reserve return retained 13 with the matching [local record](Save-Recovery.md#companion-edits). The temporary +3 bonus ended on reserve transfer. Loading the same save without the record gave 12 base and 15 effective Might. The test used native calls and fixed experience. Inn dialogue, manual Load menu navigation and newly earned changes need separate checks.

Automated sessions on Windows used copies of saves and successive development builds. Examples include twelve-to-six roster reduction on GOG followed by a reserve swap on Steam, Copperlane sales and repurchases on GOG, and removal of individually tracked equipment on Steam. At Igrun, twelve consecutive buybacks preserved 59 existing entries. A separate sale with cleanup enabled paid once and retained the original stock after reload. That example does not measure late-game slowdown.

Offline checks cover normal and optional loader profiles and catalog structure. The tests sampled selected conversations and mod combinations. Some engine messages persisted during testing, including asset-bundle warnings and an exception seen with item inspection open during loading. Close inspection before saving and reloading. Keep a known-good checkpoint.

## Historical verification

IE Mod: Definitive Edition 2.0.1 uses the same plugin on standalone GOG and Steam. The checks below used **Pillars of Eternity 3.10.0.90434** on Windows x64. See [supported profiles](COMPATIBILITY.md#supported-profiles) for the exact game and loader versions.

## The 2.0.1 release

On each storefront, automated checks launched the game with BepInEx 5.4.23.6 and isolated copies of the settings and saves. The checks enabled IE Mod from the title screen, loaded an Encampment save on Path of the Damned in real-time with pause, then opened IE Mod from the game's Options screen.

| Check | Result on both storefronts |
| --- | --- |
| Startup | The plugin recognized the game profile and displayed version 2.0.1. |
| Languages | The options button and help text matched all eight included languages. An unknown locale fell back to English. The original selection was restored. |
| Shutdown | Both games exited normally with code 0. Neither log contained an exception. Both still reported game asset, missing script, cyclopedia and rendering messages. |
| Installed files | All 23 files in the plugin folder matched the tested copies after the documentation update. The game was not relaunched for that edit. |

An independent build from the 2.0.1 source reproduced both DLLs byte for byte. Its eight language packs contained the same 1,062 keys with matching numbered arguments. Those checks cannot establish translation quality or how every string fits on screen.

## What earlier gameplay tests established

These examples came from development builds leading to 2.0.1 and from the earlier 2.0.0 release. The final 2.0.1 sessions above did not repeat combat, physical controller checks or every combination of mods.

| Test | Observation | Limit |
| --- | --- | --- |
| Manual imports during 2.0.1 development | On both storefronts, cancelling left base Constitution at 12. Replacing the reviewed file invalidated the request. Confirming a fresh import raised the score to 13. With imports disabled, the edited save retained 13 and the original checkpoint restored 12. | Automatic imports can run again after loading. [Review import settings](../FEATURES.md#reviewing-changes) before restoring a checkpoint. |
| Party removal during 2.0.1 development | Testers reduced a party of twelve to six on both storefronts, saved, reopened the reduced save without IE Mod and recalled all six reserves in groups. | The reserve exchanges were not saved again in this test. [Reduce the party before removal](Save-Recovery.md). Opening an expanded save without a compatible mod remains unverified. |
| Two loaders during 2.0.1 development | With Gather Your Party 2.0.3 and Turn-Based Mode Overhaul 1.2.2, the IE Mod and Unity Mod Manager interfaces opened separately. A mouse click opened an empty Drop Items window. The desktop action was hidden during simulated controller use. | Gather Your Party controlled the roster. This check covered real-time exploration and left no items on the ground. |
| Turn-based combat in **2.0.0** | With IE Mod controlling the roster and Overhaul active, all twelve portraits remained visible at Stormwall Gorge. Eight different party members took turns, including companions beyond slot six. | Testers played part of one encounter per storefront. Gather Your Party was absent. [Earlier checks and limitations](COMPATIBILITY.md#200-verification-scope) |

## Character cleanup and shutdown

During development, a separate comparison on both storefronts used the game alone, BepInEx alone, and IE Mod disabled or enabled at its defaults. The game exited normally in all 16 trials with a recorded exit code. One additional GOG attempt lacked an exit code and was excluded. Four early Encampment trials logged no exceptions. Twelve trials with a later Caed Nua save logged **78 exceptions during character cleanup on exit**. The game also logged cleanup exceptions and reserve companion asset errors with both the loader and IE Mod absent.

The Caed Nua save had previously been used with mods. The comparison could not identify the underlying cause or rule out a change in frequency. A normal exit does not mean an error-free session. If a companion disappears, a save fails to load or the game crashes, keep the earlier save and record the area, party size, active mods and last action. [Troubleshooting](Troubleshooting.md)

## Frame times during development

A short comparison measured 9,600 frames on one standalone GOG setup at 2560 × 1440. It covered the title screen and the Encampment, with the options window open and closed. The table compares frame times at the Encampment with the window closed and the game running. Each row covers 600 frames.

| Version | Mean | 95th percentile |
| --- | ---: | ---: |
| 1.2.0 | 18.57 ms | 22.12 ms |
| 2.0.0 | 18.79 ms | 24.29 ms |
| Development build, first launch | 18.99 ms | 25.18 ms |
| Same development build, second launch | 18.05 ms | 20.51 ms |

Lower times mean faster frames. The 95th percentile is the time within which 95% of frames finished. The increase on the first launch did not recur on the second. There were still isolated hitches, including a 64.4 ms frame at the title screen with the window open. This comparison cannot predict performance in a long campaign, busy combat, another resolution or a Steam installation.

These checks did not cover online storefront services, cloud saves or achievement delivery.

[Compatibility](COMPATIBILITY.md) · [Save recovery](Save-Recovery.md) · [Changelog](../CHANGELOG.md) · [Home](../README.md)
