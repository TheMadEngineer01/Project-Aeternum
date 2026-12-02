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

    // Values are bound to the exact standalone 3.10 GOG development build.
    public static class Compatibility
    {
        public const string GameVersion = "3.10.0.90434";
        public const string GameAssemblyPath = "PillarsOfEternity_Data/Managed/Assembly-CSharp.dll";
        public const string TargetType = "GameState";
        public const string TargetMethod = "FinalizeLevelLoad";
        public const int TargetToken = 100672170;
        public static readonly Guid TargetMvid = new Guid("a01ba40c-d517-4473-909a-3840be61dbce");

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
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/UnityEngine.CoreModule.dll", "2567DB328AC9E0C31DB18596BE50927262408D725D7696DFBF9AF857376B77F0");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/UnityEngine.UI.dll", "7D07D5272E750FCA3902FD10F7141D4176EC691489904999A7BAF998AA531F17");
                yield return new FileFingerprint("PillarsOfEternity_Data/Managed/InControl.dll", "016D73FCA844F40FC7DA726BC769D925BB36D04A5DE93D7F191BEC9A26DE1816");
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

        public static IList<string> CheckFiles(string gameRoot, IEnumerable<FileFingerprint> fingerprints)
        {
            var failures = new List<string>();
            foreach (var file in fingerprints)
            {
                try
                {
                    var path = ResolveFile(gameRoot, file.RelativePath);
                    if (!File.Exists(path))
                        failures.Add("MISSING: " + file.RelativePath);
                    else if (!String.Equals(HashFile(path), file.Sha256, StringComparison.OrdinalIgnoreCase))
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
            if (assembly == null || assembly.GetName().Name != "Assembly-CSharp")
                throw new InvalidOperationException("The loaded game assembly is absent or has the wrong identity.");
            if (!String.Equals(Path.GetFullPath(assembly.Location), ResolveFile(gameRoot, GameAssemblyPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The loaded game assembly does not belong to the verified game root.");
            if (assembly.ManifestModule.ModuleVersionId != TargetMvid)
                throw new InvalidOperationException("The loaded game module is not the supported baseline.");
            var type = assembly.GetType(TargetType, true);
            var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.Name == TargetMethod).ToArray();
            if (methods.Length != 1)
                throw new InvalidOperationException("The diagnostic target is missing or ambiguous.");
            var target = methods[0];
            if (target.IsStatic || !target.IsPublic || target.IsAbstract || target.IsGenericMethod || target.ReturnType != typeof(void)
                || target.GetParameters().Length != 0 || target.MetadataToken != TargetToken || target.GetMethodBody() == null)
                throw new InvalidOperationException("The diagnostic target contract differs from the baseline.");
            return target;
        }
    }
}
