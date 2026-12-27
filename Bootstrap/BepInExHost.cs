using System;
using System.IO;
using BepInEx;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    [BepInPlugin(ModMain.OwnerId, "IE Mod: Definitive Edition — The Watcher's Toolkit", BepInExHost.PluginVersion)]
    [BepInProcess("PillarsOfEternity.exe")]
    public sealed class BepInExHost : BaseUnityPlugin
    {
        internal const string PluginVersion = "5.1.0";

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
                string expected = Path.GetFullPath(Path.Combine(Paths.PluginPath, ModMain.OwnerId));
                string actual = Path.GetDirectoryName(typeof(BepInExHost).Assembly.Location);
                if (!String.Equals(Path.GetFullPath(actual ?? ""), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Install NewIEMod.dll in the NewIEMod.Diagnostics folder under BepInEx/plugins.");
                RejectLinkedDirectory(expected);
                RejectLinkedDirectory(Paths.PluginPath);
                RejectLinkedDirectory(Path.GetDirectoryName(Paths.PluginPath));
                if (!ModMain.LoadBepInEx(expected, message => Logger.LogInfo(message))) return;
                // Commit only when all three presentation components are ready.
                // Only the host that acquired this session may roll it back.
                try
                {
                    Loc.Initialize(expected, message => Logger.LogInfo(message));
                    options.InitializeLayout(expected);
                    options.InstallController();
                    HostSafetyLoad.Install(message => Logger.LogWarning(message));
                    Logger.LogInfo("IE Mod host ready. Gameplay patches are disabled until explicitly enabled.");
                    initialized = true;
                }
                finally
                {
                    if (!initialized)
                    {
                        try { ReleaseHost(false); }
                        catch (Exception cleanup) { Logger.LogError("IE Mod startup cleanup failed: " + ModMain.RefusalDiagnostic(cleanup)); }
                    }
                }
            }
            catch (Exception error)
            {
                Logger.LogError("IE Mod host initialization refused: " + ModMain.RefusalDiagnostic(error));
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
            HostSafetyLoad.DrawFeedback();
            if (ModMain.Active) ShortcutFeatures.DrawFeedback();
            if (ModMain.Active) WatcherDialogue.Overlay();
            if (ModMain.Active) CheatFeatures.DrawFeedback();
            if (BepInExOptions.CanShow) options.Draw(DrawOptions, DrawActions);
        }

        private void DrawActions()
        {
            try
            {
                bool active = ModMain.Active;
                string toggle = active ? "Disable IE Mod" : "Enable IE Mod";
                if (OptionsGui.StyledButton(toggle, toggle, toggle, WatcherTheme.Framed, GUILayout.ExpandHeight(true)))
                {
                    notice = ModMain.SetEnabled(!active)
                        ? (active ? "IE Mod disabled." : "IE Mod enabled.")
                        : "The change was refused. See the BepInEx log.";
                    options.Announce(notice);
                }

                GUILayout.Space(10);
                if (OptionsGui.StyledButton("Save preferences", "Save preferences", "Save preferences", WatcherTheme.Primary, GUILayout.ExpandHeight(true)))
                {
                    ModMain.SaveSettings();
                    notice = "Preferences saved.";
                    options.Announce(notice);
                }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                notice = Loc.Format("ui.could-not-apply-this-change-0", (object)(error.Message));
                options.Announce(notice);
                Logger.LogError(error);
                GUIUtility.ExitGUI();
            }
        }

        private void DrawOptions()
        {
            try
            {
                if (!String.IsNullOrEmpty(notice)) GUILayout.Label(Loc.Text(notice));
                ModMain.DrawSettings();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                notice = Loc.Format("ui.could-not-apply-this-change-0", (object)(error.Message));
                options.Announce(notice);
                Logger.LogError(error);
                GUIUtility.ExitGUI();
            }
        }

        private void OnApplicationQuit()
        {
            if (!initialized) return;
            // The native HUD can outlive the global input object during a direct in-world quit.
            ReleaseHost(HotkeyShutdownFeatures.Active && (!BepInExOptions.TitleScreen || InGameHUD.Instance));
        }

        private void ReleaseHost(bool keepHotkeyGuard)
        {
            initialized = false;
            try { HostSafetyLoad.Shutdown(); }
            catch (Exception error) { Logger.LogError("IE Mod save safety shutdown failed: " + ModMain.RefusalDiagnostic(error)); }
            try { options.Shutdown(); }
            catch (Exception error) { Logger.LogError("IE Mod input shutdown failed: " + ModMain.RefusalDiagnostic(error)); }
            try
            {
                if (!ModMain.Unload(keepHotkeyGuard))
                    Logger.LogError("IE Mod refused complete shutdown.");
                else if (keepHotkeyGuard)
                    Logger.LogInfo("IE Mod host shutdown completed. The HUD guard stays in memory through native scene destruction.");
                else
                    Logger.LogInfo("IE Mod host shutdown completed.");
            }
            catch (Exception error)
            {
                Logger.LogError("IE Mod host shutdown failed: " + ModMain.RefusalDiagnostic(error));
            }
            finally
            {
                Loc.ReleasePresentation();
            }
        }

        private void OnDestroy() { if (initialized) ReleaseHost(false); }
    }
}
