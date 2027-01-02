using System;
using System.Collections.Generic;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class DropItemsFeatures
    {
        public const string Owner = "NewIEMod.Inventory.DropItemsButton";
        private static OwnedPatchSet clicks;
        private static UIMultiSpriteImageButton button;
        private static Transform craft;
        private static Vector3 originalPosition, originalScale, ownedPosition, ownedScale;
        private static bool pending;
        private static int retryFrame;
        private static FieldInfo lootContainer;
        public static bool Active { get { return clicks != null && clicks.Active; } }
        public static bool ButtonPresent { get { return button; } }
        public static GameObject ButtonObject { get { return button ? button.gameObject : null; } }
        public static void Initialize()
        {
            if (Active || button) throw new InvalidOperationException("Drop Items must be disabled before initialization.");
            InventoryContracts.Method(100667648); // Craft is a separate SendMessage recipient, removed from the clone.
            InventoryContracts.Method(100676572); InventoryContracts.Method(100676575);
            InventoryContracts.Method(100676573); InventoryContracts.Method(100676574);
            InventoryContracts.Method(100676579); InventoryContracts.Method(100676585);
            InventoryContracts.Method(100670621);
            var rawGuid = typeof(InstanceID).GetField("m_Guid", BindingFlags.Instance | BindingFlags.Public);
            if (rawGuid == null || rawGuid.MetadataToken != Compatibility.RuntimeToken(rawGuid.Module, 67118347)
                || rawGuid.IsStatic || rawGuid.FieldType != typeof(Guid))
                throw new InvalidOperationException("Unsupported native raw persistence identity field.");
            lootContainer = typeof(UILootManager).GetField("m_Container", BindingFlags.Instance | BindingFlags.NonPublic);
            if (lootContainer == null || lootContainer.MetadataToken != Compatibility.RuntimeToken(lootContainer.Module, 67114264)
                || lootContainer.FieldType != typeof(Container))
                throw new InvalidOperationException("Unsupported native loot-window ownership field.");
            clicks = new OwnedPatchSet(Owner, new PatchBinding(InventoryContracts.Method(100668285),
                prefix: InventoryContracts.Patch(typeof(DropItemsFeatures), "ClickBefore")));
        }
        public static void Apply(bool enabled)
        {
            if (clicks == null) throw new InvalidOperationException("Drop Items has not been initialized.");
            if (enabled) { clicks.Enable(); pending = true; }
            else { clicks.Disable(); RemoveButton(); }
        }
        public static void Refresh() { if (Active) pending = true; }
        public static void RefreshLoadedWorld() { Refresh(); }
        public static void Disable() { if (clicks != null) Apply(false); }
        public static void Tick()
        {
            if (GameInput.UsingGamepad)
            {
                if (button) { RemoveButton(); pending = true; }
                return;
            }
            if (!Active || GameState.IsLoading) return;
            if (button && button.Label)
            {
                string label = Loc.Get("ui.drop-items");
                if (button.Label.text != label) button.Label.text = label;
            }
            if ((!pending && button) || Time.frameCount < retryFrame) return;
            retryFrame = Time.frameCount + 60;
            try { if (EnsureButton()) pending = false; }
            catch (Exception error) { pending = true; ModMain.FeatureError("Drop Items button", error); }
        }
        private static bool Live(Component value) { return value && value.gameObject.scene.IsValid(); }
        private static bool EnsureButton()
        {
            var manager = UIInventoryManager.Instance;
            if (!Live(manager)) return false;
            var template = manager.transform.Find("InventoryWindow/UnlitContent/StuffBar/Craft");
            if (!Live(template)) return false;
            if (button && craft == template && button.transform.parent == template.parent) return true;
            RemoveButton();
            var nativeButton = template.GetComponent<UIMultiSpriteImageButton>();
            if (!nativeButton || !nativeButton.Label || !template.GetComponent<UICraftingTrigger>())
                throw new InvalidOperationException("Unsupported native Craft button topology.");
            GameObject stage = null, clone = null;
            try
            {
                // Instantiate under an inactive owned parent, so the copied crafting trigger never receives OnEnable/Update/click.
                stage = new GameObject("NewIEMod.DropItems.Staging"); stage.SetActive(false);
                clone = UnityEngine.Object.Instantiate(template.gameObject, stage.transform, false);
                clone.name = "NewIEMod.DropItems"; clone.SetActive(false);
                foreach (var trigger in clone.GetComponentsInChildren<UICraftingTrigger>(true)) UnityEngine.Object.DestroyImmediate(trigger);
                foreach (var text in clone.GetComponentsInChildren<GUIStringLabel>(true)) UnityEngine.Object.DestroyImmediate(text);
                foreach (var listener in clone.GetComponentsInChildren<UIEventListener>(true)) ClearDelegates(listener);
                foreach (var multi in clone.GetComponentsInChildren<UIMultiSpriteImageButton>(true)) ClearDelegates(multi);
                var ownedButton = clone.GetComponent<UIMultiSpriteImageButton>();
                if (!ownedButton || !ownedButton.Label || clone.GetComponentsInChildren<UICraftingTrigger>(true).Length != 0)
                    throw new InvalidOperationException("The owned Drop Items button could not be isolated from crafting.");
                // Craft can be disabled during an input switch, so initialize our own button.
                ownedButton.enabled = true;
                // Native pointer clicks arrive through the collider's child callback.
                ownedButton.onClick = OnOwnedClick;
                ownedButton.IsToggle = false; ownedButton.Label.text = Loc.Get("ui.drop-items");
                ownedButton.Label.multiLine = false; ownedButton.Label.shrinkToFit = true;
                craft = template; originalPosition = template.localPosition; originalScale = template.localScale;
                ownedPosition = originalPosition + new Vector3(0, 25, 0); ownedScale = originalScale * 0.82f;
                template.localPosition = ownedPosition; template.localScale = ownedScale;
                clone.transform.SetParent(template.parent, false);
                clone.transform.localPosition = ownedPosition + new Vector3(0, -50, 0); clone.transform.localScale = ownedScale;
                button = ownedButton;
                ownedButton.ReFindChildren(); clone.SetActive(template.gameObject.activeSelf);
                clone = null; return true;
            }
            catch { if (clone) { clone.SetActive(false); UnityEngine.Object.Destroy(clone); } RemoveButton(); throw; }
            finally { if (stage) UnityEngine.Object.Destroy(stage); }
        }
        private static void ClearDelegates(Component component)
        {
            foreach (var field in component.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!field.IsInitOnly && typeof(Delegate).IsAssignableFrom(field.FieldType)) field.SetValue(component, null);
        }
        private static bool ClickBefore(UIMultiSpriteImageButton __instance)
        {
            if (__instance != button || !button) return true;
            OnOwnedClick(__instance.gameObject);
            return false;
        }
        private static void OnOwnedClick(GameObject source)
        {
            if (!button || source != button.gameObject) return;
            try { TryOpenDropContainer(); }
            catch (Exception error) { ModMain.FeatureError("Drop Items action", error); }
        }
        // This deliberately requires an explicit player action. Apply/Tick/Disable never creates a world container.
        public static bool TryOpenDropContainer()
        {
            if (!Active || GameState.IsLoading || GameState.IsCutsceneOrConversationRunning() || GameState.InCombat || Cutscene.CutsceneActive) return false;
            var manager = UIInventoryManager.Instance;
            if (!GameState.IsInGameSession || !GameState.s_playerCharacter || (Live(manager) && manager.DraggingItem)) return false;
            var actor = Live(manager) && Live(manager.SelectedCharacter) ?
                manager.SelectedCharacter.GetComponent<PartyMemberAI>() : GameState.s_playerCharacter.GetComponent<PartyMemberAI>();
            if (!Live(actor) || !actor.IsActiveInParty || !actor.gameObject.activeInHierarchy) return false;
            if (!Live(actor) || !UILootManager.Instance || UILootManager.Instance.IsVisible) return false;
            var prefab = GameResources.LoadPrefab<Container>("DefaultDropItem", false);
            if (!prefab || !prefab.GetComponent<Inventory>() || !prefab.GetComponent<InstanceID>() || !prefab.GetComponent<Persistence>())
                throw new InvalidOperationException("Unsupported native DefaultDropItem prefab.");
            GameObject created = null, stage = null; Guid registeredGuid = Guid.Empty;
            try
            {
                stage = new GameObject("NewIEMod.DropItems.WorldStaging"); stage.SetActive(false);
                // Replace copied identity fields before activation. Native set_Guid would unregister the copied GUID,
                // including a binding belonging to another object; native OnEnable registers this fresh identity.
                created = UnityEngine.Object.Instantiate(prefab.gameObject, stage.transform, false);
                created.SetActive(false);
                if (!created || !created.scene.IsValid()) throw new InvalidOperationException("The native drop container was not created in a live scene.");
                var container = created.GetComponent<Container>(); var inventory = created.GetComponent<Inventory>();
                var identity = created.GetComponent<InstanceID>(); var persistence = created.GetComponent<Persistence>();
                if (!container || !inventory || !identity || !persistence) throw new InvalidOperationException("Native drop container components differ from the verified topology.");
                created.tag = "DropItem"; created.layer = LayerUtility.FindLayerValue("Dynamics");
                var guid = Guid.NewGuid(); registeredGuid = guid;
                identity.m_Guid = guid; identity.UniqueID = guid.ToString(); persistence.TemplateOnly = true;
                container.ManualLabelName = Loc.Get("ui.drop-items"); container.DeleteMeIfEmpty = true;
                inventory.CloseInventoryCB = container.CloseInventoryCB;
                created.transform.SetParent(null, false); created.transform.position = actor.transform.position;
                created.transform.rotation = Quaternion.identity; created.SetActive(true);
                if (inventory.ItemList.Count != 0) throw new InvalidOperationException("The native Drop Items template did not create an empty inventory.");
                UILootManager.Instance.SetData(actor, inventory, created);
                if (!UILootManager.Instance.ShowWindow()) throw new InvalidOperationException("The native Drop Items window refused to open.");
                created = null; return true;
            }
            finally
            {
                // Before publication to the native loot window, a failed creation is still our empty object.
                try
                {
                    if (created)
                    {
                        try
                        {
                            var ownedContainer = created.GetComponent<Container>(); var window = UILootManager.Instance;
                            if (window && System.Object.ReferenceEquals(lootContainer.GetValue(window), ownedContainer))
                            {
                                try { window.HideWindow(false); }
                                finally { if (System.Object.ReferenceEquals(lootContainer.GetValue(window), ownedContainer)) lootContainer.SetValue(window, null); }
                            }
                        }
                        finally
                        {
                            if (created)
                            {
                                try
                                {
                                    created.SetActive(false);
                                    if (registeredGuid != Guid.Empty && InstanceID.GetObjectByID(registeredGuid) == created)
                                        InstanceID.RemoveSpecialObjectID(registeredGuid);
                                }
                                finally { UnityEngine.Object.Destroy(created); }
                            }
                        }
                    }
                }
                finally { if (stage) UnityEngine.Object.Destroy(stage); }
            }
        }
        private static void RemoveButton()
        {
            pending = false;
            var owned = button; button = null;
            if (owned) { owned.gameObject.SetActive(false); ClearDelegates(owned); UnityEngine.Object.Destroy(owned.gameObject); }
            if (Live(craft))
            {
                if (craft.localPosition == ownedPosition) craft.localPosition = originalPosition;
                if (craft.localScale == ownedScale) craft.localScale = originalScale;
            }
            craft = null;
        }
    }
}
