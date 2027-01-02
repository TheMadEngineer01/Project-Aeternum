#if BEPINEX
using System;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Change the unit quote shared by preview and transaction. Never write the
    // merchant multipliers, room definitions or the player's currency.
    internal static partial class WatcherPrices
    {
        private static readonly int[] Rates = { 25, 50, 75, 100, 125, 150, 200 };
        private static readonly string[] Labels = Rates.Select(value => value + "%").ToArray();
        private static OwnedPatchSet patches;
        private static Guid session;
        private static int purchase = 100, sale = 100, room = 100;
        private static bool expanded;

        internal static float Quote(float value, int rate, bool roundUp)
        {
            if (rate == 100 || !(value >= 1f && value <= 1000000f) || value != Math.Truncate(value) ||
                Array.IndexOf(Rates, rate) < 0) return value;
            return Math.Max(1, ((int)value * rate + (roundUp ? 99 : 0)) / 100);
        }

        private static bool Current()
        {
            return session != Guid.Empty && ModMain.Active && GameState.Instance && !GameState.IsLoading &&
                GameState.IsInGameSession && !GameState.Instance.TrialOfIron && GameState.s_playerCharacter &&
                session == GameState.s_playerCharacter.SessionID;
        }

        private static void Buy(Store __0, ref float __result)
        {
            if (!readingBase && __0 && Current()) __result = Quote(__result, purchase, true);
        }

        private static void Sell(Store __0, ref float __result)
        {
            if (!readingBase && __0 && Current()) __result = Quote(__result, sale, false);
        }

        private static void Stay(Inn __0, ref int __result)
        {
            if (__0 && !__0.IsPlayerOwned && Current() && __result > 0 && __result <= 1000000)
                __result = (int)Quote(__result, room, true);
        }

        private static PatchBinding Bind(Type type, string method, Type arg, Type returns, string callback)
        {
            var target = type.GetMethod(method, new[] { arg });
            if (target == null || target.IsStatic || target.ReturnType != returns ||
                target.DeclaringType != type || !Compatibility.IsSupportedModule(target.Module))
                throw new MissingMethodException(type.Name, method);
            return new PatchBinding(target, postfix:typeof(WatcherPrices).GetMethod(callback,
                BindingFlags.NonPublic | BindingFlags.Static));
        }

        private static void Reset()
        {
            session = Guid.Empty;
            purchase = sale = room = 100;
        }

        internal static void Disable()
        {
            Reset();
            GameResources.OnPreloadGame -= Reset;
            if (patches != null && patches.Active) patches.Disable();
        }

        private static bool CanEdit()
        {
            return ModMain.Active && GameState.Instance && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID != Guid.Empty && !GameState.Instance.TrialOfIron &&
                GameState.IsInGameSession && !GameState.IsLoading && PartyEditor.PartyReady() &&
                (!UIStoreManager.Instance || !UIStoreManager.Instance.WindowActive());
        }

        internal static bool Change(int buying, int selling, int lodging)
        {
            if (!CanEdit() || Array.IndexOf(Rates, buying) < 0 || Array.IndexOf(Rates, selling) < 0 ||
                Array.IndexOf(Rates, lodging) < 0) return false;
            try
            {
                if (buying == 100 && selling == 100 && lodging == 100) { Disable(); return true; }
                if (patches == null)
                    patches = new OwnedPatchSet("NewIEMod.MarketPrices",
                        Bind(typeof(Item), "GetBuyValue", typeof(Store), typeof(float), nameof(Buy)),
                        Bind(typeof(Item), "GetSellValue", typeof(Store), typeof(float), nameof(Sell)),
                        Bind(typeof(Inn.InnRoom), "ActualCost", typeof(Inn), typeof(int), nameof(Stay)));
                if (!patches.Active) patches.Enable();
                GameResources.OnPreloadGame -= Reset;
                GameResources.OnPreloadGame += Reset;
                purchase = buying;
                sale = selling;
                room = lodging;
                session = GameState.s_playerCharacter.SessionID;
                return true;
            }
            catch (Exception ex)
            {
                Reset();
                ModMain.FeatureError("shop prices", ex);
                Toolkit.Status(Loc.Text("The temporary rule could not be applied. Check the mod log."));
                return false;
            }
        }

        private static void Choice(string name, int which)
        {
            int buy = purchase, sell = sale, inn = room;
            var player = GameState.s_playerCharacter;
            var id = player.SessionID;
            int value = which == 0 ? buy : which == 1 ? sell : inn;
            ModMain.DrawChoice(name, Array.IndexOf(Rates, value), Labels, index =>
            {
                if (index < 0 || index >= Rates.Length || !CanEdit() || player != GameState.s_playerCharacter ||
                    player.SessionID != id || buy != purchase || sell != sale || inn != room) return;
                Change(which == 0 ? Rates[index] : buy, which == 1 ? Rates[index] : sell, which == 2 ? Rates[index] : inn);
            }, 7961 + which);
        }

        internal static void Draw()
        {
            if (!CanEdit()) return;
            if (session != Guid.Empty && !Current()) Reset();
            expanded = OptionsGui.Toggle(expanded, "Shop and inn prices");
            if (!expanded) return;
            GUILayout.Label(Loc.Text("Set prices before opening the shop. Loading a save restores normal prices. Completed trades and stays are permanent."));
            GUILayout.Label("For 100 copper before discounts   •   Pay "+Quote(100,purchase,true)+"   •   Receive "+Quote(100,sale,false));
            GUILayout.Label("Check the final copper balance in the store. Clean sales permanently remove buyback for eligible gear after verified payment.");
            Choice("Price you pay", 0);
            Choice("Price you receive", 1);
            Choice("Lodging price", 2);
            if (OptionsGui.Button("Restore normal prices")) Change(100, 100, 100);
        }
    }
}
#endif
