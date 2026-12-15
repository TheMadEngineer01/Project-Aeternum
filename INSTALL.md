# Install IE Mod: Definitive Edition 2.0.0

## Before you start

Use a separate manual save and retain it outside the normal autosave rotation. Stronghold hires, spending, XP, discoveries, quest edits, lost items and script consequences can survive removal of the plugin. For a rollback, restore the earlier mod folder with its own preferences and reload the earlier save. Keep that checkpoint separate from saves you make after editing.

## Download the Windows installation ZIP

Open the [Nexus Mods Files tab](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files) and select the **2.0.0** Main file, `IE-Mod-Definitive-Edition-2.0.0-PoE-3.10.zip`. Check the listed version before downloading.

The standard installation requires no scripts. The optional coexistence tool is supplied separately in the developer source package.

The [GitHub source ZIP](https://github.com/TheMadEngineer01/Project-Aeternum/releases) and GitHub's automatically generated **Source code** archives are for developers and require a build. Use the Nexus installation ZIP for the steps below.

## Requirements

- **Pillars of Eternity 3.10.0.90434** on 64-bit Windows, using Unity Mono. Check the version at the title screen. This package supports standalone GOG and Steam app `291650`, build `26435298`. [Compatibility and verification scope](Documentation/COMPATIBILITY.md)
- **BepInEx 5.4.23.6 for Windows x64** is a separate download. Choose `BepInEx_win_x64_5.4.23.6.zip`. [Official BepInEx release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
- For the standard setup, use a clean 3.10 installation or one already running the required BepInEx version. If you also use UMM mods, start with a separate clean game copy and follow the [optional coexistence guide](Documentation/UMM-COEXISTENCE.md) after installing BepInEx and IE Mod.

## Install

1. Close the game and open the folder containing `PillarsOfEternity.exe`. On Steam, right-click **Pillars of Eternity** in your library and choose **Manage** → **Browse local files**. For standalone GOG, open the folder where you installed the game or use **Open file location** on the game's shortcut. If upgrading from an earlier IE Mod installation, set aside its preferences and custom files first. [Update or reinstall](#update-or-reinstall)
2. If BepInEx 5.4.23.6 for Windows x64 is already installed and working in this game folder, skip to step 4. Otherwise, extract the contents of the official BepInEx ZIP directly into the game folder. `winhttp.dll`, `doorstop_config.ini`, and the `BepInEx` folder should sit beside `PillarsOfEternity.exe`. [Official BepInEx installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html)
3. Launch the game once and exit at the title screen. Use **Play** in Steam or launch `PillarsOfEternity.exe` from the standalone GOG installation. Check for `BepInEx/LogOutput.log` in the game folder to confirm the loader started.
4. Open the installation ZIP from Nexus Mods and copy its `BepInEx` folder into the same game folder. Merge the folders when prompted. Check that the mod files are installed at the paths below. The Markdown guides are in the ZIP for reference.

   ```text
   Pillars of Eternity/
     PillarsOfEternity.exe
     BepInEx/
       plugins/
         NewIEMod.Diagnostics/
           NewIEMod.dll
           NewIEMod.Core.dll
           ATTRIBUTION.md
           Data/
           Localization/
   ```

5. Start the game the same way. At the title screen, open **IE Mod options**, select **Enable IE Mod**, and choose the features you want. Select **Save preferences** to keep your preferred settings.

The official BepInEx Windows x64 ZIP has SHA-256 `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755`. Compare the checksum with the official release record if needed. [Official asset checksums](https://github.com/BepInEx/BepInEx/releases/expanded_assets/v5.4.23.6)

## Open and navigate the options

At the title screen, click **IE Mod options** in the top right, press **Ctrl+F10** with BepInEx alone, or press the controller's **right stick**. In coexistence mode, use **Ctrl+F11** for IE Mod. Enable IE Mod each session. A clean installation starts with the game's defaults. **Save preferences** stores your feature selections for future launches.

With a save loaded, open the game's **Options** screen first. From there, use the same top-right button, shortcut, or right-stick click. Closing IE Mod Options returns you to the game's **Options** screen. Close that screen to resume play. If a custom binding conflicts with the controller opener, use the button or the keyboard shortcut for your setup.

Use the left pane to select one of the nineteen categories. The settings pane scrolls independently, and the blue help area follows the setting under the pointer or the focused control.

Drag the title bar to move the window or drag the bottom-right handle to resize it. With a keyboard or controller, select **Move Window** or **Resize Window**, use the arrow keys or D-pad, then confirm or go Back to finish. **Background opacity** adjusts the background from 20% to 100%. **Reset Window Layout** restores the centered default size and 85% opacity. **Save preferences** saves gameplay settings separately.

The keyboard uses Tab or Down to advance, Shift+Tab or Up to go back one control, Enter to activate, and Escape to go Back. With a category focused, press Right to enter its settings. From a non-adjustable setting, press Left to return to the categories. While editing a text field, Tab returns to navigation and Escape leaves the field.

| Default controller input | Action |
| --- | --- |
| D-pad or left stick | Move the selection |
| A on Xbox or Cross on PlayStation | Select or confirm |
| B on Xbox or Circle on PlayStation | Dismiss a dropdown or close the panel |
| LB/RB or L1/R1 | Change categories |
| Left or right on a slider or selection grid | Adjust the value |
| Right from a category or Left from a non-adjustable setting | Jump between the settings and category panes |

File path fields can open the game's on-screen keyboard where available, with keyboard input as a fallback. Assigning a shortcut requires a keyboard key. [Feature guide](FEATURES.md)

## Optional party and exploration settings

These settings start off. After enabling IE Mod at the title screen, choose the settings you want and select **Save preferences**. For a first trial, keep an earlier manual save and use another slot.

1. **Up to 12 active members.** Use one party-size mod. If Gather Your Party is loaded, leave IE Mod’s party expansion off. To use IE Mod’s expansion on its own, open **Party editor → Allow up to 12 active party members** at the title screen, review the change and select **Confirm change**. Before loading an expanded party, check that the panel says **Active party limit set to 12.** If the option is unavailable, stop and check for another party-size mod. Start with a six-member save and add companions through the game’s party management screen. On every later launch, enable IE Mod and check the setting before loading that party.
2. **Companion conversations.** Under **Party editor**, select **Wait for a quiet moment for native banter** to defer eligible conversations during interruptions. This works with the standard party limit.
3. **Trap detection.** Under **World**, select **Use scouting detection for traps**. Ordinary skill and visibility checks still apply.
4. **Loot distances.** Under **World**, choose **Extend nearby area loot by 2 m** for grouping, **Extend loot interaction reach by 1 m** for opening a pile, or both. [Which drops qualify](FEATURES.md#party-and-exploration-options)

## Choose a language

Under **Controls → IE Mod language**, choose a language or keep **Use game language**. Then use **Save preferences** to retain the choice. Players can add UTF-8 XML catalogs to the mod's `Localization` folder. [Languages, editing, and fallback](Documentation/Localization.md)

## HUD artwork

The mod uses artwork from your installed game. To use custom button sheets or portrait frames, place your own files in `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png`. You can move and reorient HUD elements with either artwork source. [Custom HUD assets](FEATURES.md#using-custom-hud-assets)

## Update or reinstall

1. Close the game. In that installation's `BepInEx/plugins/NewIEMod.Diagnostics` folder, back up `Settings.xml`, any exported `GameplayProfile.xml`, `WindowLayout.xml`, `Custom`, and any language packs you added or edited. If you use both Steam and GOG, back up and restore each installation's files independently.
2. Move the old `NewIEMod.Diagnostics` folder outside `BepInEx/plugins` so BepInEx loads just one copy. Install the 2.0.0 package in the same game folder using the steps above.
3. With the game still closed, restore your backed-up preferences, window layout, and custom files to the new mod folder. Restore added language packs under `Localization`. If you edited a bundled pack, apply your edits to the new copy so it retains the current keys and formatting arguments. Launch the game and check your saved settings and window layout.

Earlier preferences that selected a bundled legacy button sheet or portrait frame will use the game's artwork after migration. Your HUD positions, orientations, and unrelated settings carry over.

`Settings.xml` and `WindowLayout.xml` remain editable with a plain text editor. Close the game before editing them, then restart to load your changes. If IE Mod reports that a file changed or is busy, the in-game save did not complete. Close the editor or sync process and restart to load the current file before trying again. An interrupted save can leave a recovery copy inside the mod folder. Keep recovery files if the game reports a conflict.

## Before disabling or removing the mod

**Keep your original manual save.** If IE Mod controls your party size, follow the steps below before removing the plugin. If Gather Your Party controls it, follow that mod’s instructions for its roster.

Before disabling other saved options, reduce any raised hireling count with the game’s dismissal interface and restore the native limit. Remove excess wizard preparations before reverting to the four-slot rule. Clearing a visitor queue leaves existing visitors in place. [Settings that affect a save](FEATURES.md#settings-that-affect-a-save)

1. Keep IE Mod and party expansion active. Open **Party Management** and move extra members to reserve. Check that six or fewer characters are active.
2. Save in a **new slot** and return to the title screen. Keep your earlier checkpoint.
3. Open **IE Mod options → Party editor**. Turn off **Allow up to 12 active party members**, confirm and select **Save preferences**. If the limit cannot return to six, stop. Keep expansion enabled for the expanded save or use your earlier six-member checkpoint.
4. To remove the plugin, disable IE Mod and close the game. Move `NewIEMod.Diagnostics` outside `BepInEx/plugins`.
5. Restart and load the **reduced save**. Check the active party, reserves and any animal companion before continuing. Use your pre-edit checkpoint to undo saved changes.

On Steam and standalone GOG, tests reduced a seven-member party to six, loaded the reduced save without IE Mod, exchanged a companion with one in reserve and reloaded that new save. Direct removal above six and a full reduction from twelve to six remain untested. [Verification and remaining issues](Documentation/COMPATIBILITY.md#200-verification-scope)

## Remove or troubleshoot

- If you never expanded the party, review the [saved options above](#before-disabling-or-removing-the-mod), then disable IE Mod, close the game and move `NewIEMod.Diagnostics` outside `BepInEx/plugins`.
- If a shortcut does nothing, wait for the title menu to finish loading and give the game window focus. In a loaded game, open **Options** first. Try the **IE Mod options** button. With UMM installed, use **Ctrl+F11** for IE Mod and **Ctrl+F10** for UMM.
- If the title control is missing, check `BepInEx/LogOutput.log`, confirm the game's build and both mod DLL paths, and look for the `Verified Steam game profile` or `Verified GOG game profile` message. In coexistence mode, the message also names Unity Mod Manager. The compatibility check verifies the runtime files for the selected storefront. Restart the game after changing loader or mod files.
- If a previously configured UMM profile or overlay fails verification, generate a fresh overlay from a clean copy of your game using the [coexistence guide](Documentation/UMM-COEXISTENCE.md).

For project license information and upstream credits, see [Licensing and attribution](ATTRIBUTION.md).
