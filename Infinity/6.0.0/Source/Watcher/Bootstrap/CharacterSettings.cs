using System;
using System.IO;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class CharacterSettings
    {
        public bool EnableCustomStats;
        public bool AutoApplyAfterLoad;
        public bool ImportAtStart, ImportAtRestore, ImportAtJoin, ImportAtSummon;
        public bool LiveSkills=true, ExactNames;
        public string ApprovedRules="", Campaign="";
        public CharacterStatFileFormat Format;
        public CharacterStatScope Scope;
        public string StatFilePath = "Custom/companionStats.json";

        public CharacterSettings Clone() { return (CharacterSettings)MemberwiseClone(); }
        public void Validate()
        {
            if (!Enum.IsDefined(typeof(CharacterStatFileFormat), Format) || !Enum.IsDefined(typeof(CharacterStatScope), Scope))
                throw new ArgumentOutOfRangeException("Unknown character stat file format or scope.");
            if (StatFilePath == null || StatFilePath.Length > 1024 || (EnableCustomStats && String.IsNullOrWhiteSpace(StatFilePath)))
                throw new ArgumentException("Select a character stat file relative to the mod folder.");
            if (!String.IsNullOrWhiteSpace(StatFilePath) && (Path.IsPathRooted(StatFilePath)
                || StatFilePath.IndexOf(':') >= 0 || StatFilePath.Replace('\\', '/').Split('/').Length > 20
                || Array.IndexOf(StatFilePath.Replace('\\', '/').Split('/'), "..") >= 0))
                throw new ArgumentException("The character stat file must stay inside the mod folder.");
        }

        internal void ValidateFileSelection()
        {
            // Preserve older preferences on load. Enforce the intended directories
            // when the user changes the path and when the feature opens the file.
            Validate();
            if (!String.IsNullOrWhiteSpace(StatFilePath))
                CharacterStatFile.ValidatePath(StatFilePath);
        }
    }
}
