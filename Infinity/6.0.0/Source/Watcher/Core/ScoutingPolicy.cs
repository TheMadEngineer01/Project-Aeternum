using System;

namespace NewIEMod.Core
{
    public enum ScoutingEnemyAwareness { Basic = 0, PartyLineOfSight = 1, IndividualLineOfSight = 2 }

    public static class ScoutingPolicy
    {
        public const float EnemySpottingDistanceSquared = 361f;
        public const float VisibleFogThreshold = .7f;
        public static void Validate(ScoutingEnemyAwareness value)
        {
            if (!Enum.IsDefined(typeof(ScoutingEnemyAwareness), value)) throw new ArgumentOutOfRangeException("value");
        }
        public static bool ThreatCandidate(bool hostile, bool hasActiveAI, bool pet, bool invisible, bool dead,
            bool unconscious, float distanceSquared)
        {
            return hostile && hasActiveAI && !pet && !invisible && !dead && !unconscious
                && distanceSquared >= 0f && distanceSquared < EnemySpottingDistanceSquared;
        }
        public static bool VisibleThreat(bool candidate, float fogValue, bool lineOfSight)
        { return candidate && fogValue < VisibleFogThreshold && lineOfSight; }
        public static bool AllowFastScouting(ScoutingEnemyAwareness mode, bool individualSeesEnemy, bool partySeesEnemy)
        {
            Validate(mode);
            switch (mode)
            {
                case ScoutingEnemyAwareness.PartyLineOfSight: return !partySeesEnemy;
                case ScoutingEnemyAwareness.IndividualLineOfSight: return !individualSeesEnemy;
                default: return true;
            }
        }
        public static float DetectionRange(bool removeNonStealthPenalty, bool inStealth, float nativeRange)
        {
            if (!removeNonStealthPenalty || inStealth) return nativeRange;
            if (Single.IsNaN(nativeRange) || Single.IsInfinity(nativeRange)) throw new ArgumentOutOfRangeException("nativeRange");
            float result = nativeRange + 4f;
            if (Single.IsNaN(result) || Single.IsInfinity(result)) throw new OverflowException("Detection range overflow.");
            return result;
        }
    }
}
