using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using NewIEMod.Core;

namespace InfinityToolkit
{
    // BepInEx owns the Watcher window. The manager starts once and runs other UMM mods.
    [BepInPlugin("InfinityWatcher.Manager", "Pillars UMM coexistence", "6.0.0")]
    [BepInDependency("NewIEMod.Diagnostics", BepInDependency.DependencyFlags.HardDependency)]
    [BepInProcess("PillarsOfEternity.exe")]
    public class ManagerStarter : BaseUnityPlugin
    {
        static void Check(string file, string expected)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Unexpected link in manager profile.");
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != expected)
                    throw new InvalidOperationException("Incompatible " + Path.GetFileName(file));
        }
        void Awake()
        {
            try
            {
                var root = Paths.GameRootPath;
                var manager = Path.Combine(root, "PillarsOfEternity_Data", "Managed", "UnityModManager");
                var inventory = AppDomain.CurrentDomain.GetAssemblies().ToLookup(a=>a.GetName().Name,StringComparer.OrdinalIgnoreCase);
                var game = inventory["Assembly-CSharp"].Single();
                Check(inventory["BepInEx"].Single().Location, "780f175821781c14fdc349bf214603b7bab594ac556aecb1f6679b80248133f0");
                Check(inventory["0Harmony"].Single().Location, "1a21cc03424fc82c3dd1346905d16494536b9595ae4162228d99fb7c285c1031");
                if (inventory["NewIEMod"].Count()!=1 || inventory["UnityModManager"].Count()>1 ||
                    inventory["InfinityWatcher"].Any() || new[]{"Info.json","InfinityWatcher.dll","NewIEMod.dll","NewIEMod.Core.dll"}
                        .Any(name=>File.Exists(Path.Combine(root,"Mods","InfinityWatcher",name))) ||
                    File.Exists(Path.Combine(manager,"0Harmony.dll")) || (File.GetAttributes(manager) & FileAttributes.ReparsePoint)!=0)
                    throw new InvalidOperationException("Use the paired layout without a standalone Watcher or private manager Harmony.");
                var path = Path.Combine(manager, "UnityModManager.dll");
                Check(path, "c5ed5617457f597d7befb272f9fe311d7128c647fd427a114c197bea13475239");
                Check(Path.Combine(manager,"Config.xml"), "b02f4d0c0e8f0130aec98111355c131ad0d93d00cbac95d016c504e97f0ce021");
                Check(Path.Combine(manager,"dnlib.dll"), "54c7968cfbdda0e9fddfa0f844d2dbef3bb3a5a4d2d7462d5413eac3fd0614ca");
                var lib = inventory["UnityModManager"].SingleOrDefault() ?? Assembly.LoadFrom(path);
                Compatibility.VerifyUmmCoexistence(game, root, lib);
                // UMM's own entry checks whether initialization has already occurred.
                lib.GetType("UnityModManagerNet.Injector",true).GetMethod("Run",new[]{typeof(bool)}).Invoke(null,new object[]{false});
                var managerType = lib.GetType("UnityModManagerNet.UnityModManager", true);
                if (!(bool)managerType.GetField("initialized", BindingFlags.Static|BindingFlags.NonPublic).GetValue(null))
                    throw new InvalidOperationException("UMM initialization failed.");
                Logger.LogInfo("UMM 0.33.4 initialized. BepInEx owns the Watcher.");
            }
            catch (Exception error)
            {
                Chainloader.PluginInfos["NewIEMod.Diagnostics"].Instance.enabled=false;
                Logger.LogError("Paired startup refused. Repair the paired loader profile and restart. "+error.GetBaseException().Message);
            }
        }
    }
}
