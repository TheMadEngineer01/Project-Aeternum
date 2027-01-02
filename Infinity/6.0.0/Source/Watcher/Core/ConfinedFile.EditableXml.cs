using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace NewIEMod.Core
{
    public static partial class ConfinedFile
    {
        // The caller holds the installation mutex from recovery through the operation.
        internal sealed class EditableXmlSlot : IDisposable
        {
            private const int MaximumJournalBytes = 512;
            private readonly PinnedDirectories directories;
            private readonly string name, prefix, journalName;
            private readonly int maximumBytes;

            internal EditableXmlSlot(string root, string path, string rootIdentity, int maximumBytes)
            {
                string fullPath = ResolvePath(root, path);
                name = Path.GetFileName(fullPath);
                prefix = ".iemod-" + name + ".";
                journalName = prefix + "pending";
                this.maximumBytes = maximumBytes;
                directories = new PinnedDirectories(root, Path.GetDirectoryName(fullPath), false);
                try
                {
                    CheckExpectedRoot(directories.Root, path, rootIdentity);
                    Recover();
                }
                catch { directories.Dispose(); throw; }
            }

            internal byte[] Read(out XmlRevision revision)
            {
                using (var handle = OpenChild(directories.Parent, name, GenericRead, FileShare.Read, NativeOpen, true))
                {
                    if (handle == null)
                    {
                        revision = null;
                        return null;
                    }
                    byte[] bytes = ReadBytes(handle, maximumBytes, name);
                    revision = XmlRevision.FromBytes(handle, bytes, bytes.Length);
                    return bytes;
                }
            }

            internal XmlRevision Write(byte[] bytes, int length, XmlRevision expected, Action<string> checkpoint)
            {
                string token = Guid.NewGuid().ToString("N");
                using (var current = OpenExclusive(name))
                {
                    RequireRevision(current, expected);
                    if (current != null && (GetInformation(current).Attributes & FileAttributes.ReadOnly) != 0)
                        throw new UnauthorizedAccessException(name + " is read-only.");
                    using (var staged = CreateFlushedChild(directories.Parent, Staged(token),
                        stream => stream.Write(bytes, 0, length)))
                    {
                        var next = XmlRevision.FromBytes(staged, bytes, length);
                        var save = new PendingSave(token, expected, next);
                        Commit(current, staged, save, checkpoint);
                        return next;
                    }
                }
            }

            internal void Delete(XmlRevision expected)
            {
                using (var current = OpenExclusive(name))
                {
                    RequireRevision(current, expected);
                    if (current != null && (GetInformation(current).Attributes & FileAttributes.ReadOnly) != 0)
                        throw new UnauthorizedAccessException(name + " is read-only.");
                    DeleteOwnedFile(current);
                }
            }

            public void Dispose() { directories.Dispose(); }

            private void Commit(SafeFileHandle current, SafeFileHandle staged, PendingSave save, Action<string> checkpoint)
            {
                SafeFileHandle journal = null;
                bool prepared = false;
                try
                {
                    byte[] record = save.Encode();
                    journal = CreateFlushedChild(directories.Parent, prefix + save.Token + ".journal",
                        stream => stream.Write(record, 0, record.Length));
                    if (!RenameIfVacant(journal, journalName)) throw new EditableXmlConflictException(name);
                    prepared = true;
                    checkpoint?.Invoke("Prepared");

                    if (current != null && !RenameIfVacant(current, Previous(save.Token)))
                        throw new EditableXmlConflictException(name);
                    checkpoint?.Invoke("PriorMoved");

                    // A concurrent editor may publish into the now-vacant slot. Its file wins.
                    if (!RenameIfVacant(staged, name)) throw new EditableXmlConflictException(name);
                    checkpoint?.Invoke("Published");
                    DeleteOwnedFile(current);
                    DeleteOwnedFile(journal);
                }
                finally
                {
                    // After the journal is installed, recovery owns both files. Before that
                    // point the live XML has not moved and only our opened files need cleanup.
                    if (!prepared)
                    {
                        if (journal != null) MarkForDeletion(journal);
                        MarkForDeletion(staged);
                    }
                    journal?.Dispose();
                }
            }

            private void Recover()
            {
                using (var journal = OpenExclusive(journalName))
                {
                    if (journal == null) return;
                    var save = PendingSave.Decode(ReadBytes(journal, MaximumJournalBytes, journalName));
                    using (var staged = OpenExclusive(Staged(save.Token)))
                    using (var previous = OpenExclusive(Previous(save.Token)))
                    {
                        RequireRecoveryRevision(staged, save.Next);
                        RequireRecoveryRevision(previous, save.Previous);

                        using (var current = OpenChild(directories.Parent, name,
                            GenericRead, FileShare.Read, NativeOpen, true))
                        {
                            if (current == null && save.Previous != null)
                            {
                                // Both versions must still be present before replay can infer
                                // that publication was interrupted. Recovery never replaces a name.
                                if (staged == null || previous == null)
                                    throw new IOException("Interrupted save for " + name
                                        + " has an uncertain outcome. Existing recovery files were preserved.");
                                if (!RenameIfVacant(previous, name)) throw new EditableXmlConflictException(name);
                            }
                            else if (current != null && previous != null && staged == null
                                && save.Next.Matches(ReadRevision(current)))
                            {
                                MarkForDeletion(previous);
                            }
                            // An independent edit at the normal name stays live. Preserve the
                            // prior complete version for the player when its replacement differs.
                        }
                        if (staged != null) MarkForDeletion(staged);
                        DeleteOwnedFile(journal);
                    }
                }
            }

            private SafeFileHandle OpenExclusive(string fileName)
            {
                return OpenChild(directories.Parent, fileName, GenericRead | DeleteAccess,
                    FileShare.None, NativeOpen, true, writeThrough: true);
            }

            private void RequireRevision(SafeFileHandle handle, XmlRevision expected)
            {
                if (handle == null ? expected != null : expected == null || !expected.Matches(ReadRevision(handle)))
                    throw new EditableXmlConflictException(name);
            }

            private void RequireRecoveryRevision(SafeFileHandle handle, XmlRevision expected)
            {
                if (handle != null && (expected == null || !expected.Matches(ReadRevision(handle))))
                    throw new IOException("A recovery file for " + name + " changed. The files were preserved.");
            }

            private XmlRevision ReadRevision(SafeFileHandle handle)
            {
                byte[] bytes = ReadBytes(handle, maximumBytes, name);
                return XmlRevision.FromBytes(handle, bytes, bytes.Length);
            }

            private static byte[] ReadBytes(SafeFileHandle handle, int maximumBytes, string name)
            {
                using (var borrowed = new SafeFileHandle(handle.DangerousGetHandle(), false))
                using (var stream = new OwnedReadStream(borrowed))
                {
                    byte[] bytes = PresentationAssetFile.ReadBytes(stream, maximumBytes, name);
                    GC.KeepAlive(handle);
                    return bytes;
                }
            }

            private string Staged(string token) { return prefix + token + ".staged"; }
            private string Previous(string token) { return prefix + token + ".previous"; }
        }

        internal sealed class XmlRevision
        {
            internal readonly string Identity, Digest;

            internal XmlRevision(string identity, string digest)
            {
                Identity = identity;
                Digest = digest;
            }

            internal static XmlRevision FromBytes(SafeFileHandle handle, byte[] bytes, int length)
            {
                using (var algorithm = SHA256.Create())
                    return new XmlRevision(ConfinedFile.Identity(GetInformation(handle)),
                        Convert.ToBase64String(algorithm.ComputeHash(bytes, 0, length)));
            }

            internal bool Matches(XmlRevision other)
            {
                return String.Equals(Identity, other.Identity, StringComparison.Ordinal)
                    && String.Equals(Digest, other.Digest, StringComparison.Ordinal);
            }
        }

        private sealed class PendingSave
        {
            internal readonly string Token;
            internal readonly XmlRevision Previous, Next;

            internal PendingSave(string token, XmlRevision previous, XmlRevision next)
            {
                Token = token;
                Previous = previous;
                Next = next;
            }

            internal byte[] Encode()
            {
                return Encoding.ASCII.GetBytes(String.Join("\n", "1", Token,
                    Previous?.Identity ?? "", Previous?.Digest ?? "", Next.Identity, Next.Digest));
            }

            internal static PendingSave Decode(byte[] bytes)
            {
                string[] fields = Encoding.ASCII.GetString(bytes).Split('\n');
                Guid token;
                if (fields.Length != 6 || fields[0] != "1" || !Guid.TryParseExact(fields[1], "N", out token))
                    throw InvalidJournal();
                var previous = fields[2].Length == 0 && fields[3].Length == 0
                    ? null : ReadRevision(fields[2], fields[3]);
                return new PendingSave(token.ToString("N"), previous, ReadRevision(fields[4], fields[5]));
            }

            private static XmlRevision ReadRevision(string identity, string digest)
            {
                if (identity.Length != 24 || digest.Length != 44) throw InvalidJournal();
                return new XmlRevision(identity, digest);
            }

            private static InvalidDataException InvalidJournal()
            {
                return new InvalidDataException("An IE Mod preference recovery record is invalid. The files were preserved.");
            }
        }
    }
}
