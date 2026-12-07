# Install IE Mod Definitive Edition 1.2.0 Universal

## Download the Windows installer

Open the [Nexus Mods Files tab](https://www.nexusmods.com/pillarsofeternity/mods/504?tab=files) and select the **1.2.0** Main file, `IE-Mod-Definitive-Edition-1.2.0-Universal-PoE-3.10.zip`, when it is available. Check the listed version before downloading.

The [GitHub Universal Source ZIP](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v1.2.0/IE-Mod-Definitive-Edition-1.2.0-Universal-Source.zip) and GitHub's automatically generated **Source code** archives are for developers and require a build. Use the Nexus installation ZIP for the steps below.

## Requirements

- **Pillars of Eternity 3.10.0.90434** on 64-bit Windows, using Unity Mono. Check the version at the title screen. This package supports standalone GOG and Steam app `291650`, build `26435298`. [Compatibility and verification scope](Documentation/COMPATIBILITY.md)
- **BepInEx 5.4.23.6 for Windows x64** is a separate download. Choose `BepInEx_win_x64_5.4.23.6.zip`. [Official BepInEx release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
- For the standard setup, use a clean 3.10 installation or one already running the required BepInEx version. If you also use UMM mods, start with a separate clean game copy and follow the [optional coexistence guide](Documentation/UMM-COEXISTENCE.md) after installing BepInEx and IE Mod.

## Install

1. Close the game and open the folder containing `PillarsOfEternity.exe`. On Steam, right-click **Pillars of Eternity** in your library and choose **Manage** → **Browse local files**. For standalone GOG, open the folder where you installed the game or use **Open file location** on the game's shortcut. If upgrading from an earlier IE Mod installation, set aside its preferences and custom files first. [Update or reinstall](#update-or-reinstall)
2. If BepInEx 5.4.23.6 for Windows x64 is already installed and working in this game folder, skip to step 4. Otherwise, extract the contents of the official BepInEx ZIP directly into the game folder. `winhttp.dll`, `doorstop_config.ini`, and the `BepInEx` folder should sit beside `PillarsOfEternity.exe`. [Official BepInEx installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html)
3. Launch the game once and exit at the title screen. Use **Play** in Steam or launch `PillarsOfEternity.exe` from the standalone GOG installation. Check for `BepInEx/LogOutput.log` in the game folder to confirm the loader started.
4. Open the Universal installation ZIP from Nexus Mods and copy its `BepInEx` folder into the same game folder. Merge the folders when prompted. Check that the mod files are installed at the paths below. The Markdown guides are in the ZIP for reference.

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

The official BepInEx Windows x64 ZIP has SHA-256 `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755`. To check your copy, run `Get-FileHash .\BepInEx_win_x64_5.4.23.6.zip -Algorithm SHA256` from its folder in PowerShell. [Official asset checksums](https://github.com/BepInEx/BepInEx/releases/expanded_assets/v5.4.23.6)

## Open and navigate the options

At the title screen, click **IE Mod options** in the top right, press **Ctrl+F10** with BepInEx alone, or press the controller's **right stick**. In coexistence mode, use **Ctrl+F11** for IE Mod. Enable IE Mod each session. A clean installation starts with the game's defaults. **Save preferences** stores your feature selections for future launches.

With a save loaded, open the game's **Options** screen first. From there, use the same top-right button, shortcut, or right-stick click. Closing IE Mod Options returns you to the game's **Options** screen. Close that screen to resume play. If a custom binding conflicts with the controller opener, use the button or the keyboard shortcut for your setup.

Use the left pane to select one of the thirteen categories. The settings pane scrolls independently, and the blue help area follows the setting under the pointer or the focused control.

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

## Choose a language

Under **Controls → IE Mod language**, choose a language or keep **Use game language**. Then use **Save preferences** to retain the choice. Players can add UTF-8 XML catalogs to the mod's `Localization` folder. [Languages, editing, and fallback](Documentation/Localization.md)

## HUD artwork

The mod uses artwork from your installed game. To use custom button sheets or portrait frames, place your own files in `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png`. You can move and reorient HUD elements with either artwork source. [Custom HUD assets](FEATURES.md#using-custom-hud-assets)

## Update or reinstall

1. Close the game. In that installation's `BepInEx/plugins/NewIEMod.Diagnostics` folder, back up `Settings.xml`, `WindowLayout.xml`, `Custom`, and any language packs you added or edited. If you use both Steam and GOG, back up and restore each installation's files independently.
2. Move the old `NewIEMod.Diagnostics` folder outside `BepInEx/plugins` so BepInEx loads just one copy. Install the Universal package in the same game folder using the steps above.
3. With the game still closed, restore your backed-up preferences, window layout, and custom files to the new mod folder. Restore added language packs under `Localization`. If you edited a bundled pack, apply your edits to the new copy so it retains the current keys and formatting arguments. Launch the game and check your saved settings and window layout.

Earlier preferences that selected a bundled legacy button sheet or portrait frame will use the game's artwork after migration. Your HUD positions, orientations, and unrelated settings carry over.

`Settings.xml` and `WindowLayout.xml` remain editable with a plain text editor. Close the game before editing them, then restart to load your changes. If IE Mod reports that a file changed or is busy, the in-game save did not complete. Close the editor or sync process and restart to load the current file before trying again. An interrupted save can leave a recovery copy inside the mod folder. Keep recovery files if the game reports a conflict.

## Remove or troubleshoot

- To remove IE Mod, close the game and move `NewIEMod.Diagnostics` outside `BepInEx/plugins`. Check the feature guide for options that can create saved changes, especially extra grimoire preparations. [Settings that affect a save](FEATURES.md#settings-that-affect-a-save)
- If the title control is missing, check `BepInEx/LogOutput.log`, confirm the game's build and both mod DLL paths, and look for the `Verified Steam game profile` or `Verified GOG game profile` message. In coexistence mode, the message also names Unity Mod Manager. The compatibility check verifies the runtime files for the selected storefront. Restart the game after changing loader or mod files.
- If a previously configured UMM profile or overlay fails verification, generate a fresh overlay from a clean copy of your game using the [coexistence guide](Documentation/UMM-COEXISTENCE.md).

For project license information and upstream credits, see [Licensing and attribution](ATTRIBUTION.md).
