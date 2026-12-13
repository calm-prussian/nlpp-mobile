using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        public static void RunOutingRegressionsFromCommandLine()
        {
            RunOutingSourcesFromCommandLine();
            var root = Path.GetFullPath("build/lover-deferred-outing-20261101/sources");
            foreach (var name in new[] { "girl-0", "girl-1", "girl-2", "media-0" })
            {
                CheckPrivateOutingShop(Path.Combine(root, name), complete: false);
                CheckPrivateOutingShop(Path.Combine(root, name), complete: true);
            }
            LoverDeferredStateSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_DEFERRED_OUTING_COMPONENTS_OK real-source/private-shop/inventory-alias/purchase/cancel/dispose/merge/source-isolation");
        }

        //Controlled908/909 VM; actual p936/p939 roots are exercised by UI QA.
        private static void CheckPrivateOutingShop(string directory, bool complete)
        {
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(persistent.TryLoad(), "Actual outing source did not load.");
            var source = Source(persistent); var now = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var selected = persistent.StoryMode.LoverDiary.FindArchivedDay(now.AddDays(-1));
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                persistent.Revision, storyMode: persistent.StoryMode);
            using (var activity = new LovePlusLoverDeferredEventSession(baseline, selected, 0, now, 0, 5, -1))
            using (var outing = new LovePlusLoverOutingScript())
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(activity.State, commands) { ScriptWeather = activity.State.NativeWeather.weather };
                var process = new LovePlusLoverScriptProcessState(0); process.Configure(commands); vm.LoverScriptProcess = process;
                activity.ConfigureLiveCommands(commands, vm);
                uint? replayQuery = null;
                vm.NativeCommandExecuted += (c, result) => { if (c.Operation.function_id == 3) replayQuery = result.ReturnValue; };
                outing.ConfigureDeferred(commands, vm, activity, _ => { });
                Need(ReferenceEquals(outing.Shop.Inventory, activity.Progression.LoverMode.Inventory) &&
                    ReferenceEquals(outing.Process, process), "Outing replaced the private inventory or actual scene process.");
                activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                var media = directory.EndsWith("media-0");
                var script = new ScenarioObjectIr {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] {
                        LoverDateScriptSmokeTest.Call(3), LoverDateScriptSmokeTest.Call(908, media ? 0u : 16u), LoverDateScriptSmokeTest.Call(909) },
                        state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
                Need(vm.Start(script) == ScenarioRuntimeStatus.Suspended && outing.Shop.IsPending,
                    "Controlled shop did not reach its real waiting request: " + vm.Error);
                Need(replayQuery == 0, "Controller7 was incorrectly reported as readonly replay.");
                var ticket = vm.PendingTicket;
                var before = activity.Progression.LoverMode.Wallet.balance;
                var product = Enumerable.Range(0, outing.Shop.Offers.Count).First(i => outing.Shop.Price(i) <= before);
                var price = outing.Shop.Price(product);
                Need(outing.Shop.Purchase(product) && activity.Progression.LoverMode.Wallet.balance == before - price,
                    "Private shop did not perform its real purchase.");
                Need(Source(persistent) == source, "Unfinished private purchase changed source roots.");
                if (complete)
                {
                    Need(vm.Resume(ticket) == ScenarioRuntimeStatus.Completed, "Controlled shop VM did not END: " + vm.Error);
                    activity.Complete(vm);
                    Need(activity.Progression.LoverMode.Wallet.balance == before - price, "Earned-state merge lost the private purchase.");
                    if (media) Need(new LovePlusLoverSharedStock(activity.State, activity.Progression.LoverMode.Inventory).CountOwned(1) == 1,
                        "Media stock was lost during deferred merge.");
                    else Need(activity.Progression.LoverMode.Inventory.CountOwned() == 1, "Primary purchase was lost during deferred merge.");
                }
                else
                {
                    outing.Dispose();
                    Need(!outing.Shop.IsPending && !outing.Shop.Purchase(product), "Retired outing retained a purchasable request.");
                    Need(vm.Resume(ticket) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                        "Disposed outing native handler accepted a late callback.");
                }
                Need(Source(persistent) == source, "Cancelled/completed unpublished shop changed source roots.");
            }
        }

        public static void RunOutingSourcesFromCommandLine()
        {
            var root = Path.GetFullPath("build/lover-deferred-outing-20261101/sources");
            for (var girl = 0; girl < 3; girl++)
            {
                var directory = Path.Combine(root, "girl-" + girl);
                Generate(directory, girl, outing: true);
            }
            Generate(Path.Combine(root, "media-0"), 0, outing: true, media: true);
            Debug.Log("LOVEPLUS_DEFERRED_OUTING_SOURCES_OK girls=3 actual-map/directory/plan/offline-settlement/save/reload");
        }

        public static void RunElectronicsSourceFromCommandLine()
        {
            Generate(Path.GetFullPath("build/rtm-electronics-20261106/deferred-source"),
                0, outing: true, outingSpot: 105);
            Debug.Log("LOVEPLUS_DEFERRED_ELECTRONICS_SOURCE_OK actual-map/plan/offline-settlement/save/reload");
        }

        public static void RunSeasideSourcesFromCommandLine()
        {
            var root = Path.GetFullPath("build/deferred-seaside-20261106/sources");
            Generate(Path.Combine(root, "day"), 0, outing: true, outingSpot: 303);
            Generate(Path.Combine(root, "night"), 0, outing: true, outingSpot: 303, outingSlot: 3);
            Debug.Log("LOVEPLUS_DEFERRED_SEASIDE_SOURCES_OK actual-map/plan/offline-settlement/save/reload");
        }

        public static void RunProgrammeSourcesFromCommandLine()
        {
            var root = Path.GetFullPath("build/deferred-programmes-20261106/sources");
            var saturday = new DateTime(2026, 9, 19, 9, 0, 0);
            foreach (var spot in new[] { 101, 301 })
                Generate(Path.Combine(root, spot.ToString()), 0, outing: true, sourceClock: saturday,
                    outingSpot: spot, outingSlot: 1);
            Debug.Log("LOVEPLUS_DEFERRED_PROGRAMME_SOURCES_OK actual-map/plan/offline-settlement/save/reload");
        }

        public static void RunCinemaSourceFromCommandLine()
        {
            Generate(Path.GetFullPath("build/deferred-cinema-20261106/source"), 0, outing: true,
                sourceClock: new DateTime(2026, 9, 19, 9, 0, 0), outingSpot: 3, outingSlot: 1);
            Debug.Log("LOVEPLUS_DEFERRED_CINEMA_SOURCE_OK actual-map/plan/offline-settlement/save/reload");
        }

        public static void RunFleaMarketSourceFromCommandLine()
        {
            var root = Path.GetFullPath("build/deferred-flea-market-20261106");
            Generate(Path.Combine(root, "source"), 0, outing: true, outingSpot: 1);
            Generate(Path.Combine(root, "source-level-2"), 0, outing: true, outingSpot: 1, outingExperience: 30);
            Generate(Path.Combine(root, "source-level-3"), 0, outing: true, outingSpot: 1, outingExperience: 50);
            Debug.Log("LOVEPLUS_DEFERRED_FLEA_MARKET_SOURCE_OK actual-map/plan/offline-settlement/save/reload");
        }

        public static void RunShoppingComplexSourcesFromCommandLine()
        {
            var root = Path.GetFullPath("build/deferred-shopping-complex-20261106/sources");
            Generate(Path.Combine(root, "302"), 0, outing: true, outingSpot: 302, outingSlot: 1);
            Generate(Path.Combine(root, "eligible"), 0, outing: true, outingSpot: 302, outingSlot: 1,
                prepareState: SeedSportsShopVisits);
            Generate(Path.Combine(root, "owned"), 0, outing: true, outingSpot: 302, outingSlot: 1,
                prepareState: state =>
                {
                    SeedSportsShopVisits(state);
                    new LovePlusLoverCouponInventory(state).Acquire(40, new DateTime(2026, 10, 24));
                });
            Debug.Log("LOVEPLUS_DEFERRED_SOUVENIR_SOURCES_OK actual-map/plan/offline-settlement/save/reload");
        }

        private static void SeedSportsShopVisits(ScenarioGameState state)
        {
            for (var i = 0; i < 40; i++) LovePlusFriendSpotCounts.Increment(state, 0, 11105);
        }
    }
}
