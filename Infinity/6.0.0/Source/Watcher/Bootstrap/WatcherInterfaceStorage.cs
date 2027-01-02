#if BEPINEX
using System;
using System.IO;
using System.Xml;
using System.Xml.Serialization;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class WatcherInterfaceProfile
    {
        public string Name = "Custom";
        public UISettings Layout = new UISettings();
        public int Panels, Dialogue, Icons;
        public int Width, Height;
        public bool Controller;
        public int Association;

        internal void Validate()
        {
            if (String.IsNullOrWhiteSpace(Name) || Name.Length>48 || Name.Trim()!=Name ||
                Name.IndexOfAny(new[]{'<','>','\r','\n','\t'})>=0 || Layout==null ||
                !WatcherSizing.Valid(Panels,false) || !WatcherSizing.Valid(Dialogue,false) || !WatcherSizing.Valid(Icons,true) ||
                Width<0 || Width>16384 || Height<0 || Height>8640 ||
                Association<0 || Association>2 || (Association>0 && (Width==0 || Height==0)))
                throw new InvalidDataException("Check the profile name, sizing and display.");
            Layout.Validate();
            foreach (string path in new[]{Layout.ButtonTexturePath, Layout.FramePath})
                if (path.Length>0 && (Path.IsPathRooted(path) || path.Contains("..") ||
                    path.Contains(":") || !path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Artwork must be a relative PNG path inside Custom.");
        }

        internal WatcherInterfaceProfile Copy(string name)
        {
            var result=(WatcherInterfaceProfile)MemberwiseClone();
            result.Name=name;
            result.Layout=WatcherInterfacePolicy.CopyLayout(new UISettings(),Layout);
            result.Validate();
            return result;
        }

        internal static WatcherInterfaceProfile Match(WatcherInterfaceProfile[] profiles,int width,int height,bool controller)
        {
            if (profiles==null || width<1 || height<1) return null;
            WatcherInterfaceProfile selected=null;
            int best=0;
            bool ambiguous=false;
            foreach (var profile in profiles)
            {
                if (profile==null || profile.Controller!=controller || profile.Width<1 || profile.Height<1) continue;
                int rank=profile.Association==1 && profile.Width==width && profile.Height==height ? 2 :
                    profile.Association==2 && (long)profile.Width*height==(long)profile.Height*width ? 1 : 0;
                if (rank==0 || rank<best) continue;
                if (rank==best) { ambiguous=true; continue; }
                selected=profile; best=rank; ambiguous=false;
            }
            if (ambiguous) throw new InvalidDataException("Multiple HUD profiles match this display. Keep only one matching association.");
            return selected;
        }

        internal static WatcherInterfaceProfile Preset(int index)
        {
            var result=new WatcherInterfaceProfile{Name=WatcherInterfacePolicy.Profiles[index]};
            if (index==1 || index==2) result.Layout=WatcherInterfacePolicy.Appearance(result.Layout,index);
            if (index==3) { result.Panels=result.Dialogue=2; result.Icons=1; }
            if (index==4) { result.Layout.EnableCustomUI=true; result.Layout.VerticalPartyBar=true; }
            if (index==5) result.Panels=result.Dialogue=4;
            if (index==6) result.Panels=result.Dialogue=1;
            if (index==7) { result.Panels=1; result.Dialogue=5; }
            if (index==8) result.Panels=result.Dialogue=6;
            return result;
        }
    }

    public sealed partial class Settings
    {
        public string InterfaceProfile = "Custom";
        public bool SwitchHudProfiles;
        public WatcherInterfaceProfile[] InterfaceProfiles = new WatcherInterfaceProfile[0];
        public bool LockToolkitWindow, StrongToolkitFocus;
        public int SidebarExtra, HelpExtra, RowSpacing, FocusPalette;

        internal UISettings SavedInterface;
        internal int SavedPanels, SavedDialogue, SavedIcons, SavedUndo;
        internal string SavedProfile;

        partial void RememberInterface()
        {
            SavedInterface=UI?.Clone();
            SavedPanels=HudSizing; SavedDialogue=TalkSizing; SavedIcons=BagIconSizing;
            SavedUndo=HudBeforeClean; SavedProfile=InterfaceProfile;
        }

        internal bool InterfaceChanged
        {
            get { return !WatcherInterfacePolicy.SameUI(UI,SavedInterface) ||
                HudSizing!=SavedPanels || TalkSizing!=SavedDialogue || BagIconSizing!=SavedIcons; }
        }

        // Patch only layout elements in the last disk document. Never read
        // through persisted here: doing that would acknowledge an outside edit.
        internal void WriteHud(string root, UISettings next)
        {
            next.Validate();
            if (persisted==null) persisted=new EditableXmlFile(root,FileName,MaximumDocumentBytes);
            persisted.CheckRoot(root);
            var doc=ReadSettingsDocument(root,FileName);
            if (doc==null)
            {
                doc=new XmlDocument { XmlResolver=null };
                doc.AppendChild(doc.CreateElement("Settings"));
            }
            var top=doc.DocumentElement;
            if (top==null || top.Name!="Settings") throw new InvalidDataException("Unexpected settings root.");
            var ui=top["UI"] ?? (XmlElement)top.AppendChild(doc.CreateElement("UI"));
            var fields=new XmlDocument { XmlResolver=null };
            using (var data=new MemoryStream())
            {
                new XmlSerializer(typeof(UISettings)).Serialize(data,next);
                data.Position=0;
                fields.Load(data);
            }
            foreach (var name in new[]{"EnableCustomUI","ArtworkOnly","Layers","VerticalPartyBar","HorizontalHud","BuffsSideLeft",
                "LogButtonsLeft","HideHudTexture","HideButtonBackgrounds","DisablePortraitHighlights","TooltipOffset",
                "UseCustomButtonTexture","ButtonTexturePath","CustomButtonLayout","FramePath","PositionOffsets"})
            {
                var node=doc.ImportNode(fields.DocumentElement[name],true);
                if (ui[name]==null) ui.AppendChild(node);
                else ui.ReplaceChild(node,ui[name]);
            }
            var undo=top["HudBeforeClean"] ?? (XmlElement)top.AppendChild(doc.CreateElement("HudBeforeClean"));
            undo.InnerText=XmlConvert.ToString(HudBeforeClean);
            var updated=WatcherInterfacePolicy.CopyLayout(SavedInterface ?? new UISettings(),next);
            persisted.Write(stream=>doc.Save(stream));
            SavedInterface=updated;
            SavedUndo=HudBeforeClean;
        }

        internal static WatcherInterfaceProfile ExchangeProfile(string root, WatcherInterfaceProfile export)
        {
            var file=new EditableXmlFile(root,"WatcherHUD.xml",262144);
            var bytes=file.Read();
            var serializer=new XmlSerializer(typeof(WatcherInterfaceProfile));
            if (export!=null)
            {
                export.Validate();
                if (bytes!=null) throw new IOException("Move the existing WatcherHUD.xml before exporting again.");
                file.Write(stream=>serializer.Serialize(stream,export));
                return export;
            }
            if (bytes==null) throw new FileNotFoundException("Place WatcherHUD.xml in the Toolkit directory first.");
            using (var stream=new MemoryStream(bytes,false))
            using (var reader=new XmlNodeReader(ReadSettingsDocument(stream)))
            {
                var imported=(WatcherInterfaceProfile)serializer.Deserialize(reader);
                imported.Validate();
                // Imported data must never start automatic switching.
                var selected=imported.Copy(imported.Name);
                selected.Association=0;
                return selected;
            }
        }
    }
}
#endif
