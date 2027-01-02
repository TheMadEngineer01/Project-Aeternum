using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    public static partial class TimeFeatures
    {
        internal static WatcherTuning.SpeedOptions Speeds;

        private static bool ProtectClock(TimeController clock)
        {
            return !Active || !clock || !GameState.Instance || !InGameHUD.Instance ||
                !GameState.IsInGameSession || GameState.IsLoading || GameState.Instance.CurrentMap == null ||
                Cutscene.CutsceneActive || GameState.IsCutsceneOrConversationRunning() ||
                GameState.CurrentSceneIsTransitionScene() || (FadeManager.Instance && FadeManager.Instance.IsFadeActive()) ||
                IsOwnedExtreme(clock);
        }

        private static float TravelRate(float nativeRate)
        {
            if (multiplier == 1f && Speeds.Fast == 0 && Speeds.Slow == 0) return nativeRate;
            var clock = TimeController.Instance;
            if (ProtectClock(clock) || GameState.InCombat) return nativeRate;
            return WatcherSpeedPolicy.TravelRate(nativeRate,clock.NormalTime,clock.FastTime,clock.SlowTime,
                multiplier,Speeds.Fast,Speeds.Slow,false);
        }

        private static float CombatRate(float nativeRate)
        {
            if (Speeds.Combat == 0) return nativeRate;
            var clock = TimeController.Instance;
            if (ProtectClock(clock) || !GameState.InCombat) return nativeRate;
            return WatcherSpeedPolicy.CombatRate(nativeRate,clock.NormalTime,Speeds.Combat,false);
        }

        private static string[] Labels(float[] choices)
        {
            return choices.Select(value => value == 0f ? Loc.Text("Game default") : value.ToString("0.##")+"×").ToArray();
        }

        internal static void DrawRates()
        {
            var settings = ModMain.Preferences;
            var options = settings.Tuning.Speed;
            var exploration = WatcherSpeedPolicy.Explore;
            int selected = Array.IndexOf(exploration,settings.ExplorationSpeed);
            var labels = Labels(exploration);
            if (selected < 0)
            {
                selected = labels.Length;
                labels = labels.Concat(new[]{ settings.ExplorationSpeed.ToString("0.##")+"×" }).ToArray();
            }
            ModMain.DrawChoice("Exploration speed",selected,labels,
                index => { if (index >= 0 && index < exploration.Length) ModMain.ConfigureExplorationSpeed(exploration[index]); },906);
            ModMain.DrawChoice("Fast mode in exploration",WatcherSpeedPolicy.Index(options.Fast,WatcherSpeedPolicy.Fast),
                Labels(WatcherSpeedPolicy.Fast),i => settings.Tuning.Speed.Fast = i,9291);
            ModMain.DrawChoice("Slow mode in exploration",WatcherSpeedPolicy.Index(options.Slow,WatcherSpeedPolicy.Slow),
                Labels(WatcherSpeedPolicy.Slow),i => settings.Tuning.Speed.Slow = i,9292);
            ModMain.DrawChoice("Real-time combat speed",WatcherSpeedPolicy.Index(options.Combat,WatcherSpeedPolicy.Combat),
                Labels(WatcherSpeedPolicy.Combat),i => settings.Tuning.Speed.Combat = i,9293);
            GUILayout.Label("Fast and slow presets replace the exploration multiplier in those modes. Historical Ctrl speeds take priority.");
            GUILayout.Label("Combat speed applies at normal speed only. Slow motion, tactical rounds, pause and scripted sequences follow the game.");
        }
    }
}
