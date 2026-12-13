using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScriptBankScenarioPlayerSmokeTest
    {
        [MenuItem("LovePlus/Verify Complete Script Bank Player")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus", "Complete script-bank player passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_SCRIPT_BANK_PLAYER_ALL_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(
                repository, "build", "LovePlusContent", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
            Require(
                scan.ContentVersion.StartsWith("m12-script-bank-all-",
                    StringComparison.Ordinal),
                "release content version");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            Require(catalog.catalogVersion == "script-bank-all-v1", "catalog version");
            Require(catalog.entries.Length == 577, "complete script count");
            Require(catalog.entries.All(value => value.bank == "script"), "script bank only");
            Require(
                catalog.entries.All(value =>
                    !value.id.Contains("NLP_01") && !value.id.Contains("NLP_02")),
                "NLP banks excluded");
            Require(catalog.Search("t028").Single().id == "script/t028", "catalog search");
            VerifyA003Preflight(scan, catalog);
            VerifyFriendModeDynamicRoutes(scan, catalog);
            VerifyCompleteFriendModeConditionRouteClosure(scan, catalog);

            var entry = catalog.RequireEntry("script/p000");
            var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry);
            Require(loaded.Document.objects.Length == entry.routeKeys.Length, "p000 route index");
            Require(loaded.SceneData != null && loaded.Presentations != null, "p000 SceneData");
            Require(loaded.TryResolveReadableSource(
                    loaded.ScenarioObject,
                    loaded.ScenarioObject.blocks
                        .SelectMany(value => value.operations)
                        .SelectMany(value => value.source_offsets)
                        .Take(1),
                    out _),
                "compressed p000 readable source");

            var localRoutes = loaded.Document.objects
                .Where(value => value?.route != null)
                .Select(value => value.route.Key)
                .ToHashSet();
            var externalCall = loaded.Document.objects
                .Where(value => value != null)
                .SelectMany(value => value.blocks ?? Array.Empty<ScenarioBasicBlock>())
                .Where(value => value != null)
                .SelectMany(value => value.operations ?? Array.Empty<ScenarioOperation>())
                .First(value => value != null &&
                    value.op == "dispatch_token64" &&
                    !localRoutes.Contains(
                        ((ulong)value.target_route_high << 32) | value.target_route_low));
            Require(
                catalog.TryFindRouteOwner(
                    externalCall.target_route_high,
                    externalCall.target_route_low,
                    out var owner) &&
                owner.bank == "script",
                "cross-script route owner");
            var externalToken =
                ((ulong)externalCall.target_route_high << 32) |
                externalCall.target_route_low |
                checked((ushort)externalCall.entry_selector);
            var routed = LovePlusScenarioPlayerLoader.LoadRoute(
                scan, catalog, externalToken);
            Require(
                routed.Entry.id == owner.id &&
                routed.ScenarioObject.route.dispatch_route_high ==
                    externalCall.target_route_high &&
                routed.ScenarioObject.route.dispatch_route_low ==
                    externalCall.target_route_low,
                "direct story route load");
            routed.ScenarioObject.RequireEntryBySelector(externalCall.entry_selector);
            Require(
                loaded.Scripts.TryResolve(
                    externalCall.target_route_high,
                    externalCall.target_route_low,
                    out var target),
                "lazy cross-script resolution");
            Require(target != null && !localRoutes.Contains(target.route.Key), "lazy target identity");
            Require(
                loaded.TryResolveReadableSource(
                    target,
                    target.blocks
                        .SelectMany(value => value.operations)
                        .SelectMany(value => value.source_offsets)
                        .Take(1),
                    out _),
                "lazy target readable source");
            Require(
                loaded.Presentations.RequireDispatchBinding(target) != null,
                "lazy target SceneData binding");

            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var coverage = LovePlusScenarioStaticCoverage.Analyze(
                    loaded, session.CreateCommandRegistry(), 32);
                Require(
                    coverage.ReachableObjectCount > 0 &&
                    coverage.ReachableObjectCount <= 32,
                    "bounded static coverage");
            }
        }

        private static void VerifyA003Preflight(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var loaded = LovePlusScenarioPlayerLoader.Load(
                scan, catalog, catalog.RequireEntry("script/a003"));
            var firstOperation = loaded.ScenarioObject.blocks
                .SelectMany(value => value.operations)
                .First();
            Require(
                loaded.TryResolveReadableSource(
                    loaded.ScenarioObject,
                    firstOperation.source_offsets,
                    out var source) &&
                source.sourceOffset == 0x48,
                "a003 dialogue readable source");
            using (var session = new LovePlusScenarioPlayerSession(loaded))
            {
                var preflight = LovePlusScenarioPreflight.Analyze(
                    loaded, session.CreateCommandRegistry());
                var coverage = LovePlusScenarioStaticCoverage.Analyze(
                    loaded, session.CreateCommandRegistry(), 256);
                Require(
                    preflight.ObjectCount > 0 &&
                    preflight.EntryCount > 0 &&
                    coverage.ReachableObjectCount > 0,
                    "a003 player preflight registry overrides");
            }
        }

        private static void VerifyFriendModeDynamicRoutes(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var packagedRoutes = LovePlusStoryModeDemoContent.CreateRouteCatalog();
            Require(
                packagedRoutes.TryResolve(
                    LovePlusStoryModeDemoContent.OriginalManakaTennisToken,
                    out var collidingPackagedRoute),
                "packaged t001 collision fixture");
            var originalConditionEvent = new LovePlusEventState(
                type: 3,
                subtype: 0,
                token: LovePlusStoryModeDemoContent.OriginalManakaTennisToken,
                heroineIndex: 0,
                metadataIndex: -1,
                stableEventId: "friend-condition:before-tertiary:-1:1910");
            Require(
                !LovePlusScheduledScenarioRoutePolicy.ShouldUsePackagedRoute(
                    collidingPackagedRoute, originalConditionEvent),
                "an original condition route must not be captured by a same-token demo route");
            Require(
                LovePlusScheduledScenarioRoutePolicy.ShouldUsePackagedRoute(
                    collidingPackagedRoute,
                    new LovePlusEventState(
                        type: 2,
                        subtype: 0x20,
                        token: collidingPackagedRoute.Token,
                        heroineIndex: 0,
                        metadataIndex: 0,
                        stableEventId: collidingPackagedRoute.StableEventId)),
                "the matching curated event still uses its packaged route");

            var routes = new[]
            {
                new
                {
                    Token = LovePlusStoryModeDemoContent.OriginalManakaTennisToken,
                    Owner = "script/t001"
                },
                new { Token = 0x1403cb04b0000002ul, Owner = "script/t971" },
                new { Token = 0x1400250064010001ul, Owner = "script/t037" },
                new { Token = 0x10000b0001000000ul, Owner = "script/p011" }
            };
            foreach (var route in routes)
            {
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(
                    scan, catalog, route.Token);
                Require(
                    loaded.Entry.id == route.Owner &&
                    loaded.ScenarioObject.route.Key == (route.Token & 0xffffffffffff0000ul),
                    "Friend Mode condition token resolves through the complete script bank");
                loaded.ScenarioObject.RequireEntryBySelector(
                    checked((int)(route.Token & 0xfffful)));
                Require(
                    !LovePlusScheduledScenarioPresentationPolicy
                        .InitialCharacterVisible(loaded.ScenarioObject),
                    "dynamic Friend Mode route begins hidden until native on(33)");
            }
        }

        private static void VerifyCompleteFriendModeConditionRouteClosure(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var queryNames = LovePlusFriendScheduleEventResolver.ReachableQueryNames;
            Require(queryNames.Count == 58, "complete Friend Mode query-owner surface");
            Require(
                queryNames.All(database.ContainsQuery),
                "every reachable Friend Mode query exists in the original condition database");

            var routes = queryNames
                .SelectMany(database.AllPossibleResults)
                .Where(result => result.Token != 0)
                .Select(result => result.Token)
                .Distinct()
                .Select(token =>
                {
                    Require(
                        catalog.TryFindTokenOwner(token, out var owner),
                        $"condition token 0x{token:x16} has a script-bank owner");
                    return new { Token = token, Owner = owner };
                })
                .ToArray();
            Require(routes.Length == 567, "complete native Friend Mode route-token closure");
            Require(
                routes.Select(value => value.Owner.id).Distinct().Count() == 41,
                "complete native Friend Mode script-owner closure");

            foreach (var ownerGroup in routes.GroupBy(value => value.Owner.id))
            {
                var loaded = LovePlusScenarioPlayerLoader.Load(
                    scan, catalog, catalog.RequireEntry(ownerGroup.Key));
                foreach (var route in ownerGroup)
                {
                    var routeHigh = checked((uint)(route.Token >> 32));
                    var routeLow = (uint)(route.Token & uint.MaxValue) & 0xffff0000u;
                    Require(
                        loaded.Scripts.TryResolve(routeHigh, routeLow, out var scenarioObject) &&
                        scenarioObject != null,
                        $"owner {ownerGroup.Key} supplies route 0x{route.Token:x16}");
                    scenarioObject.RequireEntryBySelector(
                        checked((int)(route.Token & 0xffffu)));
                }
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Complete script-bank player smoke failed: " + label);
            }
        }
    }
}
