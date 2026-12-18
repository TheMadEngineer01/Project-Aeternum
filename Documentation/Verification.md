# What the tests covered

IE Mod: Definitive Edition 2.0.1 uses the same plugin on standalone GOG and Steam. The checks below used **Pillars of Eternity 3.10.0.90434** on Windows x64. See [supported profiles](COMPATIBILITY.md#supported-profiles) for the exact game and loader versions.

## The 2.0.1 release

On each storefront, automated checks launched the game with BepInEx 5.4.23.6 and isolated copies of the settings and saves. The checks enabled IE Mod from the title screen, loaded an Encampment save on Path of the Damned in real-time with pause, then opened IE Mod from the game's Options screen.

| Check | Result on both storefronts |
| --- | --- |
| Startup | The plugin recognized the game profile and displayed version 2.0.1. |
| Languages | The options button and help text matched all eight included languages. An unknown locale fell back to English. The original selection was restored. |
| Shutdown | Both games exited normally with code 0. Neither log contained an exception. Both still reported game asset, missing script, cyclopedia and rendering messages. |
| Installed files | All 23 files in the plugin folder matched the tested copies after the documentation update. The game was not relaunched for that edit. |

An independent [build from the 2.0.1 source](Building.md) reproduced both DLLs byte for byte. All eight [language packs](Localization.md) contain the same 1,062 keys with matching numbered arguments. Those checks cannot establish translation quality or how every string fits on screen.

## What earlier gameplay tests established

These examples came from development builds leading to 2.0.1 and from the earlier 2.0.0 release. The final 2.0.1 sessions above did not repeat combat, physical controller checks or every combination of mods.

| Test | Observation | Limit |
| --- | --- | --- |
| Manual imports during 2.0.1 development | On both storefronts, cancelling left base Constitution at 12. Replacing the reviewed file invalidated the request. Confirming a fresh import raised the score to 13. With imports disabled, the edited save retained 13 and the original checkpoint restored 12. | Automatic imports can run again after loading. [Review import settings](../FEATURES.md#reviewing-changes-in-201) before restoring a checkpoint. |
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
