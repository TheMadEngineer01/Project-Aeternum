using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace NewIEMod.Core
{
    public sealed class PatchBinding
    {
        public readonly MethodInfo Target, Prefix, Postfix, Finalizer, Transpiler;
        public PatchBinding(MethodInfo target, MethodInfo prefix = null, MethodInfo postfix = null, MethodInfo finalizer = null, MethodInfo transpiler = null)
        {
            if (target == null || (prefix == null && postfix == null && finalizer == null && transpiler == null)) throw new ArgumentException("A target and at least one patch are required.");
            Target = target; Prefix = prefix; Postfix = postfix; Finalizer = finalizer; Transpiler = transpiler;
        }
    }

    // Each feature has a distinct owner. Installation is a transaction across its declared targets.
    public sealed class OwnedPatchSet
    {
        private readonly Harmony harmony;
        private readonly PatchBinding[] bindings;
        public bool Active { get; private set; }
        public string Owner { get { return harmony.Id; } }
        public OwnedPatchSet(string owner, params PatchBinding[] bindings)
        {
            if (String.IsNullOrWhiteSpace(owner) || bindings == null || bindings.Length == 0 || bindings.Any(binding => binding == null)
                || bindings.Select(binding => binding.Target).Distinct().Count() != bindings.Length)
                throw new ArgumentException("A unique owner and nonempty, distinct target bindings are required.");
            harmony = new Harmony(owner);
            this.bindings = (PatchBinding[])bindings.Clone();
        }
        public void Enable()
        {
            if (Active) { AssertInstalled(); return; }
            if (CountOwned() != 0) throw new InvalidOperationException("Unexpected patches already use owner " + Owner);
            try
            {
                foreach (var binding in bindings)
#if BEPINEX
                    harmony.Patch(binding.Target, Wrap(binding.Prefix), Wrap(binding.Postfix), Wrap(binding.Transpiler), Wrap(binding.Finalizer), ilmanipulator: null);
#else
                    harmony.Patch(binding.Target, Wrap(binding.Prefix), Wrap(binding.Postfix), Wrap(binding.Transpiler), Wrap(binding.Finalizer));
#endif
                AssertInstalled();
                Active = true;
            }
            catch (Exception installation)
            {
                Active = CountOwned() != 0;
                try { Disable(); }
                catch (Exception rollback) { throw new AggregateException("Feature installation and rollback failed: " + Owner, installation, rollback); }
                throw;
            }
        }
        public void Disable()
        {
            // Do not rebuild native wrappers when this owner is already absent.
            // This also leaves an unrelated owner's already-installed wrapper untouched.
            if (CountOwned() == 0) { Active = false; return; }
            var failures = new List<Exception>();
            foreach (var binding in bindings)
                try { harmony.Unpatch(binding.Target, HarmonyPatchType.All, Owner); }
                catch (Exception error) { failures.Add(error); }
            Active = CountOwned() != 0;
            if (Active) failures.Add(new InvalidOperationException("Owned feature patches remain: " + Owner));
            if (failures.Count != 0) throw new AggregateException("Feature cleanup failed: " + Owner, failures);
        }
        private int CountOwned()
        {
            return bindings.Sum(binding => { var info = Harmony.GetPatchInfo(binding.Target); return info == null ? 0 : info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).Count(patch => patch.owner == Owner); });
        }
        private void AssertInstalled()
        {
            foreach (var binding in bindings)
            {
                var info = Harmony.GetPatchInfo(binding.Target);
                if (info == null || !Matches(info.Prefixes, binding.Prefix) || !Matches(info.Postfixes, binding.Postfix)
                    || !Matches(info.Finalizers, binding.Finalizer) || !Matches(info.Transpilers, binding.Transpiler))
                    throw new InvalidOperationException("Feature patch ownership differs from its contract: " + Owner);
            }
        }
        private bool Matches(IEnumerable<Patch> patches, MethodInfo expected)
        {
            var ours = patches.Where(patch => patch.owner == Owner).ToArray();
            return expected == null ? ours.Length == 0 : ours.Length == 1 && ours[0].PatchMethod == expected;
        }
        private static HarmonyMethod Wrap(MethodInfo method) { return method == null ? null : new HarmonyMethod(method); }
    }
}
