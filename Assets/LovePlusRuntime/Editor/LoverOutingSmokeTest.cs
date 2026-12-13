#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateMeetingSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverOutingSmokeTest
    {
        private static void Need(bool value, string detail)
        { if (!value) throw new InvalidOperationException(detail); }
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_RTM_OUTING_SMOKE_PASS");
        }
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_outing_native.json")));
            Need(proof["catalog"].Count() == 64 && proof["rows"].Count() == 768, "RTM native fixture is incomplete.");
            var calendar = new LovePlusLoverCalendar(null, null, 0);
            foreach (var row in proof["catalog"])
            {
                var action = new LovePlusScheduleAction(2, (ushort)row["variant"], (ushort)row["extra"]);
                Need(LovePlusLoverOutingMap.Find(action).Spot == (int)row["spot"] &&
                    LovePlusLoverOutingMap.Cost(action) == (int)row["cost"] &&
                    LovePlusLoverActionResolver.Supports(action) &&
                    LovePlusLoverActionResolver.SourceEffects(action).SequenceEqual(row["source"].Values<int>()),
                    "RTM native map tuple/cost/effect differs: " + row);
            }
            foreach (var row in proof["rows"])
            {
                var input = row["input"]; var state = new ScenarioGameState();
                for (uint i = 0; i < 112; i++) state.WriteNativeValue(0xa5f60100 + i, (uint)input["history_flags"]);
                var choices = LovePlusLoverOutingMap.Candidates(state, new DateTime(2026, (int)input["month"],
                    (int)input["day"]), (int)input["slot"], calendar);
                Need(choices.Any(choice => choice.Spot == (int)row["spot"]) == ((int)row["enabled"] != 0),
                    "RTM mode1 differs from unchanged ARM: " + row);
            }
            VerifyDestination(root, 1);
            VerifyDestination(root, 9);
            VerifyDestination(root, 9, true);
        }
        private static string Snapshot(LovePlusPersistentSession persistent) => LovePlusSaveCodec.Serialize(
            LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch, persistent.StoryMode));
        private static void VerifyRelationshipCommands(string root, LovePlusPersistentSession persistent, DateTime now)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/rtm_relationship_native.json")));
            Need(proof["rows"].Count() == 288, "RTM relationship native fixture is incomplete.");
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 0, storyMode: persistent.StoryMode);
            foreach (var row in proof["rows"])
            {
                var fixture = LovePlusSaveCodec.Restore(baseline);
                var lover = fixture.Progression.LoverMode;
                lover.ApplyClockFeeling(128);
                lover.AddFriendshipDelta(500 - lover.Friendship.Value);
                lover.AddFriendshipDelta(0); // explicit original current/previous500 fixture
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(fixture.ScenarioState, commands);
                new LovePlusLoverOutingScript().Configure(commands, runtime, fixture.Progression, fixture.StoryMode, now, _ => { });
                var value = LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(
                    (int)row["native"], row["arguments"].Values<uint>().ToArray()));
                Need(value == (uint)row["result"] && lover.Friendship == (int)row["friendship"][0] &&
                    lover.PreviousFriendship == (int)row["friendship"][1] && lover.Feeling == (int)row["feeling"]["lover"],
                    "RTM native arity/return/signed Lover mutation differs: " + row);
                for (uint girl = 0; girl < 3; girl++) Need(fixture.Progression.Relationship(girl).Feeling ==
                    (int)row["feeling"]["friend_" + girl], "RTM native Friend routing differs: " + row);
            }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void VerifyDestination(string root, int spot, bool failSave = false)
        {
            var path = Path.Combine(Path.GetTempPath(), "loveplus-rtm-outing-" + Guid.NewGuid().ToString("N"));
            var now = new DateTime(2026, 10, 25, 9, 0, 0);
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.OpeningProfile.SetRoomStyle(1);
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                Host(persistent).InitializeLoverHome(observedTime: now);
                for (uint i = 0; i < 112; i++) persistent.ScenarioState.WriteNativeValue(0xa5f60100 + i, 1u | (10u << 8));
                var fixture = persistent.Save();
                fixture.progression.profile_confession_date = now.ToString("O");
                new LovePlusJsonSaveStore(path).Save(persistent.SlotName, fixture);
                Need(persistent.TryLoad(), "RTM fixture failed to restore.");
                var host = Host(persistent);
                var state = persistent.ScenarioState;
                var progression = persistent.Progression;
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                    File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes"))));
                var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, progression.ProfileConfessionDate, 0);
                Func<ScenarioGameState, LovePlusLoverSchedulePlanState, IReadOnlyList<LovePlusLoverScheduleCandidate>[]> directory = (_, plan) =>
                    LovePlusLoverScheduleDirectory.Build(now.Date, calendar.ScheduleDayKind(now), progression.LoverMode.Appointments,
                        plan.IsSelectionLocked, slot => new LovePlusLoverScheduleCandidate(plan.Record(slot).Category),
                        (slot, time) => null, (slot, time, subtype) => null, false, calendar.SchoolCalendarClass(now));
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var active = progression.PlayerActive.Current;
                var choice = LovePlusLoverOutingMap.Catalogue.Single(row => row.Spot == spot);
                var cancelled = new LovePlusLoverSchedulePlanningSession(progression, state, host.LoverCurrentDay, directory);
                var candidate = Enumerable.Range(0, cancelled.Candidates[0].Count).Single(i => cancelled.Candidates[0][i].Category == 2);
                cancelled.Select(0, candidate, choice.Variant, choice.Extra);
                Need(host.LoverCurrentDay.IsEmpty && progression.PlayerActive.Current == active &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Cancelled outing leaked owners.");
                var planning = new LovePlusLoverSchedulePlanningSession(progression, state, host.LoverCurrentDay, directory);
                planning.Select(0, candidate, choice.Variant, choice.Extra);
                var newCosts = Enumerable.Range(0, 4).Select(slot => LovePlusLoverOutingMap.Cost(planning.Selection(slot))).ToArray();
                Need(planning.TryCommit(newCosts, null, out var committed), "RTM plan rejected actual map cost.");
                Need(progression.PlayerActive.Current == active - committed.Difference, "RTM did not charge the original Active difference.");
                var charged = progression.PlayerActive.Current;
                var repeated = new LovePlusLoverSchedulePlanningSession(progression, state, host.LoverCurrentDay, directory);
                Need(repeated.TryCommit(newCosts, newCosts, out var same) && same.Difference == 0 && progression.PlayerActive.Current == charged,
                    "Reconfirming same RTM map charged twice.");
                var alternative = LovePlusLoverOutingMap.Catalogue.Single(row => row.Spot == (spot == 1 ? 4 : 1));
                var change = new LovePlusLoverSchedulePlanningSession(progression, state, host.LoverCurrentDay, directory);
                change.Select(0, candidate, alternative.Variant, alternative.Extra);
                var changedCosts = Enumerable.Range(0, 4).Select(slot => LovePlusLoverOutingMap.Cost(change.Selection(slot))).ToArray();
                Need(change.TryCommit(changedCosts, newCosts, out var changed) &&
                    changed.Difference == alternative.Cost - choice.Cost && progression.PlayerActive.Current == charged - changed.Difference,
                    "RTM changing actual destination failed old/new map-cost settlement.");
                var refund = new LovePlusLoverSchedulePlanningSession(progression, state, host.LoverCurrentDay, directory);
                refund.Select(0, candidate, choice.Variant, choice.Extra);
                Need(refund.TryCommit(newCosts, changedCosts, out _) && progression.PlayerActive.Current == charged,
                    "RTM restoring a destination did not refund/recharge the original cost difference.");
                persistent.Save();
                Need(persistent.TryLoad(), "RTM selected map did not survive reload.");
                host = Host(persistent); state = persistent.ScenarioState; progression = persistent.Progression;
                Need(LovePlusLoverOutingMap.Find(host.LoverCurrentDay.Plan.Record(0).Action)?.Spot == spot &&
                    progression.PlayerActive.Current == charged, "RTM tuple or cost lost on reload.");
                Need(host.TryBeginDueLoverAction(now, (query, day, slot, time) =>
                {
                    var weather = LovePlusLoverWeatherResolver.TryApply(query, time, calendar.ForcedSunny(time));
                    var input = new LovePlusLoverDreamProgressionInput(progression, time,
                        bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                        scenarioState: query, playerProfile: persistent.StoryMode.Profile, weatherAvailable: weather,
                        currentDay: day, calendarEnabled: true)
                    {
                        NativeClockTime = now, CurrentActionCategory = day.Plan.Record(slot).Category,
                        CurrentActionLocation = LovePlusLoverActionLocation.Resolve(day.Plan.Record(slot).Action), CurrentActionGrade = day.Plan.Record(slot).Grade,
                        PreviousActionCategory = slot == 0 ? (byte)0 : day.Plan.Record(slot - 1).Category,
                        IsFriendContext = false, IgnoreFixedStudySessionCapacity = true
                    };
                    return resolver.ResolveMain(time, new LovePlusLoverDreamConditionContext(query, input).Evaluate,
                        null, count => (int)query.NextRandom((uint)count));
                }, out var selected, out _), "RTM due action did not begin.");
                Need(selected != null, "Representative RTM destination selected no actual script: " + spot);
                if (spot == 1) VerifyRelationshipCommands(root, persistent, now);
                var boundary = Snapshot(persistent);
                persistent.BeginLoverActionCheckpoint(); persistent.Save();
                var diskBefore = File.ReadAllText(Path.Combine(path, persistent.SlotName + ".json"));
                persistent.BeginEvent("rtm-outing");
                var scan = LovePlusExternalContentScanner.Scan(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ?? Path.Combine(root, "build/LovePlusContent/v1"));
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, selected.Token);
                var sink = new Presentation();
                if (spot == 1) sink.SelectChoiceIndex = choices => choices.Count - 1; //Decline the actual arcade menu; do not repeatedly choose play.
                var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                    "resource/animations/runtime/unity_backgrounds_v1.json")));
                var background = new ResolvedBackground(backgrounds, (byte)now.Month, (byte)now.Hour);
                var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, sceneDataCatalog: route.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("RTM fallback " + fallback.FunctionId);
                var vm = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                vm.RejectGenericPortableCommands = true;
                var outing = new LovePlusLoverOutingScript();
                outing.Configure(commands, vm, progression, persistent.StoryMode, now, shop => Need(shop.IsPending, "Shop has no real ticket."));
                var status = vm.Start(route.ScenarioObject, checked((int)(selected.Token & 0xffff)));
                var purchases = 0;
                for (var round = 0; round < 100; round++)
                {
                    Run(vm, status, false, sink, stopAtTicket: ticket => outing.Shop?.Ticket == ticket);
                    if (vm.Status == ScenarioRuntimeStatus.Completed) break;
                    var ticket = vm.PendingTicket;
                    Need(outing.Shop.Ticket == ticket, "RTM suspended outside its original shop ticket.");
                    var affordable = Enumerable.Range(0, outing.Shop.Offers.Count).FirstOrDefault(i => outing.Shop.Price(i) <= progression.LoverMode.Wallet.balance);
                    if (outing.Shop.Offers.Count > 0 && outing.Shop.Price(affordable) <= progression.LoverMode.Wallet.balance)
                    { Need(outing.Shop.Purchase(affordable), "Actual RTM purchase rejected."); purchases++; }
                    else outing.Shop.Cancel();
                    status = vm.Resume(ticket, 0);
                }
                Need(vm.Status == ScenarioRuntimeStatus.Completed, "RTM original VM did not END.");
                if (spot == 9) Need(purchases > 0, "RTM shop original script never bought an item.");
                var wallet = progression.LoverMode.Wallet.balance;
                var inventory = JsonConvert.SerializeObject(progression.LoverMode.Inventory);
                persistent.CompleteEvent(); host.CompleteScheduledEvent();
                if (failSave)
                {
                    var blocked = Path.Combine(path, persistent.SlotName + ".tmp");
                    Directory.CreateDirectory(blocked);
                    var failed = false;
                    try { persistent.SaveCompletedLoverAction(); }
                    catch (IOException) { failed = true; }
                    catch (UnauthorizedAccessException) { failed = true; }
                    Need(failed && persistent.HasScheduledEventCheckpoint &&
                        File.ReadAllText(Path.Combine(path, persistent.SlotName + ".json")) == diskBefore,
                        "Failed RTM completion released its checkpoint or replaced durable roots.");
                    Need(persistent.RollbackScheduledEventCheckpoint() && Snapshot(persistent) == boundary,
                        "Failed RTM save did not fully restore wallet/inventory/RNG/plan/relationship owners.");
                    Directory.Delete(blocked);
                    Debug.Log("LOVEPLUS_RTM_OUTING_SAVE_ROLLBACK_OK actualPurchase=" + purchases);
                    return;
                }
                persistent.SaveCompletedLoverAction();
                Need(persistent.TryLoad() && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    persistent.Progression.PlayerActive.Current == charged && persistent.Progression.LoverMode.Wallet.balance == wallet &&
                    JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) == inventory,
                    "RTM result did not return/save/reload actual owners.");
                Need(!Host(persistent).TryBeginDueLoverAction(now, (_, __, ___, ____) => throw new Exception("RTM replayed"), out _, out _),
                    "RTM result executed twice after reload.");
                Need(persistent.ScenarioState.ReadNativeValue(0x534b4950) == 0, "RTM wrote the Skip mode flag.");
                Debug.Log("LOVEPLUS_RTM_OUTING_DESTINATION_OK spot=" + spot + " token=" + selected.Token.ToString("x16") + " purchases=" + purchases);
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }
    }
}
#endif
