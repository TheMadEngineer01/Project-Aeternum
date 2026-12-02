using System;

namespace NewIEMod.Core
{
    // Historical declarations did not specify these algorithms. EC10's direct owner
    // clarification supplies the modern behavior; native eligibility remains authoritative.
    public static class GameplayToolsPolicy
    {
        public static bool ImproveAutomaticSelection(bool partyActor, bool hostileActor,
            bool partyEnabled, bool enemyEnabled, bool forceAttack, bool queuedAbility,
            bool explicitCurrentOrder, bool queuedOrder, bool recentPlayerMovement)
        {
            if (forceAttack) return false;
            if (partyActor)
                return partyEnabled && !queuedAbility && !explicitCurrentOrder && !queuedOrder && !recentPlayerMovement;
            return hostileActor && enemyEnabled;
        }

        public static bool AutomaticAbilityEligible(bool ready, bool activeModal,
            bool perRest, bool partyActor, bool partyAllowsPerRest)
        { return ready && !activeModal && (!perRest || !partyActor || partyAllowsPerRest); }

        // Repeats the native base research installment. Native completion alone keeps
        // its final remainder. Small native rewards may legitimately round to zero.
        public static int RepeatBestiaryInstallment(bool enabled, bool previouslyMastered,
            int totalNativeExperience, int numberOfUnlocks)
        {
            if (!enabled || !previouslyMastered || totalNativeExperience <= 0 || numberOfUnlocks <= 0) return 0;
            return totalNativeExperience / numberOfUnlocks;
        }
    }
}
