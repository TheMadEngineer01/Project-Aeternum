#if BEPINEX
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private static StatusEffect selectedEffect;

        // Use the effect family and source definition, never an actor name, translated
        // description or transient instance ID. Store only the digest in Settings.xml.
        private static string FavoriteKey(StatusEffect effect)
        {
            var p = effect.Params;
            string source = effect.AbilityOrigin ? effect.AbilityOrigin.name :
                effect.EquipmentOrigin ? effect.EquipmentOrigin.name :
                effect.AfflictionOrigin ? effect.AfflictionOrigin.name :
                effect.PhraseOrigin ? effect.PhraseOrigin.name : "";
            return FavoriteDigest(String.Join("|", new [] { p.AffectsStat.ToString(), p.AttributeType.ToString(),
                p.DefenseType.ToString(), p.DmgType.ToString(), p.IsHostile.ToString(),
                effect.AbilityType.ToString(), source.Replace("(Clone)", "").Trim() }));
        }

        internal static string FavoriteDigest(string definition)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(definition))).Replace("-", "");
        }

        internal static HashSet<string> ReadFavorites(string[] saved)
        {
            return new HashSet<string>((saved ?? Array.Empty<string>()).Take(128)
                .Where(k => k != null && k.Length == 64 && k.All(c => (c >= '0' && c <= '9') ||
                    (c >= 'A' && c <= 'F'))), StringComparer.Ordinal);
        }
        private static bool effectsVisible, favoritesOnly;
        private static string effectSearch = "";
        private static int effectsPage;

        private static string EffectLabel(StatusEffect item)
        {
            var source = item.Origin;
            return (NativeText(item.GetDisplayName()) ?? "") + "  ·  " + item.Params.AffectsStat +
                (source ? "  ·  " + NativeText(source.name) : "");
        }

        // Origin falls back to the owner even when no source exists. Check actual
        // references first, including destroyed Unity objects, then unresolved IDs.
        private static bool IndependentEffectSource(CharacterStats target, StatusEffect effect)
        {
            return !effect.IsAura && !effect.IsFromAura &&
                System.Object.ReferenceEquals(effect.Source, null) &&
                System.Object.ReferenceEquals(effect.AbilityOrigin, null) &&
                System.Object.ReferenceEquals(effect.EquipmentOrigin, null) &&
                System.Object.ReferenceEquals(effect.PhraseOrigin, null) &&
                System.Object.ReferenceEquals(effect.AfflictionOrigin, null) &&
                System.Object.ReferenceEquals(effect.Origin, target) &&
                effect.SourceSerialized == Guid.Empty && effect.AbilityOriginSerialized == Guid.Empty &&
                effect.EquipmentOriginSerialized == Guid.Empty && effect.PhraseOriginSerialized == Guid.Empty &&
                effect.AfflictionOriginSerialized == Guid.Empty;
        }

        private static bool IsolatedEffectRemoval(CharacterStats target, StatusEffect effect)
        {
            if (effect.IsSuspended) return false;
            switch (effect.Params.AffectsStat)
            {
                case StatusEffect.ModifiedStat.AddAfflictionImmunity:
                case StatusEffect.ModifiedStat.AddDamageTypeImmunity:
                case StatusEffect.ModifiedStat.KeywordImmunity:
                case StatusEffect.ModifiedStat.ImmuneToEngageStop:
                case StatusEffect.ModifiedStat.AfflictionShield:
                case StatusEffect.ModifiedStat.DamageShield:
                case StatusEffect.ModifiedStat.StasisShield:
                case StatusEffect.ModifiedStat.SuspendHostileEffects:
                case StatusEffect.ModifiedStat.SuspendBeneficialEffects:
                case StatusEffect.ModifiedStat.ResistAffliction:
                case StatusEffect.ModifiedStat.ResistKeyword:
                case StatusEffect.ModifiedStat.PreventDeath:
                case StatusEffect.ModifiedStat.GenericMarker:
                    return false;
            }
            // A suppressed peer can become active when the game rebuilds its stack tracker.
            foreach (var other in target.ActiveStatusEffects)
            {
                if (System.Object.ReferenceEquals(other, effect)) continue;
                if (other == null || other.Params == null) return false;
                if (!effect.Stackable && !other.Stackable && effect.GetStackingKey() == other.GetStackingKey() &&
                    effect.NonstackingEffectType == other.NonstackingEffectType) return false;
            }
            return true;
        }

        private static bool CanRemove(CharacterStats target, StatusEffect effect)
        {
            return PartyReady() && target == actor && Eligible(target) && !GameState.Instance.TrialOfIron &&
                effect != null && effect.Params != null && effect.Owner == target.gameObject && effect.m_applied &&
                effect.EffectID != 0 && !effect.RemovingEffect && !effect.IsSuppressed && effect.TimeLeft > 0 &&
                effect.Duration > 0 && effect.Duration < 86400 && !effect.Params.Persistent && !effect.Params.KeepOnDeath &&
                !effect.LastsUntilRest && !effect.IsOverTime && IndependentEffectSource(target, effect) && IsolatedEffectRemoval(target, effect) &&
                effect.BundleId <= 0 && target.ActiveStatusEffects.Count(x => x != null && x.EffectID == effect.EffectID) == 1 &&
                System.Object.ReferenceEquals(effect, target.FindStatusEffect(effect.EffectID));
        }

        private static void ReviewRemoval(CharacterStats target, StatusEffect effect, string label)
        {
            if (!CanRemove(target, effect)) return;
            uint id = effect.EffectID;
            var previous = target.ActiveStatusEffects.ToArray();
            Toolkit.Review("Remove timed effect", target.Name() + "  #" + id, label, "Removed",
                "Only this independent timed effect is removed. Reapplying it may require reloading your save.",
                () => CanRemove(target, effect) && effect.EffectID == id && EffectLabel(effect) == label &&
                    previous.SequenceEqual(target.ActiveStatusEffects), () =>
                {
                    if (!target.ClearEffect(effect) || target.ActiveStatusEffects.Contains(effect) ||
                        !previous.Where(x => !System.Object.ReferenceEquals(x, effect)).SequenceEqual(target.ActiveStatusEffects))
                        throw new InvalidOperationException("Effect list changed during removal.");
                    return Loc.Text("Effect removal verified.");
                });
        }

        private static void DrawEffectReview(CharacterStats target)
        {
            effectsVisible = OptionsGui.Toggle(effectsVisible, "Inspect status effects and rest bonuses");
            if (!effectsVisible) return;
            GUILayout.Label(Loc.Text("Source-bound, persistent, suppressed and resting effects are protected. Save preferences to keep favorite effect types."));
            var watchedEffects = ReadFavorites(ModMain.Preferences.FavoriteEffects);
            if (selectedEffect != null && (!target.ActiveStatusEffects.Contains(selectedEffect) ||
                selectedEffect.Params == null || selectedEffect.HideBecauseUntriggered)) selectedEffect = null;
            if (selectedEffect != null && OptionsGui.Button("Show all effects")) selectedEffect = null;
            string next = LimitedField("Search status effects", effectSearch, 90);
            bool only = OptionsGui.Toggle(favoritesOnly, "Favorite effects only");
            if (next != effectSearch || only != favoritesOnly) { effectsPage = 0; selectedEffect = null; }
            effectSearch = next;
            favoritesOnly = only;
            var entries = target.ActiveStatusEffects.Where(x => x != null && x.Params != null &&
                    (selectedEffect == null || ReferenceEquals(x, selectedEffect)))
                .Select(x => new { Effect = x, Label = EffectLabel(x) })
                .Where(x => Contains(x.Label, effectSearch.Trim()) && (!only || watchedEffects.Contains(FavoriteKey(x.Effect)))).ToArray();
            effectsPage = Page(entries.Length, effectsPage);
            foreach (var entry in entries.Skip(effectsPage * PageSize).Take(PageSize))
            {
                var effect = entry.Effect;
                string key = FavoriteKey(effect);
                bool favorite = watchedEffects.Contains(key);
                if (OptionsGui.ChoiceButton((favorite ? "★  " : "☆  ") + entry.Label, "party.effect." + effect.EffectID))
                {
                    if (favorite) watchedEffects.Remove(key);
                    else if (watchedEffects.Count < 128) watchedEffects.Add(key);
                    else Toolkit.Status(Loc.Text("The limit is 128 favorite effect types."));
                    ModMain.Preferences.FavoriteEffects = watchedEffects.OrderBy(k => k, StringComparer.Ordinal).ToArray();
                }
                string duration = effect.LastsUntilRest ? Loc.Text("Until rest") :
                    effect.Duration <= 0 ? Loc.Text("No timed expiry") : effect.TimeLeft.ToString("0.0") + " s";
                GUILayout.Label((effect.Params.IsHostile ? Loc.Text("Hostile") : Loc.Text("Beneficial or neutral")) +
                    "  ·  " + duration + "  ·  " + (effect.IsSuppressed ? Loc.Text("Suppressed") : Loc.Text("Active")) +
                    "  ·  " + (effect.Stackable ? Loc.Text("Stackable") : Loc.Text("Non-stacking")));
                if (CanRemove(target, effect) && OptionsGui.ChoiceButton(Loc.Text("Review effect removal"),
                    "party.effect.remove." + effect.EffectID)) ReviewRemoval(target, effect, entry.Label);
            }
        }
    }
}
#endif
