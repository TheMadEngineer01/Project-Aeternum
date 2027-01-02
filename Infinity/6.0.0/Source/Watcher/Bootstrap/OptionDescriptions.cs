using System;
using System.Collections.Generic;

namespace NewIEMod
{
    internal static class OptionDescriptions
    {
        private static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Custom difficulty
            { "Enemy accuracy and defenses", "Adjust the bonus in points. Zero keeps the game value." },
            { "Enemy Health and Endurance", "Scale both pools relative to the selected difficulty." },
            { "Enemy combat level", "Combat formulas only. Earned levels and XP stay unchanged." },
            { "Enemy recovery time", "Real time only. Lower values shorten recovery." },
            { "Enemy attack damage", "Adjust attack damage. Healing stays unchanged." },
            { "Enemy disengagement accuracy", "Adjust the bonus in points. Zero keeps the game value." },
            { "Enemy hit to crit (points)", "Adjust the difficulty bonus for converting hits to critical hits. The minimum is zero." },
            { "Party accuracy and defenses", "Adjust the bonus in points. Zero keeps the game value." },
            { "Party Health and Endurance", "Scale both pools relative to the selected difficulty." },
            { "Party combat level", "Combat formulas only. Earned levels and XP stay unchanged." },
            { "Party recovery duration", "Real time only. Lower values shorten recovery." },
            { "Party attack damage", "Adjust attack damage. Healing stays unchanged." },
            { "Party disengagement accuracy", "Adjust the bonus in points. Zero keeps the game value." },
            { "Party hit to crit (points)", "Adjust the difficulty bonus for converting hits to critical hits. The minimum is zero." },

            // Window
            { "Caed Nua", "Review your stronghold and manage its upgrades, hirelings, and visitors." },
            { "Window settings", "Adjust scale, text size, opacity and window position." },
            { "Interface scale", "Change the size of the whole toolkit, including buttons and icons." },
            { "Text scale", "Adjust the text size independently of the window controls." },
            { "Minimize", "Hide the toolkit and keep your place. Use the launcher or the open shortcut to return." },
            { "Maximize", "Fill the screen without changing the game resolution." },
            { "Restore window", "Return to the previous window size and position." },
            { "Close", "Close IE Mod Options and return input to the game or its own Options screen." },
            { "Enable Toolkit at launch", "Save preferences to apply this choice at the next launch. Compatibility checks still apply. Disable Toolkit turns features off for the current session." },
            { "Enable Toolkit", "Enable the configured mod features for the current session." },
            { "Disable Toolkit", "Disable the mod for the current session. Saved gameplay changes may persist." },
            { "Toolkit section", "Toolkit language and automatic activation. Select to expand or collapse." },
            { "Reset language and startup", "Restore defaults for toolkit language and automatic activation. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Display and audio section", "Selection circles, capes and background audio. Select to expand or collapse." },
            { "Reset display and audio", "Restore defaults for selection circles, capes and background audio. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Movement and scouting section", "Walking, scouting speed, awareness and detection. Select to expand or collapse." },
            { "Reset movement and scouting", "Restore defaults for walking, scouting speed, awareness and detection. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Camera section", "Camera shake, zoom limits and reset zoom. Select to expand or collapse." },
            { "Reset camera settings", "Restore defaults for camera shake, zoom limits and reset zoom. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Autosaves section", "Area transitions and Trial of Iron autosave behavior. Select to expand or collapse." },
            { "Reset autosave settings", "Restore defaults for area transitions and Trial of Iron autosave behavior. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Game speed section", "Fast and slow controls and exploration speed. Select to expand or collapse." },
            { "Reset game speed", "Restore defaults for fast and slow controls and exploration speed. Other sections stay unchanged. Choose Save preferences to keep the change." },
            { "Revert unsaved changes", "Return Controls to the last values saved or loaded in this session. Other pages and game saves stay unchanged." },
            { "Restore page defaults", "Use the original Controls defaults. Save preferences keeps them for future sessions. Revert unsaved changes recovers the previous values before saving." },
            { "Game sizing section", "Game HUD sizing stays separate from Toolkit text and window scaling." },
            { "HUD appearance section", "Change visible artwork without loading saved positions or textures." },
            { "HUD profiles section", "Preview a layout, compare it with the active one or exchange it as XML." },
            { "HUD positioning section", "Use offsets relative to the native game HUD. Center returns one element to its native origin." },
            { "Custom artwork section", "Validate PNG dimensions, packing and companion border metadata before activation." },
            { "Backers and memorials section", "Choose backer labels and a memorial replacement file inside Custom." },
            { "World presentation section", "Visual fog and weapon effects leave discovery and equipped items unchanged." },
            { "Tooltips and enemy information section", "Expanded information reveals enemy defenses before discovery. It is optional." },
            { "Inspection card section", "A separate card repeats visible labels. Pin a snapshot to compare it while exploring." },
            { "HUD visibility section", "Only selected artwork is hidden. Buttons, quick actions and their hit targets remain available." },
            { "Backgrounds and highlights section", "Hide selected artwork without moving controls." },
            { "Save preferences", "Keep the current mod preferences for future sessions." },
            { "Window opacity", "Adjust the window background in 5-point steps. Text and interactive controls stay fully visible." },
            { "Move Window", "Move the options window within the visible display." },
            { "Resize Window", "Adjust window width and height independently while keeping the controls reachable." },
            { "Reset Window Layout", "Restore the default window position, dimensions and 85% background opacity. Other preferences stay as they are." },

