using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendScheduleBoundaryAuditSmokeTest
    {
        public static void RunFromCommandLine()
        {
            CheckRollbackAndSuccessfulRetry();
            CheckInterruptedSaveReload();
            CheckCheckpointScopeAndShape();
            CheckHostAbortRebindAndLoginDate();
            CheckProcessRandomLoadAndSlotLifetime();
            CheckCheckpointRestoresBoundProcessRandom();
            Debug.Log("LOVEPLUS_FRIEND_SCHEDULE_BOUNDARY_RECOVERY_OK");
        }

        public static void RunPlanningAuditFromCommandLine()
        {
            // Controlled STAT rows share a token; find a seed that also keeps
            // the selected source row while the real selector draws again.
            // This diagnoses the Unity refresh seam, not native reentry lifetime.
            for (uint seed = 1; seed <= 64; seed++)
            {
                var state = new ScenarioGameState();
                var initial = state.CaptureSnapshot();
                initial.random_state = seed;
                initial.random_state_words = Array.Empty<uint>();
                state.RestoreSnapshot(initial);
                state.WriteBitFlag(0x94000002u, 1);
                var story = new LovePlusStoryModeState();
                var action = new LovePlusNormalActionDefinition("boundary-planning", "Boundary planning",
                    new LovePlusScheduleAction(0x0c), Array.Empty<int>(), new[] { 0, 1, 2, 3 },
                    new[] { 100, 0, 0, 0, 0 },
                    Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<int>)new[] { 0, 0, 0, 0 }).ToArray(),
                    0, 0, LovePlusStoryContentStatus.Verified, "Controlled planning storage fixture", null);
                var content = new LovePlusScheduleContent(new[] { action }, Array.Empty<LovePlusStoryEventCondition>());
                var session = new LovePlusStoryModeSession(new LovePlusProgressionState(), state, story, content,
                    new LovePlusFriendScheduleEventResolver(DuplicateTokenQuery()));
                session.BeginOpening();
                session.CompleteOpeningAndBuildSchedule(1);
                var before = state.CaptureSnapshot().random_state_words;
                var changed = session.RefreshPlanningScheduleIfEventSetChanged(1);
                var after = state.CaptureSnapshot().random_state_words;
                // A source row is part of StableEventId even for identical tokens.
                // Find a deterministic fixture selecting the same row both times.
                if (changed || before.SequenceEqual(after)) continue;
                Debug.Log("LOVEPLUS_FRIEND_PLANNING_REFRESH_AUDIT " + JsonConvert.SerializeObject(new
                {
                    seed,
                    directory_changed = changed,
                    random_state_changed = !before.SequenceEqual(after),
                    random_before = before,
                    random_after = after,
                    scope = "Unity characterization only; native save/reentry lifetime remains unverified"
                }));
                return;
            }
            throw new InvalidOperationException("No unchanged planning directory in bounded diagnostic seeds.");
        }

        private static void CheckRollbackAndSuccessfulRetry()
        {
            WithStore(store =>
            {
                var persistent = CreateExecutingOrdinaryEvent(store);
                var baseline = Snapshot(persistent);
                var token = Session(persistent).CurrentExecutingEvent.Token;
                var grade = persistent.StoryMode.LastNormalResult.Grade;
                persistent.BeginScheduledEventCheckpoint();
                persistent.Save();
                persistent.BeginEvent("boundary-audit-script");
                ApplyPartialScriptEffects(persistent);
                persistent.AbortEvent();
                // Reproduce the old path: AbortEvent alone retains command writes.
                Require(Snapshot(persistent) != baseline,
                    "control must reproduce partial effects retained by AbortEvent alone");
                Require(persistent.RollbackScheduledEventCheckpoint(), "checkpoint rolls back");
                Require(Snapshot(persistent) == baseline,
                    "rollback restores every persistent root, not only flags/abilities");
                var session = Session(persistent); // Rebind, as the host must do.
                session.AbortScheduledEvent("injected failure after persistent script writes");
                persistent.Save();

                persistent = Load(store);
                session = Session(persistent);
                var beforeRetryRandom = persistent.ScenarioState.CaptureSnapshot().random_state_words;
                session.RecoverFromFault();
                Require(session.CurrentExecutingEvent.Token == token &&
                    persistent.StoryMode.LastNormalResult.Grade == grade &&
                    persistent.Progression.Calendar.DayPart == 0 &&
                    beforeRetryRandom.SequenceEqual(persistent.ScenarioState.CaptureSnapshot().random_state_words),
                    "recovered ordinary event preserves selected token/grade/time/RNG");
                persistent.BeginScheduledEventCheckpoint();
                persistent.Save();
                persistent.BeginEvent("boundary-audit-script");
                ApplyPartialScriptEffects(persistent);
                persistent.CompleteEvent(recordCompletion: true);
                session.CompleteScheduledEvent();
                persistent.CommitScheduledEventCheckpoint();
                session.SettleNormalResult();
                var expected = Snapshot(persistent);
                persistent.Save();
                var loaded = Load(store);
                Require(!loaded.HasScheduledEventCheckpoint && Snapshot(loaded) == expected,
                    "successful retry commits exactly one copy of all effects and survives reload");
                Require(loaded.Progression.Relationship(0).Friendship == 7 &&
                    loaded.ScenarioState.ReadGlobal(43) == 9 &&
                    LovePlusFriendQuestState.IsActive(loaded.ScenarioState, 120) &&
                    loaded.Progression.Calendar.DayPart == 1,
                    "counter/relationship/quest writes occur once; ordinary Estimate advances once");
            });
        }

        private static void CheckInterruptedSaveReload()
        {
            WithStore(store =>
            {
                var persistent = CreateExecutingOrdinaryEvent(store);
                var baseline = Snapshot(persistent);
                persistent.BeginScheduledEventCheckpoint();
                persistent.Save();
                persistent.BeginEvent("interrupted-script");
                ApplyPartialScriptEffects(persistent);
                persistent.AbortEvent();
                // Even an error path that saves dirty state cannot turn it into
                // the restart boundary. The persisted checkpoint is authoritative.
                persistent.Save();
                var revision = persistent.Revision;
                var loaded = Load(store);
                Require(loaded.HasScheduledEventCheckpoint && Snapshot(loaded) == baseline &&
                    loaded.Revision == revision,
                    "process restart restores pre-script roots without decreasing save revision");
                loaded.BeginScheduledEventCheckpoint();
                Require(loaded.RollbackScheduledEventCheckpoint() && Snapshot(loaded) == baseline,
                    "reentering a persisted checkpoint does not capture dirty replacement state");
                Require(!loaded.RollbackScheduledEventCheckpoint(), "rollback is consumed once");
            });
        }

        private static void CheckCheckpointScopeAndShape()
        {
            WithStore(store =>
            {
                var persistent = new LovePlusPersistentSession(store);
                var rejected = false;
                try { persistent.BeginScheduledEventCheckpoint(); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "new game/opening is outside the scheduled checkpoint scope");
                persistent = CreateExecutingOrdinaryEvent(store);
                persistent.BeginEvent("active-vm-cannot-be-a-boundary");
                rejected = false;
                try { persistent.BeginScheduledEventCheckpoint(); }
                catch (InvalidOperationException) { rejected = true; }
                Require(rejected, "active VM cannot be captured as a restart checkpoint");
                persistent.AbortEvent();
                persistent.BeginScheduledEventCheckpoint();
                var document = persistent.Save();
                // Reject arbitrary nested checkpoint chains without recursion.
                document.scheduled_event_checkpoint.scheduled_event_checkpoint =
                    LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        0, storyMode: persistent.StoryMode);
                rejected = false;
                try { LovePlusSaveCodec.Serialize(document); }
                catch (FormatException) { rejected = true; }
                Require(rejected, "nested checkpoint payloads are rejected");
            });
        }

        private static void CheckHostAbortRebindAndLoginDate()
        {
            WithStore(store =>
            {
                var persistent = CreateExecutingOrdinaryEvent(store);
                var date = persistent.Progression.LoginDayCounter.LastObservedDate.Value;
                var originalCounter = persistent.Progression.LoginDayCounter.Value;
                persistent.BeginScheduledEventCheckpoint();
                persistent.Save();
                persistent = Load(store);
                // LoadSelectedSaveSlot -> ObserveLoadedLoginDate -> Save ->
                // StartOrContinueStory -> StopOriginalScenario -> boundary abort.
                Require(persistent.ObserveLoginDate(date.AddDays(2)), "new login date is observed");
                persistent.Save();
                var beforeScript = Snapshot(persistent);
                var oldProgression = persistent.Progression;
                var oldState = persistent.ScenarioState;
                var oldStory = persistent.StoryMode;
                persistent.BeginEvent("host-boundary-test");
                ApplyPartialScriptEffects(persistent);
                var gameObject = new GameObject("Friend schedule boundary host fixture");
                gameObject.SetActive(false);
                try
                {
                    var host = gameObject.AddComponent<LovePlusDemoBootstrap>();
                    var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, flags).SetValue(host, value);
                    object Get(string name) => typeof(LovePlusDemoBootstrap).GetField(name, flags).GetValue(host);
                    Set("persistentSession", persistent);
                    Set("storyModeContent", LovePlusStoryModeDemoContent.Create());
                    Set("storyModeSession", Session(persistent));
                    Set("activeOpeningProfile", oldProgression.OpeningProfile);
                    Set("activeScenarioState", oldState);
                    var abort = typeof(LovePlusDemoBootstrap).GetMethod("AbortScheduledScriptAtBoundary", flags);
                    abort.Invoke(host, new object[] { "Injected host VM failure" });
                    Require(!ReferenceEquals(persistent.Progression, oldProgression) &&
                        !ReferenceEquals(persistent.ScenarioState, oldState) &&
                        !ReferenceEquals(persistent.StoryMode, oldStory) &&
                        Get("activeScenarioState") == null &&
                        ReferenceEquals(Get("activeOpeningProfile"), persistent.Progression.OpeningProfile),
                        "actual host rollback replaces and rebinds persistent model roots");
                    var rebound = (LovePlusStoryModeSession)Get("storyModeSession");
                    Require(ReferenceEquals(rebound.StoryMode, persistent.StoryMode) &&
                        persistent.StoryMode.Phase == LovePlusStoryModePhase.Faulted,
                        "actual host session points at restored fault boundary");
                    // Error display followed by summary cleanup must not abort twice.
                    abort.Invoke(host, new object[] { "Repeated cleanup after error page" });
                    rebound.RecoverFromFault();
                    Require(Snapshot(persistent) == beforeScript,
                        "host retry restores pre-script state including observed login metadata");
                    persistent.Save();
                    var loaded = Load(store);
                    Require(loaded.Progression.LoginDayCounter.Value == originalCounter + 2 &&
                        loaded.Progression.LoginDayCounter.LastObservedDate == date.AddDays(2) &&
                        !loaded.ObserveLoginDate(date.AddDays(2)),
                        "pending-load login increment survives rollback/reload exactly once");
                }
                finally { UnityEngine.Object.DestroyImmediate(gameObject); }
            });
        }

        private static void CheckProcessRandomLoadAndSlotLifetime()
        {
            WithStore(store =>
            {
                var stream = new ScenarioRandomStream(27);
                var first = new LovePlusPersistentSession(store, "first", processRandom: stream);
                first.ScenarioState.WriteGlobal(43, 11);
                first.Save();
                var savedRandom = first.ScenarioState.CaptureRandomState();
                first.ScenarioState.NextRandom(100);
                var continuedRandom = first.ScenarioState.CaptureRandomState();
                Require(!savedRandom.SequenceEqual(continuedRandom), "positive RNG draw control");
                first.ScenarioState.WriteGlobal(43, 22);
                Require(first.TryLoad() && first.ScenarioState.ReadGlobal(43) == 11 &&
                    first.ScenarioState.CaptureRandomState().SequenceEqual(continuedRandom),
                    "ordinary load restores game fields without rewinding the process RNG");

                var second = new LovePlusPersistentSession(store, "second", processRandom: stream);
                Require(second.ScenarioState.CaptureRandomState().SequenceEqual(continuedRandom),
                    "selecting an empty slot does not reseed the process RNG");
                second.ScenarioState.NextRandom(100);
                second.Save();
                var sharedRandom = second.ScenarioState.CaptureRandomState();
                first.StartNewGame(deleteExistingSave: false);
                Require(first.ScenarioState.CaptureRandomState().SequenceEqual(sharedRandom),
                    "starting a profile retains the shared process stream");
                Require(first.TryLoad() && first.ScenarioState.CaptureRandomState().SequenceEqual(sharedRandom),
                    "switching back to a saved slot does not restore its snapshot RNG");

                var freshProcess = new ScenarioRandomStream(99);
                var restarted = new LovePlusPersistentSession(store, "first", processRandom: freshProcess);
                var processStart = restarted.ScenarioState.CaptureRandomState();
                Require(restarted.TryLoad() &&
                    restarted.ScenarioState.CaptureRandomState().SequenceEqual(processStart) &&
                    !processStart.SequenceEqual(savedRandom),
                    "cold process load retains the new process seed");
            });
        }

        private static void CheckCheckpointRestoresBoundProcessRandom()
        {
            WithStore(store =>
            {
                var stream = new ScenarioRandomStream(1);
                var persistent = CreateExecutingOrdinaryEvent(store, stream);
                var baseline = persistent.ScenarioState.CaptureRandomState();
                persistent.BeginScheduledEventCheckpoint();
                persistent.Save();
                persistent.ScenarioState.NextRandom(100);
                var freshProcess = new ScenarioRandomStream(99);
                var restarted = new LovePlusPersistentSession(store, processRandom: freshProcess);
                Require(restarted.TryLoad() && restarted.HasScheduledEventCheckpoint &&
                    restarted.ScenarioState.CaptureRandomState().SequenceEqual(baseline),
                    "explicit interrupted-script checkpoint restores its boundary RNG");
                restarted.ScenarioState.NextRandom(100);
                Require(restarted.RollbackScheduledEventCheckpoint() &&
                    restarted.ScenarioState.CaptureRandomState().SequenceEqual(baseline),
                    "in-process checkpoint rollback also restores the shared stream");
                var observer = new ScenarioGameState();
                observer.BindRandomStream(freshProcess);
                Require(observer.CaptureRandomState().SequenceEqual(baseline),
                    "checkpoint rollback keeps host stream and restored model bound together");
                Session(restarted).AbortScheduledEvent("Controlled fault after rollback");
                restarted.Save();
                var faultReload = new LovePlusPersistentSession(store,
                    processRandom: new ScenarioRandomStream(314));
                Require(faultReload.TryLoad() &&
                    faultReload.StoryMode.Phase == LovePlusStoryModePhase.Faulted &&
                    faultReload.ScenarioState.CaptureRandomState().SequenceEqual(baseline),
                    "persisted fault retry retains boundary RNG after optional checkpoint clears");
                var titleProcess = new ScenarioRandomStream(812);
                var normalSecondSlot = new LovePlusPersistentSession(store, "second",
                    processRandom: titleProcess);
                normalSecondSlot.Save();
                normalSecondSlot.ScenarioState.NextRandom(100);
                var titleRandom = normalSecondSlot.ScenarioState.CaptureRandomState();
                var unselectedPreview = new LovePlusPersistentSession(store);
                Require(unselectedPreview.TryLoad() &&
                    unselectedPreview.StoryMode.Phase == LovePlusStoryModePhase.Faulted,
                    "title preview loads the unselected faulted first slot");
                var selectedSecondSlot = new LovePlusPersistentSession(store, "second",
                    processRandom: titleProcess);
                Require(selectedSecondSlot.TryLoad() &&
                    selectedSecondSlot.ScenarioState.CaptureRandomState().SequenceEqual(titleRandom),
                    "unselected title preview cannot rewind the selected second slot's process stream");
                restarted.ScenarioState.NextRandom(100);
                Require(observer.CaptureRandomState().SequenceEqual(
                    restarted.ScenarioState.CaptureRandomState()), "retry continues the same shared stream");
            });
        }

        private static LovePlusPersistentSession CreateExecutingOrdinaryEvent(
            LovePlusJsonSaveStore store, ScenarioRandomStream processRandom = null)
        {
            var persistent = new LovePlusPersistentSession(store, processRandom: processRandom);
            persistent.StartNewGame(new LovePlusPlayerProfile("测试", "主人公", "てすと", "しゅじんこう", 7, 22),
                new DateTime(2012, 4, 9));
            var state = persistent.ScenarioState;
            var random = state.CaptureSnapshot();
            random.random_state = 1;
            random.random_state_words = Array.Empty<uint>();
            state.RestoreSnapshot(random);
            state.WriteBitFlag(0x94000005u, 1);
            new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
            var session = Session(persistent);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(1);
            for (var slot = 0; slot < 4; slot++)
                session.CommitCandidate(slot, persistent.StoryMode.CurrentDaySchedule.Slots[slot].Candidates
                    .Select((candidate, index) => new { candidate, index })
                    .OrderBy(value => value.candidate.Action.Category == 0x03 ? 0 : 1)
                    .First(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                        !value.candidate.EventState.IsEvent).index);
            session.ConfirmSchedule();
            var execution = session.ExecuteNextSlot();
            Require(execution.IsStoryEvent && persistent.StoryMode.LastNormalResult.NeedsSettlement,
                "real original query selects ordinary p011 before Estimate");
            return persistent;
        }

        private static LovePlusStoryModeSession Session(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());

        private static void ApplyPartialScriptEffects(LovePlusPersistentSession persistent)
        {
            // Controlled side-effect prefix: no forced production unlock or
            // invented original script. Exercise all persistent owner classes.
            var state = persistent.ScenarioState;
            state.WriteGlobal(43, state.ReadGlobal(43) + 9);
            state.WriteBitFlag(0x94000006u, 1);
            state.NextRandom(100);
            new LovePlusPlayerAbilityState(state).Set(0, 123);
            persistent.Progression.Relationship(0).AddFriendship(7);
            persistent.Progression.FriendMode.MailCallbacks.Add10(11);
            LovePlusFriendQuestState.Activate(state, 120);
        }

        private static string Snapshot(LovePlusPersistentSession persistent) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 0, new DateTimeOffset(2026, 10, 22, 0, 0, 0, TimeSpan.Zero),
                persistent.StoryMode));

        private static LovePlusPersistentSession Load(LovePlusJsonSaveStore store)
        {
            var persistent = new LovePlusPersistentSession(store);
            Require(persistent.TryLoad(), "fixture save loads");
            return persistent;
        }

        private static void WithStore(Action<LovePlusJsonSaveStore> run)
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-boundary-" + Guid.NewGuid().ToString("N"));
            try { run(new LovePlusJsonSaveStore(root)); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static LovePlusFriendConditionDatabase DuplicateTokenQuery()
        {
            var bytes = (byte[])LovePlus.Content.LovePlusResources.Load<TextAsset>(LovePlusFriendConditionDatabase.ResourcePath).bytes.Clone();
            var chunks = new Dictionary<string, int>();
            for (var offset = 8; offset < bytes.Length;)
            {
                var length = BitConverter.ToInt32(bytes, offset + 4);
                chunks.Add(Encoding.ASCII.GetString(bytes, offset, 4), offset + 8);
                offset += 8 + length;
            }
            void Write(int offset, byte[] value) => Buffer.BlockCopy(value, 0, bytes, offset, value.Length);
            Array.Clear(bytes, chunks["NODE"], LovePlusFriendConditionDatabase.OriginalNodeCount * 10);
            Array.Clear(bytes, chunks["COND"], 12);
            var hash = LovePlusFriendConditionDatabase.NameHash("condition_050tkn_chara_type_event");
            for (var index = 0; index < LovePlusFriendConditionDatabase.OriginalQueryCount; index++)
            {
                var offset = chunks["NPOS"] + index * 8;
                Write(offset + 4, BitConverter.GetBytes(BitConverter.ToUInt32(bytes, offset) == hash ? 10u : 0u));
            }
            Write(chunks["NODE"] + 12, BitConverter.GetBytes((ushort)2));
            for (ushort index = 0; index < 2; index++)
            {
                var offset = chunks["SINF"] + index * 16;
                Array.Clear(bytes, offset, 16);
                Write(offset, BitConverter.GetBytes(0x140017002804000aul));
                Write(chunks["U16B"] + index * 2, BitConverter.GetBytes(index));
            }
            return LovePlusFriendConditionDatabase.Parse(bytes);
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
    }
}
