# Playing with IE Mod

**IE Mod 5.1.0** · Find **Caed Nua** under **Stronghold** in the sidebar. Use **Window settings** in the title bar to adjust the panel and text.

[New tools, shortcut reset and merchant safeguards](../FEATURES.md#the-watchers-toolkit) · [Known limits](Verification.md)

The key combinations below are defaults. A valid custom menu binding takes precedence.

[Overview](../README.md) · [Installation](../INSTALL.md) · [Feature reference](../FEATURES.md) · [Save recovery](Save-Recovery.md) · [FAQ](FAQ.md)

**Keep a separate manual save before your first edit.** Try the item search below and cancel at the review screen to see how it works without changing your inventory.

| I want to… | Where to start |
| --- | --- |
| Open IE Mod during play | [First session](#first-session) |
| Make the panel easier to read | [Profiles and text size](#profiles-and-text-size) |
| Look up an item, check a variant or change a quantity | [Items](#find-and-add-an-item) |
| Review loot or recover it before leaving | [Loot recovery](#loot-recovery) |
| Change a story item | [Keys and quest items](#keys-and-quest-items) |
| See defenses on first contact | [Enemy defenses](#enemy-defenses) |
| Adjust prices or remove sold gear | [Shops and crafting](#shops-and-crafting) |
| Leave gear on the ground | [Inventory](#drop-items) |
| Travel with all eleven companions or give banter time to play | [Party editor](#party-size-and-banter) |
| Change one score or review a file of new scores | [Party editor and Characters](#character-attributes) |
| Request a destination or check factions | [World](#world-and-travel) |
| Inspect a stalled quest | [Journal](#journal-and-quests) |
| Complete an upgrade or request an adventure | [Caed Nua](#caed-nua) |
| Bind a key or cancel a pending command | [Shortcuts and Console](#commands-and-shortcuts) |

## First session

1. At the title screen, click **IE Mod options** in the top right, press **Ctrl+F10** with BepInEx alone or click the controller’s **right stick**. In the [two-loader setup](UMM-COEXISTENCE.md), use **Ctrl+F11** for IE Mod.
2. Select **Enable IE Mod** each time you launch the game. Select **Controls → IE Mod language** if you want a different menu language. **Save preferences** keeps your choices for future sessions.
3. Load a save. During exploration, open the game’s **Options** screen first, then open **IE Mod options** the same way you did at the title screen. Close both windows to resume play.

Type a category name in **Find a page**. Choose **Clear search** to show all categories. To keep a favorite at the top, select it and scroll to **Pin this page** at the bottom of the sidebar. Select **Save preferences** to retain the pin. [Window controls](../FEATURES.md#configuration-window)

Hover over a control or move focus to it for help. With a controller, use the shoulder buttons to switch categories and the D-pad to navigate. Press Right from a category to enter its settings. [All keyboard and controller inputs](../INSTALL.md#open-and-navigate-the-options)

For **Items** and **Party editor**, finish dragging any item and close the inventory, stash, loot, crafting, store and character creation windows first. Leave combat, conversations and cutscenes before using the editors. Trial of Iron blocks edits that require a separate recovery save.

When **Review changes** appears, read the target, current value, new value and consequences. Choose **Cancel** to leave the proposed change unapplied or **Confirm change** to proceed. If the target changes, inspect it again. Some settings take effect immediately, including the exploration toggles under **World**.

## Profiles and text size

Open **Window settings** to adjust readability without changing gameplay. **Interface scale** adjusts the size of the whole toolkit from 85% to 125%. **Text scale** changes the lettering from 90% to 130%. Both use five-point increments and update the active profile. Choose **Save preferences** to keep them. Resetting the window layout leaves these values in place.

To change several preferences together, open **Profiles** and note the summary under **Active settings**. To start from your current choices, select **Reset draft to active settings**, then adjust **Text scale** and **Interface scale**. To try a preset, choose **Reading**. It sets text to 120%, interface to 110% and camera shake suppression on.

**Check the entire draft.** A preset also supplies values for healing, XP, speed, walking and scouting. Choose **Review profile**, compare the two summaries, then confirm. To change the window’s position, size or opacity separately, use the [window controls](../FEATURES.md#configuration-window).

| Goal | Action |
| --- | --- |
| Keep a reusable preset | Enter a **Profile name**, choose **Store named profile** and confirm. Save preferences to keep the list. You can store up to 16 profiles. |
| Apply a saved choice | Select the saved profile to load its draft, then **Review profile** and confirm. Save preferences for the next launch. |
| Transfer one draft between installations | Back up any existing `GameplayProfile.xml` beside the mod DLLs. Choose **Export draft to GameplayProfile.xml** and confirm. With the game closed, copy that file to the other plugin folder. There, use **Import GameplayProfile.xml into draft** and review it before applying. |

Set **Auto-heal below** to 0% to stop automatic healing and **Party XP awards** to 100% for the usual awards. Changing these settings leaves earlier gains in your playthrough.

## Find and add an item

1. Open **Items**. Search by name, game ID or category. For example, try `ingredients` with **Equipment only** cleared. Leave **Index display names while this panel is open** enabled while the list fills in. If you know the ID, enter it and select **Open exact item ID**.
2. Select a result and check its description and ID. For equipment, **Switch variant** selects a related version the game provides. Check the ID again before continuing.
3. For an ordinary editable item, enter how many to add or remove, from 1 to 99. For example, if you have three and want five, enter **2** and choose **Review addition**.
4. Check that the review shows three becoming five. For a practice run, choose **Cancel**. To keep the change, confirm once and read the resulting count. Check party bags, crafting inventory and the stash for the new items. Adding an item can trigger pickup events.

**Review removal** destroys matching accessible items. The panel excludes worn gear, quick slots and inactive companions from the count. Some records allow inspection only. See [item restrictions](FAQ.md#why-can-i-see-an-item-but-not-change-it).

To look for an item in the world, select **Reveal acquisition sources and story spoilers**, then **Check merchant stock and containers in this area**. The results cover active shops and containers here, plus a few known story rewards. An empty search leaves other areas and future random loot unexplored.

## Loot recovery

**Set it up before combat.** This tool tracks eligible drops while the toolkit is active. It starts off. It cannot bring back an item from a map that has already unloaded.

1. In **Items → Loot recovery**, turn on **Track and recover encounter drops**. To include eligible bodies, enable **Include confirmed enemy corpses without theft flags**. Choose the item type, minimum value and whether to skip unique items.
2. Pick when to check for drops. The defaults cover combat end, cutscenes and leaving an area. Collection waits until combat is over and needs an eligible trigger before the area unloads.
3. Choose where gear goes. **Send eligible loot directly to stash** bypasses party packs and leaves gear behind if the stash is unavailable. Otherwise the toolkit checks party space first. **Allow overflow into the available stash** is a separate choice. Money and ingredients follow game rules.
4. For a first try, leave **Preview items by source** and **Confirm before collection** on. After the fight, return to **Items → Loot recovery**. Choose **Collect eligible items** and confirm, or choose **Leave at source**. **Review nearby area loot** is always manual. Previously opened nearby containers require an additional opt-in.
5. To collect automatically, clear **both** preview and confirmation before the encounter. Either one requires input. Changing the settings cannot approve an earlier pending review. Use **Save preferences** to keep the configuration, then enable IE Mod each session.

**A forced departure can cost you loot.** Travel proceeds even if you have a pending review. Locked, trapped, scripted or otherwise ineligible sources stay behind. Uncertain inventory slots can also prevent a pack transfer. Direct stash delivery recovered gear during [one forced departure](Verification.md#encounter-loot) where pack delivery failed. Keep a separate save and check the ground before leaving whenever possible.

## Keys and quest items

**Make a separate manual save.** Giving yourself an item can skip the conversation or event that normally goes with it. Removing one can leave a quest impossible to finish.

In **Items**, enable **Inspect keys and quest items**. Wait for the list to fill, search by name or ID and choose a verified entry from **Keys and quest items**. Check the item and acknowledge the backup. Choose **Review addition** or **Review removal** and check the destination before confirming. This affects one copy. It cannot reconstruct quest history. To undo a bad change, load the earlier save.

## Enemy defenses

Enable **Interface → Always reveal enemy defenses** and select **Save preferences**. When the game displays a hostile target’s defense panel, it shows current Deflection, Fortitude, Reflex, Will and Damage Reduction, including differing damage types. The game controls visibility and rounding. No per-fight action is needed. The option starts off and leaves combat values and bestiary progress alone. Uncheck and save to restore the usual knowledge rules.

## Shops and crafting

In **Items**, choose **Shop and inn prices** before opening a store. Set **Price you pay**, **Price you receive** and **Lodging price** independently. **Crafting and enchanting prices** adjusts copper costs per recipe. Paid recipes cost at least one copper. Ingredients and other requirements stay the same. Restoring normal prices or loading a save resets the rates. Completed transactions remain in the campaign.

**Remove eligible gear after selling** is off by default. If you turn it on, the merchant pays you and eligible newly sold gear disappears permanently. Keep **Keep Uniques** checked to protect unique equipment. Mixed purchases and sales, uncertain transactions and pre-existing stock stay with the merchant. To preserve buyback, leave cleanup disabled. Restoring a pre-sale save can undo an unintended sale.

## Drop Items

To leave an item on the ground, use the game’s inventory. Confirming removal on the **Items** page destroys the selected quantity.

1. In IE Mod, open **Inventory** and enable **Show Drop Items button (opens an empty ground container)**. Select **Save preferences** if you want to keep the setting.
2. Return to exploration outside combat. Use keyboard and mouse, select a character and open the game’s inventory.
3. Click **Drop Items** below **Craft**. The empty container opens at the selected character’s feet. Move only the items you want to leave.

The setting makes the button available. The click opens the container. If you switched from a controller, reopen inventory with the mouse. [Troubleshooting](Troubleshooting.md)

## Party size and banter

**Choose one party-size mod.** If Gather Your Party is loaded, it controls the roster. For IE Mod’s own expansion, start without Gather Your Party and keep a separate save with six or fewer active characters.

1. At the title screen, enable IE Mod. Under **Party editor**, turn on **Allow up to 12 active party members**, review it and select **Confirm change**.
2. Look for the confirmation **Active party limit set to 12.** Select **Save preferences**. On later launches, enable IE Mod at the title screen and check that expansion is selected. If a warning says expansion is unavailable, leave the expanded save unloaded.
3. Load your game and use **Party Management** to move recruited companions into the active party. The twelve slots include the Watcher. Check both rows and save in a new slot.

Before turning expansion off, move the extra members to reserve while expansion is active, save the reduced party in a new slot and follow the [removal steps](../INSTALL.md#before-disabling-or-removing-the-mod).

For banter, select **Wait for a quiet moment for native banter** in **Party editor**. Close the menus and unpause. Eligible exchanges can wait through interruptions. The game chooses when a conversation can start and who speaks. This setting also works with six or fewer members.

## Character attributes

**Keeping a story companion’s score.** With automatic stat imports off, confirm a base score in **Party editor** and save in a new slot. Enable the toolkit before loading that save. A [local record](Save-Recovery.md#companion-edits) can restore the confirmed score if the game resets it on load or when that companion rejoins. The second number on the character sheet still depends on equipment, rest and other effects.

**Using a shared template.** For a rule that follows a name across playthroughs, use **Characters** and `Custom/companionStats.json`. For example, a file containing `{"companionStats":[{"Name":"Aloth","Might":13}]}` sets base Might for a matching Aloth. Review the recipient and scope before confirming. Automatic imports take priority over local records. Choose one workflow for the playthrough and keep a separate manual save.

**For one character**, open **Party editor** in a loaded game. Select a conscious member of the active party and choose an attribute. The first number is the base score. The second includes modifiers. Enter a different whole number for the base, then select **Review attribute change**. Check the name and value before confirming. **Reset draft to current score** discards unconfirmed input.

Use **Browse class abilities** or **Browse talents** to inspect the selected character’s options. Learn eligible abilities on the game’s level-up screen.

**For a file of changes**, use **Characters**. A later import can overwrite a score you changed by hand.

1. For a manual trial, clear **Automatically import base attributes** before enabling custom stats. Choose **Stat file format**, **Character scope** and the file path. Use **Select file** after editing the path. [File formats and templates](../FEATURES.md#using-custom-data)
2. Turn on **Enable custom character attributes and skill bonuses** and check the file, scope and automatic import settings in the review. Confirm only if those rules are right for this playthrough.
3. In a loaded game, choose **Review file and attribute changes**. Compare every matching character’s scores before confirming. If the file or party changes, start the review again.

Importing base scores can affect future saves. Rewrite JSON skill bonuses apply while the feature is active. With automatic import enabled, later loads or restores can apply base scores without another manual review.

## Custom difficulty

Set the game difficulty you want first. The sliders adjust its combat rules for the loaded session. They start at the game defaults.

1. Enable IE Mod, load your test save and open **Party editor → Session tools and party resources → Custom difficulty**.
2. Set the enemy values. Select **Edit party instead of enemies** to work on the other seven sliders. Switching sides keeps your draft. Use **Reset value** to put one slider back at its default.
3. Choose **Apply custom difficulty** to apply both sides. Apply before leaving the panel or changing other session rules. An unapplied draft can be discarded.
4. Choose **Reset both sides** to restore game difficulty factors immediately. Other session settings remain in place. Loading a save or disabling IE Mod also clears the changes.

| Control per side | Range | Effect |
| --- | --- | --- |
| Accuracy and defenses | −50 to +50 | Adds points to the game's difficulty bonus. |
| Health and Endurance | 25% to 500% | Scales both base pools in combat. The toolkit preserves the wounded fraction when applying or removing the change. Flat bonuses can affect the final ratio. |
| Combat level | 50% to 200% | Scales level inputs in selected accuracy, defense and damage formulas. Earned levels, hiring, XP and learned abilities stay unchanged. Small adjustments can round to the same level. |
| Recovery | 25% to 500% | A shorter duration means faster recovery. This setting applies to real-time combat. Turn costs stay unchanged. |
| Attack damage | 25% to 500% | Scales eligible attacks against the opposing side after armor. Healing and direct scripted damage keep their game rules. |
| Disengagement accuracy | −50 to +50 | Adds accuracy points to disengagement attacks. |
| Hit to crit | −100 to +100 | Adds percentage points to the difficulty contribution when a hit can become a critical hit. The result stays within 0–100%. A negative value cannot reduce a bonus that was already zero. |

**Example.** With Path of the Damned, 150% enemy Health and Endurance multiplies the game's 1.25 factor by 1.5, giving 1.875. An eligible enemy with 270 Health and 45 Endurance can reach 405 and 67.5. Applying 150% again uses the same baseline.

At 100% for factors or zero for bonuses the game retains its own rules. The settings apply to eligible active combatants. Neutral NPCs, summons, protected actors and faction swaps are excluded. Leave other difficulty mods off while testing. The [troubleshooting guide](Troubleshooting.md#custom-difficulty) explains conflicts.

## Paid retraining

Keep an earlier save before converting a class. At a supported retraining vendor, check the selected actor and price, then use the native confirmation once. The game can still charge copper. Review first-level abilities, skills, talents, equipment and experience after spending the points and after reload.

The toolkit checks the converted companion against eligible grants they already own. It rejects an unresolved template before taking payment. A successful conversion of one companion or hire does not establish every build. If a review fails, keep the original checkpoint and avoid repeating the transaction blindly.

## World and travel

### Walk from the local map

1. In **World → Exploration controls**, give **Walk from local map** an unused key. Turn on **Follow selected walkers** if you want the camera to move with the group.
2. Select the party members who should move. While exploring out of combat, open the local area map, hold the assigned key and click a point on the same floor.
3. Release the key and close the map within 15 seconds. Keep the same characters selected. The party needs a complete, safe walking route. A plain map click cancels an earlier destination.

If nobody moves, check that the game is unpaused and no other window has focus. Try a nearer spot on the same floor. The game handles walking and pathfinding. You cannot use this command to travel between areas.

### Travel to another area

Open **World → Destinations**. Find an unlocked location reachable from your current area. Select **Review destination**, check the route and confirm. **Next exit** shows the pending destination.

Use a normal area exit that opens the travel map within five minutes. Check the game’s travel prompt before accepting. Travel can advance time, trigger events and create autosaves. To withdraw the request before leaving, return to **Destinations → Cancel travel request**. If the request expires or the route is unavailable, use the game’s map.

- **Reputation** records positive and negative points separately. Selecting **Negative** and **+1** adds a negative point. It leaves positive points intact.
- **Team relationships** changes how the party and another loaded team treat each other. Check both directions in the review. Hostility can start combat or block a quest.
- For trap detection and loot reach, see [exploration settings](../FEATURES.md#party-and-exploration-options).

## Journal and quests

Open **Journal → Quests** and search by name or ID. Check the current objective. **Include completed quests** broadens the list. **Show authored conditions and journal notes (spoilers)** reveals details that may give away story events.

For an active quest, **Review normal quest advancement** asks the game to check its usual requirements after you confirm. An unmet objective can remain unchanged. A valid transition can grant a reward, fail a quest or trigger other story changes. **Show note** and **Hide note** change journal state and can persist in saves.

**Global variables** exposes existing story values. A change can affect later encounters. If you only want to understand an objective, stay on the quest page. [Journal limits](../FEATURES.md#work-safely-with-the-new-pages)

## Caed Nua

Unlock the stronghold through the story, then open **Stronghold** during exploration. The Caed Nua overview shows the current turn, available copper, Prestige and Security. **Hirelings** leads to Personnel. **More** lists the remaining management pages. Once in a detail page, use the page selector to switch tasks or **Overview** to return.

| Task | Steps |
| --- | --- |
| Build an upgrade | Choose **Upgrades**. In **Construction**, pick an available **Build upgrade**. Check the cost and confirm. The game charges the full price. For work already underway, review **Halve remaining build time** or **Complete construction now**. Check that the upgrade is complete before starting another. |
| Request an adventure | After restoring the main keep, open **More → Adventures**, choose a tier and select **Review adventure tier**. Leave **Repeat this tier until disabled** clear for a single offer. Confirm and wait for the game’s next eligible offer. |
| Prioritize a visitor | Open **Visitors** after restoring the main keep. Select each visitor in order and confirm each choice. Check the numbered queue. [Visitor eligibility and Azzuro](../FEATURES.md#visitor-priority) |
| Check the schedule | Open **More → Pending events**. Turn numbers show when events are due. Timers show remaining game seconds. The game can process earned stronghold turns even while paused. |

Stronghold preferences carry across saves. Review visitor order and adventure tier before switching campaigns. Keep your pre-change save to recover spent funds or reverse saved outcomes.

## Commands and shortcuts

### Recover or change the menu key

In **Shortcuts**, choose **Open toolkit menu** or **Reset menu shortcut**. The menu button in the title screen and the game’s Options screen remains available independently of this key.

With the game closed, back up `BepInEx/plugins/NewIEMod.Diagnostics/MenuKey.xml` if it exists. To use **Ctrl+Shift+F9** when that combination is free, save this single line as UTF-8 in that file.

```xml
<MenuKey key="F9" modifiers="3" />
```

Add the modifier values for Ctrl (1), Shift (2) and Alt (4). Use 0 for no modifiers. Use the exact combination. For example, Ctrl+Shift uses 3. Avoid keys already used by the game, your mods or the operating system. Ctrl+F10 belongs to Unity Mod Manager in the two-loader setup.

Restart the game and check the title menu. If the combination fails, close the game and move only `MenuKey.xml` outside the plugin directory. Reopen with the default shortcut, Ctrl+F10 for BepInEx alone or Ctrl+F11 with the verified overlay. This does not require resetting your other preferences.

### Gameplay keys

To switch between walking and running during exploration, use **Controls → Walk outside combat**. For a keyboard shortcut, follow these steps.

1. Open **Shortcuts → Toggle walking** and assign an unused key. Resolve any displayed conflict, then select **Save preferences**.
2. Load a save, close both menus and use keyboard and mouse input. Start moving outside combat.
3. Press the key once, release it and press again to switch back. Holding it does not repeat the action. The game handles movement in combat.

To change scouting speed separately, use **Controls → Scout at the character’s running speed outside combat** or assign a different key to **Toggle fast scouting**. [Troubleshoot movement](Troubleshooting.md#walking-and-scouting)

When a console command or shortcut displays **Review changes**, read the target, effect and recovery advice. To proceed, repeat the identical command or release and press the same key again within **30 seconds** in the same context. Use `IECancelReview` or let the request expire to cancel. A changed target or request can produce a new review. On-screen edits have their own **Cancel** and **Confirm change** buttons.

[Feature reference](../FEATURES.md) · [Compatibility and test coverage](COMPATIBILITY.md) · [Recovering a save](Save-Recovery.md)
