using System;
using System.IO;
using System.Xml.Serialization;
using System.Xml;
#if BEPINEX
using NewIEMod.Core;
#else
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    public sealed class Settings
#if !BEPINEX
        : UnityModManager.ModSettings
#endif
    {
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Settings));
        public bool AlwaysShowCircles;
        public bool BackgroundAudio;
        public bool BlueFriendlyCircles;
        public bool HideCapes;
        public bool WalkOutsideCombat;
        public bool FastScouting;
        public bool SuppressCameraShake;
        public bool ExtendedCameraZoom;
        public TransitionAutosavePolicy TransitionAutosave;
        public float ExplorationSpeed = 1f;
        public ShortcutSettings Shortcuts = new ShortcutSettings();
        public UISettings UI = new UISettings();
        public InventorySettings Inventory = new InventorySettings();
        public LegacyUtilitySettings LegacyUtility = new LegacyUtilitySettings();
        public CharacterSettings Characters = new CharacterSettings();
        public DispositionSettings Disposition = new DispositionSettings();
        public ProgressionSettings Progression = new ProgressionSettings();
        public SpellSettings Spells = new SpellSettings();
        public AbilitySettings Abilities = new AbilitySettings();
        public WizardSettings Wizard = new WizardSettings();
        public CombatSettings Combat = new CombatSettings();
        public ScoutingSettings Scouting = new ScoutingSettings();
        public AbilityUseSettings AbilityUse = new AbilityUseSettings();
        public ConsoleSettings Console = new ConsoleSettings();
        public GameplayToolsSettings GameplayTools = new GameplayToolsSettings();

        // An absent group identifies a pre-0.9 file. A saved Native selection remains Native.
        public void MigrateLegacyUtilities(string settingsPath)
        {
            if (LegacyUtility == null) LegacyUtility = new LegacyUtilitySettings();
            if (File.Exists(settingsPath))
            {
                var document = new XmlDocument { XmlResolver = null };
                using (var reader = XmlReader.Create(settingsPath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                    document.Load(reader);
                if (document.DocumentElement != null && document.DocumentElement.SelectSingleNode("LegacyUtility") == null)
                    LegacyUtility.CirclePalette = BlueFriendlyCircles ? CirclePaletteMode.ModernBlue : CirclePaletteMode.Native;
            }
            LegacyUtility.Validate();
            BlueFriendlyCircles = LegacyUtility.CirclePalette == CirclePaletteMode.ModernBlue;
        }
        public Settings Clone()
        {
            using (var stream = new MemoryStream())
            {
                Serializer.Serialize(stream, this);
                stream.Position = 0;
                return (Settings)Serializer.Deserialize(stream);
            }
        }
#if BEPINEX
        internal static Settings Read(string root)
        {
            string path = GetSettingsPath(root);
            if (!File.Exists(path)) return new Settings();
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4194304 };
            using (var reader = XmlReader.Create(path, options))
                return (Settings)Serializer.Deserialize(reader);
        }

        internal void Write(string root)
        {
            string path = GetSettingsPath(root);
            string temporary = Compatibility.ResolveFile(root, ".settings-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    Serializer.Serialize(stream, this);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (created && File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static string GetSettingsPath(string root)
        {
            string path = Compatibility.ResolveFile(root, "Settings.xml");
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0
                || (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0))
                throw new InvalidOperationException("The mod settings directory or file is a filesystem link.");
            return path;
        }
#else
        public override void Save(UnityModManager.ModEntry entry) { Save(this, entry); }
#endif
    }
}
