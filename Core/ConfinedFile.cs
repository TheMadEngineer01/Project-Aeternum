using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace NewIEMod.Core
{
    // Child names are resolved from open, verified directory handles. Keep the
    // directory chain open without write/delete sharing through each operation.
    public static partial class ConfinedFile
    {
        private const uint ListDirectory = 1, TraverseDirectory = 0x20, ReadAttributes = 0x80;
        private const uint DeleteAccess = 0x10000, Synchronize = 0x100000;
        private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
        private const uint NativeOpen = 1, NativeCreate = 2, NativeOpenIf = 3;
        private const uint OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
        private const uint DirectoryFile = 1, WriteThrough = 2, NonDirectoryFile = 0x40, SynchronousNonAlert = 0x20;
        private const uint CaseInsensitive = 0x40, DontReparse = 0x1000;
        private const uint FileTypeDisk = 1;
        private const int FileRenameInformation = 10, FileDispositionInfo = 4;
        private const int FileNamesInformation = 12, DirectoryQueryBufferSize = 64 * 1024;
        private const int StatusNoMoreFiles = unchecked((int)0x80000006);

        public static string ResolvePath(string root, string relativePath)
        {
            if (String.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
                throw new InvalidDataException("Choose a path relative to the mod folder.");
            var parts = relativePath.Split(new[] { '/', '\\' });
            foreach (string part in parts)
            {
                if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal)
                    || part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOf(':') >= 0
                    || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || IsDeviceName(part))
                    throw new InvalidDataException("The mod file path has an invalid component.");
            }
            string fullRoot = Path.GetFullPath(root);
            string path = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
            if (!Below(fullRoot, path))
                throw new InvalidDataException("The mod file must stay inside the mod folder.");
            return path;
        }

        public static Stream OpenRead(string root, string relativePath)
        {
            string identity;
            return OpenRead(root, relativePath, out identity);
        }

        internal static Stream OpenRead(string root, string relativePath, out string identity, string expectedRootIdentity = null)
        {
            string path = ResolvePath(root, relativePath);
            using (var directories = new PinnedDirectories(root, Path.GetDirectoryName(path), false))
            {
                CheckExpectedRoot(directories.Root, relativePath, expectedRootIdentity);
                var handle = OpenChild(directories.Parent, Path.GetFileName(path), GenericRead, FileShare.Read, NativeOpen, false);
                try
                {
                    identity = Identity(GetInformation(handle));
                    return new OwnedReadStream(handle);
                }
                catch { handle.Dispose(); throw; }
            }
        }

        internal static string DirectoryIdentity(string root)
        {
            string directory = NormalizeDirectoryPath(root);
            using (var directories = new PinnedDirectories(root, directory, false))
                return Identity(GetInformation(directories.Root));
        }

        internal static IEnumerable<string> EnumerateReadableChildNames(string root, Predicate<string> includeName)
        {
            string directory = NormalizeDirectoryPath(root);
            using (var directories = new PinnedDirectories(root, directory, false))
            {
                // Keep discovery and ordinary-file validation on the same directory handle.
                foreach (string name in EnumerateChildNames(directories.Root))
                {
                    if (includeName(name) && IsReadableChild(directories.Root, directory, name))
                        yield return name;
                }
            }
        }

        private static bool IsReadableChild(SafeFileHandle directory, string root, string name)
        {
            try
            {
                if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
                ResolvePath(root, name);
                using (var file = OpenChild(directory, name, GenericRead, FileShare.Read, NativeOpen, true))
                    return file != null;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static IEnumerable<string> EnumerateChildNames(SafeFileHandle directory)
        {
            // FILE_NAMES_INFORMATION has three 32-bit fields before the UTF-16 name.
            const int headerSize = 3 * sizeof(int);
            IntPtr buffer = Marshal.AllocHGlobal(DirectoryQueryBufferSize);
            try
            {
                while (true)
                {
                    // The first query on a fresh handle starts the scan. Following calls resume it.
                    int status = NtQueryDirectoryFile(directory, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                        out IoStatusBlock result, buffer, DirectoryQueryBufferSize, FileNamesInformation, 0, IntPtr.Zero, 0);
                    if (status == StatusNoMoreFiles) yield break;
                    if (status != 0) throw FileError("List mod directory", (int)RtlNtStatusToDosError(status));

                    long bytes = result.Information.ToInt64();
                    if (bytes < headerSize || bytes > DirectoryQueryBufferSize)
                        throw new IOException("The directory listing returned an invalid size.");

                    int offset = 0;
                    while (true)
                    {
                        int remaining = (int)bytes - offset;
                        if (remaining < headerSize) throw InvalidDirectoryEntry();
                        IntPtr entry = IntPtr.Add(buffer, offset);
                        int next = Marshal.ReadInt32(entry);
                        int nameBytes = Marshal.ReadInt32(entry, 2 * sizeof(int));
                        if (next != 0 && (next < headerSize || next > remaining - headerSize || next % sizeof(int) != 0))
                            throw InvalidDirectoryEntry();
                        int entrySize = next == 0 ? remaining : next;
                        if (nameBytes <= 0 || nameBytes % sizeof(char) != 0 || nameBytes > entrySize - headerSize)
                            throw InvalidDirectoryEntry();

                        yield return Marshal.PtrToStringUni(IntPtr.Add(entry, headerSize), nameBytes / sizeof(char));
                        if (next == 0) break;
                        offset += next;
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static IOException InvalidDirectoryEntry()
        {
            return new IOException("The directory listing returned an invalid file entry.");
        }

        public static void CreateNew(string root, string relativePath, Action<Stream> write)
        {
            if (write == null) throw new ArgumentNullException(nameof(write));
            string path = ResolvePath(root, relativePath);
            using (var directories = new PinnedDirectories(root, Path.GetDirectoryName(path), true))
            using (var staged = CreateFlushedChild(directories.Parent, ".iemod-" + Guid.NewGuid().ToString("N") + ".tmp", write))
            {
                bool published = false;
                try
                {
                    published = RenameIfVacant(staged, Path.GetFileName(path));
                    if (!published) throw new IOException("The mod file already exists.");
                }
                finally
                {
                    if (!published) MarkForDeletion(staged);
                }
            }
        }

        public static void Replace(string root, string relativePath, Action<Stream> write)
        {
            if (write == null) throw new ArgumentNullException(nameof(write));
            var file = new EditableXmlFile(root, relativePath, int.MaxValue);
            file.Read();
            file.Write(write);
        }

        public static void DeleteIfExists(string root, string relativePath)
        {
            string path = ResolvePath(root, relativePath);
            using (var directories = new PinnedDirectories(root, Path.GetDirectoryName(path), false))
            using (var handle = OpenChild(directories.Parent, Path.GetFileName(path), DeleteAccess,
                FileShare.None, NativeOpen, true))
            {
                DeleteOwnedFile(handle);
            }
        }

        private static SafeFileHandle CreateFlushedChild(SafeFileHandle parent, string name, Action<Stream> write)
        {
            var handle = OpenChild(parent, name, GenericWrite | DeleteAccess, FileShare.None,
                NativeCreate, false, writeThrough: true);
            try
            {
                using (var borrowed = new SafeFileHandle(handle.DangerousGetHandle(), false))
                using (var stream = new FileStream(borrowed, FileAccess.Write))
                {
                    write(stream);
                    stream.Flush(true);
                }
                return handle;
            }
            catch
            {
                MarkForDeletion(handle);
                handle.Dispose();
                throw;
            }
        }

        private static void DeleteOwnedFile(SafeFileHandle handle)
        {
            if (handle != null && !MarkForDeletion(handle))
                throw FileError("Delete mod file", Marshal.GetLastWin32Error());
        }

        private static string Identity(FileInformation value)
        {
            return value.VolumeSerial.ToString("X8", CultureInfo.InvariantCulture)
                + value.IndexHigh.ToString("X8", CultureInfo.InvariantCulture)
                + value.IndexLow.ToString("X8", CultureInfo.InvariantCulture);
        }

        private static void CheckExpectedRoot(SafeFileHandle handle, string relativePath, string expectedIdentity)
        {
            if (expectedIdentity != null && !String.Equals(Identity(GetInformation(handle)), expectedIdentity, StringComparison.Ordinal))
                throw new EditableXmlConflictException(relativePath);
        }

        private static string NormalizeDirectoryPath(string path)
        {
            string full = Path.GetFullPath(path);
            return String.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase)
                ? full : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool Below(string directory, string path)
        {
            string prefix = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDeviceName(string part)
        {
            string name = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (name == "CON" || name == "PRN" || name == "AUX" || name == "NUL" || name == "CONIN$" || name == "CONOUT$")
                return true;
            return name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal))
                && "123456789\u00B9\u00B2\u00B3".IndexOf(name[3]) >= 0;
        }

        private static SafeFileHandle OpenChild(SafeFileHandle parent, string name, uint access, FileShare share,
            uint disposition, bool allowMissing, bool directory = false, bool writeThrough = false)
        {
            ushort bytes = checked((ushort)(name.Length * sizeof(char)));
            IntPtr buffer = Marshal.StringToHGlobalUni(name);
            try
            {
                var nativeName = new UnicodeString { Length = bytes, MaximumLength = checked((ushort)(bytes + sizeof(char))), Buffer = buffer };
                IntPtr namePointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
                try
                {
                    Marshal.StructureToPtr(nativeName, namePointer, false);
                    var attributes = new ObjectAttributes
                    {
                        Length = Marshal.SizeOf(typeof(ObjectAttributes)),
                        RootDirectory = parent.DangerousGetHandle(),
                        ObjectName = namePointer,
                        Attributes = CaseInsensitive | DontReparse
                    };
                    uint options = SynchronousNonAlert | OpenReparsePoint | (directory ? DirectoryFile : NonDirectoryFile);
                    if (writeThrough) options |= WriteThrough;
                    IoStatusBlock result;
                    IntPtr file;
                    int status = NtCreateFile(out file, access | ReadAttributes | Synchronize, ref attributes, out result,
                        IntPtr.Zero, (uint)FileAttributes.Normal, (uint)share, disposition, options, IntPtr.Zero, 0);
                    GC.KeepAlive(parent);
                    if (status < 0)
                    {
                        int error = (int)RtlNtStatusToDosError(status);
                        if (allowMissing && error == 2) return null;
                        if (directory && error == 2) error = 3;
                        if (status == unchecked((int)0xC000050B) || status == unchecked((int)0xC0000103)
                            || status == unchecked((int)0xC00000BA))
                            throw InvalidFileType();
                        throw FileError("Open mod path", error);
                    }
                    var handle = new SafeFileHandle(file, true);
                    ValidateHandle(handle, directory);
                    return handle;
                }
                finally { Marshal.FreeHGlobal(namePointer); }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static SafeFileHandle OpenVolumeRoot(string path)
        {
            var handle = CreateFile(NativePath(path), ReadAttributes | ListDirectory | TraverseDirectory, (uint)FileShare.Read,
                IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw FileError("Open mod path root", error);
            }
            ValidateHandle(handle, true);
            return handle;
        }

        private static void ValidateHandle(SafeFileHandle handle, bool directory)
        {
            try
            {
                FileInformation data = GetInformation(handle);
                if (GetFileType(handle) != FileTypeDisk || (data.Attributes & FileAttributes.ReparsePoint) != 0
                    || ((data.Attributes & FileAttributes.Directory) != 0) != directory
                    || (!directory && data.LinkCount != 1))
                    throw InvalidFileType();
            }
            catch { handle.Dispose(); throw; }
        }

        private static InvalidDataException InvalidFileType()
        {
            return new InvalidDataException("The mod path requires ordinary directories and files without filesystem links.");
        }

        private static FileInformation GetInformation(SafeFileHandle handle)
        {
            FileInformation information;
            if (!GetFileInformationByHandle(handle, out information))
                throw FileError("Inspect mod path", Marshal.GetLastWin32Error());
            return information;
        }

        private static Exception FileError(string operation, int error)
        {
            var inner = new Win32Exception(error);
            string message = operation + ": " + inner.Message;
            if (error == 2) return new FileNotFoundException(message);
            if (error == 3) return new DirectoryNotFoundException(message);
            if (error == 5) return new UnauthorizedAccessException(message, inner);
            return new IOException(message, inner);
        }

        private static string NativePath(string fullPath)
        {
            // The canonical managed paths have already been validated. The extended
            // syntax keeps the random temporary filename from exceeding MAX_PATH.
            if (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal)) return fullPath;
            if (fullPath.StartsWith(@"\\", StringComparison.Ordinal)) return @"\\?\UNC\" + fullPath.Substring(2);
            return @"\\?\" + fullPath;
        }

        private static bool RenameIfVacant(SafeFileHandle handle, string fileName)
        {
            // FILE_RENAME_INFORMATION is aligned to a native handle, then a DWORD and a UTF-16 filename.
            int rootOffset = IntPtr.Size;
            int lengthOffset = rootOffset + IntPtr.Size;
            int nameOffset = lengthOffset + sizeof(int);
            var name = fileName.ToCharArray();
            int nameBytes = checked(name.Length * sizeof(char));
            int headerSize = IntPtr.Size == 8 ? 24 : 16;
            int size = checked(headerSize + nameBytes);
            IntPtr data = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(data, 0);
                Marshal.WriteIntPtr(data, rootOffset, IntPtr.Zero);
                Marshal.WriteInt32(data, lengthOffset, nameBytes);
                Marshal.Copy(name, 0, IntPtr.Add(data, nameOffset), name.Length);
                Marshal.WriteInt16(data, nameOffset + nameBytes, 0);
                // A simple name with a null directory handle is a same-directory rename.
                IoStatusBlock result;
                int status = NtSetInformationFile(handle, out result, data, (uint)size, FileRenameInformation);
                if (status < 0)
                {
                    int error = (int)RtlNtStatusToDosError(status);
                    if (error == 80 || error == 183) return false;
                    throw FileError("Commit mod file", error);
                }
                return true;
            }
            finally { Marshal.FreeHGlobal(data); }
        }

        private static bool MarkForDeletion(SafeFileHandle handle)
        {
            byte delete = 1;
            return SetFileInformationByHandle(handle, FileDispositionInfo, ref delete, 1);
        }

        private sealed class OwnedReadStream : FileStream
        {
            private readonly SafeFileHandle handle;

            public OwnedReadStream(SafeFileHandle handle) : base(handle, FileAccess.Read)
            {
                this.handle = handle;
            }

            protected override void Dispose(bool disposing)
            {
                try { base.Dispose(disposing); }
                finally
                {
                    // Unity Mono's FileStream may leave a supplied handle open on Dispose.
                    if (disposing) handle.Dispose();
                }
            }
        }

        private sealed class PinnedDirectories : IDisposable
        {
            private readonly Stack<SafeFileHandle> handles = new Stack<SafeFileHandle>();
            public SafeFileHandle Parent { get { return handles.Peek(); } }
            public SafeFileHandle Root { get; private set; }

            public PinnedDirectories(string root, string parentPath, bool create)
            {
                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                    throw new PlatformNotSupportedException("Confined mod files require the Windows game build.");
                string fullRoot = NormalizeDirectoryPath(root);
                var pending = new Stack<string>();
                for (string directory = parentPath; !String.IsNullOrEmpty(directory); directory = Path.GetDirectoryName(directory))
                    pending.Push(directory);
                try
                {
                    string volume = pending.Pop();
                    handles.Push(OpenVolumeRoot(volume));
                    if (String.Equals(volume, fullRoot, StringComparison.OrdinalIgnoreCase)) Root = Parent;
                    while (pending.Count != 0)
                    {
                        string directory = pending.Pop();
                        uint disposition = create && Below(fullRoot, directory) ? NativeOpenIf : NativeOpen;
                        var handle = OpenChild(Parent, Path.GetFileName(directory), ReadAttributes | ListDirectory | TraverseDirectory,
                            FileShare.Read, disposition, false, true);
                        handles.Push(handle);
                        if (String.Equals(directory, fullRoot, StringComparison.OrdinalIgnoreCase)) Root = handle;
                    }
                    if (Root == null) throw new InvalidDataException("The opened directory chain does not include the mod root.");
                }
                catch { Dispose(); throw; }
            }

            public void Dispose()
            {
                while (handles.Count != 0) handles.Pop().Dispose();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public FileAttributes Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
            public uint VolumeSerial, SizeHigh, SizeLow, LinkCount, IndexHigh, IndexLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoStatusBlock
        {
            public IntPtr Status, Information;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct UnicodeString
        {
            public ushort Length, MaximumLength;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ObjectAttributes
        {
            public int Length;
            public IntPtr RootDirectory, ObjectName;
            public uint Attributes;
            public IntPtr SecurityDescriptor, SecurityQualityOfService;
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition,
            uint flags, IntPtr template);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern uint GetFileType(SafeFileHandle handle);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, ref byte information, uint size);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern int NtCreateFile(out IntPtr file, uint access, ref ObjectAttributes attributes, out IoStatusBlock status,
            IntPtr allocationSize, uint fileAttributes, uint share, uint disposition, uint options, IntPtr eaBuffer, uint eaLength);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern int NtQueryDirectoryFile(SafeFileHandle handle, IntPtr completionEvent, IntPtr apcRoutine,
            IntPtr apcContext, out IoStatusBlock status, IntPtr buffer, uint length, int kind, byte singleEntry,
            IntPtr fileName, byte restartScan);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern int NtSetInformationFile(SafeFileHandle handle, out IoStatusBlock status, IntPtr data, uint size, int kind);

        [DllImport("ntdll.dll", ExactSpelling = true)]
        private static extern uint RtlNtStatusToDosError(int status);
    }
}
