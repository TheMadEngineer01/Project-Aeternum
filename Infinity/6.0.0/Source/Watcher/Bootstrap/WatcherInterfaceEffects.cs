#if BEPINEX
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    public static partial class PresentationFeatures
    {
        // Query only serialized actor identifiers. InstanceID.Guid can assign an ID.
        private static string EffectActor(GameObject owner)
        {
            if (!owner || !GameState.s_playerCharacter) return "";
            var identity=owner.GetComponent<InstanceID>();
            if (!identity) return "";
            Guid id=identity.m_Guid;
            if (!String.IsNullOrEmpty(identity.UniqueID))
            {
                Guid persisted;
                if (!Guid.TryParse(identity.UniqueID,out persisted) || id!=Guid.Empty && persisted!=id) return "";
                id=persisted;
            }
            if (id==Guid.Empty || InstanceID.GetObjectByID(id)!=owner) return "";
            return WatcherEquipmentEffects.Key(GameState.s_playerCharacter.SessionID,id);
        }
        private static void AdjustEffects(Equippable item,List<GameObject> effects)
        {
            if (!enabled || !item || effects==null || effects.Count==0) return;
            if (current.HideWeaponEffects) { HideEffects(effects); return; }
            var rule=current.Effects;
            if (!rule.Active) return;
            try
            {
                bool shield=item.GetComponent<Shield>();
                bool weapon=item is Weapon || item.GetComponent<Weapon>();
                bool hide=rule.Hide(weapon,shield,String.IsNullOrEmpty(rule.Muted) ? "" : EffectActor(item.EquippedOwner));
                foreach (var fx in effects)
                {
                    if (!fx || !fx.scene.IsValid() || fx==item.gameObject || fx==item.EquippedOwner) continue;
                    // Restrict changes to visual components in native equipment FX.
                    // Never alter item mods, material assets, combat VFX or stats.
                    if (hide || rule.Particles)
                        foreach (var r in fx.GetComponentsInChildren<Renderer>(true))
                            if (r && (hide || r.GetType().FullName=="UnityEngine.ParticleSystemRenderer"))
                                weaponValues.Set(r,"enabled",()=>r.enabled,v=>r.enabled=v,false);
                    foreach (var lamp in fx.GetComponentsInChildren<Light>(true))
                    {
                        if (!lamp) continue;
                        if (hide || rule.Flashes || rule.LightPercent==0)
                            weaponValues.Set(lamp,"enabled",()=>lamp.enabled,v=>lamp.enabled=v,false);
                        else if (rule.LightPercent<100)
                            weaponValues.Set(lamp,"intensity",()=>lamp.intensity,v=>lamp.intensity=v,
                                WatcherHudLayers.Fade(lamp.intensity,rule.LightPercent));
                    }
                }
            }
            catch (Exception error) { ModMain.FeatureError("equipment appearance",error); }
        }
        internal static void DrawEffects(UISettings settings)
        {
            GUILayout.Label("The combined switch takes priority. Individual settings affect equipped visuals only.");
            var rule=settings.Effects;
            rule.Weapons=OptionsGui.Toggle(rule.Weapons,"Hide weapon glows");
            rule.Shields=OptionsGui.Toggle(rule.Shields,"Hide shield glows");
            rule.Particles=OptionsGui.Toggle(rule.Particles,"Hide equipment particles");
            rule.Flashes=OptionsGui.Toggle(rule.Flashes,"Suppress equipment lights and flashes");
            GUILayout.Label("Equipment light intensity   "+rule.LightPercent+"%");
            rule.LightPercent=(int)OptionsGui.SteppedSlider("Equipment light intensity",rule.LightPercent,0,100,5);
            if (GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter)
                foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
                {
                    if (!member || !member.IsActiveInParty) continue;
                    var stats=member.GetComponent<CharacterStats>();
                    if (!stats || !stats.IsPartyMember) continue;
                    string key=EffectActor(member.gameObject);
                    if (key.Length==0) continue;
                    bool muted=rule.IsMuted(key);
                    bool next=OptionsGui.Toggle(muted,stats.Name()+"   /   "+Loc.Text("Hide equipped effects"));
                    if (next!=muted && !rule.SetMuted(key,next))
                        GUILayout.Label("The 64 character limit was reached. Reset the effect choices to clear the list.");
                }
            if (OptionsGui.Button("Reset equipment effects"))
            {
                rule=WatcherEquipmentEffects.Defaults;
                settings.HideWeaponEffects=false;
                GUI.changed=true;
            }
            settings.Effects=rule;
        }
    }
}
#endif
