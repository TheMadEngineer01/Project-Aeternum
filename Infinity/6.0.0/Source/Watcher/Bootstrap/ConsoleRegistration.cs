using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class IEConsoleCommandAttribute : Attribute { }

    // Registration owns only its exact MethodInfo entries. Native and foreign entries are
    // read again on each transition; disabling does not restore a stale whole-array snapshot.
    public static partial class ConsoleRegistration
    {
        public const string Owner = "NewIEMod.Console.Commands";
        private static OwnedPatchSet patches;
        private static FieldInfo methodsField;
        private static MethodInfo nativeSkill;
        private static MethodInfo[] exports = new MethodInfo[0];
        private static bool initialized;
        private static bool nativeSkillRemoved;
        private static int nativeSkillIndex;
        public static bool Active { get { return patches != null && patches.Active; } }
        public static MethodInfo[] RegisteredMethods { get { return (MethodInfo[])exports.Clone(); } }

        public static void Initialize(string modPath)
        {
            if (Active) throw new InvalidOperationException("Console registration must be disabled before initialization.");
            ConsoleCommands.Initialize(modPath);
            var module = typeof(CommandLineRun).Module;
            if (!Compatibility.IsSupportedModule(module)) throw new InvalidOperationException("Unsupported console module.");
            Check(100675580, "CommandLineRun", "FillMethodParams", "CE2227532538119E272D80227DE47AAA4F15247CF38F7146F7FE45BEB6E74A7C");
            Check(100675584, "CommandLineRun", "GetAllMethods", "F7474709A0332E96BBB45F2F9364BBA8FB44900AA242023B507313EFDA968F03");
            Check(100675585, "CommandLineRun", "MethodIsAvailable", "D9422193DBE442419A47B0F7E147ABC99239475FD761B052A979527DEC2006C7");
            Check(100675586, "CommandLineRun", "GetCheatMethods", "CAC0F80F75967ADD1E47BA7782DCD4FC04B004AC3A39D02375505E2761068C52");
            Check(100675587, "CommandLineRun", "GetNonCheatMethods", "0EE7199FB4A79A2C2118A9D5687B261F67A5576EE8646D119F02DE3563152D85");
            nativeSkill = Check(100665405, "CommandLine", "Skill", "7F44A39A4C7123153B03FEA52BC6D885FBBD7F084344CCC4F37FB34850C72994");
            Check(100674473, "EquipmentSoulbind", "DebugLevelUp", "BBBFAC81B67B5F5260C723CE8E4B0AE452F00D7F939C25392481D1E1389C3B88");
            Check(100678018, "QuestManager", "get_ActiveQuests", "2767338994EE02733B407AB92F6782E921D7AF5E70D466E0FC10BA865CEADBA2");
            Check(100678079, "QuestManager", "GetQuestByPath", "0AE437C863815E96C6136A7A64679749431C64105BF9C269CA966F967F2F15C4");
            methodsField = typeof(CommandLineRun).GetField("s_CommandLineMethods", BindingFlags.NonPublic | BindingFlags.Static);
            if (methodsField == null || methodsField.MetadataToken != Compatibility.RuntimeToken(methodsField.Module, 67117376)
                || methodsField.FieldType != typeof(MethodInfo[]))
                throw new InvalidOperationException("Unsupported console method cache.");
            exports = typeof(ConsoleCommands).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(ConsoleCommands.IsRegistered).OrderBy(method => method.Name, StringComparer.Ordinal)
                .ThenBy(method => method.GetParameters().Length).ToArray();
            if (exports.Length == 0 || exports.GroupBy(Signature, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1))
                throw new InvalidOperationException("The console export inventory is empty or ambiguous.");
            patches = new OwnedPatchSet(Owner, new PatchBinding(
                Check(100675579, "CommandLineRun", "RunCommand", "F49DC748D4A7A063CA5C086A2680F8AB20DA56B6408221765340FE68CE3EFE66"),
                prefix: typeof(ConsoleRegistration).GetMethod("RunCommand", BindingFlags.NonPublic | BindingFlags.Static)));
            initialized = true;
        }
        public static void Apply(bool enabled)
        {
            if (!initialized) throw new InvalidOperationException("Console registration has not been initialized.");
            if (!enabled) { Disable(); return; }
            var before = ReadMethods();
            int originalSkillIndex = Array.IndexOf(before, nativeSkill);
            var foreign = before.Where(method => !ConsoleCommands.IsRegistered(method) && method != nativeSkill).ToArray();
            if (foreign.Any(method => exports.Any(export => String.Equals(Signature(method), Signature(export), StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Another owner already registers a retained console command signature.");
            methodsField.SetValue(null, foreign.Concat(exports).ToArray());
            try { patches.Enable(); }
            catch { methodsField.SetValue(null, before); throw; }
            if (originalSkillIndex >= 0) { nativeSkillRemoved = true; nativeSkillIndex = originalSkillIndex; }
        }
        public static void Disable()
        {
            if (!initialized) return;
            patches.Disable();
            var current = ReadMethods();
            bool displacedSkillStillOwned = current.Any(method => ConsoleCommands.IsRegistered(method)
                && String.Equals(Signature(method), Signature(nativeSkill), StringComparison.OrdinalIgnoreCase));
            var remaining = current.Where(method => !ConsoleCommands.IsRegistered(method)).ToList();
            if (nativeSkillRemoved && displacedSkillStillOwned && !remaining.Contains(nativeSkill))
                remaining.Insert(Math.Min(nativeSkillIndex, remaining.Count), nativeSkill);
            methodsField.SetValue(null, remaining.ToArray());
            nativeSkillRemoved = false;
        }
        private static MethodInfo[] ReadMethods()
        {
            var value = methodsField.GetValue(null) as MethodInfo[];
            if (value == null || value.Any(method => method == null)) throw new InvalidOperationException("The native console method cache is invalid.");
            return value;
        }
        public static string Signature(MethodInfo method)
        {
            if (method == null) throw new ArgumentNullException("method");
            return method.Name + "(" + String.Join(",", method.GetParameters().Select(parameter => parameter.ParameterType.FullName)) + ")";
        }
        public static bool ValidateEnumParameters(MethodInfo method, IList<string> arguments, out string error)
        {
            error = null;
            var parameters = method.GetParameters();
            if (arguments.Count != parameters.Length + 1) { error = "Expected " + parameters.Length + " parameter(s)."; return false; }
            for (int index = 0; index < parameters.Length; index++)
            {
                var type = parameters[index].ParameterType;
                if (!type.IsEnum) continue;
                object value;
                try { value = Enum.Parse(type, arguments[index + 1], true); }
                catch (ArgumentException) { error = "Unknown " + type.Name + ": " + arguments[index + 1]; return false; }
                catch (OverflowException) { error = "Invalid " + type.Name + "."; return false; }
                if (!Enum.IsDefined(type, value)) { error = "Undefined " + type.Name + ": " + arguments[index + 1]; return false; }
            }
            return true;
        }
        private static bool RunCommand(string command)
        {
            if (!Active || String.IsNullOrWhiteSpace(command)) return true;
            // Inspect only the leading command token before invoking the native parser.
            // Unknown commands (including malformed arguments) retain the native path.
            string leading = command.TrimStart(); int end = 0;
            if (leading[0] == '"')
            {
                end = leading.IndexOf('"', 1);
                if (end < 0 || (end + 1 < leading.Length && !Char.IsWhiteSpace(leading[end + 1]))) return true;
                leading = leading.Substring(1, end - 1);
            }
            else
            {
                while (end < leading.Length && !Char.IsWhiteSpace(leading[end])) end++;
                leading = leading.Substring(0, end);
            }
            var named = ReadMethods().Where(method => String.Equals(method.Name, leading, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (!named.Any(ConsoleCommands.IsRegistered)) return true;
            IList<string> words;
            try { words = StringUtility.CommandLineStyleSplit(command); }
            catch (Exception failure) { ConsoleCommands.ReportFailure("Console parameter parsing", failure); return false; }
            if (words.Count == 0) return true;
            var candidates = named.Where(ConsoleCommands.IsRegistered).ToArray();
            if (candidates.Length == 0) return true;
            // A foreign owner may replace one arity while other owned overloads remain.
            // Such a replacement must consume its arguments through the native dispatcher.
            if (!candidates.Any(method => method.GetParameters().Length == words.Count - 1)
                && named.Any(method => !ConsoleCommands.IsRegistered(method) && method.GetParameters().Length == words.Count - 1)) return true;
            string error = "No matching parameter count.";
            bool unavailable = false;
            foreach (var method in candidates)
            {
                if (!ValidateEnumParameters(method, words, out error)) continue;
                if (!CommandLineRun.MethodIsAvailable(method)) { unavailable = true; continue; }
                object[] arguments;
                if (!CommandLineRun.FillMethodParams(method, words, out arguments, out error)) continue;
                if (!ConsoleReview.BackupForRepeat(command)) return false;
                ConsoleReview.Executing=command;
                try { method.Invoke(null, arguments); }
                catch (TargetInvocationException failure)
                { ConsoleCommands.ReportFailure(method.Name, failure.InnerException ?? failure); }
                finally { ConsoleReview.Executing=null; }
                return false;
            }
            ConsoleCommands.Message(unavailable ? "Command '" + words[0] + "' requires enabled cheats under the current console policy."
                : "Command '" + words[0] + "' parameter error: " + error, Color.yellow);
            return false;
        }
        private static MethodInfo Check(int token, string type, string name, string hash)
        {
            var module = typeof(CommandLineRun).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (method == null || method.DeclaringType.FullName != type || method.Name != name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported console target: " + type + "." + name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, hash))
                    throw new InvalidOperationException("Unsupported console target body: " + type + "." + name);
            return method;
        }
    }
}