            // Controls
            { "Always show eligible selection circles", "Keep selection circles visible where the game marks an actor and its circle as eligible." },
            { "Keep game audio playing in the background", "Let game audio continue when Pillars of Eternity loses application focus." },
            { "Selection circle width", "Choose native ring widths or use a custom selection and engagement ring width." },
            { "Selection and engagement ring width", "Set the width in game units for selection and engagement rings on current and newly created HUDs." },
            { "Selection circle palette", "Choose the native, Modern blue, Original IE Mod azure or cyan, or Rewrite palette. Each historical palette affects its own native circle states." },
            { "Friendly circle color", "Choose the Rewrite palette's color for friendly circles. The Rewrite palette must be selected." },
            { "Hide cape meshes (equipment remains equipped)", "Hide the visible cape mesh. The equipped item and its effects remain active." },
            { "Walk outside combat", "Use walking movement outside combat. Native combat movement remains in effect." },
            { "Scout at the character's running speed outside combat", "Use the character's running speed while scouting outside combat. Enemy awareness can slow scouts when a hostile is visible." },
            { "Fast scouting enemy awareness", "Choose unconditional speed, party-wide threat awareness or each scout's own detection. The native threat checks include faction, fog and line of sight." },
            { "Remove non-stealth detection penalty", "Remove the native four-point penalty when detecting hidden objects or traps while out of stealth. Native difficulty and other detection bonuses still apply." },
            { "Suppress camera shake", "Suppress the native camera shake requests handled by the mod." },
            { "Extend narrower zoom limits to cover 0.5–2.0", "Extend native zoom limits if they are narrower than 0.5× to 2.0×." },
            { "Reset zoom", "Choose whether the game's Reset Zoom control uses the native value or your custom zoom." },
            { "Reset zoom value", "Set the zoom used by Reset Zoom. The current camera limits still apply." },
            { "Ctrl fast / slow speed", "In historical mode, hold Ctrl while using Fast or Slow for 5× or 0.16× speed. The exploration multiplier returns at normal speed." },
            { "Area-transition autosaves", "Choose when transition autosaves run and how often. Modern choices preserve Trial of Iron. The historical disable choice also suppresses automatic Iron saves." },
            { "Exploration speed", "Choose the speed multiplier for exploration. Set real-time combat separately. Pause and cutscenes retain native timing." },

            // Shortcuts
            { "Toggle walking", "Assign a shortcut to switch walking outside combat on or off." },
            { "Toggle fast scouting", "Assign a shortcut to switch faster scouting outside combat on or off." },
            { "Exploration 0.5×", "Assign a shortcut to select half-speed exploration." },
            { "Exploration 1×", "Assign a shortcut to select normal-speed exploration." },
            { "Exploration 1.5×", "Assign a shortcut to select 1.5× exploration speed." },
            { "Exploration 2×", "Assign a shortcut to select double exploration speed." },
            { "Cycle exploration speed", "Assign a shortcut to cycle through the exploration speed presets." },
            { "Show brief shortcut feedback", "Show an on-screen message when a mod shortcut changes a setting." },

