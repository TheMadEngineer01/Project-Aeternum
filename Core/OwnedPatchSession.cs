using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace NewIEMod.Core
{
    // Explicit ownership is essential: disabling this mod must preserve other mods' patches.
    public sealed class OwnedPatchSession
    {
        private readonly Harmony harmony;
        private readonly MethodInfo target;
        private readonly MethodInfo postfix;
        public bool Active { get; private set; }

        public OwnedPatchSession(string owner, MethodInfo target, MethodInfo postfix)
        {
            if (String.IsNullOrWhiteSpace(owner) || target == null || postfix == null)
                throw new ArgumentException("An owner, target, and postfix are required.");
            harmony = new Harmony(owner);
            this.target = target;
            this.postfix = postfix;
        }

        public void Enable()
        {
            if (Active)
            {
                AssertInstalled();
                return;
            }
            if (OwnedCount() != 0)
                throw new InvalidOperationException("Unexpected existing patches use this mod's owner ID.");
            try
            {
                harmony.Patch(target, postfix: new HarmonyMethod(postfix));
                AssertInstalled();
                Active = true;
            }
            catch (Exception patchError)
            {
                Active = OwnedCount() != 0;
                try { Disable(); }
                catch (Exception rollbackError) { throw new AggregateException("Patch installation and rollback failed.", patchError, rollbackError); }
                throw;
            }
        }

        public void Disable()
        {
            // HarmonyX can rebuild a foreign wrapper even when this owner has no patch.
            if (OwnedCount() != 0)
                harmony.Unpatch(target, HarmonyPatchType.Postfix, harmony.Id);
            if (OwnedCount() != 0)
                throw new InvalidOperationException("The diagnostic patch could not be removed.");
            Active = false;
        }

        private int OwnedCount()
        {
            var info = Harmony.GetPatchInfo(target);
            return info == null ? 0 : info.Postfixes.Count(patch => patch.owner == harmony.Id);
        }

        private void AssertInstalled()
        {
            var info = Harmony.GetPatchInfo(target);
            if (info == null || info.Postfixes.Count(patch => patch.owner == harmony.Id) != 1
                || !info.Postfixes.Any(patch => patch.owner == harmony.Id && patch.PatchMethod == postfix))
                throw new InvalidOperationException("The expected owned diagnostic patch is not installed.");
        }
    }
}
