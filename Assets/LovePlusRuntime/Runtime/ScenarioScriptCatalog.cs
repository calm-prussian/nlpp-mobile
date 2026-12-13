using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public interface IScenarioScriptResolver
    {
        bool TryResolve(uint routeHigh, uint routeLow, out ScenarioObjectIr scenarioObject);
    }

    /// <summary>
    /// Maps the plaintext SBN2 route identity carried by opcode 0x16 to a
    /// parsed Scenario IR object. Route keys are unique within one original
    /// script bank (NLP_01, NLP_02, or script), so catalogs must not mix banks.
    /// </summary>
    public sealed class ScenarioScriptCatalog : IScenarioScriptResolver
    {
        private readonly Dictionary<ulong, ScenarioObjectIr> objects =
            new Dictionary<ulong, ScenarioObjectIr>();

        public int Count => objects.Count;
        public IReadOnlyCollection<ScenarioObjectIr> Objects => objects.Values;

        public ScenarioScriptCatalog Add(ScenarioIrDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            foreach (var scenarioObject in document.objects ?? Array.Empty<ScenarioObjectIr>())
            {
                Add(scenarioObject);
            }
            return this;
        }

        public ScenarioScriptCatalog Add(ScenarioObjectIr scenarioObject)
        {
            if (scenarioObject == null)
            {
                throw new ArgumentNullException(nameof(scenarioObject));
            }
            if (scenarioObject.route == null)
            {
                throw new FormatException(
                    $"Scenario object {scenarioObject.index} has no SBN2 dispatch route.");
            }
            if ((scenarioObject.route.dispatch_route_low & 0xffffu) != 0)
            {
                throw new FormatException(
                    $"Scenario object {scenarioObject.index} route low word uses selector bits.");
            }
            if (!objects.TryAdd(scenarioObject.route.Key, scenarioObject))
            {
                throw new FormatException(
                    $"Scenario script catalog repeats route 0x{scenarioObject.route.Key:x16}.");
            }
            return this;
        }

        public bool TryResolve(
            uint routeHigh,
            uint routeLow,
            out ScenarioObjectIr scenarioObject)
        {
            if ((routeLow & 0xffffu) != 0)
            {
                scenarioObject = null;
                return false;
            }
            return objects.TryGetValue(((ulong)routeHigh << 32) | routeLow, out scenarioObject);
        }
    }
}