            // Interface
            { "One hovered character tooltip when highlighting", "Reduce character tooltip clutter during highlight mode to the hovered character's tooltip." },
            { "Show hovered interface tooltips immediately while highlighting", "Show the hovered interface tooltip without the usual delay while highlight mode is active." },
            { "Place party tooltips over world models when hovering their models", "Anchor party tooltips to the characters in the game world when hovering over their models." },
            { "Always reveal enemy defenses", "Show exact defenses and damage reduction in enemy tooltips from the first encounter. Does not change combat or bestiary progress." },
            { "Enable HUD customization", "Enable HUD arrangement, positioning and player-supplied artwork options." },
            { "Vertical party portraits", "Stack the party portraits vertically." },
            { "Alternate HUD button orientation", "Switch the left and right HUD button groups to their alternate arrangement." },
            { "Buff icons to the left of portraits", "Place buff icons on the left side of the portraits." },
            { "Hide central HUD background", "Hide the background artwork in the middle of the HUD." },
            { "Combat / dialogue log tabs on the left", "Move the combat and dialogue log tabs to the left side." },
            { "Hide HUD button backgrounds", "Hide the background artwork behind the HUD buttons." },
            { "Hide portrait highlight panels", "Hide the native party portrait highlight panels." },
            { "Offset the large enemy tooltip for a custom frame", "Adjust the position of the large enemy tooltip for the custom HUD frame." },
            { "Custom UI path: buttons", "Enter a custom button PNG path inside the mod's Custom folder. Apply button path commits the entry." },
            { "Apply button path", "Use the entered button sheet path. A blank path restores use of the native artwork." },
            { "Custom sheet packing", "Match how the player's button PNG is arranged. Use Current native for a 512 × 512 sheet or the matching legacy layout for 512 × 256." },
            { "Use custom button texture", "Use the configured button PNG and selected packing after validating the sheet." },
            { "Custom UI path: frame", "Enter a portrait frame PNG path in Custom with a matching TXT file that gives the border sizes. A blank path uses the game frame." },
            { "Apply frame path", "Apply the entered portrait frame path. A blank path uses the game's own frame." },
            { "HUD layout element", "Choose which HUD element the horizontal and vertical offsets will move." },
            { "Horizontal HUD offset", "Shift the selected element horizontally from its native arrangement." },
            { "Vertical HUD offset", "Shift the selected element vertically from its native arrangement." },
            { "Reset this element's position", "Return the selected HUD element's position offsets to zero." },
            { "Reset all HUD layout preferences", "Clear HUD position offsets and restore the listed arrangement and appearance options. This applies to the game's HUD layout." },
            { "Backer NPC names", "Choose original names, stable names from the legacy fantasy lists, or race labels for backer NPCs." },
            { "Disable backer NPC dialogues", "Prevent the special backer dialogue opening when interacting with a backer NPC." },
            { "Minimize tombstone interaction and highlighting", "Reduce tombstone highlighting and interaction while retaining native scene objects." },
            { "Custom UI path: memorial", "Enter an XML path in Custom to supply memorial entries. Leave it blank to use the game's entries." },
            { "Apply memorial path", "Use the entered XML for memorial entries. A blank path uses the native list." },
            { "Adjust visual fog opacity without changing discovery or line of sight", "Allow adjustment of the displayed fog. Discovery and line of sight keep their native rules." },
            { "Visual fog opacity", "Set how strongly the fog is drawn. This changes appearance only." },
            { "Hide special weapon equip glows and effects", "Hide the visible special weapon equip effects while keeping the equipped item." },

            // Inventory
            { "Expand quick slots to at least 6, weapon sets to at least 4, and expose every equipment slot", "Expand available quick and weapon set slots and show every equipment slot. The Godlike and pet restrictions have a separate option." },
            { "Unlock Godlike head and companion pet slots", "Allow Godlike head equipment and companion pet equipment in those restricted slots." },
            { "Allow combat inventory and normal containers", "Permit inventory and eligible container access during combat. Use Combat compatibility to choose the protections." },
            { "Combat compatibility", "Modern rules protect armor, summoned gear, ground loot and corpses. Original IE Mod rules instead use the legacy list of protected temporary weapons and container names." },
            { "Show Drop Items button (opens an empty ground container)", "Add a button to open an empty ground container for items you choose to drop." },
            { "Randomize future loot generation", "Shuffle loot when eligible containers first generate it. Already generated contents stay as they are." },
            { "Camping supply limit", "Set the maximum number of carried camping supplies. Zero uses the difficulty limit, or 99 with no-supplies camping." },
            { "Camp without supplies or consumption (other camping restrictions remain)", "Allow camping without using a supply. Other native camping restrictions still apply." },
            { "Historical camping preset", "Select a historical capacity and consumption combination, including a no-supplies preset." },
            { "Enable soulbound enchanting option", "Expose the soulbound Enchant button according to the selected compatibility mode. Native crafting eligibility still applies." },
            { "Soulbound compatibility", "Modern mode preserves eligible inspections. BluesKutya mode also shows the button for store, prefab and no-enchant inspections." },
            { "Extra enchantment capacity", "Increase the allowed enchantment capacity. Enchantments already obtained remain saved." },

