using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual transaction/merge bindings with controlled command
    /// bodies and prior axis metadata. No natural activity eligibility or UI.</summary>
    public static class RelationshipStateWriteHostSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var failures = new List<Exception>();
            void Run(Action check)
            {
                try { check(); }
                catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            }
            Run(LoverDeferredStateSmokeTest.RunRelationshipStateWritesFromCommandLine);
            Run(LoverDeferredLiveSmokeTest.RunRelationshipStateWritesFromCommandLine);
            Run(LoverDateReturnTransactionSmokeTest.RunRelationshipStateWritesFromCommandLine);
            Run(VerifyActualSkip);
            Run(VerifyActualTelephone);
            if (failures.Count != 0) throw new AggregateException("State-writer host verification failed.", failures);
            Debug.Log("LOVEPLUS_STATE_WRITE_HOSTS_OK native-merge2/deferred6/date2/Skip1/telephone2; actual binding/END/publication/disk/cancel/retirement; controlled command bodies and history, natural full routes=0 UI=0 device=0");
        }

        internal static void Prepare(LovePlusSaveDocument document)
        {
            document.progression.friend_mode.player_personality_change = 7;
            var shared = document.progression.lover_mode.shared;
            shared.native_personality = LovePlusNativePersonalityState.CreateFriend((uint)document.progression.lover_mode.girl_id);
            var owner = shared.native_personality;
            owner.first = 7; owner.previous_first = 11; owner.second = 9; owner.previous_second = 13;
            owner.pending = 1; owner.change = 6;
            shared.character_type = owner.kind; shared.axis_1c = 7; shared.axis_28 = 9;
            shared.pending_type = 1; shared.change_byte = 6;
        }
        internal static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
        internal static string Snapshot(LovePlusProgressionState progression, ScenarioGameState state) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));
        internal static void VerifyWritten(LovePlusProgressionState progression, ScenarioGameState state, short map,
            bool expectedFlag, string label)
        {
            var owner = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch).progression.lover_mode.shared.native_personality;
            Need(owner.first == 64 && owner.second == (owner.girl == 2 ? 192 : 64) &&
                owner.previous_first == 7 && owner.previous_second == 9 && owner.pending == 1 && owner.change == 6,
                label + " lost93 current kind/previous axes or changed pending metadata.");
            Need(progression.FriendMode.MailCallbacks.PersonalityChange == 0, label + " lost actual996 Player clear.");
            Need(new LovePlusLoverStatisticsState(state).TryReadDateLocation(0, out var location, out _) && location == map,
                label + " lost actual1046 history row.");
            Need(new LovePlusLoverDateParentReturn(state).TryReadFlag(31, out var flag) && flag == expectedFlag,
                label + " used the wrong C3 record for620.");
        }
        private static void VerifyActualSkip()
        {
            var path = Path.GetFullPath("build/relationship-state-write-host-20261114/skip");
            Directory.CreateDirectory(path);
            var now = new DateTime(2026, 11, 11, 8, 0, 0);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
            persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(0);
            persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 11, 4, LovePlusOriginalCalendarDateSeed.Id));
            typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(persistent.Progression, new object[] { 0u, now.AddDays(-7) });
            persistent.StoryMode.CompleteFriendMode();
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            host.InitializeLoverHome(observedTime: now);
            var baseline = persistent.Save(); Prepare(baseline);
            var original = LovePlusSaveCodec.Serialize(baseline);
            var skip = new LovePlusSkipSession(baseline, now,
                new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()), () => now);
            skip.BeginAction(); Need(skip.HasPendingScript, "Actual Skip resolver did not produce its script.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
            skip.BindRuntime(commands, vm);
            Need(ReferenceEquals(vm.LoverScriptProcess, skip.ScriptProcess), "Skip did not publish its real typed Process to its VM.");
            var beforeFlag = new LovePlusLoverDateParentReturn(skip.State).TryReadFlag(31, out var initialFlag) && initialFlag;
            Need(Execute(vm, Call(93, 0)) == 1 && Execute(vm, Call(996)) == 0 &&
                Execute(vm, Call(620, initialFlag ? 0u : 1u, 31)) == 2 && Execute(vm, Call(1046, 304)) == 1,
                "Actual Skip writer binding failed: " + vm.Error);
            VerifyWritten(skip.Progression, skip.State, 304, beforeFlag, "Skip absent-record");
            skip.CompleteOriginalScript();
            Need(!skip.HasPendingScript && skip.Plan.CurrentSlot == 1, "Actual Skip completion did not retire its script.");
            Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(996))) == ScenarioRuntimeStatus.Faulted &&
                vm.Error is InvalidOperationException, "Completed Skip accepted a late996 callback.");
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(skip.Progression, skip.State, 0, DateTimeOffset.UnixEpoch));
            Need(restored.Progression.FriendMode.MailCallbacks.PersonalityChange == 0 &&
                new LovePlusLoverStatisticsState(restored.ScenarioState).TryReadDateLocation(0, out var map, out _) && map == 304,
                "Actual Skip completion/save lost Player clear or date history.");
            Need(LovePlusSaveCodec.Serialize(baseline) == original, "Private Skip writers published their source document.");
        }
        private static void VerifyActualTelephone()
        {
            foreach (var commit in new[] { false, true })
            {
                var source = new ScenarioGameState();
                new LovePlusLoverStatisticsState(source).InitializeNewSave();
                new LovePlusPlayerAbilityState(source).InitializeOriginalDefaults();
                new LovePlusLoverDateParentReturn(source).InitializeNewSave();
                var originalDate = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
                var progression = new LovePlusProgressionState(originalDate: originalDate);
                progression.Relationship(0).SetCharacterType(0);
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), originalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                var transaction = new LovePlusLoverTelephoneTransaction(source, progression.LoverMode,
                    new DateTime(2012, 4, 9, 18, 0, 0), false);
                var before = JsonConvert.SerializeObject(source.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(transaction.State, commands) { RejectGenericPortableCommands = true };
                transaction.Configure(commands, vm, new LovePlusFriendSpotVisitContext(originalDate, mode: 1,
                    lover: progression.LoverMode, nativeDateContextPresent: false));
                var random = transaction.State.CaptureRandomState();
                Need(Execute(vm, Call(620, 1, 31)) == 2 &&
                    new LovePlusLoverDateParentReturn(transaction.State).TryReadFlag(31, out var flag) && flag,
                    "Actual Telephone620 did not set its transaction record through the real outgoing owner.");
                Need(Execute(vm, Call(620, 0, 31)) == 2 &&
                    new LovePlusLoverDateParentReturn(transaction.State).TryReadFlag(31, out flag) && !flag &&
                    Execute(vm, Call(620, 17, 1, 31)) == 3,
                    "Actual Telephone620 did not use signed last index/nonzero penultimate value.");
                Need(random.SequenceEqual(transaction.State.CaptureRandomState()) &&
                    before == JsonConvert.SerializeObject(source.CaptureSnapshot()),
                    "Telephone620 consumed extra RNG or wrote the live record before commit.");
                var foreign = new ScenarioRuntime(transaction.State, commands);
                Need(foreign.Start(NativeAsyncRegistrationSmokeTest.Program(Call(620, 0, 31))) == ScenarioRuntimeStatus.Faulted &&
                    foreign.Error is InvalidOperationException, "Telephone620 borrowed another VM.");
                if (commit)
                {
                    transaction.Commit(vm);
                    Need(new LovePlusLoverDateParentReturn(source).TryReadFlag(31, out flag) && flag,
                        "Actual telephone commit discarded its620 record write.");
                }
                else LovePlusTelephoneSpecialDayCommands.Retire(vm); //Actual Bootstrap exit boundary; private transaction is abandoned.
                Need(vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(620, 0, 31))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is InvalidOperationException, "Completed/retired Telephone620 remained callable.");
                if (!commit) Need(before == JsonConvert.SerializeObject(source.CaptureSnapshot()),
                    "Abandoned telephone flag writes survived into the live source.");
            }
            Debug.Log("LOVEPLUS_STATE_WRITE_TELEPHONE_HOST_OK cases=2 actual-transaction/outgoing-owner/set/clear/last-arguments/RNG/source-isolation/commit/Bootstrap-retire/foreign/late-callback; controlled body, natural full telephone=0");
        }
    }

    public static partial class LoverDeferredStateSmokeTest
    {
        public static void RunRelationshipStateWritesFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/relationship_state_writes_native.json"));
            foreach (var row in proof["deferred_merge_evidence"]["rows"])
            {
                Create(new DateTime(2026, 10, 31, 12, 0, 0), out var state, out var progression, out var profile, out var selected);
                var saved = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
                saved.progression.friend_mode.player_personality_change = 7;
                SetWriterAxes(saved.progression.lover_mode.shared, row["baseline"]);
                progression = LovePlusSaveCodec.Restore(saved).Progression;
                SetWriterAxes(selected.context.shared, row["initial"]); selected.context.player_type.change = 8;
                var before = Fingerprint(state, progression);
                using (var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, new DateTime(2026, 11, 1, 21, 0, 0)))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var vm = new ScenarioRuntime(activity.State, commands) { RejectGenericPortableCommands = true,
                        LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                    LovePlusRelationshipStateWriteCommands.Configure(commands, vm,
                        LovePlusRelationshipStateWriteCommands.ForProcess(vm, activity.Progression, 0, () => { }));
                    Need(Execute(vm, Call(93, 0)) == (uint)row["result93"] && Execute(vm, Call(996)) == (uint)row["result996"],
                        "Deferred original writer arity changed.");
                    VerifyWriterAxes(activity.Progression, activity.State, row["during"]);
                    using (var restored = activity.Complete()) VerifyWriterAxes(restored.Progression, restored.State, row["after"]);
                }
                Need(Fingerprint(state, progression) == before, "Original delta merge mutated its source roots.");
            }
            Debug.Log("LOVEPLUS_STATE_WRITE_NATIVE_DEFERRED_MERGE_OK cases=2 original4b3260/opcode93+996/4b5740 axes-delta/previous/pending/change/baseline-Player-change-restore/source-isolation");
        }
        private static void SetWriterAxes(LovePlusLoverTransitionSource shared, JToken row)
        {
            var owner = shared.native_personality;
            owner.first = (short)row["axes"][0]; owner.previous_first = (short)row["axes"][1];
            owner.second = (short)row["axes"][2]; owner.previous_second = (short)row["axes"][3];
            owner.kind = (int)row["kind"]; owner.pending = (int)row["pending"];
            owner.girl = (int)row["girl"]; owner.change = (byte)row["change"];
            shared.character_type = owner.kind; shared.axis_1c = owner.first; shared.axis_28 = owner.second;
            shared.pending_type = owner.pending; shared.change_byte = owner.change;
        }
        private static void VerifyWriterAxes(LovePlusProgressionState progression, ScenarioGameState state, JToken row)
        {
            var owner = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch).progression.lover_mode.shared.native_personality;
            Need(new[] { owner.first, owner.previous_first, owner.second, owner.previous_second }.SequenceEqual(row["axes"].Values<short>()) &&
                owner.kind == (int)row["kind"] && owner.pending == (int)row["pending"] && owner.change == (byte)row["change"] &&
                progression.FriendMode.MailCallbacks.PersonalityChange == (byte)row["player_change"],
                "Actual deferred writer/restore differs from original ARM: " + row);
        }
    }

    public static partial class LoverDeferredLiveSmokeTest
    {
        public static void RunRelationshipStateWritesFromCommandLine()
        {
            var root = Path.GetFullPath("build/relationship-state-write-host-20261114/deferred");
            for (var girl = 0; girl < 3; girl++)
            {
                var source = Path.Combine(root, "source-" + girl); Generate(source, girl);
                foreach (var complete in new[] { false, true }) CheckDeferredWriters(Path.Combine(root, girl + "-" + complete), source, complete);
            }
            Debug.Log("LOVEPLUS_STATE_WRITE_DEFERRED_HOST_OK cases=6 actual-summary/ConfigureLiveCommands/capture/complete/publication/disk/cancel/foreign/retired; controlled body, natural full route=0");
        }
        private static void CheckDeferredWriters(string directory, string source, bool complete)
        {
            Directory.CreateDirectory(directory);
            foreach (var name in new[] { "save01.json", "common-band-settings.json" })
                if (File.Exists(Path.Combine(source, name))) File.Copy(Path.Combine(source, name), Path.Combine(directory, name), true);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(persistent.TryLoad(), "Deferred writer source did not load.");
            var now = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var selected = persistent.StoryMode.LoverDiary.FindArchivedDay(now.AddDays(-1).Date);
            var day = LovePlusLoverDiaryDay.Restore(selected);
            Need(day.TryGetArchiveOwners(out var summaries, out _, out var indices), "Deferred writer archive owners missing.");
            var index = indices.First(value => LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(value)));
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
            var before = Source(persistent); var disk = File.ReadAllBytes(Path.Combine(directory, "save01.json"));
            using (var activity = new LovePlusLoverDeferredEventSession(baseline, selected, index, now, 0, 5, -1))
            {
                var other = (uint)((activity.Progression.LoverMode.GirlId + 1) % 3);
                var friend = activity.Progression.Relationship(other); friend.SetCharacterType(other == 2 ? 2 : 3);
                friend.NativePersonality.first = 7; friend.NativePersonality.second = 9;
                new LovePlusLoverDateParentReturn(activity.State).SetFlag(31, 0);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(activity.State, commands) { RejectGenericPortableCommands = true,
                    ScriptWeather = activity.State.NativeWeather.weather,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                vm.LoverScriptProcess.Configure(commands); activity.ConfigureLiveCommands(commands, vm);
                var hold = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 65000, "controlled-state-writer-boundary");
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(hold));
                activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                var foreign = new ScenarioRuntime(activity.State, commands) { LoverScriptProcess = vm.LoverScriptProcess };
                Need(foreign.Start(DeferredRoomScript(activity.RootToken, new[] { DeferredRoomCall(620, 0, 1, 31) })) ==
                    ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException, "Deferred writer borrowed another VM.");
                var body = DeferredRoomScript(activity.RootToken, new[] { DeferredRoomCall(93, 0, other), DeferredRoomCall(620, 1, 1, 31),
                    DeferredRoomCall(996, 2), DeferredRoomCall(1046, 3, 304), DeferredRoomCall(65000, 4), DeferredRoomCall(620, 5, 1, 31) });
                Need(vm.Start(body) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, hold),
                    "Actual deferred state writer did not reach its terminal wait: " + vm.Error);
                Need(friend.NativePersonality.first == 64 && friend.NativePersonality.second == (other == 2 ? 192 : 64) &&
                    friend.NativePersonality.previous_first == 7 && friend.NativePersonality.previous_second == 9 &&
                    activity.Progression.FriendMode.MailCallbacks.PersonalityChange == 0 &&
                    new LovePlusLoverDateParentReturn(activity.State).TryReadFlag(31, out var set) && set &&
                    new LovePlusLoverStatisticsState(activity.State).TryReadDateLocation(0, out var map, out _) && map == 304,
                    "Deferred writes did not reach actual private owners.");
                Need(before == Source(persistent) && disk.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, "save01.json"))),
                    "Pending deferred writers published into the live/disk source.");
                if (!complete)
                {
                    activity.Dispose();
                    Need(vm.Resume(hold) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                        "Cancelled deferred writer accepted its late callback.");
                }
                else
                {
                    Need(vm.Resume(hold) == ScenarioRuntimeStatus.Completed, "Deferred writer root did not END: " + vm.Error);
                    activity.Complete(vm);
                    Need(new LovePlusLoverStatisticsState(activity.State).TryReadDateLocation(0, out map, out _) && map == 304 &&
                        new LovePlusLoverDateParentReturn(activity.State).TryReadFlag(31, out set) && set,
                        "Deferred restoration discarded shared620/1046 writes.");
                    persistent.BeginEvent("lover-deferred-event"); persistent.SaveCompletedDeferredEvent(activity);
                    Need(persistent.TryLoad() && new LovePlusLoverStatisticsState(persistent.ScenarioState).TryReadDateLocation(0, out map, out _) && map == 304 &&
                        new LovePlusLoverDateParentReturn(persistent.ScenarioState).TryReadFlag(31, out set) && set,
                        "Deferred actual publication/disk restore lost620/1046.");
                }
            }
            if (!complete) Need(before == Source(persistent) && disk.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, "save01.json"))),
                "Cancelled deferred writes reached current or disk roots.");
        }
    }

    public static partial class LoverDateReturnTransactionSmokeTest
    {
        public static void RunRelationshipStateWritesFromCommandLine()
        {
            var failures = new List<Exception>();
            foreach (var complete in new[] { false, true })
            {
                try { CheckDateWriters(complete); }
                catch (Exception error)
                {
                    failures.Add(new InvalidOperationException("Date state-writer fixture complete=" + complete, error));
                    Debug.LogException(error);
                }
            }
            if (failures.Count != 0) throw new AggregateException("Date state-writer host checks failed.", failures);
            Debug.Log("LOVEPLUS_STATE_WRITE_DATE_HOST_OK cases=2 actual-BindStage/clock/Stage11-producer-plus-two-independent1046/93/620/996/cancel/foreign/retired/return/publication/disk; controlled stage bodies, natural full date=0");
        }
        private static void CheckDateWriters(bool complete)
        {
            var source = NewSave(); RelationshipStateWriteHostSmokeTest.Prepare(source);
            var before = LovePlusSaveCodec.Serialize(source); var database = LovePlusFriendConditionDatabase.LoadFromResources();
            using (var session = NewSession(LovePlusSaveCodec.Restore(source), database))
            using (var freeTime = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { }))
            {
                BeginArchive(session);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                var ability = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135);
                session.BindStage(commands, vm, _ => ScenarioCommandResult.Suspended(ability), _ => { }, _ => { }, freeTime);
                Need(StartMini(vm, Call(135), Call(133, 2)) == ScenarioRuntimeStatus.Suspended,
                    "Date writer preparation did not wait: " + WriterRuntimeState(vm));
                session.Preparation.SelectAbility(new[] { 0, 0, 0, 0 });
                Need(vm.Resume(ability) == ScenarioRuntimeStatus.Completed,
                    "Date writer preparation did not END: " + WriterRuntimeState(vm)); session.CompleteStage(vm);
                //Preparation133 admits only its actual next stage2. The next
                //VM owns normal Date133; only that VM may enter10 then11 and
                //produce remembered_map through the original native handler.
                commands = LovePlusNativeCommands.CreateDefault(null);
                vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                session.BindStage(commands, vm, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                Need(StartMini(vm, Call(133, 10), Call(133, 11)) == ScenarioRuntimeStatus.Completed,
                    "Date stage2 did not produce its remembered map and next stage: " + WriterRuntimeState(vm));
                session.CompleteStage(vm);
                commands = LovePlusNativeCommands.CreateDefault(null);
                vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                var hold = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 65000);
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(hold));
                session.BindStage(commands, vm, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                var map = unchecked((short)session.Date.Destination);
                Need(new LovePlusLoverStatisticsState(session.State).TryReadDateLocation(0, out var firstMap, out _) && firstMap == map,
                    "Actual stage11 did not run its separate original499810 producer.");
                var foreign = new ScenarioRuntime(session.State, commands);
                Need(StartMini(foreign, Call(996)) == ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException,
                    "Date writer accepted another VM.");
                Need(StartMini(vm, Call(93, 0), Call(620, 1, 31), Call(996), Call(1046, unchecked((uint)map)),
                    Call(1046, unchecked((uint)map)), Call(65000), Call(620, 1, 31), Call(133, 39)) == ScenarioRuntimeStatus.Suspended,
                    "Actual Date writers did not suspend: " + WriterRuntimeState(vm));
                RelationshipStateWriteHostSmokeTest.VerifyWritten(session.Progression, session.State, map, true, "Date");
                var statistics = new LovePlusLoverStatisticsState(session.State);
                Need(statistics.TryReadDateLocation(1, out firstMap, out _) && firstMap == map &&
                    statistics.TryReadDateLocation(2, out firstMap, out _) && firstMap == map &&
                    statistics.TryReadDateLocation(3, out firstMap, out _) && firstMap == -1,
                    "Date entry adapter added/removed a history invocation or deduplicated same map/time.");
                Need(LovePlusSaveCodec.Serialize(source) == before, "Date writers changed their source before completion.");
                if (!complete)
                {
                    session.Dispose();
                    Need(vm.Resume(hold) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                        "Cancelled Date writer accepted its late620 callback.");
                }
                else
                {
                    Need(vm.Resume(hold) == ScenarioRuntimeStatus.Completed,
                        "Date writer return body did not END: " + WriterRuntimeState(vm)); session.CompleteStage(vm);
                    session.CompleteReturn(session.Archive, LovePlusLoverTelephoneManagerSession.For(session.State).Capture(Scheduled), 0);
                    var path = Path.GetFullPath("build/relationship-state-write-host-20261114/date");
                    var store = new LovePlusJsonSaveStore(path); store.Save("writers", source);
                    var persistent = new LovePlusPersistentSession(store, "writers", () => Scheduled);
                    Need(persistent.TryLoad(), "Date writer publication source did not load.");
                    var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
                    persistent.BeginEvent("lover-date"); persistent.PublishCompletedLoverDate(session, baseline); persistent.Save();
                    Need(persistent.TryLoad(), "Published Date writers did not reload.");
                    RelationshipStateWriteHostSmokeTest.VerifyWritten(persistent.Progression, persistent.ScenarioState, map, true, "Published Date");
                }
            }
            Need(LovePlusSaveCodec.Serialize(source) == before, "Date completion/cancel changed its source document.");
        }
        private static string WriterRuntimeState(ScenarioRuntime vm) =>
            "status=" + vm.Status + " error=" + vm.Error + " ticket=" + vm.PendingTicket;
    }
}
