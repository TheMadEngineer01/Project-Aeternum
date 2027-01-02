using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using HarmonyLib;
using NewIEMod.Core;

namespace NewIEMod
{
    // GameInput can finish destruction before native HUD hotkey buttons while UIWindowManager still exists.
    public static class HotkeyShutdownFeatures
    {
        public const string Owner = "NewIEMod.Compatibility.HotkeyShutdown";
        private static OwnedPatchSet session;
        private static MethodInfo nativeRemove;
        private static int missingInputSkips;
        public static bool Active { get { return session != null && session.Active; } }
        public static int MissingInputSkipCount { get { return Interlocked.CompareExchange(ref missingInputSkips, 0, 0); } }

        public static void Initialize()
        {
            if (Active) throw new InvalidOperationException("Hotkey shutdown compatibility must be disabled before initialization.");
            var target = Target(typeof(UITriggerButtonByHotkey), "OnDestroy", false, 100665715, typeof(void),
                "1C36FA11F298836C8D2C12D19623F1DCB18C96DA3097E6C0E2D848322340062C");
            nativeRemove = Target(typeof(GameInput), "remove_OnHandleInput", false, 100676006, typeof(void),
                "6E1A585642DBE544F7C06E9175924984AFF6907E80FD7F9351EF0CD4FDC33208", typeof(GameInput.HandleInput));
            Target(typeof(GameInput), "get_Instance", true, 100675998, typeof(GameInput),
                "3A39FA3009C9C6F409CAE775BFCED68B8E50E410F75045DA1BC985E11D91D79D");
            missingInputSkips = 0;
            session = new OwnedPatchSet(Owner, new PatchBinding(target, transpiler:
                typeof(HotkeyShutdownFeatures).GetMethod("GuardGlobalUnsubscribe", BindingFlags.NonPublic | BindingFlags.Static)));
        }
        public static void Apply(bool enabled)
        {
            if (session == null) throw new InvalidOperationException("Hotkey shutdown compatibility has not been initialized.");
            if (enabled) session.Enable(); else session.Disable();
        }
        private static MethodInfo Target(Type type, string name, bool isStatic, int token, Type result, string expectedHash, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly,
                null, parameters, null);
            if (!Compatibility.IsSupportedModule(type.Module) || method == null || method.IsStatic != isStatic
                || method.MetadataToken != Compatibility.RuntimeToken(type.Module, token)
                || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported native hotkey shutdown contract: " + type.FullName + "." + name);
            using (var hash = SHA256.Create())
            {
                string actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, expectedHash)) throw new InvalidOperationException("Unsupported native hotkey shutdown body: " + type.FullName + "." + name + "; actual SHA256=" + actual);
            }
            return method;
        }
        private static IEnumerable<CodeInstruction> GuardGlobalUnsubscribe(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var calls = code.Where(item => item.opcode == OpCodes.Callvirt && Equals(item.operand, nativeRemove)).ToArray();
            if (calls.Length != 1) throw new InvalidOperationException("Native global hotkey unsubscribe call count changed.");
            // Stack arguments, labels and exception blocks stay on the same instruction. The local parent-window branch is untouched.
            calls[0].opcode = OpCodes.Call;
            calls[0].operand = typeof(HotkeyShutdownFeatures).GetMethod("GlobalUnsubscribe", BindingFlags.NonPublic | BindingFlags.Static);
            return code;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GlobalUnsubscribe(GameInput input, GameInput.HandleInput handler)
        {
            if (System.Object.ReferenceEquals(input, null)) { Interlocked.Increment(ref missingInputSkips); return; }
            input.OnHandleInput -= handler;
        }
    }
}
