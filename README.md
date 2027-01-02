# IE Mod: Definitive Edition — The Watcher’s Toolkit 6.0.0

**The Mad Engineer** · Windows x64 Mono · [Download 6.0.0](https://github.com/TheMadEngineer01/Project-Aeternum/releases/tag/v6.0.0)

Choose your game and one loader layout. Each game has its own download. **Keep the original ZIP outside your game folder.** The files at the root of the archive are alternatives. Use the installation guide to select the right files.

| Game and download | Guide | BepInEx / UMM | Open the Toolkit |
|---|---|---|---|
| [Pillars of Eternity](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v6.0.0/Infinity-Toolkit-6.0.0-Pillars-of-Eternity.zip) | [Setup](https://github.com/TheMadEngineer01/Project-Aeternum/blob/v6.0.0/Infinity/6.0.0/Guides/Pillars-of-Eternity.md) | 5.4.23.6 / 0.33.4 | Ctrl + F7 · Right stick at the main menu or Options when available |

### The Watcher’s Toolkit

Manage saves, profiles, character progression, party members and equipment. Inspect digital rewards and use the shared narration, history and catalog pages. Save Management now uses consistent time references for displayed times and elapsed ages.

The Watcher preserves local save timestamps and calculates elapsed time from the same instant. Its two standalone loader paths require their respective matching Core DLLs.

## Install or upgrade

1. Make a separate save, exit the game and back up existing mod files, settings, profiles and loader configuration.
2. Download the game's ZIP and [SHA256SUMS.txt](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v6.0.0/SHA256SUMS.txt). Compare the ZIP with its entry using Get-FileHash -Algorithm SHA256 in PowerShell.
3. Read START-HERE.md. Supply the listed external loaders separately. Choose BepInEx, Unity Mod Manager (UMM) or Coexistence. Keep one active host and one Harmony provider.
4. Use Install.tsv for manual placement or use the [optional offline staging helper](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v6.0.0/Stage-Infinity.py) with Python 3.10 or newer. For Pillars of Eternity, a fresh BepInEx stage uses the following command.

    python Stage-Infinity.py Infinity-Toolkit-6.0.0-Pillars-of-Eternity.zip BepInEx NewStage

The helper creates a new folder. Apply the guide’s setup steps separately, preserve personal settings and add any pairing marker last. Confirm that one Toolkit opens before loading a save. For rollback, remove the marker first and restore the prior files, settings and pre-edit save together.

## Shared controls

Use Ctrl + F7 for Infinity. Press Down to reach Infinity features, Right to enter the selected page and Left to return. Use Ctrl + Shift + Home for recovery. The narration controls use Windows voices. Support for store services depends on the running game and account.

## Source and notices

- [Pillars of Eternity · corresponding source](https://github.com/TheMadEngineer01/Project-Aeternum/releases/download/v6.0.0/Infinity-Toolkit-6.0.0-Pillars-of-Eternity-Source.zip)

Use the named distribution ZIP for installation. GitHub’s automatic source snapshots contain repository files. Each title retains its own license, third-party notices and credits.

## Earlier versions

The current 6.0.0 material is under [Infinity/6.0.0](https://github.com/TheMadEngineer01/Project-Aeternum/tree/v6.0.0/Infinity/6.0.0). The original project tree documents the [5.1.0 release](https://github.com/TheMadEngineer01/Project-Aeternum/tree/v5.1.0).
