# Troubleshooting IE Mod

[New tools, shortcut reset and merchant safeguards](../FEATURES.md#the-watchers-toolkit) · [Known limits](Verification.md)

The key combinations below are defaults. A valid custom menu binding takes precedence.

[Installation](../INSTALL.md) · [Compatible builds](COMPATIBILITY.md) · [Save recovery](Save-Recovery.md) · [Report a problem](#report-a-problem)

**Protect your save first.** If a companion disappeared or a change gave an unexpected result, stop before saving over the last good slot. Keep the current party-size mod active for any save with more than six active characters. [Reduce the party before removal](Save-Recovery.md#reduce-the-party).

## The title button is missing

Let the title menu finish loading. Look for **IE Mod options** at the top right. If it never appears, check the game folder you actually launched. Steam and standalone GOG have separate installations.

| What you see | What to check |
| --- | --- |
| No recent `BepInEx/LogOutput.log` | Confirm you installed **BepInEx 5.4.23.6 for Windows x64**. Its `winhttp.dll`, `doorstop_config.ini` and `BepInEx` folder belong beside `PillarsOfEternity.exe`. [Check the folder layout](../INSTALL.md#install). |
| The loader starts but IE Mod is missing or shows an older version | Use the [matching player ZIP](Release-Version.md) under **Main files** on [Nexus Mods](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). The GitHub download contains source. Check for a single `BepInEx/plugins/NewIEMod.Diagnostics/` containing both `NewIEMod.dll` and `NewIEMod.Core.dll`, plus `Data` and `Localization`. Look for an extra nested `BepInEx` folder or an older plugin still under `plugins`. |
| The log mentions a profile, assembly or checksum refusal | Match your game and loader to the [supported profiles](COMPATIBILITY.md#supported-profiles). A matching title-screen version alone is insufficient. Restore the correct game and loader files before restarting. |
| The log shows `Verified Steam game profile` or `Verified GOG game profile` but the menu is missing | Look for `IE Mod host ready` further down. If absent, check the first IE Mod error after the profile message. A settings or file error can interrupt startup after the build check. |

Close the game before moving or replacing files. Keep backups outside `BepInEx/plugins`. If you're using Unity Mod Manager (UMM), follow the [coexistence guide](UMM-COEXISTENCE.md). That setup needs the correct storefront overlay and a single shared HarmonyX library from BepInEx.

## The menu opens at the title but not in play

In a loaded game, open the game's **Options** screen first. Give the game window focus, then use the top-right **IE Mod options** button or click the right stick. If a binding conflicts, try the button.

| Setup | IE Mod | Unity Mod Manager |
| --- | --- | --- |
| Standard BepInEx | **Ctrl+F10** | — |
| BepInEx with the verified UMM overlay | **Ctrl+F11** | **Ctrl+F10** by default |

Check the footer for **IE Mod 5.1.0**. If you see **Enable IE Mod**, select it. Saved preferences remember individual choices. Gameplay changes start disabled on each launch.

## Drop Items is on but no box appears

1. With IE Mod enabled, open **Inventory** in IE Mod options and turn on **Show Drop Items button (opens an empty ground container)**.
2. Return to exploration outside combat. Switch to mouse input, close any loot window and reopen the game's inventory. Select a party member.
3. **Before dragging an item**, click **Drop Items** below **Craft**. The click opens the empty container at that character's feet.

The controller inventory hides this desktop button. You can leave either combat mode selected. [Drop Items details](../FEATURES.md#drop-items)

## Party expansion is unavailable

Adjust the limit at the title screen, before opening an expanded save. In **Party editor**, check **Allow up to 12 active party members** and look for a conflict warning. If you just enabled it, confirm the change and look for **Active party limit set to 12.**

If Gather Your Party is loaded, it controls the roster. IE Mod also checks for other mods changing the same roster functions. To use IE Mod's expansion, start without a competing party-size mod and check again. If uncertain, use a save with six or fewer characters. [Choose a party-size mod](COMPATIBILITY.md#choosing-a-party-size-mod)

## A change is unavailable or did not take effect

| Symptom | Next step |
| --- | --- |
| An editor says the save cannot be edited | Wait for loading, combat, dialogue and cutscenes to finish. For **Items** and **Party editor**, finish dragging any item and close inventory, stash, loot, crafting, store and character creation windows. Trial of Iron restricts consequential edits. |
| The target changed during review | Reopen the action and check the current and proposed values again. If the result of an earlier attempt is unclear, inspect the save before retrying. |
| A command displays a review instead of acting | For a requested confirmation, repeat the identical command within 30 seconds in the same context. For a shortcut, release and press it again. Use `IECancelReview` to abandon the request. [Review controls](../FEATURES.md#reviewing-changes) |
| An item is missing from search or read-only | Give the catalogue time to fill in names. Try the native ID or category and check the variant. The catalogue includes protected items, such as quest and unique items, that you cannot transfer. |
| The top-right button says **Restore window** | The panel is minimized. Use the button or your normal toolkit shortcut from the title screen or the game’s Options screen. |
| Caed Nua controls are unavailable | Unlock the stronghold through the story first. Visitor priority applies only at eligible events. Check the [stronghold requirements](../FEATURES.md#caed-nua) for individual actions. |

## Settings or language changes did not stick

- Select **Save preferences** in the installation you launched. For a window problem, **Reset Window Layout** restores position, size and opacity. It leaves gameplay settings alone.
- Close the game before editing `Settings.xml` or `WindowLayout.xml`. If the file changed or was busy, close the editor and wait for any file sync to finish. Restart to load the current version before trying again. [Recover an interrupted write](Save-Recovery.md#recover-settings-after-an-interrupted-write)
- If a translation falls back to English, check **Controls → IE Mod language**. For an edited pack, verify its filename, language tag, UTF-8 encoding and numbered placeholders. Restart and check the log for rejected entries. [Language packs](Localization.md)

## Custom difficulty

- **No sliders at the title.** Load a session first. Open **Party editor → Session tools and party resources → Custom difficulty**.
- **The change is pending.** Select **Apply custom difficulty**. The checkbox switches which side you are editing. It does not enable or disable the other side.
- **The panel asks for 100%.** Set **Party damage dealt** back to 100% before changing party attack damage. Reset **Party damage received** before changing enemy attack damage. Reset **Party recovery time** before changing party recovery duration. To switch back, reset the matching custom slider and apply first.
- **The toolkit refused the configuration.** Restart with other difficulty modifiers disabled. Retain the game’s normal settings if the conflict persists. Record the game version, loader, combat mode and the setting involved.
- **Values returned to normal.** The sliders are temporary. Loading a save resets them. Combat-only effects can be invisible during exploration.

## Walking and scouting

- **The key does nothing.** Select **Enable IE Mod** for the session. Check **Shortcuts → Toggle walking** for an assigned key and any conflict. Use keyboard and mouse input, close the menus and text fields, and try again while exploring. Release the key between presses.
- **Movement changes in combat or stealth.** Combat uses the native movement rules. During stealth, check the separate fast scouting option and enemy awareness policy under **Controls**.
- **Switching still pauses.** Check that the footer shows 5.1.0. A full check runs when you enable the mod. If IE Mod cannot reliably protect the verified files, it checks their entire contents again on each switch. Keep verification enabled. If delays persist, mention whether you use the checkbox or a shortcut, whether fast scouting is enabled and whether the issue happens every time.
- **The mod refuses a switch.** Close the game. Check for a mixed DLL pair, an incomplete update or a conflicting movement mod. Restore matching files before restarting. Keep the first relevant log entry.

## Report a problem

Keep the first relevant error and a few lines around it from `BepInEx/LogOutput.log` before the next launch. Include the following details in your report.

- IE Mod version, game version, Steam or standalone GOG, and loader versions.
- Other active mods, particularly party-size mods and Turn-Based Mode Overhaul.
- Area, difficulty, combat mode, active party size and input device.
- Steps to reproduce, what you expected and what actually happened. Mention whether the issue arose during play, on returning to the title or at shutdown.

Remove personal names, account identifiers and local paths from excerpts and screenshots. Keep full logs and saves private. Some [known diagnostics](COMPATIBILITY.md#known-game-diagnostics) occurred without IE Mod present. A similar message alone cannot establish the cause of a new issue.

[Player guide](User-Guide.md) · [Frequently asked questions](FAQ.md) · [Back to the overview](../README.md)
