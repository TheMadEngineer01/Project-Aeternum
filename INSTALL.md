# Install IE Mod: Definitive Edition

**IE Mod 5.1.0** runs on **Pillars of Eternity 3.10.0.90434** for Windows x64. Steam and standalone GOG use the same [Nexus Mods main file](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files). Install **BepInEx 5.4.23.6 x64** separately. Standard play requires no scripts or Unity Mod Manager.

Keep only one copy of the plugin active. Keep your existing manual saves and restore settings individually. Never substitute a language file, source distribution or optional loader overlay for the player ZIP.

If you edit story companions, back up [CompanionEdits](Documentation/Save-Recovery.md#companion-edits) before replacing the plugin folder. Keep each save under its original filename. Enable IE Mod before loading.

[First install](#install) · [Upgrade](#update-or-reinstall) · [Keyboard and controller](#open-and-navigate-the-options) · [Remove safely](#before-disabling-or-removing-the-mod) · [Troubleshooting](Documentation/Troubleshooting.md)

## Before you start

Keep a manual save outside the autosave rotation. Back up your plugin folder, XML files and custom data with the game closed. Back up native game preferences separately. A saved game cannot restore deleted preferences. [Upgrading an existing installation](#update-or-reinstall)

Stronghold hires, spending, XP, discoveries, quest edits, lost items and script consequences can survive removal of the plugin. For rollback, close the game and move the new plugin folder outside the loader. Restore the previous plugin, its settings and any changed external files, then load your pre-edit save. Never open an expanded save with an incompatible party limit.

## Download the Windows installation ZIP

Look under [Nexus Mods → Main files](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files) for `IE-Mod-Definitive-Edition-5.1.0-PoE-3.10.zip`. [Check the version and checksum](Documentation/Release-Version.md) before installation.

The [GitHub 5.1.0 source](https://github.com/TheMadEngineer01/Project-Aeternum/releases/tag/v5.1.0), GitHub’s automatically generated archives and the optional Nexus source ZIP are for developers. All require a [build](Documentation/Building.md). Only the GitHub source includes the optional tool for players who also use Unity Mod Manager.

## Requirements

- **Pillars of Eternity 3.10.0.90434** on 64-bit Windows, using Unity Mono. Check the version at the title screen. This package supports standalone GOG and Steam app `291650`, build `26435298`. [Compatibility and verification scope](Documentation/COMPATIBILITY.md)
- **BepInEx 5.4.23.6 for Windows x64** is a separate download. Choose `BepInEx_win_x64_5.4.23.6.zip`. [Official BepInEx release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
- For the standard setup, use a clean 3.10 installation or one already running the required BepInEx version. If you also use UMM mods, start with a separate clean game copy and follow the [optional coexistence guide](Documentation/UMM-COEXISTENCE.md) after installing BepInEx and IE Mod.

## Install

1. Close the game and open the folder containing `PillarsOfEternity.exe`. On Steam, right-click **Pillars of Eternity** in your library and choose **Manage** → **Browse local files**. For standalone GOG, open the folder where you installed the game or use **Open file location** on the game's shortcut. If upgrading from an earlier IE Mod installation, set aside its preferences and custom files first. [Update or reinstall](#update-or-reinstall)
2. If BepInEx 5.4.23.6 for Windows x64 is already installed and working in this game folder, skip to step 4. Otherwise, extract the contents of the official BepInEx ZIP directly into the game folder. `winhttp.dll`, `doorstop_config.ini`, and the `BepInEx` folder should sit beside `PillarsOfEternity.exe`. [Official BepInEx installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html)
3. Launch the game once and exit at the title screen. Use **Play** in Steam or launch `PillarsOfEternity.exe` from the standalone GOG installation. Check for `BepInEx/LogOutput.log` in the game folder to confirm the loader started.
4. Open the PoE-3.10 installation ZIP and copy its `BepInEx` folder into the same game folder. Merge the folders when prompted. Check that the mod files are installed at the paths below. The Markdown guides are in the ZIP for reference.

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

5. Start the game the same way. At the title screen, open **IE Mod options** and check the footer for **IE Mod 5.1.0**. Select **Enable IE Mod** and choose the features you want. Select **Save preferences** to keep your preferred settings.

The official BepInEx Windows x64 ZIP has SHA-256 `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755`. Compare the checksum with the official release record if needed. [Official asset checksums](https://github.com/BepInEx/BepInEx/releases/expanded_assets/v5.4.23.6)

## Open and navigate the options

At the title screen, click **IE Mod options** in the top right, press **Ctrl+F10** with BepInEx alone, or press the controller's **right stick**. In coexistence mode, use **Ctrl+F11** for IE Mod. Enable IE Mod each session. A clean installation starts with the game's defaults. **Save preferences** stores your feature selections for future launches.

With a save loaded, open the game's **Options** screen first. From there, use the same top-right button, shortcut, or right-stick click. Closing IE Mod Options returns you to the game's **Options** screen. Close that screen to resume play. If a custom binding conflicts with the controller opener, use the button or the keyboard shortcut for your setup.

Use the left pane to select one of the nineteen categories. The settings pane scrolls independently, and the help area follows the setting under the pointer or the focused control.

Choose **Window settings** in the title bar to move or resize the toolkit and adjust opacity, text size and interface scale. Double-click the title bar to maximize or restore. After minimizing, click **Restore window** or use the normal menu shortcut. Finish or cancel pending reviews before leaving the page. [Window controls](FEATURES.md#configuration-window)

Drag the title bar to move the window or drag the bottom-right handle to resize it. With a keyboard or controller, select **Move Window** or **Resize Window**, use the arrow keys or D-pad, then confirm or go Back to finish. **Background opacity** adjusts the background from 20% to 100%. **Reset Window Layout** restores the centered default size and 85% opacity. **Save preferences** retains gameplay settings and active profile scales separately.

The keyboard uses Tab or Down to advance, Shift+Tab or Up to go back one control, Enter to activate, and Escape to go Back. With a category focused, press Right to enter its settings. From a non-adjustable setting, press Left to return to the categories. While editing a text field, Tab returns to navigation and Escape leaves the field.

| Default controller input | Action |
| --- | --- |
| D-pad or left stick | Move the selection |
| A on Xbox or Cross on PlayStation | Select or confirm |
| B on Xbox or Circle on PlayStation | Dismiss a dropdown, leave Window settings or close the panel |
| LB/RB or L1/R1 | Change categories |
| Left or right on a slider or selection grid | Adjust the value |
| Right from a category or Left from a non-adjustable setting | Jump between the settings and category panes |

File path fields can open the game's on-screen keyboard where available, with keyboard input as a fallback. Assigning a shortcut requires a keyboard key. [Feature guide](FEATURES.md)

To switch movement modes, use **Controls → Walk outside combat** or assign an unused key under **Shortcuts → Toggle walking**. Select **Save preferences**. Close both menus and try the key while moving outside combat. [Walking and scouting](Documentation/User-Guide.md#gameplay-keys)

## Optional party and exploration settings

These settings start off. After enabling IE Mod at the title screen, choose the settings you want and select **Save preferences**. For a first trial, keep an earlier manual save and use another slot.

1. **Up to 12 active members.** Use one party-size mod. If Gather Your Party is loaded, leave IE Mod’s party expansion off. To use IE Mod’s expansion on its own, open **Party editor → Allow up to 12 active party members** at the title screen, review the change and select **Confirm change**. After you confirm the change, look for **Active party limit set to 12.** If the option is unavailable, stop and check for another party-size mod. Start with a six-member save and add companions through the game’s party management screen. On later launches, enable IE Mod, check that the expansion setting is on and check for conflict warnings before loading that party. The confirmation message appears when you change the limit.
2. **Companion conversations.** Under **Party editor**, select **Wait for a quiet moment for native banter** to defer eligible conversations during interruptions. This works with the standard party limit.
3. **Trap detection.** Under **World**, select **Use scouting detection for traps**. Ordinary skill and visibility checks still apply.
4. **Loot distances.** Under **World**, choose **Extend nearby area loot by 2 m** for grouping, **Extend loot interaction reach by 1 m** for opening a pile, or both. [Which drops qualify](FEATURES.md#party-and-exploration-options)

## Try custom difficulty

The fourteen [difficulty controls](Documentation/User-Guide.md#custom-difficulty) are part of IE Mod. They need no separate difficulty DLL or Unity Mod Manager. Leave independent difficulty modifiers disabled when trying them. Load a manual save, enable IE Mod and open **Party editor → Session tools and party resources → Custom difficulty**. No adjustment is active by default.

## Choose a language

Under **Controls → IE Mod language**, choose a language or keep **Use game language**. Then use **Save preferences** to retain the choice. Players can add UTF-8 XML catalogs to the mod's `Localization` folder. [Languages, editing, and fallback](Documentation/Localization.md)

## HUD artwork

The game HUD uses artwork from your installed game. The Caed Nua illustration and toolkit icons are embedded in the plugin. To use custom button sheets or portrait frames, place your own files in `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png`. You can move and reorient HUD elements with either artwork source. [Custom HUD assets](FEATURES.md#using-custom-hud-assets)

## Update or reinstall

1. Close the game. In that installation's `BepInEx/plugins/NewIEMod.Diagnostics` folder, back up `Settings.xml`, any exported `GameplayProfile.xml`, `WindowLayout.xml`, `MenuKey.xml` if present, `Custom`, any [CompanionEdits](Documentation/Save-Recovery.md#companion-edits) records, and any language packs you added or edited. If you use both Steam and GOG, back up and restore each installation's files independently.
2. Move the old `NewIEMod.Diagnostics` folder outside `BepInEx/plugins` so BepInEx loads just one copy. Install the chosen version in the same game folder using the steps above. Replace the DLL pair and language packs together.
3. With the game still closed, restore your backed-up preferences, window layout, companion records, shortcut file and custom files to the new mod folder. Restore added language packs under `Localization`. If you edited a bundled pack, apply your edits to the new copy so it retains the current keys and formatting arguments. Launch the game and check your saved settings and window layout.

Earlier preferences that selected a bundled legacy button sheet or portrait frame will use the game's artwork after migration. Your HUD positions, orientations, and unrelated settings carry over.

`Settings.xml` and `WindowLayout.xml` remain editable with a plain text editor. Close the game before editing them, then restart to load your changes. If IE Mod reports that a file changed or is busy, the in-game save did not complete. Close the editor or sync process and restart to load the current file before trying again. An interrupted save can leave a recovery copy inside the mod folder. Keep recovery files if the game reports a conflict.

## Before disabling or removing the mod

**Keep your original manual save.** If IE Mod controls your party size, follow the steps below before removing the plugin. If Gather Your Party controls it, follow that mod’s instructions for its roster.

Dismiss excess Caed Nua hirelings with the game’s dismissal interface before restoring the native limit of eight. Hired adventurers have a separate limit under **Progression**. Remove excess wizard preparations before reverting to the four-slot rule. Clearing a visitor queue leaves existing visitors in place. [Settings that affect a save](FEATURES.md#settings-that-affect-a-save)

1. Keep IE Mod and party expansion active. Open **Party Management** and move extra members to reserve. Check that every active character occupies one of the **first six** slots. A party of six can still have a character in a higher slot.
2. Save in a **new slot** and return to the title screen. Keep your earlier checkpoint. If Trial of Iron or another restriction prevents a separate recovery save, keep the mod installed and the expansion enabled.
3. Open **IE Mod options → Party editor**. Turn off **Allow up to 12 active party members**, confirm and select **Save preferences**. If the limit cannot return to six, stop. Keep expansion enabled for the expanded save or use your earlier six-member checkpoint.
4. **Leave the plugin installed.** Close and restart the game. Enable IE Mod with expansion off. Load the new reduced save, verify the active party and any animal companion and check that you can recall a companion from reserve. If that fails, stop and return to the earlier save with expansion enabled.
5. Only after this check succeeds, return to the title, disable IE Mod and close the game. Move `NewIEMod.Diagnostics` outside `BepInEx/plugins`.
6. Restart without the plugin and load the **reduced save** again. Check the active party, reserves and any animal companion. If anything is missing, close the game, restore the plugin and your settings, and use your earlier checkpoint.

After the IE Mod host starts, it checks party slots when you load a save, even while gameplay features are off. If the load is refused, keep the original save. For a party above six, turn on IE Mod and expansion from the title, then select that save again. An unreadable or unfamiliar roster also stops the load. This check cannot protect a save after removal or while another mod controls the roster.

In 2.0.0 testing on Steam and standalone GOG, testers reduced a seven-member party to six, loaded the reduced save without IE Mod, exchanged a companion with one in reserve and reloaded that new save. A pre-release check also covered a twelve-to-six reduction. Keep IE Mod active until the roster has been reduced and saved. Direct removal above six remains unqualified. [Verification and remaining issues](Documentation/COMPATIBILITY.md#200-verification-scope)

## Remove or troubleshoot

- If you never expanded the party, review the [saved options above](#before-disabling-or-removing-the-mod), then disable IE Mod, close the game and move `NewIEMod.Diagnostics` outside `BepInEx/plugins`.
- If a shortcut does nothing, wait for the title menu to finish loading and give the game window focus. In a loaded game, open **Options** first. Try the **IE Mod options** button. With UMM installed, use **Ctrl+F11** for IE Mod and **Ctrl+F10** for UMM.
- If the title control is missing, check `BepInEx/LogOutput.log`, confirm the game's build and both mod DLL paths, and look for the `Verified Steam game profile` or `Verified GOG game profile` message. In coexistence mode, the message also names Unity Mod Manager. The compatibility check verifies the runtime files for the selected storefront. Restart the game after changing loader or mod files.
- If a previously configured UMM profile or overlay fails verification, generate a fresh overlay from a clean copy of your game using the [coexistence guide](Documentation/UMM-COEXISTENCE.md).

For project license information and upstream credits, see [Licensing and attribution](ATTRIBUTION.md).

[Try the player guide](Documentation/User-Guide.md) · [Save recovery](Documentation/Save-Recovery.md) · [FAQ](Documentation/FAQ.md) · [Home](README.md)
