#if BEPINEX
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Mono.Cecil;
using NewIEMod.Core;

namespace NewIEMod
{
    // Detect stale files, duplicate loader copies and mismatched builds.
    // This is a consistency check, not a signature or a trust boundary.
    internal static class HostSafety
    {
        private const string FingerprintKey = "NewIEMod.Core.SHA256";

        internal static void VerifyPair(string folder)
        {
            var host = typeof(BepInExHost).Assembly;
            var core = typeof(Compatibility).Assembly;
            string digest = null;
            foreach (AssemblyMetadataAttribute entry in host.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false))
            {
                if (entry.Key != FingerprintKey) continue;
                if (digest != null || String.IsNullOrEmpty(entry.Value) || entry.Value.Length != 64)
                    throw new InvalidOperationException("Ambiguous companion DLL fingerprint.");
                digest = entry.Value;
            }
            if (digest == null) throw new InvalidOperationException("Missing companion DLL fingerprint.");
            VerifyLoaded(folder, "NewIEMod", host, null);
            VerifyLoaded(folder, "NewIEMod.Core", core, digest);
        }

        private static void VerifyLoaded(string folder, string name, Assembly loaded, string digest)
        {
            string file = Path.GetFullPath(Path.Combine(folder, name + ".dll"));
            if (loaded.IsDynamic || loaded.GetName().Name != name || String.IsNullOrEmpty(loaded.Location) ||
                !String.Equals(file, Path.GetFullPath(loaded.Location), StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Unexpected installation path for " + name + ".");
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (!Object.ReferenceEquals(loaded, assembly) &&
                    String.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Multiple loaded copies of " + name + ".");

            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (digest != null)
                {
                    using (var sha = SHA256.Create())
                        if (!String.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""),
                            digest, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Install both IE Mod DLLs from the same archive.");
                    stream.Position = 0;
                }
                // Read the local module header only. No dependency or symbol resolution.
                using (var module = ModuleDefinition.ReadModule(stream,
                    new ReaderParameters { ReadingMode = ReadingMode.Deferred, ReadSymbols = false }))
                    if (module.Mvid != loaded.ManifestModule.ModuleVersionId || module.Assembly == null ||
                        module.Assembly.Name.Name != name)
                        throw new InvalidOperationException("A stale copy of " + name + " is loaded. Restart after reinstalling.");
            }
        }
    }
}
#endif
