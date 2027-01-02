using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NewIEMod
{
    internal static class WatcherVisuals
    {
        sealed class View { internal bool Helmet, Cape, Weapons, Shield; }
        static readonly Dictionary<GameObject,View> selected=new Dictionary<GameObject,View>();
        static readonly Dictionary<Renderer,GameObject> hidden=new Dictionary<Renderer,GameObject>();
        static readonly HashSet<NPCAppearance> helmets=new HashSet<NPCAppearance>();
        static bool expanded;
        static Color ColorOf(int rgb,float alpha)
        {
            return new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,alpha/100f);
        }
        static int ColorPick(string name,int rgb,float opacity)
        {
            var before=GUI.color;
            try
            {
                GUI.color=ColorOf(rgb,opacity);
                GUILayout.Box("█████  "+name+"   #"+rgb.ToString("X6"));
            }
            finally { GUI.color=before; }
            int r=(int)WatcherWorldControls.Slider(name+" red",rgb>>16,0,255,1);
            int g=(int)WatcherWorldControls.Slider(name+" green",(rgb>>8)&255,0,255,1);
            int b=(int)WatcherWorldControls.Slider(name+" blue",rgb&255,0,255,1);
            return (r<<16)|(g<<8)|b;
        }
        internal static void Colors(ref WatcherTuning.DisplayOptions d)
        {
            d.CustomColors=OptionsGui.Toggle(d.CustomColors,"Customize friendly and hostile selection circles");
            if (!d.CustomColors) return;
            GUILayout.Label("Native colorblind mode takes priority. Visibility and targeting stay with the game.");
            if (OptionsGui.Button("Restore native circle colors"))
            {
                var standard=WatcherTuning.Defaults.Display;
                d.CustomColors=false; d.Friendly=standard.Friendly; d.Hostile=standard.Hostile; d.Alpha=standard.Alpha;
                return;
            }
            if (OptionsGui.Button("Sky blue and orange")) { d.Friendly=0x56b4e9; d.Hostile=0xe69f00; }
            if (OptionsGui.Button("High contrast cyan and rose")) { d.Friendly=0x00ffff; d.Hostile=0xff6688; }
            d.Alpha=WatcherWorldControls.Slider("Opacity %",d.Alpha,10,100,5);
            d.Friendly=ColorPick("Friendly",d.Friendly,d.Alpha);
            d.Hostile=ColorPick("Hostile",d.Hostile,d.Alpha);
        }
        static void RestoreColors()
        {
            AppearanceFeatures.SetCustomPalette(false,Color.white,Color.white);
        }
        static void Palette(WatcherTuning.DisplayOptions d)
        {
            var target=InGameHUD.Instance;
            if (!target || !d.CustomColors || target.UseColorBlindSettings) { RestoreColors(); return; }
            AppearanceFeatures.SetCustomPalette(true,ColorOf(d.Friendly,d.Alpha),ColorOf(d.Hostile,d.Alpha));
        }
        internal static void Draw()
        {
            expanded=OptionsGui.Toggle(expanded,"Appearance for this area");
            if (!expanded) return;
            GUILayout.Label("Only visible models change. Weapons and shields return during combat. Area changes reset these choices.");
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member || !member.IsActiveInParty || !member.GetComponent<CharacterStats>()) continue;
                var actor=member.gameObject;
                View v;
                if (!selected.TryGetValue(actor,out v)) v=new View();
                string name=actor.GetComponent<CharacterStats>().Name();
                v.Helmet=OptionsGui.Toggle(v.Helmet,name+" / Hide helmet");
                v.Cape=OptionsGui.Toggle(v.Cape,name+" / Hide cape");
                v.Weapons=OptionsGui.Toggle(v.Weapons,name+" / Hide weapons outside combat");
                v.Shield=OptionsGui.Toggle(v.Shield,name+" / Hide shield outside combat");
                if (OptionsGui.Button("Restore appearance for "+name)) v=new View();
                if (v.Helmet || v.Cape || v.Weapons || v.Shield) selected[actor]=v;
                else selected.Remove(actor);
            }
        }
        static void Hide(GameObject actor,GameObject model,HashSet<Renderer> keep)
        {
            if (!model || model==actor || !model.transform.IsChildOf(actor.transform) || !model.activeInHierarchy) return;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer))) continue;
                keep.Add(r);
                if (r.enabled) { r.enabled=false; hidden[r]=model; }
            }
        }
        static void Gear(GameObject actor,Equippable gear,HashSet<Renderer> keep)
        {
            if (!gear || gear.EquippedOwner!=actor) return;
            Hide(actor,gear.gameObject,keep);
        }
        static void Restore(HashSet<Renderer> keep, HashSet<NPCAppearance> worn)
        {
            foreach (var pair in hidden.ToArray())
            {
                var r=pair.Key;
                if (r && keep!=null && keep.Contains(r)) continue;
                if (r && pair.Value && !r.enabled && r.transform.IsChildOf(pair.Value.transform)) r.enabled=true;
                hidden.Remove(r);
            }
            foreach (var a in helmets.ToArray())
            {
                if (a && worn!=null && worn.Contains(a)) continue;
                if (a && a.HideHelmet) a.SetHelmetVisibility(true);
                helmets.Remove(a);
            }
        }
        internal static void Tick(WatcherTuning.DisplayOptions d)
        {
            Palette(d);
            if (selected.Count==0 && hidden.Count==0 && helmets.Count==0) return;
            var keep=new HashSet<Renderer>(); var worn=new HashSet<NPCAppearance>();
            foreach (var pair in selected.ToArray())
            {
                var actor=pair.Key; var v=pair.Value;
                if (!actor || !PartyMemberAI.OnlyPrimaryPartyMembers.Any(m=>m && m.gameObject==actor && m.IsActiveInParty))
                { selected.Remove(actor); continue; }
                var a=actor.GetComponent<NPCAppearance>();
                if (a && v.Helmet)
                {
                    worn.Add(a);
                    if (!a.HideHelmet) { a.SetHelmetVisibility(false); helmets.Add(a); }
                }
                if (a && v.Cape && !ModMain.Preferences.HideCapes) Hide(actor,AppearanceFeatures.CapeFor(a),keep);
                var eq=actor.GetComponent<Equipment>();
                if (!GameState.InCombat && eq)
                {
                    if (v.Weapons) { Gear(actor,eq.PrimaryWeapon,keep); Gear(actor,eq.SecondaryWeapon,keep); }
                    if (v.Shield && eq.EquippedShield) Gear(actor,eq.EquippedShield.GetComponent<Equippable>(),keep);
                }
            }
            Restore(keep,worn);
        }
        internal static void Clear()
        {
            selected.Clear();
            Restore(null,null);
            RestoreColors();
        }
    }
}
