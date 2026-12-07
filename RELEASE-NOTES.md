# IE Mod: Definitive Edition 1.1.0 Universal

One ZIP supports both standalone GOG and Steam for **Pillars of Eternity 3.10.0.90434** on 64-bit Windows with Unity Mono. The supported Steam build is `26435298` for app `291650`. The release candidate passed hands-on testing with keyboard and mouse, a physical controller, and mid-session switching on both storefronts. GOG Galaxy client and overlay behavior remain unverified.

Install **BepInEx 5.4.23.6 for Windows x64** separately, or keep it in place if it already works with your game. Launch through **Play** on Steam or the usual standalone GOG shortcut or executable. Close the game before upgrading and back up that installation's `Settings.xml`, `WindowLayout.xml`, and `Custom` folder if present. [Installation guide](INSTALL.md)

This update hardens custom file imports, texture and metadata validation, and how IE Mod writes its preferences and window layout.

`Settings.xml` and `WindowLayout.xml` remain editable. Hands-on testing confirmed that edits to both files load after restart. Automated checks on both storefronts verified that the mod preserves independent edits during conflicting saves and recovers interrupted saves.

The hardened build passed automated options and gameplay testing, including save and reload, in both combat modes on both storefronts.

## IE Mod Options

- Open the panel at the title screen or from the game's **Options** screen during play.
- Browse thirteen categories in the left pane and scroll through settings independently on the right. Hover over a control or focus it with a keyboard or controller to read the blue help panel.
- Drag the title bar or lower-right handle to move or resize the window. Use **Move Window** or **Resize Window** with a keyboard or controller.
- Adjust background opacity from 20% to 100%. The default is 85%. Window settings carry over across launches separately from gameplay preferences.

See the player guides for the feature list, save effects, and verification scope. The Definitive Edition credits the original IE Mod, the BluesKutya continuation, and SiliconMage's IE Mod Rewrite. [Feature guide](FEATURES.md) · [Changelog](CHANGELOG.md) · [Licensing and attribution](ATTRIBUTION.md)
