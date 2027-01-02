using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace NewIEMod.Core
{
    public sealed class FileFingerprint
    {
        public readonly string RelativePath;
        public readonly string Sha256;
        public FileFingerprint(string relativePath, string sha256)
        {
            RelativePath = relativePath;
            Sha256 = sha256;
        }
    }

    // Patch contracts use GOG metadata as their baseline. Steam has its own exact file and binding profile.
    public static partial class Compatibility
    {
        public const string GameVersion = "3.10.0.90434";
        public const string GameAssemblyPath = "PillarsOfEternity_Data/Managed/Assembly-CSharp.dll";
        internal const string InControlPath = "PillarsOfEternity_Data/Managed/InControl.dll";
        public const string TargetType = "GameState";
        public const string TargetMethod = "FinalizeLevelLoad";
        public const int TargetToken = 100672170;
        public static readonly Guid TargetMvid = new Guid("a01ba40c-d517-4473-909a-3840be61dbce");
        private static Module verifiedUmmGameModule;
        private static bool pristineUmm;
        public static bool UsesUmmCoexistence { get { return pristineUmm || verifiedUmmGameModule != null; } }

        private static readonly Guid GogInControlMvid = new Guid("12e8f4d3-5237-4642-a034-99fbd34ebffd");

        public static IEnumerable<FileFingerprint> RequiredFiles
        {
            get
            {
                // Return fresh records so callers cannot replace the supported fingerprint set.
                yield return new FileFingerprint("PillarsOfEternity.exe", "549887774DC591B906F846FCB87A30A0EB95164F3A1770DC0725B24F52E11B7D");
                yield return new FileFingerprint("UnityPlayer.dll", "86BB8B0DC47662E984C1454785DEBEDF423B3270B55ACD2D55EB8EA7417C8F4B");
                yield return new FileFingerprint("PillarsOfEternity_Data/globalgamemanagers", "AAC6A93BFB6E08A1FCD0017AF5C44914C66F93929AFE33E464BB2BA2F0340790");
                yield return new FileFingerprint(GameAssemblyPath, "89E31B3AB3297743388A957304046DB92E7989AE5872D2FE72493FE48B453850");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/Assembly-CSharp-firstpass.dll", "1624F97C97FA3FF931DCB4C617B5430D7A34F3D22ECC0C5D295688AC6138730E");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/OEIFormats.dll", "6C5547A86BDEF9EF49A067BC3F149CD130F5DAEE8900C1C3995C1657D735343B");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/UnityEngine.CoreModule.dll", "2567DB328AC9E0C31DB18596BE50927262408D725D7696DFBF9AF857376B77F0");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/UnityEngine.UI.dll", "7D07D5272E750FCA3902FD10F7141D4176EC691489904999A7BAF998AA531F17");
                yield return new FileFingerprint(InControlPath, "016D73FCA844F40FC7DA726BC769D925BB36D04A5DE93D7F191BEC9A26DE1816");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/mscorlib.dll", "6B226D4B6BC520438F81A45CB478B0D13D2187ED679936BF9A2B82978198511C");
                yield return new FileFingerprint("MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll", "AFFD0A2D897897901A41CDD1DDC2D754B81B739DAD32F532F3374AA53BCD2BCC");
            }
        }

        public static string HashFile(string path)
        {
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "");
        }

        public static string ResolveFile(string root, string relativePath)
        {
            if (String.IsNullOrWhiteSpace(root) || String.IsNullOrWhiteSpace(relativePath))
                throw new ArgumentException("A game root and relative file path are required.");
            var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(Path.Combine(fullRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (Path.IsPathRooted(relativePath) || !candidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Fingerprint path leaves the supplied root.");
            return candidate;
        }

        public static IList<string> CheckFiles(string gameRoot)
        {
            return CheckFiles(gameRoot, RequiredFiles);
        }

        public static IEnumerable<FileFingerprint> RequiredFilesFor(Guid moduleVersionId)
        {
            return IsSteam(moduleVersionId) ? SteamRuntimeProfile.RequiredFiles : RequiredFiles;
        }

        public static IList<string> CheckFiles(string gameRoot, Guid moduleVersionId)
        {
            return CheckFiles(gameRoot, RequiredFilesFor(moduleVersionId));
        }

        public static string RuntimeName(Guid moduleVersionId)
        {
            return IsSteam(moduleVersionId) ? "managed profile B" : "managed profile A";
        }

        public static bool IsSupportedModule(Module module)
        {
            if (module == null || module.Assembly.GetName().Name != "Assembly-CSharp") return false;
            var moduleVersionId = module.ModuleVersionId;
            return moduleVersionId == TargetMvid || moduleVersionId == SteamRuntimeProfile.GameMvid;
        }

        public static int RuntimeToken(Module module, int baselineToken)
        {
            if (ReferenceEquals(module, verifiedUmmGameModule))
                return UmmRuntimeProfile.For(module.ModuleVersionId).RuntimeToken(baselineToken);
            return IsSteam(module.ModuleVersionId) ? SteamRuntimeProfile.RuntimeToken(baselineToken) : baselineToken;
        }

        public static int BaselineToken(Module module, int runtimeToken)
        {
            if (ReferenceEquals(module, verifiedUmmGameModule))
                return UmmRuntimeProfile.For(module.ModuleVersionId).BaselineToken(runtimeToken);
            return IsSteam(module.ModuleVersionId) ? SteamRuntimeProfile.BaselineToken(runtimeToken) : runtimeToken;
        }

        public static string RuntimeHash(MethodBase method, string baselineHash)
        {
            if (ReferenceEquals(method.Module, verifiedUmmGameModule))
                return UmmRuntimeProfile.For(method.Module.ModuleVersionId).RuntimeHash(method.MetadataToken, baselineHash);
            return IsSteam(method.Module.ModuleVersionId) ? SteamRuntimeProfile.RuntimeHash(method.MetadataToken, baselineHash) : baselineHash;
        }

        public static void VerifyInControl(Module gameModule, Assembly inputAssembly, string expectedPath)
        {
            var gameMvid = gameModule.ModuleVersionId;
            var expectedMvid = IsSteam(gameMvid) ? SteamRuntimeProfile.InControlMvid : GogInControlMvid;
            var expectedHash = RequiredFilesFor(gameMvid).Single(file => file.RelativePath == InControlPath).Sha256;
            if (inputAssembly == null || inputAssembly.GetName().Name != "InControl"
                || !String.Equals(Path.GetFullPath(inputAssembly.Location), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase)
                || inputAssembly.ManifestModule.ModuleVersionId != expectedMvid || HashFile(expectedPath) != expectedHash)
                throw new InvalidOperationException("The native InControl assembly differs from the verified " + RuntimeName(gameMvid) + " build.");
        }

        private static bool IsSteam(Guid moduleVersionId)
        {
            if (moduleVersionId == TargetMvid) return false;
            if (moduleVersionId == SteamRuntimeProfile.GameMvid) return true;
            throw new InvalidOperationException("The loaded game module is not a supported build.");
        }

        public static IList<string> CheckFiles(string gameRoot, IEnumerable<FileFingerprint> fingerprints)
        {
            return CheckFiles(gameRoot, fingerprints, null);
        }

        public static IList<string> CheckFiles(string gameRoot, IEnumerable<FileFingerprint> fingerprints, RuntimeFileGuard files)
        {
            var failures = new List<string>();
            foreach (var file in fingerprints)
            {
                try
                {
                    var path = ResolveFile(gameRoot, file.RelativePath);
                    if (!File.Exists(path))
                        failures.Add("MISSING: " + file.RelativePath);
                    else if (!String.Equals(RuntimeFileGuard.Digest(path, files), file.Sha256, StringComparison.OrdinalIgnoreCase))
                        failures.Add("HASH MISMATCH: " + file.RelativePath);
                }
                catch (Exception error)
                {
                    failures.Add("UNREADABLE: " + file.RelativePath + " (" + error.GetType().Name + ")");
                }
            }
            return failures;
        }

        public static MethodInfo ResolveLoadedTarget(Assembly assembly, string gameRoot)
        {
            var module = RequireGameModule(assembly, gameRoot);
            if (module.ModuleVersionId != TargetMvid)
                throw new InvalidOperationException("The loaded game module is not the supported baseline.");
            return ResolveTarget(assembly, TargetToken);
        }

        public static MethodInfo VerifyRuntime(Assembly assembly, string gameRoot)
        {
            return VerifyRuntime(assembly, gameRoot, null);
        }

        public static MethodInfo VerifyRuntime(Assembly assembly, string gameRoot, RuntimeFileGuard files)
        {
            return VerifyRuntime(assembly, gameRoot, files, null);
        }

        public static MethodInfo VerifyRuntime(Assembly assembly, string gameRoot, RuntimeFileGuard files, string localLauncher)
        {
            var module = RequireGameModule(assembly, gameRoot);
            var failures = CheckFiles(gameRoot, SessionFiles(module.ModuleVersionId, localLauncher), files);
            if (failures.Count != 0) throw new InvalidOperationException(String.Join("; ", failures));
            pristineUmm = false;
            return ResolveTarget(assembly, RuntimeToken(module, TargetToken));
        }

        public static MethodInfo VerifyUmmCoexistence(Assembly assembly, string gameRoot, Assembly manager)
        {
            return VerifyUmmCoexistence(assembly, gameRoot, manager, null);
        }

        public static MethodInfo VerifyUmmCoexistence(Assembly assembly, string gameRoot, Assembly manager, RuntimeFileGuard files)
        {
            return VerifyUmmCoexistence(assembly, gameRoot, manager, files, null);
        }

        public static MethodInfo VerifyUmmCoexistence(Assembly assembly, string gameRoot, Assembly manager, RuntimeFileGuard files, string localLauncher)
        {
            var module = RequireGameModule(assembly, gameRoot);
            var profile = UmmRuntimeProfile.For(module.ModuleVersionId);
            profile.Verify(module, gameRoot, manager, files);
            var target = VerifyRuntime(assembly, gameRoot, files, localLauncher);
            pristineUmm = true;
            verifiedUmmGameModule = null;
            return target;
        }

        private static Module RequireGameModule(Assembly assembly, string gameRoot)
        {
            if (assembly == null || assembly.GetName().Name != "Assembly-CSharp")
                throw new InvalidOperationException("The loaded game assembly is absent or has the wrong identity.");
            if (!String.Equals(Path.GetFullPath(assembly.Location), ResolveFile(gameRoot, GameAssemblyPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The loaded game assembly does not belong to the verified game root.");
            return assembly.ManifestModule;
        }

        private static MethodInfo ResolveTarget(Assembly assembly, int token)
        {
            var type = assembly.GetType(TargetType, true);
            var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.Name == TargetMethod).ToArray();
            if (methods.Length != 1)
                throw new InvalidOperationException("The diagnostic target is missing or ambiguous.");
            var target = methods[0];
            if (target.IsStatic || !target.IsPublic || target.IsAbstract || target.IsGenericMethod || target.ReturnType != typeof(void)
                || target.GetParameters().Length != 0 || target.MetadataToken != token || target.GetMethodBody() == null)
                throw new InvalidOperationException("The diagnostic target contract differs from the baseline.");
            return target;
        }
    }
}
