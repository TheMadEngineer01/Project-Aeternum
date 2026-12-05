using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace NewIEMod.Core
{
    public sealed class EditableXmlConflictException : IOException
    {
        internal EditableXmlConflictException(string fileName)
            : base(fileName + " changed after it was loaded. Restart the game to load the current file.") { }
    }

    // The on-disk document stays editable. The observed revision belongs to the live instance.
    public sealed class EditableXmlFile
    {
        private const int ReadLockWaitMilliseconds = 500;
        private readonly string root, fileName, rootIdentity, mutexName;
        private readonly int maximumBytes;
        private readonly Action<string> saveCheckpoint;
        private ConfinedFile.XmlRevision observed;

        public EditableXmlFile(string root, string fileName, int maximumBytes)
            : this(root, fileName, maximumBytes, null) { }

        // The isolated runtime probe coordinates worker interruption at commit boundaries.
        internal EditableXmlFile(string root, string fileName, int maximumBytes, Action<string> saveCheckpoint)
        {
            if (maximumBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
            this.root = Path.GetFullPath(root);
            this.fileName = fileName;
            this.maximumBytes = maximumBytes;
            this.saveCheckpoint = saveCheckpoint;
            ConfinedFile.ResolvePath(this.root, fileName);
            rootIdentity = ConfinedFile.DirectoryIdentity(this.root);
            byte[] key = Encoding.UTF8.GetBytes(rootIdentity);
            using (var algorithm = SHA256.Create())
                mutexName = @"Global\NewIEMod.EditableXml." + Convert.ToBase64String(algorithm.ComputeHash(key));
        }

        public void CheckRoot(string requestedRoot)
        {
            if (!String.Equals(rootIdentity, ConfinedFile.DirectoryIdentity(requestedRoot), StringComparison.Ordinal))
                throw new EditableXmlConflictException(fileName);
        }

        public byte[] Read()
        {
            byte[] bytes = null;
            WithSlot(slot => bytes = slot.Read(out observed), ReadLockWaitMilliseconds);
            return bytes;
        }

        public void Write(Action<Stream> serialize)
        {
            if (serialize == null) throw new ArgumentNullException(nameof(serialize));
            using (var document = new MemoryStream())
            {
                serialize(document);
                if (document.Length > maximumBytes)
                    throw new InvalidDataException(fileName + " exceeds its XML byte limit.");
                int length = (int)document.Length;
                WithSlot(slot => observed = slot.Write(document.GetBuffer(), length, observed, saveCheckpoint));
            }
        }

        public void Delete()
        {
            WithSlot(slot =>
            {
                slot.Delete(observed);
                observed = null;
            });
        }

        private void WithSlot(Action<ConfinedFile.EditableXmlSlot> use, int waitMilliseconds = 0)
        {
            using (var mutex = new Mutex(false, mutexName))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(waitMilliseconds); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new IOException("Another IE Mod instance is accessing preferences. Try again shortly.");
                try
                {
                    using (var slot = new ConfinedFile.EditableXmlSlot(root, fileName, rootIdentity, maximumBytes))
                        use(slot);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
