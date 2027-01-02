using System;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEngine;
using UnityModManagerNet;

namespace NewIEMod
{
    // This file is compiled only in the UMM variant. The host body, game logic, menus,
    // controller and settings serializer are generated from the regular Watcher build.
    public sealed partial class BepInExHost
    {
        internal static UnityModManager.ModEntry Owner;
        internal static string Root { get { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Mods")); } }
        private static class Logger
        {
            internal static void LogInfo(object text) { if (Owner != null) Owner.Logger.Log(text.ToString()); }
            internal static void LogWarning(object text) { if (Owner != null) Owner.Logger.Warning(text.ToString()); }
            internal static void LogError(object text) { if (Owner != null) Owner.Logger.Error(text.ToString()); }
        }
        internal bool Detach()
        {
            if (initialized)
            {
                if (!BepInExOptions.TitleScreen || !ModMain.SetEnabled(false)) return false;
                ReleaseHost(false);
            }
            enabled = false;
            return ModMain.Preferences == null;
        }
        internal bool Prepare()
        {
            if (!initialized && BepInExOptions.TitleScreen)
                InitializeAtTitle();
            return initialized || !initializationAttempted;
        }
    }

    public static class WatcherManager
    {
        private static BepInExHost host;
        private static object registration;
        // Stock UMM runs a numbered cache file beside the installed assembly.
        // Only accept a byte-identical copy in the same directory.
        internal static bool IsLoadedFile(string actual,string expected)
        {
            if (String.IsNullOrEmpty(actual)) return false;
            string full = Path.GetFullPath(actual);
            if (String.Equals(full,expected,StringComparison.OrdinalIgnoreCase)) return true;
            if (!full.StartsWith(expected+".",StringComparison.OrdinalIgnoreCase) ||
                !full.EndsWith(".cache",StringComparison.OrdinalIgnoreCase)) return false;
            var suffix = full.Substring(expected.Length).Split('.');
            return suffix.Length == 3 && suffix[1].Length>0 && suffix[1].All(c=>c>='0'&&c<='9') &&
                (File.GetAttributes(full) & FileAttributes.ReparsePoint)==0 &&
                (File.GetAttributes(expected) & FileAttributes.ReparsePoint)==0 &&
                InfinityToolkit.Hub.Digest(full)==InfinityToolkit.Hub.Digest(expected);
        }
        internal static bool Authenticated(UnityModManager.ModEntry entry)
        {
            if (entry == null || entry.Info == null || entry.Info.Id != "InfinityWatcher" ||
                entry.Assembly != typeof(WatcherManager).Assembly) return false;
            string root = Path.GetDirectoryName(Application.dataPath);
            string path = Path.Combine(BepInExHost.Root, "InfinityWatcher");
            string managed = Path.GetFullPath(Path.Combine(Application.dataPath, "Managed", "UnityModManager"));
            string location = typeof(WatcherManager).Assembly.Location;
            if (!String.Equals(Path.GetFullPath(path),Path.GetFullPath(entry.Path).TrimEnd('/','\\'),StringComparison.OrdinalIgnoreCase)
                || !IsLoadedFile(location,Path.Combine(path,"NewIEMod.dll")))
                return Refuse(entry,"Install the complete standalone Watcher in Mods/InfinityWatcher.");
            foreach (string dir in new [] {root, BepInExHost.Root, path, managed})
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return Refuse(entry,"The loader path is a link.");
            var all = AppDomain.CurrentDomain.GetAssemblies().ToLookup(a=>a.GetName().Name,StringComparer.OrdinalIgnoreCase);
            if (all.Any(g=>g.Key.StartsWith("BepInEx",StringComparison.OrdinalIgnoreCase)) ||
                all["NewIEMod"].Count()!=1 || all["InfinityWatcher"].Any() ||
                all["NewIEMod.Core"].Count()>1 || all["UnityModManager"].Count()!=1 || all["0Harmony"].Count()!=1)
                return Refuse(entry,"Remove other Watcher hosts and competing loaders before starting standalone UMM.");
            foreach (var lib in new [] {typeof(UnityModManager).Assembly,typeof(HarmonyLib.Harmony).Assembly})
                if (!String.Equals(Path.GetFullPath(lib.Location),Path.Combine(managed,lib.GetName().Name+".dll"),StringComparison.OrdinalIgnoreCase)
                    || !System.Object.ReferenceEquals(all[lib.GetName().Name].Single(),lib)) return Refuse(entry,"Wrong loaded manager dependency "+lib.GetName().Name);
            foreach (var pair in new [] {
                new [] {"UnityModManager.dll","c5ed5617457f597d7befb272f9fe311d7128c647fd427a114c197bea13475239"},
                new [] {"0Harmony.dll","9611251f080e4855cd9d5fa54b5e56034df25b70b374c49ba09550b08a1bf875"},
                new [] {"dnlib.dll","54c7968cfbdda0e9fddfa0f844d2dbef3bb3a5a4d2d7462d5413eac3fd0614ca"},
                new [] {"Config.xml","b02f4d0c0e8f0130aec98111355c131ad0d93d00cbac95d016c504e97f0ce021"}})
            {
                var file=Path.Combine(managed,pair[0]);
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint)!=0 || InfinityToolkit.Hub.Digest(file)!=pair[1])
                    return Refuse(entry,"Reinstall the supported UMM profile. Incorrect "+pair[0]);
            }
            return true;
        }

        private static bool Refuse(UnityModManager.ModEntry entry,string reason)
        {
            entry.Logger.Error(reason);
            return false;
        }
        public static bool Load(UnityModManager.ModEntry entry)
        {
            if (BepInExHost.Owner!=null || !Authenticated(entry)) return false;
            BepInExHost.Owner=entry;
            var current=registration=new object();
            entry.OnToggle=(caller,on)=> {
                if (!IsOwner(current,entry,caller)) return false;
                if (!on) return Stop();
                if (!Authenticated(entry)) { Stop(); return false; }
                if (host!=null) return host.Prepare();
                var node=new GameObject("Infinity Watcher");
                try
                {
                    UnityEngine.Object.DontDestroyOnLoad(node);
                    host=node.AddComponent<BepInExHost>();
                    if (host.Prepare()) return true;
                }
                catch (Exception failure) { entry.Logger.Error("Watcher startup failed. "+failure.GetType().Name); }
                UnityEngine.Object.Destroy(node);
                host=null;
                return false;
            };
            entry.OnGUI=caller=>{
                if (IsOwner(current,entry,caller)) GUILayout.Label("The Watcher's Toolkit   /   "+InfinityToolkit.Hub.PrimaryShortcut);
            };
            entry.OnUnload=caller=>{
                if (!IsOwner(current,entry,caller) || !Stop()) return false;
                registration=null;
                entry.OnToggle=null;
                entry.OnUnload=null;
                entry.OnGUI=null;
                BepInExHost.Owner=null;
                return true;
            };
            return true;
        }
        private static bool IsOwner(object current,UnityModManager.ModEntry entry,UnityModManager.ModEntry caller)
        {
            return System.Object.ReferenceEquals(current,registration) && System.Object.ReferenceEquals(entry,caller)
                && System.Object.ReferenceEquals(entry,BepInExHost.Owner);
        }
        private static bool Stop()
        {
            if (host==null) return true;
            if (!host.Detach()) return false;
            UnityEngine.Object.Destroy(host.gameObject);
            host=null;
            return true;
        }
    }
}