            // Characters
            { "Enable custom character attributes and skill bonuses", "Apply base attributes from a configured file. Rewrite JSON can also add temporary skill bonuses while the option is enabled." },
            { "Stat file format", "Use Rewrite JSON for optional attributes and skill bonuses or Original XML for six required base attributes." },
            { "Character scope", "Choose whether to match only the party, hirelings and their ranger companions or all eligible loaded characters." },
            { "Character stat file path", "Enter the stat file path inside the mod folder. Editable files belong in Custom." },
            { "Select file", "Use the entered path as the selected character stat file." },
            { "Create empty template if file is absent", "Create a starter character stat file in the selected format if the path does not already contain one." },
            { "Automatically import base attributes after completed area/save loads", "Reapply base attributes from Original XML when a supported area or save load finishes." },
            { "Automatically import base attributes after restores, recruitment and completed area loads", "Reapply Rewrite JSON base attributes after native restoration, recruitment or a completed area load." },
            { "Review file and attribute changes", "Review matching characters before applying the file. Imported base values can persist in saves." },

            // Disposition
            { "NPC priest / paladin bonuses", "Choose who gets disposition-based Holy Radiance and Faith and Conviction bonuses. Historical scope includes non-party priests and paladins." },
            { "Pallegina's order dispositions", "Use the order's native disposition traits or choose custom favored and disfavored axes. An appropriate NPC bonus scope is required for Pallegina." },
            { "Favored disposition 1", "Choose the first favored axis for the custom Brotherhood of the Five Suns calculation." },
            { "Favored disposition 2", "Choose the second favored axis. Each custom slot contributes independently." },
            { "Disfavored disposition 1", "Choose the first disfavored axis for the custom Brotherhood of the Five Suns calculation." },
            { "Disfavored disposition 2", "Choose the second disfavored axis. Each custom slot contributes independently." },

            // Progression
            { "XP required to level", "Choose the XP thresholds for future level eligibility. Native XP awards remain the same, and selecting a table does not directly rewrite saved XP or levels." },
            { "Maximum hired adventurers", "Set how many active and stored hirelings count toward the hiring limit. Lowering it does not remove existing hired adventurers." },

            // Spells
            { "Spell resource implementation", "Choose native spell resources, Original mastery thresholds, Blues tier recovery, or Rewrite refunds and recovery for the supported caster classes." },
            { "Legacy per-encounter schedule", "Set the levels used by the selected historical spell policy for tier mastery or restoration. Above the supported native stage, mastery remains capped." },
            { "Cipher focus implementation", "Choose native Cipher focus, the Original initial and maximum focus rules, or the Rewrite initial-focus rule with the native maximum." },
            { "Cipher starting focus", "Set the starting fraction for the selected Cipher policy. Native refresh events apply it. This selection does not refill current Focus immediately." },
            { "Intellect bonus spell slots", "Add spell slots based on the caster's Intellect. The historical Original and Rewrite modes check different native capacity stages." },

            // Abilities
            { "Spell toolbar grouping", "Choose native, Original and Blues cross-class grouping, or the Rewrite spell group for druids, priests and wizards." },
            { "Chanter: start combat with maximum invocation phrases", "Start combat with enough phrases for the most expensive known active invocation, with a native minimum of one." },
            { "Ability file format", "Choose Rewrite ability and talent JSON or BluesKutya attack XML. Disable file customization before switching to a format with no valid file." },
            { "Enable file customization", "Apply validated changes from the configured ability or attack file. Disabling restores native fields where the mod still owns the changes." },
            { "Ability file path", "Enter a mod-relative path to the selected ability JSON or attack XML file." },
            { "Use path", "Use the entered path for the selected ability data format." },
            { "Create empty template", "Create an empty template for the selected ability data format inside Custom. The file must be new." },
            { "Reload file and apply", "Validate and apply the configured ability file. If validation fails, the previous valid configuration stays active." },

            // Wizard
            { "Wizard preparations per spell level", "Add up to three preparations to each grimoire chapter. Extra prepared spells are saved. Keep the option enabled when loading a save that uses them." },

            // Combat
            { "Suppress disengagement attacks, engagement logs and indicators", "Remove disengagement attacks, notices, logs and indicators. Native engagement relationships and AI events continue." },
            { "Remove movement recovery penalty (including ranged movement adjustment)", "Remove the movement-specific recovery adjustment while retaining the other native recovery rules." },
            { "Friendly-fire protection", "Original and Blues protect friendly targets in supported hit and area paths. Rewrite also protects neutrals in those paths. Trap protections vary by mode." },
            { "Turned enemy targeting", "Original and Blues adjust native target predicates for turned actors. Rewrite adjusts protection helpers while ordinary targeting remains native." },
            { "Allow combat-only abilities outside combat", "Remove the combat-only activation check for supported abilities. Cooldowns, prerequisites, uses and targeting restrictions still apply." },

