using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace NewIEMod.Core
{
    // UMM Assembly mode retains the original MVID and rewrites metadata tokens and method IL.
    internal sealed class UmmRuntimeProfile
    {
        private const string ManagerDirectory = "PillarsOfEternity_Data/Managed/UnityModManager/";
        private const string ManagerDll = ManagerDirectory + "UnityModManager.dll";
        private static readonly UmmRuntimeProfile Gog = new UmmRuntimeProfile(
            "Gog", "788980C8802E4E93AA22C4ED93449643F3C464F6BEDF1329A5D9E06EB4770095");
        private static readonly UmmRuntimeProfile Steam = new UmmRuntimeProfile(
            "Steam", "246455260EC5DD0406B2826EDC3F901AC2657AE095F993B71C23DC2D7DED5DCD");
        private readonly string patchedGameHash;
        private readonly Lazy<Bindings> nativeBindings;

        private UmmRuntimeProfile(string platform, string patchedGameHash)
        {
            this.patchedGameHash = patchedGameHash;
            nativeBindings = new Lazy<Bindings>(() => new Bindings("NewIEMod.Core." + platform + "UmmNativeBindings.csv"));
        }

        internal static UmmRuntimeProfile For(Guid gameMvid)
        {
            if (gameMvid == Compatibility.TargetMvid) return Gog;
            if (gameMvid == SteamRuntimeProfile.GameMvid) return Steam;
            throw new InvalidOperationException("Unsupported game and Unity Mod Manager coexistence configuration.");
        }

        internal void Verify(Module gameModule, string gameRoot, Assembly manager, RuntimeFileGuard files)
        {
            var managerPath = Compatibility.ResolveFile(gameRoot, ManagerDll);
            if (manager == null || manager.GetName().Name != "UnityModManager"
                || manager.GetName().Version != new Version(0, 33, 4, 0)
                || !String.Equals(Path.GetFullPath(manager.Location), managerPath, StringComparison.OrdinalIgnoreCase)
                || File.Exists(Compatibility.ResolveFile(gameRoot, ManagerDirectory + "0Harmony.dll")))
                throw new InvalidOperationException("Unsupported " + Compatibility.RuntimeName(gameModule.ModuleVersionId)
                    + " and Unity Mod Manager coexistence configuration.");

            var fingerprints = Compatibility.RequiredFilesFor(gameModule.ModuleVersionId)
                .Select(file => file.RelativePath == Compatibility.GameAssemblyPath
                    ? new FileFingerprint(file.RelativePath, patchedGameHash) : file)
                .Concat(new[]
                {
                    new FileFingerprint(ManagerDll, "C5ED5617457F597D7BEFB272F9FE311D7128C647FD427A114C197BEA13475239"),
                    new FileFingerprint(ManagerDirectory + "Config.xml", "B02F4D0C0E8F0130AEC98111355C131AD0D93D00CBAC95D016C504E97F0CE021"),
                    new FileFingerprint(ManagerDirectory + "dnlib.dll", "54C7968CFBDDA0E9FDDFA0F844D2DBEF3BB3A5A4D2D7462D5413EAC3FD0614CA")
                });
            var failures = Compatibility.CheckFiles(gameRoot, fingerprints, files);
            if (failures.Count != 0)
                throw new InvalidOperationException(String.Join(". ", failures));
        }

        internal int RuntimeToken(int baseline) { return nativeBindings.Value.Forward[baseline]; }
        internal int BaselineToken(int runtime) { return nativeBindings.Value.Reverse[runtime]; }

        internal string RuntimeHash(int runtime, string baseline)
        {
            var row = nativeBindings.Value.MethodDigests[runtime];
            if (!String.Equals(row[0], baseline, StringComparison.Ordinal))
                throw new InvalidOperationException("The baseline method digest differs from the reviewed UMM binding.");
            return row[1];
        }

        private sealed class Bindings
        {
            internal readonly Dictionary<int, int> Forward = new Dictionary<int, int>();
            internal readonly Dictionary<int, int> Reverse = new Dictionary<int, int>();
            internal readonly Dictionary<int, string[]> MethodDigests = new Dictionary<int, string[]>();

            internal Bindings(string resource)
            {
                using (var stream = typeof(UmmRuntimeProfile).Assembly.GetManifestResourceStream(resource))
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        var fields = line.Split(',');
                        int original = Int32.Parse(fields[0], CultureInfo.InvariantCulture);
                        int runtime = Int32.Parse(fields[1], CultureInfo.InvariantCulture);
                        Forward.Add(original, runtime);
                        Reverse.Add(runtime, original);
                        if (fields[2].Length != 0)
                            MethodDigests.Add(runtime, new[] { fields[2], fields[3] });
                    }
                }
            }
        }
    }
}
