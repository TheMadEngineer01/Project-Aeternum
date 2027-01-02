using System;
using System.IO;
using System.Xml.Serialization;
using System.Xml;
using NewIEMod.Core;
#if !BEPINEX
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    public sealed partial class Settings
#if !BEPINEX
        : UnityModManager.ModSettings
#endif
    {
        private const int MaximumDocumentCharacters = 4194304;
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Settings));
#if BEPINEX
        private const int MaximumDocumentBytes = MaximumDocumentCharacters * 4 + 4;
        private const string FileName = "Settings.xml";
        private EditableXmlFile persisted;
        internal bool ReadFromFile;
        public bool RememberActivation;
        public WatcherShortcutLibrary ShortcutLibrary = new WatcherShortcutLibrary();
#endif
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
        public string LocalizationLanguage;
#if BEPINEX
        public ToolkitSettings Toolkit = new ToolkitSettings();
        public StrongholdSettings Stronghold = new StrongholdSettings();
        public PartyFeatureSettings PartyFeatures = new PartyFeatureSettings();
        public bool AutoDetectTraps, ExtendAreaLoot, ExtendLootReach;
        public bool CleanSales;
        public bool KeepUniques = true;
        public bool CompactMenu;
        public int HudSizing, TalkSizing, BagIconSizing;
        public int PinnedPages;
        public WatcherTuning Tuning = WatcherTuning.Defaults;
        public WatcherSaveOptions SaveManagement = new WatcherSaveOptions();
        public string[] FavoriteEffects = Array.Empty<string>();
        public bool ShowRequirements, ShowConsequences;
        public LootRecoverySettings Recovery = new LootRecoverySettings();
        public LootPreferences ContainerLoot = new LootPreferences();
        public PartyRecovery PartyRules = new PartyRecovery();
        public FigurinePreferences FigurineRules = new FigurinePreferences();
        public EquipmentPreferences EquipmentRules = new EquipmentPreferences();
        public int HudBeforeClean = -1;
        public ExplorationKeys WalkKeys = new ExplorationKeys();
#endif

        // An absent group identifies a pre-0.9 file. A saved Native selection remains Native.
        public void MigrateLegacyUtilities(string settingsPath)
        {
            string path = Path.GetFullPath(settingsPath);
            ApplyLegacyUtilities(ReadSettingsDocument(Path.GetDirectoryName(path), Path.GetFileName(path)));
        }

        private void ApplyLegacyUtilities(XmlDocument document)
        {
            if (LegacyUtility == null) LegacyUtility = new LegacyUtilitySettings();
            if (document != null && document.DocumentElement.SelectSingleNode("LegacyUtility") == null)
                LegacyUtility.CirclePalette = BlueFriendlyCircles ? CirclePaletteMode.ModernBlue : CirclePaletteMode.Native;
            LegacyUtility.Validate();
            BlueFriendlyCircles = LegacyUtility.CirclePalette == CirclePaletteMode.ModernBlue;
        }

        private static XmlDocument ReadSettingsDocument(string root, string fileName)
        {
            Stream stream;
            try { stream = ConfinedFile.OpenRead(root, fileName); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }

            using (stream) return ReadSettingsDocument(stream);
        }

        private static XmlDocument ReadSettingsDocument(Stream stream)
        {
            var options = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumDocumentCharacters
            };
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(stream, options))
                document.Load(reader);
            return document;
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
        partial void RememberInterface();
        internal void CaptureInterfaceDefaults() { RememberInterface(); }
        internal static Settings Read(string root)
        {
            var file = new EditableXmlFile(root, FileName, MaximumDocumentBytes);
            byte[] bytes = file.Read();
            if (bytes == null) { var fresh = new Settings { persisted = file }; fresh.RememberInterface(); return fresh; }
            XmlDocument document;
            using (var stream = new MemoryStream(bytes, false))
                document = ReadSettingsDocument(stream);
            Settings settings;
            using (var reader = new XmlNodeReader(document))
                settings = (Settings)Serializer.Deserialize(reader);
            if (settings == null) throw new InvalidOperationException("The settings document contains no preferences.");
            settings.persisted = file;
            settings.ApplyLegacyUtilities(document);
            settings.ReadFromFile = true;
            settings.RememberInterface();
            return settings;
        }

        internal void Write(string root)
        {
            if (persisted == null) persisted = new EditableXmlFile(root, FileName, MaximumDocumentBytes);
            persisted.CheckRoot(root);
            persisted.Write(stream => Serializer.Serialize(stream, this));
            RememberInterface();
        }

        internal void DeleteForReset(string root, Settings replacement)
        {
            if (persisted == null) persisted = new EditableXmlFile(root, FileName, MaximumDocumentBytes);
            persisted.CheckRoot(root);
            persisted.Delete();
            replacement.persisted = persisted;
        }
#else
        public override void Save(UnityModManager.ModEntry entry) { Save(this, entry); }
#endif
    }
}
