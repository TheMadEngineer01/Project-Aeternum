using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class ProgressionFeatures
    {
        public const string ExperienceOwner = "NewIEMod.Progression.Experience";
        public const string AdventurerOwner = "NewIEMod.Progression.Adventurers";
        private static OwnedPatchSet experience, adventurers;
        private static ProgressionSettings current = new ProgressionSettings();
        private static MethodInfo forLevel, forNextLevel, nativeMaximumLevel, nativeBasedOnXp, nativeMaximumXp, nativeLevelAvailable;
        private static FieldInfo nativeAdventurerLimit;
        private static bool initialized;
        private static readonly Dictionary<int, int> levelCalls = new Dictionary<int, int> {
            {100664451, 1}, {100664456, 1}, {100664722, 2}, {100665215, 2}, {100669554, 2},
            {100672696, 1}, {100672866, 1}, {100672867, 2} };
        private static readonly Dictionary<int, int> nextCalls = new Dictionary<int, int> {
            {100664724, 1}, {100664725, 1}, {100664729, 1} };
        private sealed class ConsumerRead
        {
            internal readonly int NativeToken, Count;
            internal readonly string Adapter;
            internal ConsumerRead(int token, int count, string adapter) { NativeToken = token; Count = count; Adapter = adapter; }
        }
        // These native level helpers are also small enough to inline. Guard their callers explicitly,
        // including already-warmed portrait, creation and CharacterStats.Update code.
        private static readonly Dictionary<int, ConsumerRead> helperCalls = new Dictionary<int, ConsumerRead> {
            {100664341,new ConsumerRead(100664722,1,"ReadMaximumXp")},
            {100664456,new ConsumerRead(100664725,1,"ReadBasedOnXp")},
            {100664588,new ConsumerRead(100664724,2,"ReadMaximumLevel")},
            {100664723,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100664726,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100665215,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100668571,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100669370,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100669372,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100669374,new ConsumerRead(100664724,4,"ReadMaximumLevel")},
            {100669583,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100669591,new ConsumerRead(100664724,1,"ReadMaximumLevel")},
            {100664727,new ConsumerRead(100664726,1,"ReadLevelAvailable")},
            {100664729,new ConsumerRead(100664726,1,"ReadLevelAvailable")},
            {100668535,new ConsumerRead(100664726,1,"ReadLevelAvailable")}
        };
        public static bool ExperienceActive { get { return experience != null && experience.Active; } }
        public static bool AdventurersActive { get { return adventurers != null && adventurers.Active; } }
        public static ProgressionSettings Current { get { return current.Clone(); } }

        public static void Initialize(string modPath)
        {
            if (ExperienceActive || AdventurersActive) throw new InvalidOperationException("Progression owners must be disabled before initialization.");
            forLevel = Method(100664806); forNextLevel = Method(100664805);
            nativeMaximumLevel = Method(100664724); nativeBasedOnXp = Method(100664725);
            nativeMaximumXp = Method(100664722); nativeLevelAvailable = Method(100664726);
            nativeAdventurerLimit = typeof(PartyMemberAI).GetField("MaxAdventurers", BindingFlags.Static | BindingFlags.Public);
            if (nativeAdventurerLimit == null || nativeAdventurerLimit.MetadataToken != Compatibility.RuntimeToken(nativeAdventurerLimit.Module, 67108931)
                || nativeAdventurerLimit.FieldType != typeof(int) || !nativeAdventurerLimit.IsInitOnly)
                throw new InvalidOperationException("Unsupported adventurer-limit field.");
            var xpBindings = new List<PatchBinding> {
                new PatchBinding(forLevel, postfix: Patch("LevelThreshold")),
                new PatchBinding(forNextLevel, postfix: Patch("NextLevelThreshold")) };
            foreach (int token in levelCalls.Keys.Concat(nextCalls.Keys).Concat(helperCalls.Keys).Distinct())
                xpBindings.Add(new PatchBinding(Method(token), transpiler: Patch("ReplaceThresholdCalls")));
            experience = new OwnedPatchSet(ExperienceOwner, xpBindings.ToArray());
            adventurers = new OwnedPatchSet(AdventurerOwner,
                new PatchBinding(Method(100671110), transpiler: Patch("ReplaceAdventurerRead")),
                new PatchBinding(Method(100671113), transpiler: Patch("ReplaceAdventurerRead")));
            current = new ProgressionSettings(); initialized = true;
        }
        public static void Apply(ProgressionSettings value, bool active)
        {
            if (!initialized) throw new InvalidOperationException("Progression owners have not been initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            var previous = current; current = active ? value.Clone() : new ProgressionSettings();
            try { Install(current); }
            catch (Exception transition)
            {
                current = previous;
                try { Install(previous); }
                catch (Exception rollback) { throw new AggregateException("Progression transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        private static void Install(ProgressionSettings value)
        {
            if (value.ExperienceMode == XpProgressionMode.GameDefault) experience.Disable(); else experience.Enable();
            if (value.AdventurerLimit == AdventurerLimitPreset.GameDefault) adventurers.Disable(); else adventurers.Enable();
        }
        public static void Disable() { if (initialized) Apply(new ProgressionSettings(), false); }
        private static void LevelThreshold(int level, ref int __result)
        { if (current.ExperienceMode != XpProgressionMode.GameDefault) __result = ProgressionPolicy.ExperienceForLevel(current.ExperienceMode, level); }
        private static void NextLevelThreshold(int currentLevel, ref int __result)
        { if (current.ExperienceMode != XpProgressionMode.GameDefault) __result = ProgressionPolicy.ExperienceForNextLevel(current.ExperienceMode, currentLevel); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadLevelThreshold(int level)
        {
            return current.ExperienceMode == XpProgressionMode.GameDefault
                ? CharacterStats.ExperienceNeededForLevel(level) : ProgressionPolicy.ExperienceForLevel(current.ExperienceMode, level);
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadNextLevelThreshold(int level)
        {
            return current.ExperienceMode == XpProgressionMode.GameDefault
                ? CharacterStats.ExperienceNeededForNextLevel(level) : ProgressionPolicy.ExperienceForNextLevel(current.ExperienceMode, level);
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadAdventurerLimit()
        { return ProgressionPolicy.AdventurerLimit(current.AdventurerLimit, PartyMemberAI.MaxAdventurers); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadMaximumLevel(CharacterStats stats)
        { return (int)InvokeNativeHelper(nativeMaximumLevel, stats); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadBasedOnXp(CharacterStats stats)
        { return (int)InvokeNativeHelper(nativeBasedOnXp, stats); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadMaximumXp(CharacterStats stats)
        { return (int)InvokeNativeHelper(nativeMaximumXp, stats); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool ReadLevelAvailable(CharacterStats stats)
        { return (bool)InvokeNativeHelper(nativeLevelAvailable, stats); }
        private static object InvokeNativeHelper(MethodInfo method, CharacterStats stats)
        {
            // Reflection dispatch cannot inline the unmodified method definition into this adapter.
            // Dispatch through the actual patched native helper also retains other owners' patches.
            if (ReferenceEquals(stats, null)) throw new NullReferenceException();
            try { return method.Invoke(stats, null); }
            catch (TargetInvocationException error)
            {
                if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
        private static IEnumerable<CodeInstruction> ReplaceThresholdCalls(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList(); int expected; bool declared = false;
            int token = Compatibility.BaselineToken(__originalMethod.Module, __originalMethod.MetadataToken);
            if (levelCalls.TryGetValue(token, out expected))
            {
                ReplaceCalls(code, forLevel, Patch("ReadLevelThreshold"), expected, __originalMethod);
                declared = true;
            }
            if (nextCalls.TryGetValue(token, out expected))
            {
                ReplaceCalls(code, forNextLevel, Patch("ReadNextLevelThreshold"), expected, __originalMethod);
                declared = true;
            }
            ConsumerRead helper;
            if (helperCalls.TryGetValue(token, out helper))
            {
                ReplaceCalls(code, Method(helper.NativeToken), Patch(helper.Adapter), helper.Count, __originalMethod);
                declared = true;
            }
            if (!declared) throw new InvalidOperationException("Undeclared XP consumer.");
            return code;
        }
        private static void ReplaceCalls(List<CodeInstruction> code, MethodInfo native, MethodInfo adapter, int expected, MethodBase consumer)
        {
            var reads = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, native)).ToArray();
            if (reads.Length != expected) throw new InvalidOperationException("Unsupported XP call topology: " + consumer.Name);
            foreach (var read in reads) { read.opcode = OpCodes.Call; read.operand = adapter; }
        }
        private static IEnumerable<CodeInstruction> ReplaceAdventurerRead(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var reads = code.Where(item => item.opcode == OpCodes.Ldsfld && Equals(item.operand, nativeAdventurerLimit)).ToArray();
            if (reads.Length != 1) throw new InvalidOperationException("Unsupported adventurer-limit read topology.");
            reads[0].opcode = OpCodes.Call; reads[0].operand = Patch("ReadAdventurerLimit");
            return code;
        }
        public static void DrawUI(Action<ProgressionSettings> configure)
        {
            if (configure == null) throw new ArgumentNullException("configure");
            var draft = ModMain.Preferences.Progression.Clone();
            ModMain.DrawChoice("XP required to level", (int)draft.ExperienceMode,
                new[] { "Game default", "25% higher thresholds", "33% higher thresholds (Blues)", "50% higher thresholds",
                    "Original square progression", "Rewrite Squared / twice native thresholds" }, choice => {
                        var selected = ModMain.Preferences.Progression.Clone(); selected.ExperienceMode = (XpProgressionMode)choice; configure(selected);
                    }, 1101);
            var presets = new[] { AdventurerLimitPreset.GameDefault, AdventurerLimitPreset.Sixteen, AdventurerLimitPreset.TwentyFour,
                AdventurerLimitPreset.ThirtyTwo, AdventurerLimitPreset.OneHundredTwentyEight };
            ModMain.DrawChoice("Maximum hired adventurers", Array.IndexOf(presets, draft.AdventurerLimit),
                new[] { "Game default (8)", "16 adventurers", "24 adventurers", "32 adventurers", "128 adventurers" }, choice => {
                    if (choice < 0 || choice >= presets.Length) return;
                    var selected = ModMain.Preferences.Progression.Clone(); selected.AdventurerLimit = presets[choice]; configure(selected);
                }, 1102);
            GUILayout.Label("Changes XP thresholds, including native level checks and character creation. Quest and enemy XP awards remain native.");
            GUILayout.Label("Original square: (level - 1) squared x 1000. Rewrite's Squared option uses (level - 1) x level x 1000; both remain selectable.");
            GUILayout.Label("Selecting a table does not directly rewrite stored XP or levels. Native character creation and restore/scaling can use the selected thresholds, including scaled non-mobile NPCs.");
            GUILayout.Label("Future level eligibility and the native XP cap follow this table. Changing back can make future XP awards apply a lower native cap.");
            GUILayout.Label("The hireling limit counts active and stored adventurers. Lowering it blocks further hiring while over the limit; existing hires remain in your save.");
            GUILayout.Label("Disabling restores native thresholds and hiring rules. Levels and hires deliberately acquired while enabled remain saved.");
        }

        private sealed class Contract
        {
            internal readonly string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100664805,new Contract("CharacterStats","ExperienceNeededForNextLevel","73552B38E80FCA11465607A8FCAEF8B7848D9C8383D5B470C5C9EF994D718991")},
            {100664806,new Contract("CharacterStats","ExperienceNeededForLevel","719113146BDA422B9820E58CA4CF4CDAFD4B63F8868FEF3270E276CD77E1E52F")},
            {100664451,new Contract("CharacterStats","Start","CD44BF6BA9A81058685E11D0FB444B0C53E9A4F0E92C2131C1D9C86CE817F780")},
            {100664456,new Contract("CharacterStats","Restored","81FD6350501F5876E3E11B4EB9FEE93FFB5FA296D7947277A3D46E24BF483942")},
            {100664722,new Contract("CharacterStats","GetMaxExperienceObtainable","4FAD5650783EE03203F5E01203CD1BD836ACCBCD3479A0C4E23F869E51F76F02")},
            {100664724,new Contract("CharacterStats","GetMaxLevelCanLevelUpTo","F62411220C83C1C438E91E8FEF720A907CEBDA682FAA758A1532C7B3C1749D7C")},
            {100664725,new Contract("CharacterStats","GetLevelBasedOnExperience","BE8530716FA90F06DA2857433CF89DCC9BDEA55F40C542627A097C86D655B325")},
            {100664729,new Contract("CharacterStats","LevelUpToMaxPossibleLevel","069098C65F8FAE692D6D6935A158799DE77C79B6A0FD2862E452D399CFCBC408")},
            {100665215,new Contract("PresetProgression","HandlePresetProgression","6778F98C2C0F4F0F88DB202230DDFC804F0924908449372990DB63EEB53C9809")},
            {100669554,new Contract("UICharacterSheetContentManager","LoadCharacter","96AC33429C31D194E3314E2FBE104AF7C86B980F30C6E3E82A95A768D6381662")},
            {100672696,new Contract("Scripts","AddExperienceToLevel","5014EE85549326CF7FDFA180E3C38E51DED4133F3F07CEEF284505FADE421BE9")},
            {100672866,new Contract("Scripts","OpenCharacterCreation","FAE7B312436CFC680559E2BCE11EA777AF8636B3A8D2C17B83004D0947D37120")},
            {100672867,new Contract("Scripts","OpenCharacterCreationNewCompanion","D62174D1A7BB5D355CF43A6A779C26623A067722C83E6F36465AC20ABEB9EF46")},
            {100671110,new Contract("UIStoreRecruitRow","OnChildClick","638256925CA31D24912E0F5225DE93774C6B51602E6208A16CDEDB297E290F40")},
            {100671113,new Contract("UIStoreRecruitRow","SpaceToHire","F9058C5FBB9FD60F262B03F9E5AA3E1B9603DDA60963C7F373984D65CD2111A3")},
            {100664341,new Contract("CharacterStats","set_Experience","A4BC21FE520798E446F6A213BC95A655D36E2B9DCBAE910E81933A2D9C942232")},
            {100664588,new Contract("CharacterStats","Update","14879AB76324E3B904FC117EE4245D393929EB6E0BAF49A330C0B8BEE055C66A")},
            {100664723,new Contract("CharacterStats","AddExperience","572FD8E5CCDBE615232E8D6E8686251BE84184D637276C42BC656CD484408C2A")},
            {100664726,new Contract("CharacterStats","LevelUpAvailable","6036DBE2B8B3175BF3AB97719FB6C1C5A821374328092803721623C838E12BED")},
            {100668571,new Contract("UIPartyPortraitIcon","OnLevelUpClick","C36A12A23404EBE9B3A41F6EE222B1E557F2CAD0FFEFD61ECC9C8269CB2971D2")},
            {100669370,new Contract("UICharacterCreationManager","OnSpellPerEncounterLevelUpDialogConfirmed","B1FA1F7162887291DF51F3A1A0A623E118180F71AD7F660F5A8F245C095B365F")},
            {100669372,new Contract("UICharacterCreationManager","HandleCharacterCreationComplete","5A8A57EFD4124550B9C60CFA02B9D78D25C229085B2ABD2A73C60CFD7EA17E4B")},
            {100669374,new Contract("UICharacterCreationManager","HandleDoneVisibility","7C2825DDFA81906D81B13CE8A82D30F0EB917D684BF0230509FB6CCE52A0FD27")},
            {100669583,new Contract("UICharacterSheetManager","OnLevelUp","FDEFE7511B55612F02368C5843C0D572C850138B1A26D33BA45D489B9F54463F")},
            {100669591,new Contract("UICharacterSheetManager","LoadCharacter","B9E6570ABBCA928F8872D937720C994A84A7D711D41FCA0DC88C0A16B614EE1F")},
            {100664727,new Contract("CharacterStats","LevelUpSingleLevel","40FB796124864AEF443FF6CAA83B4BC296C5AF5480A8D058CCE3D2426E6F6530")},
            {100668535,new Contract("UIPartyPortrait","UpdateLevelTalkGrid","BAC3031D1E9DE5C358DD10385DBFCFB4630A81D14C11B245EFE6CAA1FC3B6EF1")}
        };
        private static MethodInfo Patch(string name)
        { return typeof(ProgressionFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Method(int token)
        {
            Contract expected; if (!contracts.TryGetValue(token, out expected)) throw new InvalidOperationException("Undeclared progression target.");
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null
                || method.DeclaringType.FullName != expected.Type || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported progression target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported progression method body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