            // Console
            { "Native console command availability", "Keep the native console restriction or use the Original and Blues command-availability behavior." },
            { "IRoll20s achievement eligibility", "Use native behavior or preserve existing eligibility when IRoll20s enables cheats. This option does not clear an existing disabled flag or award achievements." },
            { "WaitHours / WaitDays also notify stronghold time changes (Rewrite)", "When those commands advance time, also pass the change to the native stronghold clock." },
            { "Enable cheat keys (Blues)", "Enable the configured Blues-style cheat actions in the game world. Completed gameplay changes can persist in a save." },
            { "Assign historical Ctrl+J / Y / R / T / L / S bindings", "Apply the legacy key assignments. Bindings that conflict with active game or mod shortcuts remain blocked." },
            { "Teleport selected party to cursor", "Bind the command that moves the selected party to an eligible cursor location." },
            { "Damage character under cursor", "Bind the command that damages the character under the cursor." },
            { "Restore health and clear afflictions", "Bind the command that restores health and stamina and clears supported afflictions on the character under the cursor." },
            { "Advance eight hours and one stronghold turn", "Bind the command that advances eight in-game hours and one stronghold turn." },
            { "Unlock container under cursor", "Bind the command that unlocks an eligible object under the cursor." },
            { "Reset spell uses / restore one spent ability use", "Bind the command that resets spell uses and restores one spent use per eligible active ability." },

            // Tools
            { "Improve automatic party ability selection", "Improve automatic party AI choices by skipping unavailable abilities and scoring valid targets. Manual orders and per-rest permissions still apply." },
            { "Improve automatic enemy ability selection", "Improve automatic enemy AI choices by skipping unavailable abilities and scoring valid targets." },
            { "Timer-free Spiritshift with manual return", "Keep Spiritshift active without its duration timer and use the active Spiritshift to return. Native costs and cleanup still apply." },
            { "Continue bestiary XP after full research", "After full research, apply the native base research installment to each later qualifying kill. Earned XP remains in the save." },
            { "Open object browser", "Open the advanced browser for game objects and components in the current scene." },
            { "Close object browser", "Close the advanced scene object browser." },
            { "Open model viewer", "Open the advanced character appearance editor during exploration outside combat. Preview changes before deciding whether to keep them." },
            { "Cancel model viewer", "End the appearance editing session and revert the uncommitted preview." },
        };

        internal static string Get(string key)
        {
            if (String.IsNullOrEmpty(key)) return null;
            switch (key)
            {
                case "Pin this page": case "Unpin this page": return Loc.Text("Pinned pages appear first in every language. Save preferences to keep this order.");
                case "Compact layout": case "Standard layout": return Loc.Text("Changes the toolkit panels. Small windows use compact spacing automatically.");
                case "Open toolkit menu": case "Bind Open toolkit menu": case "Clear Open toolkit menu":
                case "Reset menu shortcut": return Loc.Text("Choose a keyboard shortcut or reset it. Delete MenuKey.xml with the game closed to restore the default.");
                case "Soulbound equipment": case "Advance One Level": return Loc.Text("Advance only the selected bound item by one native stage. Keep a separate save.");
                case "Loot recovery": case "Track and recover encounter drops": return Loc.Text("Only unowned, unlocked, safe loot is eligible. Preview or confirmation requires input here before travel. Unclaimed items stay at the source.");
                case "Keep Uniques": case "Remove eligible gear after selling": return Loc.Text("Removed gear cannot be bought back. Turning off Keep Uniques also allows unique gear to be lost. Mixed purchases and ambiguous sales stay in stock.");
            }
            string description;
            if (Descriptions.TryGetValue(key, out description)) return Loc.Text(description);

            if (key.StartsWith("Bind ", StringComparison.Ordinal)
                && Descriptions.TryGetValue(key.Substring(5), out description))
                return Loc.Text(description);

            if (key.StartsWith("Clear ", StringComparison.Ordinal)
                && Descriptions.ContainsKey(key.Substring(6)))
                return Loc.Format("ui.remove-the-assigned-key-for-0", Loc.Text(key.Substring(6)));

            // Popup choice rows inherit help from their own setting.
            int separator = key.IndexOf(": ", StringComparison.Ordinal);
            if (separator > 0 && Descriptions.TryGetValue(key.Substring(0, separator), out description))
                return Loc.Text(description);

            return null;
        }
    }
}
