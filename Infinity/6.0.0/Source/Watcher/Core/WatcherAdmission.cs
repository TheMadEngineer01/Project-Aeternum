using System;
using System.Collections.Generic;
using System.Linq;

namespace NewIEMod.Core
{
    public static partial class Compatibility
    {
        // The host passes the digest observed during admission only for a Local session.
        // A known launcher must use its original complete profile, including its paired game DLL.
        internal static IEnumerable<FileFingerprint> SessionFiles(Guid moduleVersionId, string localLauncher)
        {
            var files = RequiredFilesFor(moduleVersionId);
            if (localLauncher == null) return files;
            const string launcher = "PillarsOfEternity.exe";
            if (localLauncher.Length != 64 || !localLauncher.All(Uri.IsHexDigit) ||
                RequiredFiles.Concat(SteamRuntimeProfile.RequiredFiles).Any(file =>
                    file.RelativePath == launcher && String.Equals(file.Sha256, localLauncher, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Invalid local Pillars executable profile.");

            return files.Select(file => file.RelativePath == launcher
                ? new FileFingerprint(launcher, localLauncher)
                : file);
        }
    }
}
