using System;
using System.Collections.Generic;
using System.Linq;

namespace NewIEMod
{
    // Only preferences live here. Native stronghold state remains in the campaign save.
    public sealed partial class StrongholdSettings
    {
        public int AdventureTier;
        public bool RepeatTier;
        public bool AllowAzzuroPrestigeOverride;
        public bool AwayVictory;
        public bool ProtectBuildings;
        public bool ProtectHirelings;
        public int Capacity;
        public string[] VisitorQueue = Array.Empty<string>();

        public void Validate()
        {
            if (AdventureTier < 0 || AdventureTier > 5) AdventureTier = 0;
            if (AdventureTier == 0) RepeatTier = false;
            if (Capacity < 0) Capacity = 0;
            if (VisitorQueue == null || VisitorQueue.Length > 256)
                VisitorQueue = Array.Empty<string>();
            ValidateQueues();
            var unique = new HashSet<string>(StringComparer.Ordinal);
            VisitorQueue = VisitorQueue.Where(id => !String.IsNullOrWhiteSpace(id)
                && id.Length <= 160 && !id.Any(Char.IsControl) && unique.Add(id)).ToArray();
        }

        internal StrongholdSettings Copy()
        {
            var result = (StrongholdSettings)MemberwiseClone();
            result.VisitorQueue = (string[])VisitorQueue.Clone();
            result.CampaignVisitors = CampaignVisitors.Select(row => row.Copy()).ToArray();
            return result;
        }

        internal void Replace(StrongholdSettings next)
        {
            AdventureTier = next.AdventureTier;
            RepeatTier = next.RepeatTier;
            AllowAzzuroPrestigeOverride = next.AllowAzzuroPrestigeOverride;
            AwayVictory = next.AwayVictory;
            ProtectBuildings = next.ProtectBuildings;
            ProtectHirelings = next.ProtectHirelings;
            Capacity = next.Capacity;
            VisitorQueue = next.VisitorQueue;
            CampaignVisitors = next.CampaignVisitors;
        }
    }
}
