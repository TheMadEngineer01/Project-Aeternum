# Save recovery and safe removal

If a companion returns with a different score, compare the base value and bonuses separately. An expired rest bonus can change the total even when the base score is correct.

Keep `MenuKey.xml` alongside your other backups if present. With the game closed, move just that file out of the plugin folder to recover the default shortcut. For party expansion, return to six active members, make a new manual save, reload it and verify reserve membership before removal. Use the earlier manual save for recovery if a check fails.

[IE Mod: Definitive Edition](../README.md) · [Installation](../INSTALL.md) · [Troubleshooting](Troubleshooting.md)

**If something just went wrong, keep your earlier save untouched.** Stop before repeating an action or saving over the last good slot. For a party of seven or more, keep its party-size mod active until you have a separate save with six or fewer.

[Undo a change](#undo-a-change) · [Reduce the party](#reduce-the-party) · [Remove the plugin](#remove-the-plugin) · [Recover settings](#recover-settings-after-an-interrupted-write)

## Inventory and travel

Turn off **Track and recover encounter drops** to stop collection. Unclaimed items stay at their source and may become unreachable after travel. For an unexpected transfer, check the stash, party bags and crafting inventory before repeating any action. To recover a lost item or reverse a completed quest-item change, restore the pre-change save. Turning off **Remove eligible gear after selling** cannot recreate a deleted buyback entry.

## Combat settings

**Reset value** changes one draft value. Choose **Apply custom difficulty** to use that draft. **Reset both sides** immediately restores the game factors. Loading a save or disabling the toolkit clears the temporary factors. A separately saved outcome, such as a completed battle, spent resource or paid retraining, stays in the save.

For removal, restore both sides, finish combat, close any open review or item inspection, then make and reload a new manual save with the plugin still enabled. Follow the [party reduction steps](#reduce-the-party) if necessary. Keep your pre-test save.

## Companion edits

The toolkit keeps confirmed base-attribute edits for the eleven permanent story companions in local XML files under `BepInEx/plugins/NewIEMod.Diagnostics/CompanionEdits/`. The game continues to write its own saves. The toolkit never inserts a record into the save archive. Keep the original save separately.

1. Enable the toolkit **before loading**. Leave automatic stat imports off. Make the edit in **Party editor**, confirm it and save to a fresh slot. Wait for the save to finish.
2. Back up the `CompanionEdits` folder together with your save. Move both when switching installations. A cloud save alone cannot carry that folder. Each record is specific to the exact save filename, file contents and playthrough. A renamed or changed file will not match.
3. Reload and check the base score. The toolkit restores a tracked value when the game has returned it to its original base. A different new base is left alone. Equipment, rest bonuses, levels and earned XP use their normal rules.
4. To stop using the records, close the game and move the folder outside the plugin. To remove only one, move the XML for that save. Its filename is a fingerprint. If unsure, move the entire folder and keep a backup. Reopen the game and reload to check. Moving a record cannot undo changes already saved by the game.

Records only cover changes confirmed with this version and a matching successful save. They do not reconstruct earlier intentions. The Watcher, temporary guests, hired adventurers and Trial of Iron are outside this mechanism. Keep custom JSON templates separate. Only use trusted local files.

## Before making a change

1. Make a manual save in a separate slot while you can still load the game with your current setup. For party expansion, keep a second checkpoint with the Watcher and at most five other active characters. Keep these saves outside your quicksave and autosave rotation.
2. With the game closed, back up the entire `BepInEx/plugins/NewIEMod.Diagnostics` folder **outside the loader**. Include custom files, edited languages and any exported profiles. Keep Steam and standalone GOG backups separate.
3. Check whether the action affects the game, the mod's preferences or files on disk. Back up native game preferences separately before using any command that changes or clears them. If you cannot restore them, skip that command.

**Trial of Iron** restricts consequential edits. If you cannot keep a separate checkpoint, avoid experimenting on that campaign. The historical blanket autosave suppression option can also suppress automatic Iron saves. [Autosave rules](../FEATURES.md#settings-that-affect-a-save)

## Undo a change

| What happened | What to do |
| --- | --- |
| The **Review changes** panel is still open | Choose **Cancel**. For a pending console or shortcut review, use `IECancelReview` or let the 30-second window expire. Cancellation cannot undo a completed action. |
| An item, attribute, XP award, reputation, quest, date or stronghold outcome changed | Load the save from before the change. Switching off a feature changes future behavior. A later save can retain the edit and any story events it triggered. |
| Imported scores return after a reload | Follow [Restore a character](#restore-a-character) before reopening the checkpoint. |
| A preference changed across multiple saves | Restore the prior choice and select **Save preferences**, or restore the backed-up `Settings.xml` with the game closed. Check visitor priorities and automatic imports when switching campaigns. |
| An export replaced a file, or a command cleared native preferences | Restore the affected file or preferences from their own backup with the game closed. Loading an earlier save cannot recover them. |
| A batch failed or the mod could not verify the result | Inspect the target before doing anything else. Some changes may already have applied. If the outcome is unclear, restore the affected files and reload your checkpoint. |

### Restore a character

At the title screen, open **IE Mod options → Characters**, turn off **Enable custom character attributes and skill bonuses** and select **Save preferences**. Close the game before restoring any edited import file. Restart and check that automatic imports are inactive before loading your pre-import save.

Compare the character's base scores with the ones you expected. Base attributes can persist in a save. Rewrite skill bonuses apply only while enabled. Recheck the file, format and character scope before turning imports back on. [Custom character files](../FEATURES.md#using-custom-data)

## Reduce the party

Use the steps below when **IE Mod** controls the active roster. If **Gather Your Party** controls it, keep that mod active and follow its own instructions for reducing the roster. Never rely on two party-size mods at once.

1. Leave IE Mod and party expansion enabled. Open the game's **Party Management** screen where you can change the roster. Move extra members into reserve and accept the change. Count the Watcher as one of the six. Ranger companions share their owners' portraits.
2. Check the active roster and the members in reserve. Save in a **new slot** while the mod is still active. Keep the expanded save and your earlier checkpoint.
3. Return to the title screen. Open **IE Mod options → Party editor**, clear **Allow up to 12 active party members** and choose **Confirm change**. Look for **Six-member limit restored.** Select **Save preferences**.
4. Load the reduced save under the normal limit. Check portraits, reserves and ranger companions. If you intend to remove IE Mod, complete the checks below before closing the game.

**Stop if restoring six fails or someone is missing.** Keep the expanded save for use with its original setup. If you already removed the plugin, restore that setup first and verify the party setting at the title screen before opening the expanded save. Otherwise use your original six-member checkpoint.

On Steam and standalone GOG, 2.0.0 tests covered a seven-to-six reduction and a reserve exchange after removal. Separate pre-release checks covered twelve to six and recalling the six reserves in groups. Opening an expanded save directly without a compatible party-size mod remains unverified. [Test details and limits](COMPATIBILITY.md)

## Remove the plugin

Before switching off IE Mod, check any other limits you raised.

- **Wizard** · Remove extra grimoire preparations in the editor before returning to four slots. A reload with the normal limit can discard extra preparations.
- **Caed Nua** · Use the stronghold's dismissal controls to reduce paid personnel to the normal maximum of eight before lowering their limit. Clearing the visitor queue leaves existing visitors in place.
- **Progression** · Hired adventurers have a separate cap. Lowering it leaves current hires in the save and can prevent further hiring.

After any cleanup, save separately and return to the title screen. Disable IE Mod and exit the game. Move only `NewIEMod.Diagnostics` out of `BepInEx/plugins`. Other mods may still need the loader. For an update rollback, restore the prior plugin folder with its own settings and custom files. [Update instructions](../INSTALL.md#update-or-reinstall)

Restart and load the reduced or pre-edit save appropriate to your setup. Check your roster and the values you intended to preserve before continuing. Keep the backup until you are satisfied with a fresh reload.

## Recover settings after an interrupted write

`Settings.xml` holds feature preferences, including the active profile’s display scales. `WindowLayout.xml` holds the options window's position, size and opacity. Version 5.1.0 adds an optional `maximized` flag. Older layouts without it open at their saved size. `GameplayProfile.xml` is a separate export for exchanging a profile.

If a file changed while the game was running, close the game and any editor using it. Copy the entire plugin folder to a safe location, including any files beginning with `.iemod-`. Leave the originals together so IE Mod can check the interrupted write on restart.

If a warning persists or the outcome is uncertain, keep that backup intact. Restore a known-good plugin folder and its matching settings with the game closed, or [report the exact warning](Troubleshooting.md#report-a-problem). Avoid deleting or renaming individual recovery files.

[Player guide](User-Guide.md) · [Frequently asked questions](FAQ.md) · [Back to the overview](../README.md)
