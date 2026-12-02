# Install IE Mod Definitive Edition 1.0

## Requirements

- **Pillars of Eternity 3.10.0.90434**, standalone GOG build for 64-bit Windows, using Unity Mono. Check the build number at the game's title screen.
- **BepInEx 5.4.23.6 for Windows x64.** The exact asset is `BepInEx_win_x64_5.4.23.6.zip`. [Official BepInEx 5.4.23.6 downloads](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)
- A clean game installation with one loader. If you have a working 3.9 or Unity Mod Manager setup, keep it in a separate game folder and use a clean 3.10 installation for these steps. The 1.0 compatibility target is the standalone GOG build. Steam, other store builds, other operating systems, and combinations with other mods remain unverified.

## Install

1. Close the game. Open the game folder that directly contains `PillarsOfEternity.exe`. For a first test, keep a backup of the saved games you want to preserve.
2. If the matching loader is already installed, continue to step 4. Otherwise, extract the contents of the BepInEx Windows x64 ZIP directly into the game folder so `winhttp.dll`, `doorstop_config.ini`, and the `BepInEx` directory sit alongside `PillarsOfEternity.exe`. [Official BepInEx installation guide](https://docs.bepinex.dev/articles/user_guide/installation/index.html)
3. Launch `PillarsOfEternity.exe` directly once, reach the title screen, and exit. Check for `BepInEx/LogOutput.log` in the game folder to confirm the loader started.
4. Open the Definitive Edition ZIP. Extract its `BepInEx` folder into the same game folder, merging the directories when prompted. The Markdown guides in the ZIP are references you can open separately. Check the installed layout below.

   ```text
   Pillars of Eternity/
     PillarsOfEternity.exe
     BepInEx/
       plugins/
         NewIEMod.Diagnostics/
           NewIEMod.dll
           NewIEMod.Core.dll
           Data/
   ```

5. Launch `PillarsOfEternity.exe` directly. At the title screen, open **IE Mod options**, select **Enable IE Mod**, and choose the features you want. Select **Save preferences** to keep your settings.

You can verify the BepInEx ZIP before installing with `Get-FileHash .\BepInEx_win_x64_5.4.23.6.zip -Algorithm SHA256`. The official SHA-256 is `6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755`. [Official asset checksums](https://github.com/BepInEx/BepInEx/releases/expanded_assets/v5.4.23.6)

## Open and navigate the options

At the title screen, click **IE Mod options** in the top right, press **Ctrl+F10**, or press the controller's **right stick**. Enable the mod each session. Settings start at game defaults for a clean install, and **Save preferences** stores your selections for future launches.

With a save loaded, open the game's **Options** screen first. From there, use the same top-right button, shortcut, or right-stick click. Closing IE Mod Options returns you to the game's Options screen. Close that screen to resume play. If a custom binding conflicts with the controller opener, use the button or **Ctrl+F10**.

| Default controller input | Action |
| --- | --- |
| D-pad or left stick | Move the selection |
| A on Xbox or Cross on PlayStation | Select or confirm |
| B on Xbox or Circle on PlayStation | Dismiss a dropdown or close the panel |
| LB/RB or L1/R1 | Change tabs |
| Left or right on a slider or selection grid | Adjust the value |

File path fields can open the game's on-screen keyboard where available, with keyboard input as a fallback. Assigning a shortcut requires a keyboard key. [Feature guide](FEATURES.md)

## HUD artwork

The package uses the artwork from your installed game. To use custom button sheets or portrait frames, place your own files in `BepInEx/plugins/NewIEMod.Diagnostics/Custom` and enter a path relative to that folder in **Interface**, such as `my-buttons.png`. With the game's artwork or a local import, you can move and reorient HUD elements. [Custom HUD assets](FEATURES.md#using-custom-hud-assets)

## Update, remove, or troubleshoot

- For an update or reinstall, close the game and back up `Settings.xml` and your `Custom` folder from `BepInEx/plugins/NewIEMod.Diagnostics`. Move the old `NewIEMod.Diagnostics` folder outside `BepInEx/plugins`, install the new copy, then restore your preferences and custom files as needed. Launch once and verify that your selections loaded.
- When you restore earlier preferences that selected a bundled legacy button sheet or portrait frame, those artwork selections switch to the game's artwork. HUD positions, orientations, and unrelated settings carry over.
- To remove the mod, close the game and move `NewIEMod.Diagnostics` out of `BepInEx/plugins`. This keeps the loader and any other plugin folders available. See the feature guide for options that create saved changes, especially extra grimoire preparations.
- If the title control is missing, check the exact game build, verify both DLLs are in `BepInEx/plugins/NewIEMod.Diagnostics`, and open `BepInEx/LogOutput.log`. The log reports which runtime check or feature failed. After changing loader or mod files, restart the game.

For the project license and upstream credits, see [Licensing and attribution](ATTRIBUTION.md).
