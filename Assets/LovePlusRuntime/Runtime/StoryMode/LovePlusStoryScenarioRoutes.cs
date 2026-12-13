using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed class LovePlusStoryScenarioRoute
    {
        public LovePlusStoryScenarioRoute(
            ulong token,
            string stableEventId,
            string sceneId,
            int objectIndex,
            int entrySelector,
            string scenarioIrFile,
            LovePlusStoryContentStatus status,
            string evidence)
        {
            if (token == 0 || string.IsNullOrWhiteSpace(stableEventId) ||
                string.IsNullOrWhiteSpace(sceneId) || string.IsNullOrWhiteSpace(scenarioIrFile))
            {
                throw new ArgumentException("Scheduled scenario route identity is incomplete.");
            }
            if (objectIndex < 0 || entrySelector < 0 || entrySelector > ushort.MaxValue ||
                !Enum.IsDefined(typeof(LovePlusStoryContentStatus), status))
            {
                throw new ArgumentOutOfRangeException(nameof(objectIndex));
            }
            Token = token;
            StableEventId = stableEventId;
            SceneId = sceneId;
            ObjectIndex = objectIndex;
            EntrySelector = entrySelector;
            ScenarioIrFile = scenarioIrFile;
            Status = status;
            Evidence = evidence ?? string.Empty;
        }

        public ulong Token { get; }
        public string StableEventId { get; }
        public string SceneId { get; }
        public int ObjectIndex { get; }
        public int EntrySelector { get; }
        public string ScenarioIrFile { get; }
        public LovePlusStoryContentStatus Status { get; }
        public string Evidence { get; }

        public void ValidateEventState(LovePlusEventState eventState)
        {
            if (eventState == null || eventState.Token != Token ||
                !string.Equals(
                    eventState.StableEventId, StableEventId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The committed EventState does not match its scheduled scenario route.");
            }
        }
    }

    public sealed class LovePlusStoryScenarioRouteCatalog
    {
        private readonly Dictionary<ulong, LovePlusStoryScenarioRoute> routes;

        public LovePlusStoryScenarioRouteCatalog(
            IEnumerable<LovePlusStoryScenarioRoute> routes)
        {
            var values = (routes ?? throw new ArgumentNullException(nameof(routes))).ToArray();
            if (values.Any(value => value == null) ||
                values.GroupBy(value => value.Token).Any(group => group.Count() != 1) ||
                values.GroupBy(value => value.StableEventId, StringComparer.Ordinal)
                    .Any(group => group.Count() != 1) ||
                values.GroupBy(value => new
                    {
                        value.SceneId,
                        value.ObjectIndex,
                        value.EntrySelector,
                        value.ScenarioIrFile
                    }).Any(group => group.Count() != 1))
            {
                throw new FormatException(
                    "Scheduled scenario routes contain null or repeat an identity.");
            }
            this.routes = values.ToDictionary(value => value.Token);
        }

        public IReadOnlyList<LovePlusStoryScenarioRoute> Routes =>
            routes.Values.OrderBy(value => value.Token).ToArray();
        public bool IsReleaseReady =>
            routes.Values.All(value => value.Status == LovePlusStoryContentStatus.Verified);

        public bool TryResolve(ulong token, out LovePlusStoryScenarioRoute route) =>
            routes.TryGetValue(token, out route);

        public LovePlusStoryScenarioRoute Require(LovePlusEventState eventState)
        {
            if (eventState == null || !eventState.IsEvent ||
                !routes.TryGetValue(eventState.Token, out var route))
            {
                throw new KeyNotFoundException(
                    $"No scheduled scenario route exists for token 0x{eventState?.Token ?? 0:x16}.");
            }
            route.ValidateEventState(eventState);
            return route;
        }
    }
}
