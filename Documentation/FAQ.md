# IE Mod frequently asked questions

[New tools, shortcut reset and merchant safeguards](../FEATURES.md#the-watchers-toolkit) · [Known limits](Verification.md)

The key combinations below are defaults. A valid custom menu binding takes precedence.

[Overview](../README.md) · [Player guide](User-Guide.md) · [Troubleshooting](Troubleshooting.md) · [Save recovery](Save-Recovery.md)

## Getting started

### Which download do I need for Steam or GOG?

Use the **Main file** on the [Nexus Mods Files tab](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). The same Windows x64 ZIP serves the supported Steam and standalone GOG installations of Pillars of Eternity 3.10.0.90434. Install BepInEx 5.4.23.6 separately. GitHub supplies developer source that requires a build. [Installation steps](../INSTALL.md)

### Why does my menu look different?

In 5.1.0, **Stronghold** opens the Caed Nua overview. **Window settings** sits beside the minimize, maximize and close controls. If you still see **Caed Nua** in the sidebar, check the footer for your installed version and [update the plugin](../INSTALL.md#update-or-reinstall) if needed. [Window controls](../FEATURES.md#configuration-window)

### How do I switch between walking and running?

Select **Controls → Walk outside combat** or assign a key in **Shortcuts → Toggle walking**. The 5.1.0 update fixes the long pause when switching modes. Scouting uses a separate setting. [Movement shortcuts](User-Guide.md#gameplay-keys) · [Troubleshooting](Troubleshooting.md#walking-and-scouting)

### Do I need Unity Mod Manager or a script?

For IE Mod alone, **no**. The installation ZIP runs through BepInEx. If another mod needs Unity Mod Manager, see the [optional coexistence guide](UMM-COEXISTENCE.md) for the supported setup and its separate preparation tool.

### Why do I have to enable IE Mod again after restarting?

**Enable IE Mod** activates the mod for this session. **Save preferences** remembers the settings you chose. Check the party limit at the title screen before loading any save with more than six active characters.

### How do I open the menu after loading a game?

Open the game’s **Options** screen first. Click **IE Mod options** at the top right or click the controller’s right stick. With BepInEx alone, press **Ctrl+F10**. With both loaders, press **Ctrl+F11** for IE Mod and **Ctrl+F10** for UMM. [Navigation and input](../INSTALL.md#open-and-navigate-the-options)

### Can I change the mod language without changing the game?

Yes. Choose **Controls → IE Mod language**, then **Save preferences**. The game still supplies item names, quest text and some descriptions. If a translation is missing, the mod can display English. [Language packs](Localization.md)

## Items and party members

### I enabled Drop Items. Where is the box?

Close the menus, switch to keyboard and mouse, then open a character’s inventory outside combat. Click **Drop Items** below **Craft** to open the empty ground container. Close any open loot window and finish dragging items first. The button is hidden while controller input is active. You can leave turn-based combat selected during exploration. [Drop Items walkthrough](User-Guide.md#drop-items)

### Can I search for a weapon and add it without the console?

Yes, for eligible gear. Open **Items**, search by name, ID or category, select the exact variant and choose **Review addition**. If the list still shows IDs, let the panel finish reading names. Check party bags and the stash after confirming. [Item walkthrough](User-Guide.md#find-and-add-an-item)

### Why can I see an item but not change it?

The ordinary catalogue limits some items to inspection. Use the [separate keys and quest items list](User-Guide.md#keys-and-quest-items) for supported story items. Some equipment, grimoires and soulbound records have additional restrictions. The editor also blocks changes if it cannot reliably distinguish two items or verify your inventory. Removal has extra safeguards for modified or protected copies.

The **total** includes the stash. The **accessible** count respects stash restrictions. Both exclude equipped items, quick slots and inactive companions. To leave an item on the ground, use **Drop Items**. **Review removal** leads to destruction if you confirm.

### Can I bring every companion without installing Gather Your Party?

Yes. IE Mod’s limit of twelve includes the Watcher and eleven companions. Enable it at the title screen before loading. Recruit companions through the game and use **Party Management** to move them into the active party. If Gather Your Party is loaded, let it control the roster and leave IE Mod’s expansion off. [Party setup](User-Guide.md#party-size-and-banter)

### Does having everyone in the party guarantee every comment?

No. Story conditions, location and the game’s own choices still govern conversations. **Wait for a quiet moment for native banter** lets eligible exchanges wait through interruptions. Close menus and unpause to give them a chance to play.

### Does the expanded party work with Turn-Based Mode Overhaul?

During 2.0.0 testing on Steam and standalone GOG, a character beyond the sixth slot took a turn in a twelve-member party with Turn-Based Mode Overhaul 1.2.2. The tests covered part of an encounter. Separate exploration checks used Gather Your Party as the roster manager. The 5.0.0 tests included a separate [native turn-based combat check](Verification.md#custom-difficulty) on standalone GOG. That check ran without Turn-Based Mode Overhaul. [Test coverage and known limits](COMPATIBILITY.md)

## Custom difficulty

**Does 100% turn off Path of the Damned?** No. It leaves the game's difficulty multiplier intact. 150% applies one additional factor of 1.5. See the [worked example](User-Guide.md#custom-difficulty).

**Do I need another mod or a different save?** The controls are built into IE Mod. They start at the game defaults on a loaded save. Test on a separate manual save first.

**Can I keep the party unchanged?** Yes. Adjust enemies only, leave party sliders at their defaults and choose **Apply custom difficulty**. A change to the combat level slider does not award levels or change earned XP.

## Preferences and saved changes

### Why did an edited attribute change again?

The **Party editor** shows base and effective scores side by side. Modifiers can change the effective value. A later import can replace the base value. Under **Characters**, check the selected file, scope and automatic import setting before reloading a checkpoint. [Character walkthrough](User-Guide.md#character-attributes)

### Why did my command show a review instead of running?

Some commands and shortcuts now ask for a second action. Check the target and proposed change. Repeat the same request in the same context within 30 seconds to proceed, or use `IECancelReview` to abandon it. In the options window, use the on-screen confirmation buttons instead. [Review and cancellation](User-Guide.md#commands-and-shortcuts)

### Will the achievement option unlock missed achievements?

No. The preservation option under **Console** concerns future `IRoll20s` calls. It leaves an existing disabled flag unchanged. Changing the game’s eligibility flag awards nothing by itself. Platform delivery remains outside the verified scope.

### Why did the visitor I chose at Caed Nua fail to arrive?

**100%** gives priority at an eligible random event. Current guests or delayed arrivals can keep the slot busy. Check that the main keep is restored and review the queue, story conditions, Prestige and Security. [Visitor priority](../FEATURES.md#visitor-priority)

### Why is early adventure completion unavailable?

Check **Stronghold → More → Treasury → Bonus income per turn**. A positive bonus blocks early completion to avoid a second payout. Pending events and the assignment’s state can also prevent it. Check **Pending events** and let the game process due work.

### Can I remove IE Mod and keep playing?

First move extra active companions to reserve with expansion still enabled. Save the reduced party of six or fewer in a new slot. Check excess wizard preparations and stronghold hires before restoring native limits. Follow the [removal sequence](../INSTALL.md#before-disabling-or-removing-the-mod). To reverse saved changes, use your earlier manual save. [Recovery guide](Save-Recovery.md)
