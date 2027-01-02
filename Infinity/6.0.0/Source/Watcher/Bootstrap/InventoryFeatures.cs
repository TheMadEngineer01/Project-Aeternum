using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public enum CombatInventoryCompatibility { ModernProtected, OriginalNameGuards }
    public enum SoulboundEnchantCompatibility { ModernEligible, BluesForceButton }

    [Serializable]
    public sealed class InventorySettings
    {
        public bool AllInventorySlots, UnlockEquipmentSlots, CombatInventory, ShuffleLoot, DropItemsButton, SoulboundEnchanting;
        public int CampingSupplyLimit, ExtraEnchantmentCapacity;
        public bool NoCampingSuppliesConsumed;
        public bool Split, QuickOnly, WeaponOnly, HeadOnly, PetOnly, OtherOnly, RestrictContainers;
        internal bool Quick { get { return Split ? QuickOnly : AllInventorySlots; } }
        internal bool Sets { get { return Split ? WeaponOnly : AllInventorySlots; } }
        internal bool Head { get { return Split ? HeadOnly : AllInventorySlots || UnlockEquipmentSlots; } }
        internal bool Pet { get { return Split ? PetOnly : AllInventorySlots || UnlockEquipmentSlots; } }
        internal bool Other { get { return Split ? OtherOnly : AllInventorySlots; } }
        public CombatInventoryCompatibility CombatCompatibility = CombatInventoryCompatibility.ModernProtected;
        public SoulboundEnchantCompatibility SoulboundCompatibility = SoulboundEnchantCompatibility.ModernEligible;
        internal bool Same(InventorySettings other)
        {
            foreach(var f in typeof(InventorySettings).GetFields(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public))
                if(!object.Equals(f.GetValue(this),f.GetValue(other))) return false;
            return true;
        }
        public InventorySettings Copy() { return (InventorySettings)MemberwiseClone(); }
        public void Validate()
        {
            if (CampingSupplyLimit < 0 || CampingSupplyLimit > 100 || ExtraEnchantmentCapacity < 0 || ExtraEnchantmentCapacity > 50)
                throw new ArgumentOutOfRangeException("Inventory settings exceed their supported bounds.");
            if (!Enum.IsDefined(typeof(CombatInventoryCompatibility), CombatCompatibility)
                || !Enum.IsDefined(typeof(SoulboundEnchantCompatibility), SoulboundCompatibility))
                throw new ArgumentOutOfRangeException("Invalid inventory compatibility mode.");
        }
    }

    // New source: historical behavior is an inventory of requirements, never a copied patch body.
    // These policies change native requests. They do not rewrite inventories, enchantments, or soulbind progress.
    public static partial class InventoryFeatures
    {
        public const string SlotsOwner = "NewIEMod.Inventory.Slots";
        public const string CombatOwner = "NewIEMod.Inventory.CombatAccess";
        public const string CampingOwner = "NewIEMod.Inventory.Camping";
        public const string EnchantOwner = "NewIEMod.Inventory.Enchanting";
        public const string LootOwner = "NewIEMod.Inventory.LootSeed";
        private static OwnedPatchSet slots, combat, camping, enchanting, loot;
        private static InventorySettings current = new InventorySettings();
        private static bool initialized, refreshPending, inspectRefreshPending;
        private static readonly Dictionary<int, List<Replacement>> replacements = new Dictionary<int, List<Replacement>>();
        private sealed class Replacement { internal MethodInfo Native, Adapter; internal int Count; }
        [ThreadStatic] private static int capacityReadDepth;
        [ThreadStatic] private static int lootDepth;
        [ThreadStatic] private static Stack<UIItemInspectManager> inspectContexts;
        private sealed class LootScope { internal UnityEngine.Random.State State; internal bool Entered, Outermost; }
        private static readonly System.Random entropy = new System.Random();
        private static readonly object entropyLock = new object();
        private static FieldInfo inspectNeedsReload;
        public static bool SlotsActive { get { return slots != null && slots.Active; } }
        public static bool CombatActive { get { return combat != null && combat.Active; } }
        public static bool CampingActive { get { return camping != null && camping.Active; } }
        public static bool EnchantingActive { get { return enchanting != null && enchanting.Active; } }
        public static bool LootActive { get { return loot != null && loot.Active; } }
        public static InventorySettings Current { get { return current.Copy(); } }

        public static void Initialize()
        {
            if (SlotsActive || CombatActive || CampingActive || EnchantingActive || LootActive || DropItemsFeatures.Active)
                throw new InvalidOperationException("Inventory modules must be disabled before initialization.");
            replacements.Clear();
            var slotBindings = new List<PatchBinding> {
                Bind(100664705, postfix: "WeaponMaximum"), Bind(100664706, postfix: "QuickMaximum"),
                Bind(100664903, postfix: "EquipmentSlotAllowed") };
            foreach (int token in new[] { 100664889, 100664910, 100667019, 100670362 })
                slotBindings.Add(AdapterBinding(token, 100664705, "ReadWeaponMaximum", 1));
            foreach (int token in new[] { 100674893, 100674896, 100678101 })
                slotBindings.Add(AdapterBinding(token, 100664706, "ReadQuickMaximum", 1));
            slotBindings.Add(AdapterBinding(100669986, 100664903, "ReadSlotAllowed", 1));
            slots = new OwnedPatchSet(SlotsOwner, slotBindings.ToArray());
            var access = AdapterBinding(100670197, typeof(GameState).GetProperty("InCombat").GetGetMethod(), "CombatAccessBlocked", 1);
            var container = AdapterBinding(100678744, typeof(GameState).GetProperty("InCombat").GetGetMethod(), "ContainerCombatBlocked", 1);
            container = new PatchBinding(container.Target, prefix: Patch("ContainerBefore"), transpiler: container.Transpiler,
                finalizer: Patch("ContainerFinished"));
            combat = new OwnedPatchSet(CombatOwner, access, container,
                Bind(100670078, prefix: "TransferToZone"), Bind(100670079, prefix: "TransferToSlot"));
            InventoryContracts.Method(100677466); // Exact summoned-item property, rather than names alone.
            var campBindings = new List<PatchBinding> { Bind(100677235, postfix: "CampingMaximum"),
                Bind(100674558, postfix: "CampingReason"), AdapterBinding(100674557, 100677945, "ConsumeCampingSupply", 1) };
            foreach (int token in new[] { 100667334, 100677934, 100677936, 100677937, 100677945 })
                campBindings.Add(AdapterBinding(token, 100677235, "ReadCampingMaximum", 1));
            campBindings.Add(AdapterBinding(100671153, 100677235, "ReadCampingMaximum", 2));
            camping = new OwnedPatchSet(CampingOwner, campBindings.ToArray());
            var enchantBindings = new List<PatchBinding> { Bind(100677742, postfix: "EnchantmentMaximum") };
            foreach (int token in new[] { 100669764, 100669776, 100674606 })
                enchantBindings.Add(AdapterBinding(token, 100677742, "ReadEnchantmentMaximum", 1));
            var inspect = AdapterBinding(100670418, 100677742, "ReadEnchantmentMaximum", 1);
            enchantBindings.Add(new PatchBinding(inspect.Target, prefix: Patch("InspectBefore"),
                transpiler: Patch("InspectEnchantPolicy"), finalizer: Patch("InspectFinished")));
            enchanting = new OwnedPatchSet(EnchantOwner, enchantBindings.ToArray());
            InventoryContracts.Method(100670406); InventoryContracts.Method(100674610); // Native combat/crafting eligibility retained.
            var lootBindings = new List<PatchBinding> { Bind(100665047, prefix: "ChooseLootSeed") };
            foreach (int token in new[] { 100665039, 100665045 })
            {
                var binding = AdapterBinding(token, 100665047, "ReadLootSeed", 1);
                lootBindings.Add(new PatchBinding(binding.Target, prefix: Patch("LootBefore"),
                    transpiler: binding.Transpiler, finalizer: Patch("LootFinished")));
            }
            loot = new OwnedPatchSet(LootOwner, lootBindings.ToArray());
            inspectNeedsReload = typeof(UIItemInspectManager).GetField("m_NeedsReload", BindingFlags.NonPublic | BindingFlags.Instance);
            if (inspectNeedsReload == null || inspectNeedsReload.MetadataToken != Compatibility.RuntimeToken(inspectNeedsReload.Module, 67114167)
                || inspectNeedsReload.FieldType != typeof(bool))
                throw new InvalidOperationException("Unsupported item inspection refresh field.");
            DropItemsFeatures.Initialize();
            current = new InventorySettings(); initialized = true;
        }

        private static MethodInfo Patch(string name) { return InventoryContracts.Patch(typeof(InventoryFeatures), name); }
        private static PatchBinding Bind(int token, string prefix = null, string postfix = null)
        { return new PatchBinding(InventoryContracts.Method(token), prefix == null ? null : Patch(prefix), postfix == null ? null : Patch(postfix)); }
        private static PatchBinding AdapterBinding(int target, int native, string adapter, int count)
        { return AdapterBinding(target, InventoryContracts.Method(native), adapter, count); }
        private static PatchBinding AdapterBinding(int target, MethodInfo native, string adapter, int count)
        {
            List<Replacement> list;
            if (!replacements.TryGetValue(target, out list)) replacements.Add(target, list = new List<Replacement>());
            list.Add(new Replacement { Native = native, Adapter = Patch(adapter), Count = count });
            return new PatchBinding(InventoryContracts.Method(target), transpiler: Patch("ReplaceCalls"));
        }
        private static IEnumerable<CodeInstruction> ReplaceCalls(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList(); List<Replacement> list;
            if (!replacements.TryGetValue(Compatibility.BaselineToken(__originalMethod.Module, __originalMethod.MetadataToken), out list))
                throw new InvalidOperationException("Undeclared inventory adapter target.");
            foreach (var replacement in list)
            {
                var matches = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, replacement.Native)).ToArray();
                if (matches.Length != replacement.Count) throw new InvalidOperationException("Inventory call topology changed: " + __originalMethod.Name);
                foreach (var item in matches) { item.opcode = OpCodes.Call; item.operand = replacement.Adapter; }
            }
            return code;
        }
        private static void Set(OwnedPatchSet feature, bool enabled) { if (enabled) feature.Enable(); else feature.Disable(); }
        private static void Install(InventorySettings settings)
        {
            Set(slots, settings.Quick || settings.Sets || settings.Head || settings.Pet || settings.Other);
            Set(combat, settings.CombatInventory);
            Set(camping, settings.CampingSupplyLimit != 0 || settings.NoCampingSuppliesConsumed);
            Set(enchanting, settings.SoulboundEnchanting || settings.ExtraEnchantmentCapacity != 0);
            Set(loot, settings.ShuffleLoot);
            DropItemsFeatures.Apply(settings.DropItemsButton);
        }
        public static void Apply(InventorySettings settings, bool enabled)
        {
            if (!initialized) throw new InvalidOperationException("Inventory modules have not been initialized.");
            if (settings == null) throw new ArgumentNullException("settings"); settings.Validate();
            var previous = current; current = enabled ? settings.Copy() : new InventorySettings();
            try { Install(current); Refresh(); }
            catch (Exception transition)
            {
                current = previous;
                try { Install(previous); Refresh(); }
                catch (Exception rollback) { throw new AggregateException("Inventory transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        public static void Disable() { if (initialized) Apply(new InventorySettings(), false); }
        public static void Refresh()
        {
            refreshPending = true; inspectRefreshPending = true;
            // UMM stops our Tick after master disable. Flag native windows during the transition;
            // their own Update performs Reload later, with the installed or restored policy.
            FlagInspectionReload();
            DropItemsFeatures.Refresh();
        }
        public static void RefreshLoadedWorld() { Refresh(); }
        private static void FlagInspectionReload()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<UIItemInspectManager>())
                if (window && window.gameObject.scene.IsValid()) inspectNeedsReload.SetValue(window, true);
            inspectRefreshPending = false;
        }
        public static void Tick()
        {
            DropItemsFeatures.Tick();
            if ((!refreshPending && !inspectRefreshPending) || GameState.IsLoading) return;
            try
            {
                var manager = UIInventoryManager.Instance;
                if (refreshPending && manager && manager.gameObject.scene.IsValid() && manager.SelectedCharacter && !manager.DraggingItem)
                { manager.LoadCharacter(manager.SelectedCharacter); refreshPending = false; }
                if (inspectRefreshPending) FlagInspectionReload();
            }
            catch (Exception error) { ModMain.FeatureError("inventory UI refresh", error); }
        }
        private static int Expanded(int native, int minimum) { return !inspecting && (minimum==4 ? current.Sets : current.Quick) ? Math.Max(native,minimum) : native; }
        private static void WeaponMaximum(ref int __result) { __result = Expanded(__result, 4); }
        private static void QuickMaximum(ref int __result) { __result = Expanded(__result, 6); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadWeaponMaximum(CharacterStats stats) { return Expanded(stats.MaxWeaponSets, 4); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadQuickMaximum(CharacterStats stats) { return Expanded(stats.MaxQuickSlots, 6); }
        private static bool SlotAllowed(bool native, Equippable.EquipmentSlot slot)
        { return native || !inspecting && Access(current,slot); }
        private static void EquipmentSlotAllowed(Equippable.EquipmentSlot __0, ref bool __result) { __result = SlotAllowed(__result, __0); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool ReadSlotAllowed(Equipment equipment, Equippable.EquipmentSlot slot)
        { return SlotAllowed(equipment.HasEquipmentSlot(slot), slot); }

        // Per-call context forwards every unrelated OCL decision and does not modify GameState.InCombat.
        [ThreadStatic] private static Stack<Container> containerContexts;
        private static void ContainerBefore(Container __instance, out bool __state)
        { if (containerContexts == null) containerContexts = new Stack<Container>(); containerContexts.Push(__instance); __state = true; }
        private static void ContainerFinished(bool __state) { if (__state) containerContexts.Pop(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool CombatAccessBlocked() { return !current.CombatInventory && GameState.InCombat; }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool ContainerCombatBlocked()
        {
            if (!GameState.InCombat) return false;
            var container = containerContexts != null && containerContexts.Count != 0 ? containerContexts.Peek() : null;
            return !current.CombatInventory || current.RestrictContainers || !container || container.GetComponent<CharacterStats>()
                || container.gameObject.name.IndexOf("DefaultDropItem", StringComparison.Ordinal) >= 0
                || (current.CombatCompatibility == CombatInventoryCompatibility.ModernProtected && container.CompareTag("DropItem"));
        }
        private static readonly HashSet<string> legacyTemporaryNames = new HashSet<string>(StringComparer.Ordinal) {
            "Druid Cat Claws", "Druid Bear Claws", "Druid Boar Tusks", "Druid Stag Horns", "Druid Wolf Teeth",
            "Concelhaut's Parasitic Quarterstaff", "Citzal's Spirit Lance", "Firebrand", "Kalakoth's Minor Blight - Burn",
            "Kalakoth's Minor Blight - Corrode", "Kalakoth's Minor Blight - Freeze", "Kalakoth's Minor Blight - Shock", "Dragon Sky Claws" };
        private static bool CombatTransferDenied(InventoryItem item, UIInventoryGridItem from, UIInventoryGridItem to)
        {
            if (!current.CombatInventory || !GameState.InCombat || item == null || !item.baseItem) return false;
            var equipment = item.baseItem as Equippable;
            return (from && from.EquipmentSlot == Equippable.EquipmentSlot.Armor)
                || (to && to.EquipmentSlot == Equippable.EquipmentSlot.Armor)
                || (current.CombatCompatibility == CombatInventoryCompatibility.ModernProtected && equipment && equipment.IsSummoned)
                || legacyTemporaryNames.Contains(item.baseItem.Name);
        }
        private static bool TransferToZone(InventoryItem __0, UIInventoryGridItem __1, ref string __3, ref bool __result)
        { if (!CombatTransferDenied(__0, __1, null)) return true; __3 = GUIUtils.GetText(217); __result = false; return false; }
        private static bool TransferToSlot(InventoryItem __0, UIInventoryGridItem __1, UIInventoryGridItem __2, ref string __3, ref bool __result)
        { if (!CombatTransferDenied(__0, __1, __2)) return true; __3 = GUIUtils.GetText(217); __result = false; return false; }
        private static int CampingLimit(int native)
        { if (inspecting) return native; return current.CampingSupplyLimit > 0 ? current.CampingSupplyLimit : current.NoCampingSuppliesConsumed ? 99 : native; }
        private static void CampingMaximum(ref int __result) { __result = CampingLimit(__result); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadCampingMaximum() { return CampingLimit(CampingSupplies.StackMaximum); }
        private static void CampingReason(ref RestZone.CannotCampReason __result)
        { if (current.NoCampingSuppliesConsumed) __result = (RestZone.CannotCampReason)((int)__result & ~2); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void ConsumeCampingSupply(PlayerInventory inventory, int value)
        { if (!current.NoCampingSuppliesConsumed) inventory.CampingSuppliesTotal = value; }
        private static void EnchantmentMaximum(ref int __result)
        { if (capacityReadDepth == 0) __result = checked(__result + current.ExtraEnchantmentCapacity); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadEnchantmentMaximum()
        {
            capacityReadDepth++;
            try { return checked(ItemMod.MaximumModValue + current.ExtraEnchantmentCapacity); }
            finally { capacityReadDepth--; }
        }
        private static IEnumerable<CodeInstruction> InspectEnchantPolicy(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = ReplaceCalls(instructions, __originalMethod).ToList(); int matches = 0;
            var implicitObject = typeof(UnityEngine.Object).GetMethod("op_Implicit", BindingFlags.Public | BindingFlags.Static);
            for (int i = 1; i + 2 < code.Count; i++)
                if (code[i].opcode == OpCodes.Call && Equals(code[i].operand, implicitObject)
                    && LocalIndex(code[i - 1]) == 21 && code[i + 1].opcode == OpCodes.Ldc_I4_0 && code[i + 2].opcode == OpCodes.Ceq)
                { code[i].operand = Patch("SoulboundBlocksEnchant"); matches++; }
            if (matches != 1) throw new InvalidOperationException("The soulbound enchant eligibility decision changed.");
            var button = typeof(UIItemInspectManager).GetField("EnchantButton", BindingFlags.Public | BindingFlags.Instance);
            var gameObject = typeof(Component).GetProperty("gameObject").GetGetMethod();
            var setActive = typeof(GameObject).GetMethod("SetActive", new[] { typeof(bool) });
            var buttonReads = code.Select((item, index) => new { item, index })
                .Where(item => item.item.opcode == OpCodes.Ldfld && Equals(item.item.operand, button)).ToArray();
            if (button == null || buttonReads.Length != 2) throw new InvalidOperationException("The native enchant button topology changed.");
            for (int index = 0; index < buttonReads.Length; index++)
            {
                int at = buttonReads[index].index;
                if (at + 3 >= code.Count || code[at + 1].opcode != OpCodes.Callvirt || !Equals(code[at + 1].operand, gameObject)
                    || code[at + 3].opcode != OpCodes.Callvirt || !Equals(code[at + 3].operand, setActive)
                    || (index == 0 ? code[at + 2].opcode != OpCodes.Ldc_I4_0 : LocalIndex(code[at + 2]) != 31))
                    throw new InvalidOperationException("The native enchant button activation sequence changed.");
            }
            // The first activation hides the button at initialization. Only the later equippable-item decision is overridden.
            var activation = code[buttonReads[1].index + 3];
            activation.opcode = OpCodes.Call; activation.operand = Patch("NativeEnchantButton");
            return code;
        }
        private static void InspectBefore(UIItemInspectManager __instance, out bool __state)
        {
            if (inspectContexts == null) inspectContexts = new Stack<UIItemInspectManager>();
            inspectContexts.Push(__instance); __state = true;
        }
        private static void InspectFinished(bool __state) { if (__state) inspectContexts.Pop(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void NativeEnchantButton(GameObject button, bool requested)
        {
            bool forced = false;
            try
            {
                var window = inspectContexts != null && inspectContexts.Count != 0 ? inspectContexts.Peek() : null;
                forced = current.SoulboundEnchanting && current.SoulboundCompatibility == SoulboundEnchantCompatibility.BluesForceButton
                    && window && window.EnchantButton && window.EnchantButton.gameObject == button && window.InspectionObject
                    && window.InspectionObject.GetComponent<EquipmentSoulbind>();
            }
            catch (Exception failure) { ModMain.FeatureError("historical soulbound button", failure); }
            // Keep the native setter and its null/destroyed-reference behavior. Crafting and OnEnchant remain native.
            button.SetActive(requested || forced);
        }
        private static int LocalIndex(CodeInstruction item)
        {
            if (item.opcode != OpCodes.Ldloc && item.opcode != OpCodes.Ldloc_S) return -1;
            var local = item.operand as LocalBuilder; if (local != null) return local.LocalIndex;
            return item.operand is int ? (int)item.operand : item.operand is byte ? (byte)item.operand : -1;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool SoulboundBlocksEnchant(UnityEngine.Object soulbound)
        { return !(current.SoulboundEnchanting && current.SoulboundCompatibility == SoulboundEnchantCompatibility.ModernEligible) && soulbound; }
        private static bool ChooseLootSeed() { ReadLootSeed(null); return false; }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void ReadLootSeed(Loot instance)
        { int seed; lock (entropyLock) seed = entropy.Next(Int32.MinValue, Int32.MaxValue); UnityEngine.Random.InitState(seed); }
        private static void LootBefore(out LootScope __state)
        {
            __state = new LootScope { Outermost = lootDepth == 0 };
            if (__state.Outermost) __state.State = UnityEngine.Random.state;
            lootDepth++; __state.Entered = true;
        }
        private static void LootFinished(LootScope __state)
        {
            if (__state == null || !__state.Entered) return;
            lootDepth--; __state.Entered = false;
            if (__state.Outermost) UnityEngine.Random.state = __state.State;
        }
        public static void DrawSettings(InventorySettings draft)
        {
            if (draft == null) throw new ArgumentNullException("draft");
            GUILayout.Label(Loc.Get("ui.inventory-and-equipment"));
            if (WatcherSections.Begin("Slot access"))
            {
                SlotsUI(draft);
                if (draft.Head || draft.Pet) GUILayout.Label("Helmets may clip. Remove restricted items before disabling access.");
            }
            if (WatcherSections.Begin("Combat and ground loot"))
            {
            draft.CombatInventory = OptionsGui.Toggle(draft.CombatInventory, "Allow inventory access in combat");
            if (draft.CombatInventory)
            {
                draft.RestrictContainers=!OptionsGui.Toggle(!draft.RestrictContainers,"Allow normal containers in combat");
                InventoryChoice(draft, "Combat compatibility", (int)draft.CombatCompatibility,
                    new[] { "Modern protected rules", "Original IE Mod name guards" },
                    (value, choice) => value.CombatCompatibility = (CombatInventoryCompatibility)choice, 9411);
                if (draft.CombatCompatibility == CombatInventoryCompatibility.OriginalNameGuards)
                    GUILayout.Label(Loc.Get("ui.original-rules-protect-armor-13-named-temporary-weapons-de"));
                else GUILayout.Label(Loc.Get("ui.modern-rules-protect-armor-summoned-gear-ground-loot-and-c"));
            }
            draft.DropItemsButton = OptionsGui.Toggle(draft.DropItemsButton, "Show Drop Items button (opens an empty ground container)");
            draft.ShuffleLoot = OptionsGui.Toggle(draft.ShuffleLoot, "Randomize future loot generation");
            GUILayout.Label("Shuffle affects future rolls only. A first-opening rule checks the finished roll. Reopening a generated chest does not run it again.");
            Ground();
            }
            if (WatcherSections.Begin("Camping and enchanting"))
            {
            int effectiveLimit = draft.CampingSupplyLimit > 0 ? draft.CampingSupplyLimit : draft.NoCampingSuppliesConsumed ? 99 : 0;
            GUILayout.Label(Loc.Format("ui.camping-supply-limit-0", (object)((effectiveLimit == 0 ? "native difficulty limit" : effectiveLimit.ToString()
                + (draft.CampingSupplyLimit == 0 ? " (no-supplies default)" : "")))));
            draft.CampingSupplyLimit = Mathf.RoundToInt(OptionsGui.HorizontalSlider("Camping supply limit", draft.CampingSupplyLimit, 0, 100));
            draft.NoCampingSuppliesConsumed = OptionsGui.Toggle(draft.NoCampingSuppliesConsumed, "Camp without supplies or consumption (other camping restrictions remain)");
            int[] campingPresets = { 8, 16, 24, 32, 64, 99 };
            int campingChoice = draft.NoCampingSuppliesConsumed ? (draft.CampingSupplyLimit == 0 ? 8 : 0)
                : draft.CampingSupplyLimit == 0 ? 1 : Array.IndexOf(campingPresets, draft.CampingSupplyLimit) + 2;
            if (campingChoice == 1 && draft.CampingSupplyLimit != 0) campingChoice = 0;
            InventoryChoice(draft, "Historical camping preset", campingChoice,
                new[] { "Current custom settings", "Difficulty limit / consume", "8 / consume", "16 / consume", "24 / consume",
                    "32 / consume", "64 / consume", "99 / consume", "No supplies / capacity 99" },
                (value, choice) => {
                    if (choice == 0) return;
                    value.NoCampingSuppliesConsumed = choice == 8;
                    value.CampingSupplyLimit = choice == 1 || choice == 8 ? 0 : campingPresets[choice - 2];
                }, 9412);
            draft.SoulboundEnchanting = OptionsGui.Toggle(draft.SoulboundEnchanting, "Enable soulbound enchanting option");
            if (draft.SoulboundEnchanting)
            {
                InventoryChoice(draft, "Soulbound compatibility", (int)draft.SoulboundCompatibility,
                    new[] { "Modern eligible items", "BluesKutya force button" },
                    (value, choice) => value.SoulboundCompatibility = (SoulboundEnchantCompatibility)choice, 9413);
                if (draft.SoulboundCompatibility == SoulboundEnchantCompatibility.BluesForceButton)
                    GUILayout.Label(Loc.Get("ui.historical-behavior-shows-the-soulbound-enchant-button-eve"));
            }
            GUILayout.Label(Loc.Format("ui.extra-enchantment-capacity-0", (object)(draft.ExtraEnchantmentCapacity)));
            EnchantmentSlider(draft);
            Limits(draft);
            GUILayout.Label(Loc.Get("ui.disabling-restores-native-rules-items-or-enchantments-you"));
            }
        }
        private static void InventoryChoice(InventorySettings draft, string label, int selected, string[] choices,
            Action<InventorySettings, int> change, int identity)
        {
            ModMain.DrawChoice(label, selected, choices, choice => {
                if (choice < 0 || choice >= choices.Length || ModMain.Preferences == null) return;
                // A popup may complete after this GUI draft was drawn. Apply against the current saved selections.
                var requested = ModMain.Preferences.Inventory.Copy(); change(requested, choice);
                if (ModMain.ConfigureInventory(requested)) change(draft, choice);
            }, identity);
        }
    }
}
