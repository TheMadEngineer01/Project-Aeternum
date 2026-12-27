# IE Mod: Definitive Edition features

**IE Mod 5.1.0** · [Window controls](#configuration-window) · [Walking and scouting](#walking-and-scouting) · [Stronghold](#caed-nua) · [All nineteen categories](#options-by-category)

## The Watcher's Toolkit

| Where | How to use it safely |
| --- | --- |
| **Interface → Always reveal enemy defenses** | Show current Deflection, Fortitude, Reflex, Will and Damage Reduction in the normal enemy tooltip, even on first contact. Choose **Save preferences** to keep the setting across sessions. Off by default. Turning it off restores the game’s normal knowledge rules. The panel still follows the game’s visibility settings. Combat values and bestiary progress stay unchanged. |
| **Shortcuts** | Use **Open toolkit menu** to assign a shortcut. Press the exact modifiers. Restore the default with **Reset menu shortcut**. If locked out, close the game and move `MenuKey.xml` out of the plugin folder. The title button remains available. |
| **Items** | Search by name or ID. A unified item result clears the equipment filter so you can inspect the selected item. Names and optional descriptions fill in while indexing runs. Some entries have no description. Review the target, quantity, quality, destination and preview before applying. Make space first when the stash is unavailable. Use a fresh review after changing party members. Bulk operations exclude protected items. |
| **Items → Loot recovery** | Track eligible encounter drops. Choose review or automatic collection, and decide where eligible gear goes. [Set it up before combat](Documentation/User-Guide.md#loot-recovery). |
| **Items → Inspect keys and quest items** | Search the separate list and review a single change. [Make a separate save first](Documentation/User-Guide.md#keys-and-quest-items). Quest states can break. |
| **Items → Remove eligible gear after selling** | Off by default. A normal sale retains buyback. When enabled, eligible new sales disappear after payment. Keep Uniques defaults to on. Disabling it can permanently lose a unique weapon or armour. Unclassified rows, pre-existing stock and ambiguous transactions stay with the merchant. A purchase and sale in the same transaction is left alone. |
| **Items → Soulbound equipment** | Inspect the equipped copy and its owner. Only advance when both match the review. One use advances one eligible level. To start over on another character, sever the bond in the game and bind the item to that character. The toolkit offers no independent reset. Close inspection before a load. |
| **Party editor** | Confirm the selected companion and base score. Keep a separate save and back up [companion edit records](Documentation/Save-Recovery.md#companion-edits) with it. Turn on the toolkit before loading. Compare equipment and rest bonuses separately. |
| **Party editor → Session tools and party resources → Custom difficulty** | Set seven values for enemies and seven for the party. Adjust accuracy and defenses, Health and Endurance, combat level, recovery, attack damage, disengagement accuracy and hit conversion. [Examples and ranges](Documentation/User-Guide.md#custom-difficulty). |
| **Party editor → Combat factors and after-combat recovery** | Adjust attack rolls, damage and action timing. Set the matching factor to 100% before using a custom damage or recovery slider. Combat-end recovery has separate eligibility checks. |
| **World** | Bind a key to [walk from the local map](Documentation/User-Guide.md#walk-from-the-local-map). Choose a reachable point on the same floor and close the map. Optional camera follow stops at arrival. |
| **Journal** | Start with **Game rules**. Relaxing a supported response check can change later choices. Compound and ambiguous checks remain under game control. |
| **Stronghold** | Check active tasks and available staff before changing timers. Advancing time can also trigger unrelated events. |

**Before a forced trip.** Check bodies and containers manually whenever possible. Preview and confirmation require time for input. A cinematic may take you away before you can respond. Pending items stay behind when the map unloads.

**Equipment loadouts.** Start with a manual save. A missing or incompatible item can mean that the game cannot identify a unique inventory slot. If restoration fails, stop and load your earlier save without saving over it.

**After a mistake.** Restore the save from before the transaction. Disabling a setting cannot restore a deleted item, spent copper, a companion decision or a quest outcome.

[Player walkthroughs](Documentation/User-Guide.md) · [All categories](#options-by-category) · [Party size](#party-and-exploration-options) · [Drop Items](#drop-items) · [Stronghold](#caed-nua) · [Save recovery](Documentation/Save-Recovery.md)

## Reviewing changes

Make a separate manual save before changing characters, the party, items, quests or time. Keep copies of your settings, data files and native game preferences separately. A save cannot restore deleted preferences or external files.

- In **Characters**, check the scope and file before enabling or changing an import policy. An enabled automatic policy can apply later without asking about each character. Switch automation off before a reload if you want to inspect the original scores first.
- For a manual import, choose **Review file and attribute changes**. Check the proposed scores against the current party before selecting **Confirm change**. Cancel to leave them alone. Review again if the file or party changes.
- When a console command or shortcut displays a review, read the target, effect and recovery instructions. To proceed, repeat the identical command or release and press the same shortcut again within 30 seconds in the same context. A different request replaces this pending review. Use `IECancelReview` or let it expire to abandon it. The toolkit's on-screen confirmation is separate.
- Pause when reviewing time or other changing values. Changed conditions can invalidate a request. If a batch or native operation only partly succeeds, check the result before retrying. Restore the prior save and any changed external files if needed. Avoid deleting preferences without a verified backup. The game does not expose every stored value for review.

## Options by category

The Definitive Edition carries forward features from the original IE Mod, its BluesKutya continuation, and SiliconMage's IE Mod Rewrite. **IE Mod Options** groups the modern controls in nineteen categories. You can open it from the title screen or from the game's **Options** window with a save loaded. Most changes are opt-in, and fresh preferences use the game's defaults. [Installation](INSTALL.md) · [Changelog](CHANGELOG.md)

| Category | Features |
| --- | --- |
| **Controls** | Mod language, eligible selection-circle visibility, Original and Rewrite color options, custom circle width, background audio, cape visibility, camera shake and zoom, walking and fast scouting, optional removal of the non-stealth detection penalty, exploration speed, historical speed controls, and transition autosave policies. |
| **Shortcuts** | Assign keys to walking, scouting, and the exploration speed presets or cycle. Shortcut activation respects blocked input contexts and native input conflicts. |
| **Interface** | Hover and highlight tooltip options, world-model party tooltips, HUD orientation and placement, a live HUD layout editor, local button and portrait-frame imports, backer names and dialogue controls, tombstone and memorial handling, visual fog opacity, and weapon-effect visibility. |
| **Inventory** | Separate inventory and equipment-slot unlocks, combat access with modern or historical protections, an explicit Drop Items action, future loot randomization, camping capacity and consumption choices, and soulbound enchantment options. |
| **Characters** | Import character statistics in Rewrite JSON or Original XML. Choose the file and character scope, and apply when requested or after a level loads. Rewrite also supports temporary skill bonuses. |
| **Disposition** | Native, party, and historical all-NPC scopes for disposition bonuses. Pallegina's favored and disfavored axes can use native or custom selections. |
| **Progression** | Six XP threshold tables including both historical square or double variants, and native or expanded adventurer limits. |
| **Spells** | Original mastery schedules within native limits, BluesKutya tier recovery, Rewrite recovery or refunds, Cipher focus formulas, and Intellect-based bonus slots. |
| **Abilities** | Spell-bar grouping, Chanter phrase behavior, validated Rewrite ability/talent JSON, and BluesKutya attack-prefab XML for runtime edits, indexed effects and afflictions, nested areas, and exports. |
| **Wizard** | Four to seven preparations per grimoire chapter, with editor support for the extra slots. |
| **Combat** | Disengagement and indicator options, movement recovery, Original and Rewrite friendly-fire and turned-targeting variants, and combat-only ability restrictions. |
| **Console** | Retained commands and aliases, optional cheat shortcuts, cheat availability and achievement-eligibility policy, and time advancement with optional stronghold progression. |
| **Tools** | Scene browser, player appearance editor, HUD layout tools, independent party and enemy AI options, timer-free Spiritshift with manual return, and optional repeated bestiary XP after research completes. |
| **Profiles** | Use a preset, store up to 16 named profiles, or exchange one draft using XML. Set health recovery, party XP, exploration, scouting, camera shake and independent interface and text scales. |
| **Items** | Search by name, native ID or category. Check the selected version, carried quantity and available provenance. Add or remove supported ordinary items. Configure encounter loot, prices, sale cleanup and special item reviews. |
| **Party editor** | Set the active party limit at the title screen and choose when eligible banter can play. Set custom difficulty and review base attributes for active party members and preview equipment, abilities and talents. |
| **World** | Adjust trap detection and loot distances. Inspect positive and negative faction reputation, adjust mutual team relationships and request travel to an eligible world destination. |
| **Journal** | Inspect quests, objectives, conditions and integer globals. Review a note change or ask the game to check progress. |
| **Stronghold** | Manage construction, visitors, adventures, personnel, defense, scores, finances, prisoners and pending events once the stronghold is active. |

## Work safely with the new pages

Make a manual save before editing. The new editors need an eligible session for world changes. Leave combat, dialogue and cutscenes first. Trial of Iron restricts consequential edits. Check the target, current value, proposed value and consequences, then select **Confirm change** or cancel. A changed target can invalidate your review. A successful readback of one value cannot guarantee future story outcomes.

- **Profiles** starts with Game defaults, Exploration and Reading. Edit a draft, review it, apply it and use **Save preferences** for the next session. Import reads `GameplayProfile.xml` beside the mod DLLs into the draft. Export replaces the exchange file after review. Back it up before exporting. Profiles cover the listed options only. The interface scale is 85–125% and text scale is 90–130%. Window geometry remains separate.
- A healing threshold of zero switches automatic healing off. Otherwise the check runs about once a second during eligible unpaused exploration and restores conscious party members below the threshold to full health. Party XP scales positive awards from 50–300% before native adjustments. Set 100% for normal gain.
- **Items** loads progressively. Select an exact native variant, such as Fine, before reviewing a quantity from 1 to 99. Worn equipment and protected items are outside ordinary transfers. Reveal spoilers only if you want to see available acquisition clues. These include current-area observations and a small set of authored grants. An unknown result leaves other sources possible.
- **Party editor** previews abilities, talents and equipment. Use the existing file-based tools for supported ability and attack changes. A preview does not teach an ability or bypass class and level prerequisites.
- **World** stages a single destination for the next ordinary area exit within five minutes. Use the game’s travel confirmation. You can cancel the request. Existing local teleport and scene inspection remain separate. A reputation change can affect later encounters.
- **Journal** asks the game to evaluate its own advancement rules. Unmet objectives can stay unchanged. Showing or hiding a journal note can change saved state. The editor restricts `b_` globals to 0 and 1 even where a script uses other integer values. Only change a global whose consequences you understand.

## Party and exploration options

Each option is independent and starts off. Select **Save preferences** to remember your choices. [Setup and recovery](INSTALL.md#optional-party-and-exploration-settings)

- **Party editor → Allow up to 12 active party members** raises the active party limit from six to 12, including the Watcher. Pets use their owners’ portraits. Set it at the title screen before loading. The game still handles recruitment and reserves. Party Management has two rows of six active slots. With more than six active characters, the standard HUD makes room for the portraits by moving controls to the right and lifting the log. All active companions remain eligible for their own scripted comments. Relationships, quests, area triggers and random selection still determine who speaks. This leaves the adventurer hiring limit and Caed Nua payroll separate. Keep a save from before the change. If Gather Your Party is loaded, it controls party size. When using IE Mod expansion, [reduce the party before disabling it](INSTALL.md#before-disabling-or-removing-the-mod).
- **Party editor → Wait for a quiet moment for native banter** lets an eligible area conversation wait through interruptions such as combat, resting, open windows or another conversation. The game chooses the speakers, dialogue and chance of an exchange. Silence can be normal.
- **World → Use scouting detection for traps** removes the usual non-scouting detection penalty for eligible hidden traps during exploration. Visibility, skill and difficulty still matter. The bonus cannot stack with **Controls → Remove non-stealth detection penalty**. You still need to disarm a discovered trap.
- **World → Extend nearby area loot by 2 m** widens the area around the pile you open. **Extend loot interaction reach by 1 m** lets a party member open an eligible pile from slightly farther away. You still choose what to take. The extra distances apply only to accessible loose drops and bodies with ordinary loot. Both piles must qualify for grouping. The game keeps its usual rules for locks, ownership, traps, scripts, hidden objects, quest items and loot awaiting generation. A wall, poor visibility or a change in elevation can prevent the extra reach.

## Caed Nua

Choose **Stronghold** in the sidebar. The overview shows Prestige, Security, the current turn and available copper when the stronghold is ready. **Upgrades** opens Construction, **Hirelings** opens Personnel and **Visitors** opens the visitor queue. Choose **More** for Adventures, Defense, Treasury, Prisoners and Pending events. Use **Overview** to return from a detail page.

Unlock the stronghold through normal play. The toolkit does not demolish buildings. Construction uses native prerequisites and costs. You may halve the remaining time or finish existing work. Adjusting base Prestige or Security can change later outcomes. Use available party funds to pay debt. The Treasury shows the bonus actually paid per turn. A zero or negative bonus pays nothing.

**Pending events** shows the schedule and the number of queued turns. The game spends earned stronghold turns automatically, even while paused. Turn numbers mark when taxes, adventure offers and other turn events are due. Timers show remaining game seconds. Use **Defense** to resolve an eligible attack while away from Caed Nua or **Construction** to speed up a paid project. Review each change before confirming it.

Select the next adventure tier once or keep it for subsequent offers. Availability and assignment rules still apply. An eligible assignment can be settled early only when the Treasury shows zero bonus income per turn. A positive bonus blocks early completion so the game cannot pay it twice.

### Visitor priority

1. After restoring the main keep, open **Stronghold → Visitors**. Select each desired visitor or guest hireling and confirm each change. Numbers show queue order. **100%** means priority at the next eligible random event. The game controls when that event happens.
2. The first eligible entry gets priority once current visitors, a guest hireling and delayed arrivals have cleared. A successful choice moves to the end. Ineligible entries stay queued. Prestige, Security, quest flags, prisoners and unresolved dilemmas can all affect eligibility. Even very high scores can put some events outside the normal range.
3. For Azzuro, start with **Azzuro • initial request**. Resolve the request in play. A qualifying outcome opens **Azzuro • return visits** for the game’s choice of offer, or choose a specific return by its displayed tag. **Allow Azzuro below the normal Prestige threshold** relaxes only the lower score requirement. It leaves story decisions and permanent departures intact.
4. To restore the normal selection rules, choose **Clear visitor queue** and confirm. Turn off the Azzuro override if enabled. Existing visitors stay. Preferences apply across saves, so check the order when switching campaigns.

### Personnel and defense

The personnel limit comes from distinct recruits. The original limit is eight. Only nine and ten hires were exercised above that limit. Keep a pre-hire save, check payroll and use native dismissal before lowering the limit. Higher values remain unqualified. Away defense, structure protection and casualty protection are independent choices. Prisoner controls apply to existing captives after building the dungeons. Story capture still belongs to the game. See [verification limits](Documentation/COMPATIBILITY.md) before changing a campaign.

## Walking and scouting

Turn on **Controls → Walk outside combat** to walk during exploration. Turn it off to return to running. For a keyboard binding, use **Shortcuts → Toggle walking**. The game handles movement in combat.

Scouting has its own setting, **Controls → Scout at the character’s running speed outside combat**, and an independent **Toggle fast scouting** shortcut. Your enemy awareness setting can slow scouts near visible threats. [How to bind a key](Documentation/User-Guide.md#gameplay-keys)

## Configuration window

The sidebar and settings pane scroll independently. Enter part of a category name in **Find a page**. Choose **Clear search** to see the full list. Scroll to the end of the sidebar to select **Pin this page** or **Compact layout**. Pinned pages appear first. Choose **Save preferences** to keep your choices. Hover over a setting or focus it with the keyboard or controller for help.

| Window control | Effect |
| --- | --- |
| Minimize | Hide the toolkit. Select **Restore window** or use the normal open shortcut to return to the current view. |
| Maximize / Restore | Fill the available game view or recover the previous window bounds. Double-clicking the title bar also switches sizes. |
| Close | Leave the panel. Enabled features keep running. |
| Window settings | Move or resize the window, change opacity, reset the layout or adjust display scales. Choose **Back to toolkit** to return. |

Minimizing, closing or switching to **Window settings** cancels an unconfirmed toolkit review. Previously completed operations remain in effect.

Drag the title bar to move the window or the lower-right grip to resize it. Dragging a maximized title bar restores the window first. For keyboard or controller input, choose **Move Window** or **Resize Window** under **Window settings**, use arrows or the D-pad, then confirm or go Back.

**Background opacity** ranges from 20% to 100% in five-point steps. `WindowLayout.xml` stores position, size, maximization and opacity. **Reset Window Layout** restores a centered, unmaximized window at 85% opacity. The [display scales](Documentation/User-Guide.md#profiles-and-text-size) belong to the active profile and survive this reset.

Under **Controls → IE Mod language**, choose English, French, Italian, German, Spanish for Spain, Polish, Russian, Korean, or automatic selection from the game. The mod uses valid translations and falls back through the parent locale and English as needed. [Edit or add language packs](Documentation/Localization.md)

## Drop Items

Enable IE Mod for the current session. Under **Inventory** in IE Mod Options, select **Show Drop Items button (opens an empty ground container)**. Choose **Save preferences** to retain that setting for future launches.

With keyboard and mouse active, leave the options screen, select a party member, and open the game's inventory outside combat. Click **Drop Items** below **Craft** to open an empty container at the character's feet. Move only the items you want to leave. The button is available during exploration with either combat mode selected and is hidden while controller input is active. If you were using a controller, switch back to the mouse and reopen inventory. The setting enables the button. Click the button to open the window.

![Drop Items window with an empty ground container above the selected character’s inventory](Documentation/Images/05-Drop-Items.png)

*IE Mod 2.0.0, mouse inventory. The upper grid is the ground container. The lower grid shows what the selected character carries.*

## Settings that affect a save

- **Wizard preparations.** Remove excess grimoire preparations in the editor before returning to **Game default**. Loading a save with the option or mod disabled follows the game's four-slot rule and can discard extra preparations.
- **Character, inventory, progression, and console actions.** Deliberate edits to base attributes, items, time, XP, or levels can become part of later saves. Disable a feature to restore its native rules for future actions. Keep a backup if you want to undo saved changes.
- **Autosaves.** Modern transition choices preserve the game's Trial of Iron behavior. The separate historical blanket option also suppresses the automatic Iron branch of the game's autosave entry point. Manual saves, quicksaves, and explicit Iron save paths follow their own native rules.
- **Achievements.** The preservation option applies to future `IRoll20s` calls. The status and re-enable commands read or change the game's eligibility flag. Actual awards still depend on the underlying platform.
- **Loot.** Randomization applies when eligible loot is generated. Containers that already generated their inventory keep those contents, including unopened containers the game generated earlier.

## Using custom data

1. In **Characters** or **Abilities**, select the format and use a path relative to `BepInEx/plugins/NewIEMod.Diagnostics`. Keep file customization disabled while setting up a new ability file.
2. Use a file under the mod's `Custom` folder. Use the template button to create an empty file at a new path. Character defaults use `Custom/companionStats.json`. The two ability formats default to `Custom/abilityMods.json` and `Custom/abilitydata.xml`.
3. Edit the file, enable the relevant option, and use **Review file and attribute changes** followed by **Confirm change** in Characters or **Reload file and apply** in Abilities to validate and apply changes. Invalid ability input leaves the previous valid configuration active.

The original attack XML matches exact prefab names. Runtime edits reach owned scene instances, including secondary areas created during impact. The game previews the shared prefab's original values before that area is spawned. Named and all-attack exports go to the BepInEx log. Rewrite JSON applies to the ability and talent definitions handled by its runtime path.

## Using custom HUD assets

The release uses artwork from the installed game. You can move and reorient the native HUD in **Interface** regardless of which artwork you use. Open **Customize HUD** in a loaded game to position individual elements, then save the layout. Earlier preferences that reference bundled legacy artwork switch to the game's artwork and retain their layouts and unrelated HUD settings.

Use your own compatible button sheet or portrait frame to change the artwork. Place the files under `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png` or `frames/my-frame.png`. For a button sheet, select **Apply button path**, choose the matching packing, then enable **Use custom button texture**. **Current native** uses a 512 × 512 sheet. **Original legacy** and **Repacked legacy** use their respective 512 × 256 layouts. For a portrait frame, place a matching `.txt` beside the PNG with three lines giving the left, bottom, and right widths in pixels, then select **Apply frame path**.

## Compatibility and verification scope

Windows x64 Pillars of Eternity **3.10.0.90434** supports the same IE Mod plugin on standalone GOG and Steam app `291650`, build `26435298`. **BepInEx 5.4.23.6** runs IE Mod in both the standard and optional UMM setups. [Supported profiles and tested behavior](Documentation/COMPATIBILITY.md)

During **2.0.0 testing** on Steam and standalone GOG, testers played through part of a turn-based encounter with a twelve-member party and **Turn-Based Mode Overhaul 1.2.2**. In separate exploration sessions with **Gather Your Party 2.0.3** also loaded, Gather Your Party retained roster control. See the [test matrix and remaining issues](Documentation/COMPATIBILITY.md#200-verification-scope).

When Turn-Based Mode Overhaul owns elapsed initiative in turn-based combat, IE Mod defers its timer-free Spiritshift and manual return behavior to the native or Overhaul implementation. Your IE Mod preference is retained for when those conditions clear. [Optional coexistence setup](Documentation/UMM-COEXISTENCE.md)

[Verification by version](Documentation/Verification.md) · [Frequently asked questions](Documentation/FAQ.md) · [Home](README.md)
