using System;
using System.IO;
using BepInEx;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    [BepInPlugin(ModMain.OwnerId, "New IE Mod — Definitive Edition", BepInExHost.PluginVersion)]
    [BepInProcess("PillarsOfEternity.exe")]
    public sealed class BepInExHost : BaseUnityPlugin
    {
        internal const string PluginVersion = "2.0.1";

        private readonly BepInExOptions options = new BepInExOptions();
        private bool initialized;
        private bool initializationAttempted;
        private string notice;

        private void Update()
        {
            if (!initializationAttempted && BepInExOptions.TitleScreen)
                InitializeAtTitle();
            if (!initialized) return;

            Loc.Refresh(ModMain.LocalizationLanguage);
            options.Update();
            if (!ModMain.Active) return;
            try { ModMain.Tick(); }
            catch (Exception error) { ModMain.FeatureError("update", error); }
        }

        private void InitializeAtTitle()
        {
            initializationAttempted = true;
            try
            {
                string expected = Compatibility.ResolveFile(Paths.PluginPath, ModMain.OwnerId);
                string actual = Path.GetDirectoryName(typeof(BepInExHost).Assembly.Location);
                if (!String.Equals(Path.GetFullPath(actual ?? ""), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Install NewIEMod.dll in the NewIEMod.Diagnostics folder under BepInEx/plugins.");
                RejectLinkedDirectory(expected);
                RejectLinkedDirectory(Paths.PluginPath);
                RejectLinkedDirectory(Path.GetDirectoryName(Paths.PluginPath));
                initialized = ModMain.LoadBepInEx(expected, message => Logger.LogInfo(message));
                if (initialized)
                {
                    Loc.Initialize(expected, message => Logger.LogInfo(message));
                    options.InitializeLayout(expected);
                    try { options.InstallController(); }
                    catch (Exception error) { Logger.LogError("IE Mod title controller support unavailable: " + error); }
                    Logger.LogInfo("IE Mod host ready. Gameplay patches are disabled until explicitly enabled.");
                }
            }
            catch (Exception error)
            {
                Logger.LogError("IE Mod host initialization refused: " + error);
            }
        }

        private static void RejectLinkedDirectory(string path)
        {
            if (String.IsNullOrEmpty(path) || !Directory.Exists(path))
                throw new DirectoryNotFoundException("The plugin installation is incomplete.");
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("The plugin directory is a filesystem link: " + path);
        }

        private void OnGUI()
        {
            if (!initialized) return;
            Loc.Draw(DrawHost);
        }

        private void DrawHost()
        {
            if (ModMain.Active) ShortcutFeatures.DrawFeedback();
            if (ModMain.Active) CheatFeatures.DrawFeedback();
            if (BepInExOptions.CanShow) options.Draw(DrawOptions);
        }

        private void DrawOptions()
        {
            try
            {
                bool active = ModMain.Active;
                if (OptionsGui.Button(active ? "Disable IE Mod" : "Enable IE Mod"))
                {
                    notice = ModMain.SetEnabled(!active)
                        ? (active ? "IE Mod disabled." : "IE Mod enabled.")
                        : "The change was refused. See the BepInEx log.";
                }

                if (OptionsGui.Button("Save preferences"))
                {
                    ModMain.SaveSettings();
                    notice = "Preferences saved.";
                }
                if (!String.IsNullOrEmpty(notice)) GUILayout.Label(Loc.Text(notice));
                ModMain.DrawSettings();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                notice = Loc.Format("ui.could-not-apply-this-change-0", (object)(error.Message));
                Logger.LogError(error);
                GUIUtility.ExitGUI();
            }
        }

        private void OnApplicationQuit()
        {
            if (!initialized) return;
            try
            {
                // The native HUD can outlive the global input object during a direct in-world quit.
                bool keepHotkeyGuard = HotkeyShutdownFeatures.Active && (!BepInExOptions.TitleScreen || InGameHUD.Instance);
                if (!ModMain.Unload(keepHotkeyGuard))
                    Logger.LogError("IE Mod refused complete shutdown.");
                else if (keepHotkeyGuard)
                    Logger.LogInfo("IE Mod host shutdown completed. The HUD guard stays in memory through native scene destruction.");
                else
                    Logger.LogInfo("IE Mod host shutdown completed.");
            }
            catch (Exception error)
            {
                Logger.LogError("IE Mod host shutdown failed: " + error);
            }
            finally
            {
                initialized = false;
                options.Shutdown();
            }
        }

        private void OnDestroy() { options.Shutdown(); Loc.ReleasePresentation(); }
    }
}
