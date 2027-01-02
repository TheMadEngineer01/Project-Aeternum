using System;
using System.Collections.Generic;
using System.Linq;

namespace NewIEMod
{
    public sealed class WatcherVisitorQueue
    {
        public string Campaign;
        public string[] Order;
        internal WatcherVisitorQueue Copy()
        {
            return new WatcherVisitorQueue { Campaign = Campaign, Order = (string[])Order.Clone() };
        }
    }

    public sealed partial class StrongholdSettings
    {
        // VisitorQueue is the existing, shared list. The player must explicitly
        // opt into a separate queue. An empty campaign queue means no preference.
        public WatcherVisitorQueue[] CampaignVisitors = Array.Empty<WatcherVisitorQueue>();
        internal bool HasPriority
        {
            get { return VisitorQueue.Length > 0 || CampaignVisitors.Any(row => row.Order.Length > 0); }
        }

        private void ValidateQueues()
        {
            var clean = new List<WatcherVisitorQueue>();
            if (CampaignVisitors != null)
                foreach (var row in CampaignVisitors)
                {
                    Guid id;
                    if (row == null || !Guid.TryParseExact(row.Campaign,"D",out id) || id == Guid.Empty) continue;
                    var name = id.ToString("D");
                    var prior = clean.Find(x => x.Campaign == name);
                    if (prior != null) { prior.Order = Array.Empty<string>(); continue; }
                    var order = row.Order ?? Array.Empty<string>();
                    if (order.Length > 256 || order.Any(value => String.IsNullOrWhiteSpace(value) ||
                        value.Length > 160 || value.Any(Char.IsControl)) || order.Distinct(StringComparer.Ordinal).Count() != order.Length)
                        order = Array.Empty<string>();
                    clean.Add(new WatcherVisitorQueue { Campaign = name, Order = (string[])order.Clone() });
                }
            CampaignVisitors = clean.ToArray();
        }
        internal WatcherVisitorQueue Override(Guid owner)
        {
            if (owner == Guid.Empty) return null;
            string id = owner.ToString("D");
            return Array.Find(CampaignVisitors,row => row.Campaign == id);
        }
        internal string[] Queue(Guid owner)
        {
            var local = Override(owner);
            return local != null ? local.Order : VisitorQueue;
        }
        internal void SetScope(Guid owner, bool separate, bool copy)
        {
            if (owner == Guid.Empty) throw new InvalidOperationException("Campaign unavailable.");
            var local = Override(owner);
            if (separate && local == null)
                CampaignVisitors = CampaignVisitors.Concat(new[] { new WatcherVisitorQueue {
                    Campaign = owner.ToString("D"), Order = copy ? (string[])VisitorQueue.Clone() : Array.Empty<string>()
                } }).ToArray();
            if (!separate && local != null) CampaignVisitors = CampaignVisitors.Where(q => q != local).ToArray();
        }
        internal void SetQueue(Guid owner,string[] order)
        {
            var local = Override(owner);
            if (local != null) local.Order = order;
            else VisitorQueue = order;
        }
        internal void Move(Guid owner,string id,int direction)
        {
            string[] queue = Queue(owner);
            int at = Array.IndexOf(queue,id);
            int to = at + direction;
            if (at < 0 || (direction != 1 && direction != -1) || to < 0 || to >= queue.Length)
                throw new InvalidOperationException("Visitor queue changed.");
            queue[at] = queue[to];
            queue[to] = id;
        }
    }
}
