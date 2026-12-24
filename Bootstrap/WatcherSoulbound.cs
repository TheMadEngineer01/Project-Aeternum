using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private static bool showBound, showInstalledBound;
        private static EquipmentSoulbind selectedBound;
        private static CharacterStats selectedBearer;
        private static int lastAdvance = -1;
        private const BindingFlags BoundFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo BoundIdentity = typeof(EquipmentSoulbind).GetField("BoundGuid", BoundFields);
        private static readonly FieldInfo NextStage = typeof(EquipmentSoulbind).GetField("m_NextUnlockLevel", BoundFields);
        private static readonly FieldInfo QueuedStage = typeof(EquipmentSoulbind).GetField("m_UnlockNextWhenAllowed", BoundFields);

        internal static void ResetSoulbound()
        {
            selectedBound = null;
            selectedBearer = null;
            showBound = showInstalledBound = false;
        }

        // UnlockLevel is a raw array index. Class alternatives can make adjacent stages
        // several indices apart. Refuse to process an unlock already queued by the game.
        internal sealed class BoundStep
        {
            internal EquipmentSoulbind Item;
            internal Equippable Gear;
            internal CharacterStats Owner;
            internal Guid Id;
            internal int Current, Next, Stage, Maximum;
            internal float Normal, Alternate;
            internal SoulbindUnlock Requirement;
            internal string Detail;
            internal bool Complete { get { return Stage == Maximum; } }

            internal static BoundStep Read(CharacterStats owner, Equippable gear)
            {
                if (!Ready() || !Eligible(owner) || !gear || gear.EquippedOwner != owner.gameObject ||
                    BoundIdentity == null || NextStage == null || QueuedStage == null) return null;
                var equip = owner.GetComponent<Equipment>();
                var ownerId = PersistentId(owner);
                var item = gear.GetComponent<EquipmentSoulbind>();
                if (!equip || equip.CurrentItems == null || !equip.CurrentItems.Any(x => x == gear) ||
                    ownerId == Guid.Empty || !item || !item.IsBound ||
                    ownerId != (Guid)BoundIdentity.GetValue(item) || item.BoundClass != owner.CharacterClass ||
                    item.Unlocks == null || item.UnlockLevel < -1 || item.UnlockLevel >= item.Unlocks.Length ||
                    (bool)QueuedStage.GetValue(item)) return null;
                int stage = 0, max = 0, next = item.Unlocks.Length;
                for (int i = 0; i < item.Unlocks.Length; i++)
                {
                    var slot = item.Unlocks[i];
                    if (slot == null) return null;
                    if (!slot.IsValidForClass(item.BoundClass))
                    {
                        if (i == item.UnlockLevel) return null;
                        continue;
                    }
                    max++;
                    if (i <= item.UnlockLevel) stage++;
                    else if (next == item.Unlocks.Length) next = i;
                }
                bool done = next == item.Unlocks.Length;
                if (max == 0 || next != (int)NextStage.GetValue(item) || done != item.AreUnlocksComplete) return null;
                return new BoundStep { Item = item, Owner = owner, Gear = gear, Id = ownerId,
                    Current = item.UnlockLevel, Next = next, Stage = stage, Maximum = max,
                    Requirement = done ? null : item.Unlocks[next],
                    Normal = item.UnlockProgress, Alternate = item.DegenerateUnlockProgress,
                    Detail = done ? Loc.Text("Maximum stage") : item.GetNextRequirementString(false) + "\n" + item.GetProgressString(false) };
            }

            internal bool Valid()
            {
                if (Complete || selectedBound != Item || selectedBearer != Owner || lastAdvance == Time.frameCount) return false;
                var now = Read(Owner, Gear);
                return now != null && now.Id == Id && now.Item == Item && now.Current == Current && now.Next == Next &&
                    ReferenceEquals(now.Requirement, Requirement) && now.Stage == Stage && now.Maximum == Maximum &&
                    now.Normal == Normal && now.Alternate == Alternate && now.Detail == Detail;
            }

            internal string Advance()
            {
                if (!Valid()) return Loc.Text("Selection changed. Review the item again.");
                selectedBound = null;
                selectedBearer = null;
                lastAdvance = Time.frameCount;
                // The native method attaches/removes the authored item mods, rebuilds
                // appearance and refreshes inspection. Never dispatch a console command.
                Item.DebugLevelUp();
                if (!Item || Item.UnlockLevel != Next || !Item.IsBound || Id != (Guid)BoundIdentity.GetValue(Item) ||
                    !Gear || !Owner || Gear.EquippedOwner != Owner.gameObject || Item.BoundClass != Owner.CharacterClass)
                    throw new InvalidOperationException("Unexpected soulbind state after native advancement.");
                return Loc.Text("Advanced one stage. Close item inspection before saving or loading.");
            }
        }

        internal static void DrawSoulbound()
        {
            if (OptionsGui.Button("Soulbound equipment")) { showBound = !showBound; selectedBound = null; selectedBearer = null; }
            if (!showBound || !ReadyToDraw()) return;
            GUILayout.Label(Loc.Text("Close item inspection before saving or loading."));
            GUILayout.Label(Loc.Text("To start over, sever the bond in the game and bind the item to a different character."));
            AdvanceCatalog();
            if (OptionsGui.Button("Installed soulbound equipment")) showInstalledBound = !showInstalledBound;
            if (showInstalledBound)
            {
                if (scan == null || !scan.Complete || !scan.Rows.IsEmpty || names < Catalog.Count)
                    GUILayout.Label(string.Format(Loc.Text("Display name search is partial · {0} / {1} checked"), names, Catalog.Count));
                foreach (var entry in Catalog.Where(e=>e.Soulbound))
                    GUILayout.Label((entry.Display ?? entry.Id) + " · " + entry.Id);
            }
            GUILayout.Label(Loc.Text("Equip the item on its bound character and select it below."));
            BoundStep selected = null;
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member) continue;
                var owner = member.GetComponent<CharacterStats>();
                var equipment = member.GetComponent<Equipment>();
                if (!Eligible(owner) || !equipment || equipment.CurrentItems == null) continue;
                foreach (var gear in equipment.CurrentItems.Where(x => x).Distinct())
                {
                    var item = gear.GetComponent<EquipmentSoulbind>();
                    if (!item) continue;
                    var step = BoundStep.Read(owner, gear);
                    string title = owner.Name() + " · " + (ItemTitle(gear) ?? gear.name) + " #" + gear.GetInstanceID();
                    if (step == null) { GUILayout.Label(title + " · " + Loc.Text("Unbound or unavailable")); continue; }
                    title += " · " + step.Stage + "/" + step.Maximum;
                    if (OptionsGui.ChoiceButton(title, "bound." + gear.GetInstanceID()))
                    {
                        selectedBound = item;
                        selectedBearer = owner;
                    }
                    if (selectedBound == item && selectedBearer == owner) selected = step;
                }
            }
            if (selected == null || selected.Item != selectedBound) return;
            GUILayout.Label(selected.Detail);
            if (selected.Complete) return;
            if (OptionsGui.Button("Advance One Level")) ReviewBoundStep(selected);
        }

        private static void ReviewBoundStep(BoundStep snapshot)
        {
            if (snapshot != null && snapshot.Valid())
            {
                Toolkit.Review("Advance One Level", snapshot.Owner.Name() + " · " + ItemTitle(snapshot.Gear) +
                    " #" + snapshot.Gear.GetInstanceID(), snapshot.Stage + "/" + snapshot.Maximum + "\n" + snapshot.Detail,
                    (snapshot.Stage + 1) + "/" + snapshot.Maximum,
                    "Applies the next native stage. Some stages weaken the item. Native completion tracking still applies.",
                    snapshot.Valid, snapshot.Advance);
            }
        }
    }
}
