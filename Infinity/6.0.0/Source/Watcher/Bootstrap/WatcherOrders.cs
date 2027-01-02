using System;
using System.Linq;
using UnityEngine;
namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        static readonly string[] groups={"Find items","Loot recovery","Trade","Crafting","Soulbound","Batch review"};
        static int group,resultPage;
        static string[] report;
        static string checkpoint;
        static Player recipient;
        static int generation;
        static bool uncertain;
        static bool awaitingLoad, loadedSave;
        static Player beforeLoad;
        internal static void BeginCampaignLoad()
        {
            awaitingLoad=true; loadedSave=false;
            beforeLoad=GameState.s_playerCharacter;
            WatcherSaves.Reset();
        }
        internal static void LoadedCampaign()
        {
            awaitingLoad=loadedSave=true;
            WatcherSaves.Reset();
        }
        internal static void FinishCampaignLoad()
        {
            if (!awaitingLoad || !GameState.Instance || !GameState.IsInGameSession || GameState.IsLoading ||
                !GameState.s_playerCharacter || GameState.CurrentSceneIsTransitionScene() ||
                (!loadedSave && beforeLoad==GameState.s_playerCharacter)) return;
            awaitingLoad=loadedSave=false; beforeLoad=null;
            WatcherLoot.NewCampaign();
            DeliveryReport=null;
            report=null; uncertain=false; checkpoint=null; resultPage=0;
        }
        internal static void ItemsByTask()
        {
            if (!uncertain && (generation!=GameState.NumSceneLoads || recipient!=GameState.s_playerCharacter))
            { report=null; uncertain=false; resultPage=0; checkpoint=null; }
            if (DeliveryReport!=null) GUILayout.Label(DeliveryReport);
            ModMain.DrawChoice("Item task",group,groups,v=>group=v,7862);
            GUILayout.Label("Equipped, bound, unique, key and quest items require separate checks. Story state belongs in Journal.");
            if (uncertain)
            {
                GUILayout.Label("A batch stopped. Inspect the results before preparing another order. "+
                    (checkpoint==null?"No checkpoint requested.": "Reload "+checkpoint+" to reverse the entire batch and later changes."));
                if (OptionsGui.Button("Inspect interrupted batch")) group=5;
            }
            switch (group)
            {
                case 0: if (!uncertain) DrawItems(); break;
                case 1:
                    GUILayout.Label("Check ownership, traps and access in the area before recovery. Skipped sources stay in the world.");
                    WatcherRecovery.Draw(); break;
                case 2: WatcherPrices.Cart(); WatcherTrades.Draw(); WatcherPrices.Draw(); break;
                case 3: WatcherCrafting.Draw(); break;
                case 4: DrawSoulbound(); break;
                case 5:
                    if (report==null) GUILayout.Label("No order results for this area.");
                    else
                    {
                        GUILayout.Label(checkpoint==null?"No checkpoint requested.":"Verified checkpoint   "+checkpoint);
                        resultPage=Page(report.Length,resultPage);
                        foreach(var row in report.Skip(resultPage*PageSize).Take(PageSize)) GUILayout.Label(row);
                        if (uncertain && OptionsGui.Button("Rescan inventory and discard the old order"))
                        {
                            var state=OrderContext.Capture();
                            if (state!=null && state.Current())
                            {
                                foreach(var member in state.Active.Where(x=>x.Valid)) new BagView(member);
                                new BagView(state.Stash);
                                ResetOrders(); uncertain=false; group=0;
                            }
                        }
                    }
                    break;
            }
            if (OptionsGui.Button("Inventory options and custom containers")) BepInExOptions.RequestCategory("Inventory");
            if (OptionsGui.Button("Return to reference catalog")) InfinityToolkit.Hub.RecallReference();
            if (OptionsGui.Button("Inspect Digital Rewards")) InfinityToolkit.Hub.ShowFeature("Digital Rewards");
        }
    }
    internal static partial class WatcherPrices
    {
        [ThreadStatic] static bool readingBase;
        static long Subtotal(Store shop,UIInventoryItemGrid grid,bool buying)
        {
            if (!grid || grid.ApplicableInventory==null) throw new InvalidOperationException();
            long sum=0;
            foreach (var cell in grid.ApplicableInventory)
            {
                if (InventoryItem.IsNullOrEmpty(cell)) continue;
                var item=cell.BaseItem;
                float native;
                try
                {
                    readingBase=true;
                    native=buying ? item.GetBuyValue(shop) : item.GetSellValue(shop);
                }
                finally { readingBase=false; }
                var adjusted=buying ? item.GetBuyValue(shop) : item.GetSellValue(shop);
                if (!(adjusted>=0 && adjusted<=1000000) || adjusted!=Math.Truncate(adjusted) || cell.StackSize<1)
                    throw new InvalidOperationException();
                sum=checked(sum+checked((long)adjusted*cell.StackSize));
                GUILayout.Label((buying?"Buy   ":"Sell   ")+item.name+" × "+cell.StackSize+"   •   Unit price "+native+" → "+adjusted);
            }
            return sum;
        }
        internal static void Cart()
        {
            var ui=UIStoreManager.Instance;
            if (!ui || !ui.WindowActive() || !ui.StorePage || !ui.Store || GameState.IsLoading) return;
            try
            {
                var shop=ui.Store;
                var cost=Subtotal(shop,ui.StorePage.ToBuyGrid,true);
                var income=Subtotal(shop,ui.StorePage.ToSellGrid,false);
                GUILayout.Label("Visible trade preview   •   Pay "+cost+"   •   Receive "+income+"   •   Net copper "+(income-cost)+
                    ". Verify the final in-game balance before trading. Clean sales can lose buyback.");
            }
            catch { GUILayout.Label("The current trade could not be verified. Check the shop total."); }
        }
    }
    internal static partial class WatcherCrafting
    {
        static Recipe[] recipes;
        static int first;
        static void PreviewCosts()
        {
            if (OptionsGui.Button("Inspect loaded recipe costs"))
            {
                recipes=Resources.FindObjectsOfTypeAll<Recipe>().Where(r=>r && r.DisplayName!=null && r.DisplayName.IsValidString)
                    .OrderBy(r=>r.DisplayName.GetText()).ToArray();
                first=0;
            }
            if (recipes==null) return;
            if (recipes.Length==0) GUILayout.Label("No recipes loaded. Open the crafting panel first.");
            if (first>0 && OptionsGui.Button("Previous recipes")) first-=6;
            if (first+6<recipes.Length && OptionsGui.Button("More recipes")) first+=6;
            foreach(var r in recipes.Skip(first).Take(6))
            {
                if (!r) continue;
                GUILayout.Label(r.DisplayName.GetText()+"   •   Base "+(float)r.Cost+" → "+(float)UnitCost(r)+" copper per unit before target modifiers");
                if (r.Ingredients!=null) foreach(var ingredient in r.Ingredients)
                    if (ingredient!=null && ingredient.RecipeItem) GUILayout.Label(ingredient.Quantity+" × "+ingredient.RecipeItem.name+
                        (ingredient.Destroyed?"  consumed":"  retained"));
            }
        }
    }
}
