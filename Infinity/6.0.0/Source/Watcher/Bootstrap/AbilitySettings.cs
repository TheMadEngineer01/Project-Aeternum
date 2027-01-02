using System;
using System.IO;
using NewIEMod.Core;

namespace NewIEMod
{
    public enum AbilityModsFormat { RewriteJson, LegacyAttackXml }

    [Serializable]
    public sealed class AbilitySettings
    {
        public AbilityToolbarGrouping ToolbarGrouping;
        public bool ChanterCombatStartMaxPhrases;
        public bool EnableAbilityMods;
        public int InfinityVeil;
        internal bool VeilEnabled { get { return InfinityVeil != 0; } }
        public bool MindWavePreview;
        public AbilityModsFormat AbilityModsFormat;
        public string AbilityModsFile = "Custom/abilityMods.json";
        public string AttackPrefabDataFile = AttackPrefabFile.DefaultRelativePath;
        internal bool UsesLegacyAttackXml { get { return AbilityModsFormat == AbilityModsFormat.LegacyAttackXml; } }
        internal string SelectedDataFile
        {
            get { return UsesLegacyAttackXml ? AttackPrefabDataFile : AbilityModsFile; }
            set { if (UsesLegacyAttackXml) AttackPrefabDataFile = value; else AbilityModsFile = value; }
        }

        public AbilitySettings Clone() { return (AbilitySettings)MemberwiseClone(); }
        public void Validate()
        {
            if (!Enum.IsDefined(typeof(AbilityToolbarGrouping), ToolbarGrouping)) throw new ArgumentOutOfRangeException("ToolbarGrouping");
            if (!Enum.IsDefined(typeof(AbilityModsFormat), AbilityModsFormat)) throw new ArgumentOutOfRangeException(nameof(AbilityModsFormat));
            if (InfinityVeil < 0 || InfinityVeil > 2) throw new ArgumentOutOfRangeException("InfinityVeil");
            if (VeilEnabled && EnableAbilityMods && UsesLegacyAttackXml)
                throw new ArgumentException("Return Arcane Veil to Native before enabling attack XML.");
            ValidatePath(AbilityModsFile);
            ValidatePath(AttackPrefabDataFile);
        }

        private static void ValidatePath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length > 1024 || Path.IsPathRooted(path) || path.IndexOf(':') >= 0)
                throw new ArgumentException("Choose an ability file inside the mod folder.");
            var parts = path.Replace('\\', '/').Split('/');
            if (parts.Length > 20 || Array.IndexOf(parts, "..") >= 0)
                throw new ArgumentException("Choose an ability file inside the mod folder.");
        }
    }
}
