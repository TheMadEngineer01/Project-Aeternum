#if BEPINEX
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherSizing
    {
        // Preserve every legacy preset index. Explicit percentages occupy a
        // separate, bounded interval so malformed historical values stay inert.
        internal static bool Valid(int value,bool icon)
        {
            return value>=0 && value<=(icon ? 3 : 6) ||
                   value>=(icon ? 85 : 90) && value<=(icon ? 100 : 115);
        }
        internal static int Percent(int value,bool icon,int height)
        {
            if (!Valid(value,icon) || value==0) return 100;
            if (value>=85) return value;
            if (icon) return 80+value*5;
            if (value==1) return height>=1800 ? 115 : height>=1300 ? 110 : height<900 ? 90 : 100;
            return value<4 ? 80+5*value : 85+5*value;
        }
        internal static int Target(int mode,int natural,int w,int h)
        {
            if (mode==0 || !Valid(mode,false) || natural<1 || natural>8192 || w<1024 || h<720 || w>16384 || h>8640)
                return 0;
            int ratio=Percent(mode,false,h);
            int target=(natural*100+ratio/2)/ratio;
            if (target<720 || target>8192 || (long)target*w<1024L*h || target==natural) return 0;
            return target;
        }
    }

    // Value types keep live settings, profile previews and the editor's undo
    // snapshots independent. Older XML files inherit the field initializers.
    [Serializable]
    public struct WatcherHudLayers
    {
        public int Center, Buttons, Highlights, Borders, Empty, Inactive;
        public int Portrait, Ability, Status;
        public static WatcherHudLayers Defaults
        {
            get { return new WatcherHudLayers { Center=100, Buttons=100, Highlights=100, Borders=100,
                Empty=100, Inactive=100, Portrait=100, Ability=100, Status=100 }; }
        }
        internal bool HasArtwork { get { return Center!=100 || Buttons!=100 || Highlights!=100 ||
            Borders!=100 || Empty!=100 || Inactive!=100; } }
        internal bool HasSizing { get { return Portrait!=100 || Ability!=100 || Status!=100; } }
        public void Validate()
        {
            foreach (int n in new[]{Center,Buttons,Highlights,Borders,Empty,Inactive})
                if (n<0 || n>100) throw new ArgumentException("HUD opacity must be between 0 and 100%.");
            foreach (int n in new[]{Portrait,Ability,Status})
                if (n<85 || n>100) throw new ArgumentException("Icon sizes must be between 85 and 100%.");
        }
        internal static float Fade(float native,int percent)
        {
            return native * (Math.Min(100,Math.Max(0,percent))*.01f);
        }
    }

    [Serializable]
    public struct WatcherEquipmentEffects
    {
        public bool Weapons, Shields, Particles, Flashes;
        public int LightPercent;
        public string Muted;
        public static WatcherEquipmentEffects Defaults
        {
            get { return new WatcherEquipmentEffects {LightPercent=100,Muted=""}; }
        }
        internal bool Active { get { return Weapons || Shields || Particles || Flashes || LightPercent!=100 || !String.IsNullOrEmpty(Muted); } }
        internal static string Key(Guid session,Guid actor)
        {
            return session==Guid.Empty || actor==Guid.Empty ? "" : session.ToString("N")+"/"+actor.ToString("N");
        }
        public void Validate()
        {
            if (LightPercent<0 || LightPercent>100 || Muted==null || Muted.Length>66*64)
                throw new ArgumentException("Check equipped light brightness and party effect settings.");
            if (Muted.Length==0) return;
            var seen=new HashSet<string>();
            foreach (var key in Muted.Split(','))
            {
                Guid session,actor;
                if (key.Length!=65 || !Guid.TryParseExact(key.Substring(0,32),"N",out session) ||
                    !Guid.TryParseExact(key.Substring(33),"N",out actor) || key!=Key(session,actor) || !seen.Add(key))
                    throw new ArgumentException("Invalid or duplicate actor in effect settings.");
            }
        }
        internal bool IsMuted(string key)
        {
            return !String.IsNullOrEmpty(key) && !String.IsNullOrEmpty(Muted) && Muted.Split(',').Contains(key);
        }
        internal bool SetMuted(string key,bool mute)
        {
            var list=String.IsNullOrEmpty(Muted) ? new List<string>() : Muted.Split(',').ToList();
            list.Remove(key);
            if (String.IsNullOrEmpty(key) || mute && list.Count>=64) return false;
            if (mute) list.Add(key);
            var next=this;
            next.Muted=String.Join(",",list.ToArray());
            next.Validate();
            this=next;
            return true;
        }
        internal bool Hide(bool weapon,bool shield,string actor)
        {
            return IsMuted(actor) || (shield ? Shields : weapon && Weapons);
        }
    }

    [Serializable]
    public struct WatcherInspectionOptions
    {
        public bool Card, Read, Context;
        public int ShowMs, HideMs, Width, Font, Opacity, Anchor, X, Y, Information, Scenes;
        public static WatcherInspectionOptions Defaults
        {
            get { return new WatcherInspectionOptions { Width=380,Font=16,Opacity=95,ShowMs=250,HideMs=150,Scenes=1 }; }
        }
        public void Validate()
        {
            if (ShowMs<0 || ShowMs>2000 || HideMs<0 || HideMs>2000 || Width<240 || Width>720 ||
                Font<12 || Font>32 || Opacity<30 || Opacity>100 || Anchor<0 || Anchor>4 ||
                X< -800 || X>800 || Y< -800 || Y>800 || Information<0 || Information>3 || Scenes<0 || Scenes>63)
                throw new ArgumentException("Invalid inspection card or HUD visibility settings.");
        }

        // The legacy checkbox is the opt-in. Imported profile layouts cannot
        // enable disclosure. An old enabled checkbox retains its original scope.
        internal int Level(bool optIn)
        {
            if (!optIn) return Information==1 ? 1 : 0;
            return Information==2 ? 2 : 3;
        }
        internal bool Hide(int state,bool cutscene,bool focused)
        {
            return !Context || (!cutscene && !focused && (state & Scenes)!=0);
        }
        internal Vector2 Origin(float w,float h,float width,float height,float mouseX,float mouseY)
        {
            float left=Anchor==0 ? mouseX+18 : Anchor==2 || Anchor==4 ? w-width-16 : 16;
            float top=Anchor==0 ? mouseY+18 : Anchor>=3 ? h-height-16 : 16;
            return new Vector2(Math.Max(0,Math.Min(w-width,left+X)),Math.Max(0,Math.Min(h-height,top+Y)));
        }
    }

    internal sealed class WatcherInspectionClock
    {
        private string pending="";
        private float since;
        internal string Text { get; private set; }
        internal void Clear() { pending=Text=""; since=0; }
        internal bool Sample(string value,float now,WatcherInspectionOptions settings)
        {
            if (value!=pending)
            {
                if (value.Length>0) Text="";
                pending=value; since=now;
            }
            if (value==Text || (now-since)*1000f<(value.Length>0 ? settings.ShowMs : settings.HideMs)) return false;
            Text=value;
            return value.Length>0;
        }
    }

    // Layout and appearance deliberately exclude detection, spoilers, world
    // presentation, game saves, language and every other settings page.
    internal static class WatcherInterfacePolicy
    {
        internal static readonly string[] Presets = {
            "Original", "Classic", "Clean", "Minimal", "Immersive", "Cinematic", "Accessibility", "Custom"
        };
        internal static readonly string[] Profiles = {
            "Original", "Classic", "Clean", "Compact", "Expanded Party", "Controller", "Steam Deck",
            "Ultrawide", "Accessibility", "Custom"
        };
        internal static int Flags(UISettings ui)
        {
            return WatcherHudPreset.Capture(ui) | (ui.ArtworkOnly ? 16 : 0);
        }
        internal static UISettings RestoreAppearance(UISettings original, int mask)
        {
            if (mask < 0 || mask > 31) throw new ArgumentOutOfRangeException(nameof(mask));
            var result = WatcherHudPreset.WithFlags(original, mask & 15);
            result.ArtworkOnly = (mask & 16) != 0;
            return result;
        }
        private static readonly int[] HiddenLayers = { 0, 2, 14, 6, 12, 10, 4 };
        internal static int AppearanceFlags(UISettings original,int preset)
        {
            if (preset < 0 || preset >= Presets.Length) throw new ArgumentOutOfRangeException(nameof(preset));
            if (preset == 7) return Flags(original);
            // Do not touch the positioning switch. In particular, enabling Clean
            // on a native HUD must never activate stored offsets or artwork.
            int mask = (original.EnableCustomUI ? 1 : 0) | HiddenLayers[preset];
            if (!original.EnableCustomUI && HiddenLayers[preset] != 0) mask |= 16;
            return mask;
        }
        internal static UISettings Appearance(UISettings original, int preset)
        {
            return RestoreAppearance(original, AppearanceFlags(original,preset));
        }
        internal static string AppearanceSummary(UISettings ui,int preset)
        {
            int mask=AppearanceFlags(ui,preset);
            bool enabled=(mask & 17)!=0;
            var hidden=new List<string>();
            if (enabled && (mask&2)!=0) hidden.Add("central background");
            if (enabled && (mask&4)!=0) hidden.Add("button backgrounds");
            if (enabled && (mask&8)!=0) hidden.Add("portrait highlights");
            if (hidden.Count==0) return "All three artwork layers visible.";
            return (ui.Inspection.Context ? "Hidden in selected situations • " : "Hidden • ")+String.Join(", ",hidden);
        }
        internal static UISettings CopyLayout(UISettings target, UISettings from)
        {
            from.Validate();
            var next = target.Clone();
            next.EnableCustomUI = from.EnableCustomUI;
            next.ArtworkOnly = from.ArtworkOnly;
            next.Layers = from.Layers;
            next.VerticalPartyBar = from.VerticalPartyBar;
            next.HorizontalHud = from.HorizontalHud;
            next.BuffsSideLeft = from.BuffsSideLeft;
            next.LogButtonsLeft = from.LogButtonsLeft;
            next.HideHudTexture = from.HideHudTexture;
            next.HideButtonBackgrounds = from.HideButtonBackgrounds;
            next.DisablePortraitHighlights = from.DisablePortraitHighlights;
            next.TooltipOffset = from.TooltipOffset;
            next.ButtonTexturePath = from.ButtonTexturePath;
            next.CustomButtonLayout = from.CustomButtonLayout;
            next.UseCustomButtonTexture = from.UseCustomButtonTexture;
            next.FramePath = from.FramePath;
            next.PositionOffsets = (Vector2[])from.PositionOffsets.Clone();
            return next;
        }
        internal static UISettings ResetLayout(UISettings source)
        {
            return CopyLayout(source, new UISettings { EnableCustomUI=source.EnableCustomUI });
        }
        internal static bool SameLayout(UISettings a, UISettings b)
        {
            if (a == null || b == null || !a.Layers.Equals(b.Layers) || Flags(a)!=Flags(b) || a.VerticalPartyBar!=b.VerticalPartyBar ||
                a.HorizontalHud!=b.HorizontalHud || a.BuffsSideLeft!=b.BuffsSideLeft || a.LogButtonsLeft!=b.LogButtonsLeft ||
                a.TooltipOffset!=b.TooltipOffset || a.ButtonTexturePath!=b.ButtonTexturePath ||
                a.CustomButtonLayout!=b.CustomButtonLayout || a.UseCustomButtonTexture!=b.UseCustomButtonTexture ||
                a.FramePath!=b.FramePath || a.PositionOffsets.Length!=b.PositionOffsets.Length) return false;
            for (int i=0; i<a.PositionOffsets.Length; i++)
                if (!a.PositionOffsets[i].Equals(b.PositionOffsets[i])) return false;
            return true;
        }
        internal static bool SameUI(UISettings a, UISettings b)
        {
            return SameLayout(a,b) && a.IndividualBackers.SequenceEqual(b.IndividualBackers) &&
                a.Inspection.Equals(b.Inspection) && a.OneTooltip==b.OneTooltip &&
                a.InstantHighlightTooltips==b.InstantHighlightTooltips && a.WorldPartyTooltips==b.WorldPartyTooltips &&
                a.AlwaysRevealEnemyDefenses==b.AlwaysRevealEnemyDefenses && a.BackerNames==b.BackerNames &&
                a.DisableBackerDialogs==b.DisableBackerDialogs && a.MinimizeTombstones==b.MinimizeTombstones &&
                a.MemorialEntriesPath==b.MemorialEntriesPath && a.ChangeFogOpacity==b.ChangeFogOpacity &&
                a.FogOpacity==b.FogOpacity && a.HideWeaponEffects==b.HideWeaponEffects && a.Effects.Equals(b.Effects);
        }
        internal static string Aspect(int width,int height)
        {
            if (width<=0 || height<=0) return "unknown";
            int a=width, b=height;
            while (b!=0) { int remainder=a%b; a=b; b=remainder; }
            return (width/a) + ":" + (height/a);
        }
        internal static bool Number(string text, float min, float max, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !float.IsNaN(value) && !float.IsInfinity(value) && value>=min && value<=max;
        }
        internal static Vector2 Align(float x,float y,int grid)
        {
            if (float.IsInfinity(x) || float.IsInfinity(y) || float.IsNaN(x) || float.IsNaN(y))
                throw new ArgumentException("Position must contain finite coordinates.");
            if (grid>1) { x=(float)Math.Round(x/grid)*grid; y=(float)Math.Round(y/grid)*grid; }
            return new Vector2(Math.Max(-10000f, Math.Min(10000f,x)), Math.Max(-10000f, Math.Min(10000f,y)));
        }
        internal static bool MoveGroup(Vector2[] positions,int selected,Vector2 desired,int[] groups,bool[] locked,int grid)
        {
            var point=Align(desired.x,desired.y,grid);
            float dx=point.x-positions[selected].x, dy=point.y-positions[selected].y;
            if (dx==0 && dy==0) return false;
            for (int i=0;i<positions.Length;i++)
            {
                if (i!=selected && (groups[i]==0 || groups[i]!=groups[selected])) continue;
                if (locked[i] || Math.Abs(positions[i].x+dx)>10000 || Math.Abs(positions[i].y+dy)>10000) return false;
            }
            for (int i=0;i<positions.Length;i++)
                if (i==selected || groups[i]!=0 && groups[i]==groups[selected])
                    positions[i]=new Vector2(positions[i].x+dx,positions[i].y+dy);
            return true;
        }
        internal static float Snap(float position,float span,IEnumerable<float> points,float range)
        {
            float nearest=position,best=range;
            foreach (float p in points)
            {
                float d=Math.Abs(p-position);
                if (p>=0 && p<=span && d<=best) { nearest=p; best=d; }
            }
            return nearest;
        }
    }
}
#endif
