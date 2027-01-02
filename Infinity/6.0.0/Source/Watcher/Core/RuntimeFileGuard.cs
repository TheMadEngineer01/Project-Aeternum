using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace NewIEMod.Core
{
    // One enable cycle only. A digest is reusable only while the original file is
    // continuously open without write/delete sharing AND the current path still
    // resolves to that same local file. All expected hashes are checked as usual.
    public sealed class RuntimeFileGuard : IDisposable
    {
        private sealed class Pin
        {
            internal FileStream Stream;
            internal string Identity, Digest;
        }
        private readonly Dictionary<string, Pin> pins = new Dictionary<string, Pin>(StringComparer.Ordinal);
        private bool sealedSet, disposed;

        public void Seal() { sealedSet = true; }

        public static string Digest(string path, RuntimeFileGuard files)
        {
            using (var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return Digest(input, files);
        }

        public static string Digest(FileStream input, RuntimeFileGuard files)
        {
            if (input.GetType() != typeof(FileStream) || input.Position != 0) throw new InvalidOperationException("Expected a complete runtime file.");
            if (files != null) return files.Check(input);
            return Compute(input);
        }

        private static string Compute(Stream input)
        {
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(input)).Replace("-", "");
        }

        private string Check(FileStream input)
        {
            if (disposed) throw new ObjectDisposedException(nameof(RuntimeFileGuard));
            string path = input.Name;
            Pin pin;
            if (pins.TryGetValue(path, out pin))
            {
                if (!pin.Stream.CanRead || pin.Stream.SafeFileHandle.IsClosed
                    || ConfinedFile.RuntimeIdentity(pin.Stream) != pin.Identity
                    || ConfinedFile.RuntimeIdentity(input) != pin.Identity)
                    throw new IOException("A protected runtime file changed. Re-enable the mod after verifying the installation.");
                return pin.Digest;
            }
            // Keep XML editable and continue hashing it. Unknown paths and file systems
            // without stable local identities also get a fresh full hash on every call.
            if (sealedSet || path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                || !LocalNtfs(path)) return Compute(input);
            var identity = ConfinedFile.RuntimeIdentity(input);
            if (identity == null) return Compute(input);
            var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (ConfinedFile.RuntimeIdentity(held) != identity)
                    throw new IOException("Runtime file changed during verification.");
                string digest = Compute(input);
                if (ConfinedFile.RuntimeIdentity(held) != identity)
                    throw new IOException("Runtime file changed during hashing.");
                pins.Add(path, new Pin { Stream = held, Identity = identity, Digest = digest });
                held = null;
                return digest;
            }
            finally { if (held != null) held.Dispose(); }
        }

        private static bool LocalNtfs(string path)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || path.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            try
            {
                // A drive letter alone says nothing about a mounted library beneath it.
                // Fall back to full hashing across junctions, mount points and symlinks.
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return false;
                for (var parent = new DirectoryInfo(Path.GetDirectoryName(path)); parent != null; parent = parent.Parent)
                    if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                var drive = new DriveInfo(Path.GetPathRoot(path));
                return drive.DriveType == DriveType.Fixed && drive.DriveFormat == "NTFS";
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public void Dispose()
        {
            disposed = true;
            foreach (var pin in pins.Values) pin.Stream.Dispose();
            pins.Clear();
        }
    }

    public static partial class ConfinedFile
    {
        internal static string RuntimeIdentity(FileStream stream)
        {
            var handle = stream.SafeFileHandle;
            FileInformation data;
            if (handle.IsInvalid || GetFileType(handle) != FileTypeDisk
                || !GetFileInformationByHandle(handle, out data) || data.VolumeSerial == 0
                || (data.IndexHigh == 0 && data.IndexLow == 0)) return null;
            return Identity(data) + "/" + data.SizeHigh + "/" + data.SizeLow
                + "/" + unchecked((uint)data.Write.dwHighDateTime) + "/" + unchecked((uint)data.Write.dwLowDateTime);
        }
    }
}
