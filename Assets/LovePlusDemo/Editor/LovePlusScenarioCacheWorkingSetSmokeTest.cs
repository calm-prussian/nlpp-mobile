using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioCacheWorkingSetSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            LovePlusScenarioPlayerLoader.ClearPreparedContent();
            LovePlusLoadedScenario Load(string script) => LovePlusScenarioPlayerLoader.Load(
                scan, catalog, catalog.RequireEntry("script/" + script));
            var large = Load("a142");
            var small = Load("t051");
            var repeatedLarge = Load("a142");
            var repeatedSmall = Load("t051");
            Require(ReferenceEquals(large.Document, repeatedLarge.Document) &&
                ReferenceEquals(small.Document, repeatedSmall.Document),
                "Alternating a large real scenario and the next scene reparses both scripts.");
            Require(!ReferenceEquals(large.Presentations, repeatedLarge.Presentations) &&
                !ReferenceEquals(large.Scripts, repeatedLarge.Scripts),
                "A cache hit shared mutable playback cursors or resolvers.");
            using (var first = new LovePlusScenarioPlayerSession(large))
            using (var second = new LovePlusScenarioPlayerSession(repeatedLarge))
            {
                first.StartDebug();
                second.StartDebug();
                Require(!ReferenceEquals(first.Runtime, second.Runtime), "VM state must remain playback-owned.");
            }
            LovePlusScenarioPlayerLoader.ClearPreparedContent();
            var afterRelease = Load("a142");
            Require(!ReferenceEquals(afterRelease.Document, large.Document),
                "Low-memory release retained the prepared script working set.");
            Require(large.Document.RequireObject(0) != null,
                "Eviction invalidated a still-active playback document.");
            LovePlusScenarioPlayerLoader.ClearPreparedContent();
            CheckStaticDependencies(scan, catalog);
            Debug.Log("LOVEPLUS_SCENARIO_CACHE_WORKING_SET_OK");
        }

        private static void CheckStaticDependencies(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            // Captured day-27 schedule: the event calls t142/k142 while the VM
            // is running. Preparation must not execute the native writes/RNG.
            var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/t920"), 2, 0);
            var call = loaded.ScenarioObject.blocks.SelectMany(block => block.operations)
                .First(operation => operation.op == "dispatch_token64");
            var originalSelector = call.entry_selector;
            try
            {
                call.entry_selector = -1;
                // A malformed call in an unexecuted branch belongs to VM
                // validation, not speculative preparation of another branch.
                LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scan, catalog);
                Require(call.entry_selector == -1, "Lookahead rewrote a script operand.");
            }
            finally { call.entry_selector = originalSelector; }
            LovePlusScenarioPlayerLoader.ClearPreparedContent();
            LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scan, catalog);
            var before = LovePlusScenarioPlayerLoader.PreparedContentParseCount;
            Require(loaded.Scripts.TryResolve(call.target_route_high, call.target_route_low, out var target) &&
                target != null, "Prepared entry call lost its original SBN2 target.");
            Require(LovePlusScenarioPlayerLoader.PreparedContentParseCount == before,
                "The unconditional entry callee still parses JSON on the VM thread.");
            // This real event's entry calls t142; k142 belongs to a later
            // conditional branch and must not delay the first visible scene.
            LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/k142"));
            Require(LovePlusScenarioPlayerLoader.PreparedContentParseCount == before + 1,
                "Preparation decoded an unselected conditional branch (k142).");
            LovePlusScenarioPlayerLoader.ClearPreparedContent();
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
    }
}
