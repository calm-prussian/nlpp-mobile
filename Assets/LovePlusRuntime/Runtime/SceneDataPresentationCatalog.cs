using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Strictly pairs every loaded Scenario IR route with the SceneData object
    /// that owns its record indexes. Token64 calls change the active IR object,
    /// so presentation lookup must follow the route instead of staying bound to
    /// the standalone scene that started the runtime.
    /// </summary>
    public sealed class SceneDataPresentationCatalog
    {
        private sealed class Entry
        {
            public SceneDataDispatchBinding Dispatch;
            public SceneDataPresentationBinding Presentation;
        }

        private readonly Dictionary<ulong, Entry> entries =
            new Dictionary<ulong, Entry>();

        public int Count => entries.Count;

        public SceneDataPresentationCatalog Add(
            ScenarioIrDocument scenario,
            SceneDataDocument sceneData)
        {
            if (scenario == null)
            {
                throw new ArgumentNullException(nameof(scenario));
            }
            if (sceneData == null)
            {
                throw new ArgumentNullException(nameof(sceneData));
            }

            foreach (var scenarioObject in scenario.objects ?? Array.Empty<ScenarioObjectIr>())
            {
                if (scenarioObject == null || scenarioObject.route == null)
                {
                    throw new FormatException(
                        $"Scenario document {scenario.source ?? "<unknown>"} contains an object without a route.");
                }
                if ((scenarioObject.route.dispatch_route_low & 0xffffu) != 0)
                {
                    throw new FormatException(
                        $"Scenario object {scenarioObject.index} route low word uses selector bits.");
                }

                var sceneObject = sceneData.RequireObject(scenarioObject.index);
                if (!entries.TryAdd(scenarioObject.route.Key, new Entry
                    {
                        Dispatch = new SceneDataDispatchBinding(sceneObject),
                        Presentation = new SceneDataPresentationBinding(sceneObject)
                    }))
                {
                    throw new FormatException(
                        $"SceneData presentation catalog repeats route 0x{scenarioObject.route.Key:x16}.");
                }
            }
            return this;
        }

        public SceneDataDispatchBinding RequireDispatchBinding(ScenarioObjectIr scenarioObject) =>
            RequireEntry(scenarioObject).Dispatch;

        public SceneDataPresentationBinding RequirePresentationBinding(
            ScenarioObjectIr scenarioObject) => RequireEntry(scenarioObject).Presentation;

        public void ResetPresentationCursors()
        {
            foreach (var entry in entries.Values)
            {
                entry.Presentation.ResetPresentationCursor();
            }
        }

        private Entry RequireEntry(ScenarioObjectIr scenarioObject)
        {
            if (scenarioObject == null)
            {
                throw new InvalidOperationException(
                    "Scenario runtime has no active object for SceneData presentation.");
            }
            if (scenarioObject.route == null ||
                !entries.TryGetValue(scenarioObject.route.Key, out var entry))
            {
                var route = scenarioObject.route == null
                    ? "<missing>"
                    : $"0x{scenarioObject.route.Key:x16}";
                throw new FormatException(
                    $"Active Scenario object {scenarioObject.index} route {route} has no loaded SceneData binding.");
            }
            return entry;
        }
    }
}
