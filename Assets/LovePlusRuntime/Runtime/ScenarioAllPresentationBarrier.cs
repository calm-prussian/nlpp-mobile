using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Creates one cmdAllWait ticket for all in-flight presentation work.</summary>
    public sealed class ScenarioAllPresentationBarrier : IScenarioTicketCompletionSource
    {
        private readonly Func<bool>[] requiredBusySources;
        private readonly Func<bool>[] deferrableBusySources;
        private readonly double maximumDeferrableWaitSeconds;
        private readonly Func<double> realtimeSeconds;
        private readonly HashSet<long> pendingTickets = new HashSet<long>();
        private readonly Dictionary<long, double> deferrableDeadlines =
            new Dictionary<long, double>();
        private ScenarioAsyncTicket scopedTicket;
        private Func<bool> scopedBusy;
        private ScenarioRuntime scopedRuntime;
        private bool scopedIncludesFallback;
        private double scopedDeferrableDeadline;

        public ScenarioAllPresentationBarrier(params Func<bool>[] busySources)
            : this(
                busySources,
                Array.Empty<Func<bool>>(),
                0.0,
                () => 0.0)
        {
        }

        public ScenarioAllPresentationBarrier(
            IEnumerable<Func<bool>> requiredBusySources,
            IEnumerable<Func<bool>> deferrableBusySources,
            double maximumDeferrableWaitSeconds,
            Func<double> realtimeSeconds)
        {
            if (requiredBusySources == null)
            {
                throw new ArgumentNullException(nameof(requiredBusySources));
            }
            if (deferrableBusySources == null)
            {
                throw new ArgumentNullException(nameof(deferrableBusySources));
            }
            if (maximumDeferrableWaitSeconds < 0.0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximumDeferrableWaitSeconds));
            }

            this.requiredBusySources = CollectSources(requiredBusySources);
            this.deferrableBusySources = CollectSources(deferrableBusySources);
            this.maximumDeferrableWaitSeconds = maximumDeferrableWaitSeconds;
            this.realtimeSeconds = realtimeSeconds ??
                throw new ArgumentNullException(nameof(realtimeSeconds));
        }

        public bool IsBusy =>
            AnyBusy(requiredBusySources) || AnyBusy(deferrableBusySources);

        public ScenarioAsyncTicket CreateWaitTicket()
        {
            if (!IsBusy)
            {
                return null;
            }

            var ticket = new ScenarioAsyncTicket(
                ScenarioTicketKind.AllPresentation,
                label: "cmdAllWait");
            pendingTickets.Add(ticket.Id);
            deferrableDeadlines[ticket.Id] =
                realtimeSeconds() + maximumDeferrableWaitSeconds;
            return ticket;
        }

        public ScenarioAsyncTicket CreateScopedWaitTicket(ScenarioRuntime runtime, Func<bool> isBusy,
            bool includePresentationFallback = false)
        {
            scopedTicket = null;
            scopedBusy = null;
            scopedRuntime = null;
            if (!isBusy() && (!includePresentationFallback || !IsBusy)) return null;
            scopedBusy = isBusy;
            scopedRuntime = runtime;
            scopedIncludesFallback = includePresentationFallback;
            scopedDeferrableDeadline = includePresentationFallback
                ? realtimeSeconds() + maximumDeferrableWaitSeconds : 0;
            scopedTicket = new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation, label: "cmdAllWait:registeredPresentation");
            return scopedTicket;
        }

        public bool OwnsScopedWait(ScenarioRuntime runtime, ScenarioAsyncTicket ticket) =>
            runtime != null && ticket != null && ticket == scopedTicket && ReferenceEquals(runtime, scopedRuntime) &&
            runtime.PendingTicket == ticket;

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket != null && ticket == scopedTicket)
            {
                var current = scopedRuntime.PendingTicket == ticket;
                if (current && (scopedBusy() || (scopedIncludesFallback &&
                    (AnyBusy(requiredBusySources) ||
                     (realtimeSeconds() < scopedDeferrableDeadline && AnyBusy(deferrableBusySources)))))) return false;
                scopedTicket = null;
                scopedBusy = null;
                scopedRuntime = null;
                return current;
            }
            if (ticket == null ||
                ticket.Kind != ScenarioTicketKind.AllPresentation ||
                !pendingTickets.Contains(ticket.Id) ||
                AnyBusy(requiredBusySources))
            {
                return false;
            }

            if (AnyBusy(deferrableBusySources) &&
                deferrableDeadlines.TryGetValue(ticket.Id, out var deadline) &&
                realtimeSeconds() < deadline)
            {
                return false;
            }

            deferrableDeadlines.Remove(ticket.Id);
            return pendingTickets.Remove(ticket.Id);
        }

        private static Func<bool>[] CollectSources(
            IEnumerable<Func<bool>> busySources)
        {
            var sources = new List<Func<bool>>();
            foreach (var source in busySources)
            {
                if (source != null)
                {
                    sources.Add(source);
                }
            }
            return sources.ToArray();
        }

        private static bool AnyBusy(IEnumerable<Func<bool>> busySources)
        {
            foreach (var source in busySources)
            {
                if (source())
                {
                    return true;
                }
            }
            return false;
        }

        internal string DescribeBusyPredicates()
        {
            var active = new List<string>(4);
            if (scopedBusy != null)
            {
                try
                {
                    if (scopedBusy())
                        active.Add("scoped:" + DescribeDelegate(scopedBusy));
                }
                catch { active.Add("scoped:<error>"); }
            }
            for (var i = 0; i < requiredBusySources.Length; i++)
            {
                try
                {
                    if (requiredBusySources[i]())
                        active.Add("req:" + DescribeDelegate(requiredBusySources[i]));
                }
                catch { active.Add("req:<error>"); }
            }
            for (var i = 0; i < deferrableBusySources.Length; i++)
            {
                try
                {
                    if (deferrableBusySources[i]())
                        active.Add("def:" + DescribeDelegate(deferrableBusySources[i]));
                }
                catch { active.Add("def:<error>"); }
            }
            return string.Join("|", active);
        }

        private static string DescribeDelegate(Func<bool> predicate)
        {
            if (predicate?.Method == null) return "unknown";
            var owner = predicate.Target?.GetType().Name ?? predicate.Method.DeclaringType?.Name ?? "?";
            return owner + "." + predicate.Method.Name;
        }
    }
}
