using System;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        // Match each game's original toolkit. Create our own styles and textures
        // so another Unity window never inherits this panel's colors or padding.
        sealed class Edition
        {
            internal readonly string Name;
            internal readonly Color Ink, Panel, Edge, Accent, Text, Selection;
            internal Edition(string name,int ink,int panel,int edge,int accent,int text,int selection)
            {
                Name=name;
                Ink=Rgb(ink); Panel=Rgb(panel); Edge=Rgb(edge);
                Accent=Rgb(accent); Text=Rgb(text); Selection=Rgb(selection);
            }
            static Color Rgb(int value)
            {
                return new Color(((value>>16)&255)/255f,((value>>8)&255)/255f,(value&255)/255f);
            }
        }
        static readonly Edition watcher=new Edition("The Watcher's Toolkit",0x091623,0x162839,0xdeb667,0x63ddc8,0xfaf1da,0x4d412c);
        static readonly Edition captain=new Edition("The Captain's Toolkit",0x031728,0x122f42,0x88a3b1,0x70edea,0xf8f0e0,0x1c5361);
        static readonly Edition fatebinder=new Edition("The Fatebinder's Toolkit",0x140f0d,0x261f1b,0xeba84c,0xfcd27c,0xfbeacc,0x53351d);
        static readonly Edition castoff=new Edition("The Last Castoff's Toolkit",0x091316,0x102728,0xde9659,0x0de3cc,0xfcedcf,0x184847);
        static Edition CurrentEdition()
        {
            if (Project=="Aeternum") return watcher;
            if (Project=="Meridian") return captain;
            if (Project=="Imperium") return fatebinder;
            return castoff;
        }
        static Edition edition;
        static int styledSize;
        static GUISkin styledSkin;
        static GUIStyle tabStyle,selectedStyle,captionStyle,windowStyle,returnStyle,launchStyle,titleStyle;
        static readonly List<Texture2D> surfaces=new List<Texture2D>();
        static void ReleasePresentation()
        {
            foreach (var surface in surfaces) if (surface!=null) UnityEngine.Object.Destroy(surface);
            surfaces.Clear();
            edition=null;
            styledSkin=null;
            label=heading=button=tabStyle=selectedStyle=captionStyle=windowStyle=returnStyle=launchStyle=titleStyle=null;
        }
        static Texture2D Surface(Color center,Color border,bool rail)
        {
            const int n=12;
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,false) {
                hideFlags=HideFlags.HideAndDontSave, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Point
            };
            surfaces.Add(tex);
            var pixels=new Color[n*n];
            for (int y=0;y<n;++y)
                for (int x=0;x<n;++x)
                    pixels[y*n+x]=rail && x<4 ? edition.Accent :
                        (x==0 || x==n-1 || y==0 || y==n-1 ? border : center);
            tex.SetPixels(pixels);
            tex.Apply(false,true);
            return tex;
        }
        static void State(GUIStyleState state,Texture2D image,Color text)
        {
            state.background=image;
            state.textColor=text;
        }
        static GUIStyle Framed(GUIStyle source,Texture2D normal,Texture2D active,Color text,int size)
        {
            var style=new GUIStyle(source) {
                border=new RectOffset(5,5,5,5),padding=new RectOffset(10,9,6,6),
                margin=new RectOffset(3,4,3,3),fixedWidth=0,fixedHeight=0,
                fontSize=size,wordWrap=true,richText=false,stretchWidth=true
            };
            State(style.normal,normal,text);
            State(style.onNormal,normal,text);
            State(style.hover,active,edition.Text);
            State(style.onHover,active,edition.Text);
            State(style.active,active,edition.Accent);
            State(style.onActive,active,edition.Accent);
            State(style.focused,active,edition.Text);
            State(style.onFocused,active,edition.Text);
            return style;
        }
        static void PreparePresentation()
        {
            int font = Math.Max(12, Math.Min(48,
                (Hub.font * WatcherTextPercent() + 50) / 100));
            var current=CurrentEdition();
            if (edition==current && styledSize==font && styledSkin==GUI.skin && windowStyle!=null &&
                surfaces.Count!=0 && surfaces[0]!=null) return;
            ReleasePresentation();
            edition=current;
            styledSize=font;
            styledSkin=GUI.skin;
            var frameTexture=Surface(edition.Ink,edition.Edge,false);
            var plain=Surface(edition.Panel,edition.Panel,false);
            var outline=Surface(edition.Panel,edition.Edge,false);
            var selected=Surface(edition.Selection,edition.Edge,true);
            windowStyle=Framed(GUI.skin.window,frameTexture,frameTexture,edition.Edge,15);
            windowStyle.padding=new RectOffset(10,10,34,10);
            titleStyle=new GUIStyle(GUI.skin.label) { fontSize=15,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold };
            titleStyle.normal.textColor=edition.Edge;
            label=new GUIStyle(GUI.skin.label) { fontSize=font,wordWrap=true,richText=false };
            label.normal.textColor=edition.Text;
            heading=new GUIStyle(label) { fontSize=font+5,fontStyle=FontStyle.Bold };
            heading.normal.textColor=edition.Edge;
            captionStyle=new GUIStyle(label) { fontSize=Math.Max(12,font-2),fontStyle=FontStyle.Bold };
            captionStyle.normal.textColor=edition.Accent;
            button=Framed(GUI.skin.button,outline,selected,edition.Text,font);
            returnStyle=Framed(GUI.skin.button,outline,selected,edition.Accent,font);
            tabStyle=Framed(GUI.skin.button,plain,selected,edition.Text,font);
            selectedStyle=Framed(GUI.skin.button,selected,selected,edition.Text,font);
            tabStyle.alignment=selectedStyle.alignment=TextAnchor.MiddleLeft;
            selectedStyle.fontStyle=FontStyle.Bold;
            launchStyle=Framed(GUI.skin.button,outline,selected,edition.Text,15);
            launchStyle.fontStyle=FontStyle.Bold;
        }
        // Coordinates are in the same GUI space as the hit target. Keep title
        // indicators (and their hover regions) clear even on wider displays.
        public static Rect LauncherRect(int screenWidth,int screenHeight)
        {
            int top=Project=="Imperium" ? Math.Max(120,(int)Math.Ceiling(screenHeight*.12)) :
                    Project=="Meridian" ? Math.Max(62,(int)Math.Ceiling(screenHeight*.05)) : 16;
            int width=Math.Min(460,screenWidth-32);
            if (width<260 || top+46+16>screenHeight) return new Rect();
            return new Rect(screenWidth-width-16,top,width,46);
        }
        static bool DrawLauncher()
        {
            PreparePresentation();
            var bounds=LauncherRect(Screen.width,Screen.height);
            if (bounds.width<=0) return false;
            string title=Project=="Imperium" ? "Open Fatebinder" : Project=="Tsunami" ?
                "Open Castoff" : Project=="Meridian" ? "Open Reforged" : "Open Watcher";
            if (OpenTools==null && Project!="Aeternum") title="Inspect";
            title=W(title)+" / Infinity Toolkit / "+PrimaryShortcut;
            launchStyle.fontSize=bounds.width<370 ? 13 : 15;
            return GUI.Button(bounds,title,launchStyle);
        }

        // Embedded views share the host's window, input gate and native skin.
        // Visible remains reserved for the standalone inspection fallback.
        public static bool FeatureActive { get; private set; }
        public static string FeatureName { get { return FeatureActive ? page : null; } }
        public static string[] FeaturePages() { return Tabs(); }
        static bool featureCollapsed, featureLayout, featureFocus, revealFeature;
        public static bool FeatureCollapsed
        {
            get { return featureCollapsed; }
            set { featureCollapsed=value; revealFeature=true; }
        }
        static int lastRailSelection=-1;
        static float lastRailHeight, lastRailWidth;
        static Vector2 featureScroll;
        static float featureViewport;
        static bool PanelActive { get { return Visible || FeatureActive; } }
        public static void ShowFeature(string name)
        {
            if (Project==null || Visible || Array.IndexOf(Tabs(),name)<0) return;
            handoff=null; requestedUntil=0;
            if (!FeatureActive) ResetPad();
            FeatureActive=true;
            featureCollapsed=false;
            Init();
            Select(name);
        }
        public static void LeaveFeature()
        {
            if (FeatureActive) Close();
        }
        public static float FeatureRailHeight(float available)
        {
            if (available<=0) return 0;
            return Math.Min(available,featureCollapsed ? 38 : Math.Min(330,Math.Max(74,available*.40f)));
        }
        public static void DrawFeatureRail(Rect area)
        {
            DrawFeatureRail(area,-1);
        }
        public static void DrawFeatureRail(Rect area,int selected)
        {
            if (area.width<30 || area.height<1 || Project==null) return;
            PreparePresentation();
            float w=area.width,h=area.height;
            if (FeatureActive) selected=-1;
            var header=new GUIStyle(selected==0 ? selectedStyle : returnStyle) { alignment=TextAnchor.MiddleLeft,
                fontSize=w<190 ? 12 : 16, padding=new RectOffset(5,2,3,3) };
            float top=Math.Min(h,36), side=Math.Min(w*.21f,33);
            if (GUI.Button(new Rect(area.x,area.y,w-side,top),W("Infinity features"),header)) ShowFeature("Overview");
            if (GUI.Button(new Rect(area.x+w-side,area.y,side,top),featureCollapsed?"+":"−",button))
                FeatureCollapsed=!featureCollapsed;
            if (featureCollapsed || h<top+10) return;
            float foot=h>=125 ? 24 : 0;
            if (foot>0) GUI.Label(new Rect(area.x+6,area.y+h-foot,w-6,foot),"6.0.0   /   "+Store,captionStyle);
            var names=Tabs();
            float row=w<190 ? 36 : 34, view=h-top-foot;
            // Follow controller focus on motion or resize. Do not fight manual scrolling.
            if (revealFeature || lastRailSelection!=selected || lastRailHeight!=view || lastRailWidth!=w)
            {
                int index=selected>=0 ? Math.Min(names.Length-1,selected) : Array.IndexOf(names,page);
                float start=Math.Max(0,(index-1)*row);
                featureScroll.y=index<=0 ? 0 : Math.Min(start,Math.Max(featureScroll.y,index*row-view));
                lastRailSelection=selected;
                lastRailHeight=view;
                lastRailWidth=w;
                revealFeature=false;
            }
            float body=Math.Max(1,w-21);
            var normal=new GUIStyle(tabStyle) {fontSize=w<190 ? 13 : 16, padding=new RectOffset(6,3,2,2)};
            var chosenTab=new GUIStyle(selectedStyle) {fontSize=normal.fontSize, padding=normal.padding};
            featureScroll=GUI.BeginScrollView(new Rect(area.x,area.y+top,w,view),featureScroll,
                new Rect(0,0,body,(names.Length-1)*row));
            try
            {
                for (int i=1;i<names.Length;++i)
                    if (GUI.Button(new Rect(0,(i-1)*row,body,row-1),W(names[i]),
                        (selected>=0 ? selected==i : FeatureName==names[i]) ? chosenTab : normal))
                        ShowFeature(names[i]);
            }
            finally { GUI.EndScrollView(); }
        }
        public static bool DrawFeaturePage(Rect area)
        {
            if (!FeatureActive) return false;
            if (area.width<1 || area.height<1) return true;
            // A rail click often arrives on MouseUp. Wait for Layout before
            // changing GUILayout groups inside a GUI.Window callback.
            if (Event.current.type==EventType.Layout)
            {
                ApplyWatcherLink();
                if (Array.IndexOf(Tabs(),page)<0) Select("Overview");
                ValidateAccount();
                featureLayout=true;
            }
            if (!featureLayout) return true;
            if (featureFocus) { GUI.FocusControl(null); featureFocus=false; }
            PreparePresentation();
            featureViewport=Math.Max(40,area.height-110);
            BeginAccessFrame();
            GUILayout.BeginArea(area);
            try
            {
                GUILayout.Label(W(page),heading);
                GUILayout.Label("Infinity Toolkit 6.0.0    /    "+Store+"    /    "+Version,captionStyle);
                PageContent();
                if (Click(W("Return to")+" "+edition.Name)) LeaveFeature();
            }
            finally { GUILayout.EndArea(); EndAccessFrame(); }
            return true;
        }
    }
}
