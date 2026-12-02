using System;
using UnityEngine;
#if !BEPINEX
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    public enum ConsoleAvailabilityMode { GameDefault = 0, OriginalBlues = 1 }
    public enum IRoll20sAchievementPolicy { GameDefault = 0, PreserveEligibility = 1 }

    [Serializable]
    public sealed class CheatKeySettings
    {
        public KeyBinding Teleport = new KeyBinding();
        public KeyBinding Damage = new KeyBinding();
        public KeyBinding Restore = new KeyBinding();
        public KeyBinding AdvanceTime = new KeyBinding();
        public KeyBinding Unlock = new KeyBinding();
        public KeyBinding Replenish = new KeyBinding();
        public KeyBinding[] Bindings() { return new[] { Teleport, Damage, Restore, AdvanceTime, Unlock, Replenish }; }
        public void Validate()
        {
            foreach (var binding in Bindings())
                if (binding == null || !Enum.IsDefined(typeof(KeyCode), binding.keyCode) || binding.modifiers > 7)
                    throw new InvalidOperationException("Invalid cheat key or modifiers.");
        }
        public CheatKeySettings Clone()
        {
            Validate(); var result = new CheatKeySettings(); var source = Bindings(); var destination = result.Bindings();
            for (int index = 0; index < source.Length; index++) destination[index].Change(source[index].keyCode, source[index].modifiers);
            return result;
        }
        public static CheatKeySettings Historical()
        {
            var result = new CheatKeySettings(); var keys = new[] { KeyCode.J, KeyCode.Y, KeyCode.R, KeyCode.T, KeyCode.L, KeyCode.S };
            var bindings = result.Bindings();
            for (int index = 0; index < keys.Length; index++) bindings[index].Change(keys[index], 1);
            return result;
        }
    }

    [Serializable]
    public sealed class ConsoleSettings
    {
        public ConsoleAvailabilityMode Availability = ConsoleAvailabilityMode.GameDefault;
        public IRoll20sAchievementPolicy IRoll20sAchievements = IRoll20sAchievementPolicy.GameDefault;
        public bool AdvanceStrongholdTimeWithCommands;
        public bool CheatKeysEnabled;
        public CheatKeySettings CheatKeys = new CheatKeySettings();
        public void Validate()
        {
            if (!Enum.IsDefined(typeof(ConsoleAvailabilityMode), Availability)
                || !Enum.IsDefined(typeof(IRoll20sAchievementPolicy), IRoll20sAchievements) || CheatKeys == null)
                throw new InvalidOperationException("Invalid console policy.");
            CheatKeys.Validate();
        }
        public ConsoleSettings Clone()
        {
            Validate(); return new ConsoleSettings { Availability = Availability, IRoll20sAchievements = IRoll20sAchievements,
                AdvanceStrongholdTimeWithCommands = AdvanceStrongholdTimeWithCommands, CheatKeysEnabled = CheatKeysEnabled,
                CheatKeys = CheatKeys.Clone() };
        }
    }
}
