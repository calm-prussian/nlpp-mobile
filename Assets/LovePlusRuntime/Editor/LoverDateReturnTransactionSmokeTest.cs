using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Composition/lifecycle test with two tiny VMs, not an assertion
    /// that an original full date route or renderer was played. Each composed
    /// native operation has its separate unchanged-ARM differential fixture.</summary>
    public static partial class LoverDateReturnTransactionSmokeTest
    {
        private static readonly DateTime Scheduled = new DateTime(2012, 4, 15, 12, 0, 0);
        private static readonly LovePlusPlayerProfile Profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);

        public static void RunFromCommandLine()
        {
            var live = NewSave();
            var baseline = LovePlusSaveCodec.Serialize(live);
            var liveRestored = LovePlusSaveCodec.Restore(live);
            var transaction = LovePlusSaveCodec.Restore(live);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            using (var session = NewSession(transaction, database))
            using (var unrelated = NewSession(LovePlusSaveCodec.Restore(live), database))
            using (var freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => { }, generation => { }))
            {
                BeginArchive(session); BeginArchive(unrelated);
                var liveHost = LovePlusLoverTelephoneManagerSession.For(liveRestored.ScenarioState);
                var telephone = liveHost.Capture(Scheduled);
                var before = Capture(session);
                Reject(() => session.CompleteReturn(session.Archive, telephone, 0));
                Need(Capture(session) == before, "Return before VM admission changed transaction owners");
                var available = session.Preparation.AvailableGrades();
                var selected = available.Select(value => Math.Min(1, value)).ToArray();
                var pendingAbility = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135, "component ability selection");
                var preparationCommands = LovePlusNativeCommands.CreateDefault(null);
                var preparationVm = new ScenarioRuntime(session.State, preparationCommands);
                session.BindStage(preparationCommands, preparationVm, native => ScenarioCommandResult.Suspended(pendingAbility),
                    _ => { }, _ => { }, freeTime);
                Need(StartMini(preparationVm, LoverDateScriptSmokeTest.Call(135), LoverDateScriptSmokeTest.Call(158), LoverDateScriptSmokeTest.Call(133, 2)) ==
                    ScenarioRuntimeStatus.Suspended, "Preparation did not retain its real selection ticket");
                Reject(() => session.CompleteReturn(session.Archive, telephone, 0));
                session.Preparation.SelectAbility(selected);
                Need(preparationVm.Resume(pendingAbility, 0) == ScenarioRuntimeStatus.Completed, "Preparation component VM did not END");
                session.CompleteStage(preparationVm);

                var commands = LovePlusNativeCommands.CreateDefault(null);
                var finishTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 9000, "component terminal hold");
                commands.Register(9000, _ => ScenarioCommandResult.Suspended(finishTicket));
                var runtime = new ScenarioRuntime(session.State, commands);
                session.BindStage(commands, runtime, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                Need(StartMini(runtime, LoverDateScriptSmokeTest.Call(159), LoverDateScriptSmokeTest.Call(133, 39), LoverDateScriptSmokeTest.Call(9000)) ==
                    ScenarioRuntimeStatus.Suspended && session.Date.Stage == 39, "Terminal test did not reach its suspended stage39");
                before = Capture(session);
                Reject(() => session.CompleteReturn(session.Archive, telephone, 0));
                Need(Capture(session) == before, "Stage39 bypassed real VM END");
                Need(runtime.Resume(finishTicket, 0) == ScenarioRuntimeStatus.Completed, "Terminal component VM did not END");
                session.CompleteStage(runtime);
                Need(session.AtReturnBoundary, "Completed component VMs did not admit return");
                before = Capture(session);
                Reject(() => session.CompleteReturn(unrelated.Archive, telephone, 0));
                Need(Capture(session) == before, "Foreign archive changed transaction owners");

                var completeState = session.State.CaptureSnapshot();
                var partialState = session.State.CaptureSnapshot();
                partialState.native_values = partialState.native_values.Where(value => value.id != 0x4c410023).ToArray();
                session.State.RestoreSnapshot(partialState);
                before = Capture(session);
                Need(!session.Archive.TryStoreReturn(session.Preparation.SelectedGrades, session.Preparation.Biorhythm,
                    out var unavailableArchive, out var archiveError) && unavailableArchive == ushort.MaxValue &&
                    !string.IsNullOrEmpty(archiveError) && Capture(session) == before && !session.ReturnCompleted,
                    "Missing packed archive word was accepted by the archive return preflight");
                session.State.RestoreSnapshot(completeState);

                session.Evaluation.Add(90, 100);
                foreach (var flag in new uint[] { 1, 5, 15, 17, 18 }) session.Date.SetFlag(flag, true);
                var visits = new LovePlusLoverDateLocationVisits();
                visits.RestoreSnapshot(new LovePlusLoverDateLocationVisits.Snapshot
                { roots = new short[] { 101, 102, 103, -1 }, submaps = new short[] { 101, 102, 103, -1 }, count = 3 });
                session.Date.StoreLocationVisits(visits);
                session.MailRequests.Submit(5, 0);
                session.State.WriteBitFlag(0x0400039a, 1);
                var proposal = session.Outfit.Prepared.Coordinate.Temporary.Copy();
                var appointmentBefore = session.Progression.LoverMode.Appointments.CaptureSnapshot();
                var result = session.CompleteReturn(session.Archive, telephone, 0);
                Need(session.ReturnCompleted && session.Outfit.Completed && session.Outfit.Prepared.Coordinate.Temporary == null &&
                    result.Outfit.VisibleAppearanceRebuilt && result.ArchiveEvent != ushort.MaxValue, "Return did not close its real owners");
                Need(JsonConvert.SerializeObject(session.Progression.LoverMode.Appearance.date_descriptor_48) == JsonConvert.SerializeObject(proposal),
                    "Return did not persist the actual outfit proposal");
                var abilities = new LovePlusPlayerAbilityState(session.State);
                for (var axis = 0; axis < 4; axis++)
                    Need(abilities.Get(axis) == LovePlusLoverDatePowerRules.GradeValue(available[axis] - selected[axis]),
                        "Return did not publish remaining ability in the transaction");
                var appointmentAfter = session.Progression.LoverMode.Appointments.CaptureSnapshot();
                Need(appointmentAfter.records[0].status == 6 && appointmentAfter.draft_kind == appointmentBefore.draft_kind &&
                    appointmentAfter.draft_committed == appointmentBefore.draft_committed &&
                    JsonConvert.SerializeObject(appointmentAfter.draft) == JsonConvert.SerializeObject(appointmentBefore.draft),
                    "Return changed more than original appointment completion");
                VerifySavedOwners(session.State, session.Progression, result.ArchiveEvent);
                before = Capture(session);
                Reject(() => session.CompleteReturn(session.Archive, telephone, 0));
                Need(Capture(session) == before, "Duplicate return changed transaction owners");
                Need(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(liveRestored.Progression, liveRestored.ScenarioState,
                    live.revision, DateTimeOffset.Parse(live.saved_at_utc))) == baseline,
                    "Date return published any live state before final host acceptance");
                Need(JsonConvert.SerializeObject(liveHost.Capture(Scheduled)) == JsonConvert.SerializeObject(telephone),
                    "Date return published the live telephone owner");
                var saved = LovePlusSaveCodec.Capture(session.Progression, session.State, 2);
                var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/date-return-transaction-save"));
                store.Save("return", saved); Need(store.TryLoad("return", out var loaded), "Complete return disk save missing");
                var restored = LovePlusSaveCodec.Restore(loaded);
                VerifySavedOwners(restored.ScenarioState, restored.Progression, result.ArchiveEvent);
                Need(JsonConvert.SerializeObject(restored.Progression.LoverMode.Appearance) ==
                    JsonConvert.SerializeObject(session.Progression.LoverMode.Appearance), "Returned outfit lost on disk restore");
                Need(new LovePlusPlayerAbilityState(restored.ScenarioState).Snapshot().SequenceEqual(abilities.Snapshot()),
                    "Remaining ability lost on disk restore");
                VerifyPublication(session, live, result.ArchiveEvent);
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_RETURN_TRANSACTION_OK: two component VMs with genuine END/tickets; wrong archive, pending VM, duplicate return, live isolation and complete owner disk save. This is not a full original-route/render test.");
        }

        private static void VerifyPublication(LovePlusLoverDateSession date, LovePlusSaveDocument source, ushort archiveEvent)
        {
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath,
                "../build/lover-implementation-20261024/date-return-publication-save"));
            store.Save("publish", source);
            var persistent = new LovePlusPersistentSession(store, "publish", () => Scheduled);
            Need(persistent.TryLoad(), "Publication source save missing");
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                persistent.Revision, storyMode: persistent.StoryMode);
            Reject(() => persistent.PublishCompletedLoverDate(date, baseline));
            persistent.BeginEvent("lover-date");
            Reject(() => persistent.Save());
            var ability = new LovePlusPlayerAbilityState(persistent.ScenarioState);
            var original = ability.Get(0); ability.Set(0, original - 1);
            Reject(() => persistent.PublishCompletedLoverDate(date, baseline));
            Need(persistent.Progression.ActiveEventId == "lover-date" && ability.Get(0) == original - 1 &&
                persistent.Progression.LoverMode.Appointments.Record(0).Status != 6,
                "Publication conflict lost active event or partially published date");
            ability.Set(0, original);
            persistent.PublishCompletedLoverDate(date, baseline);
            Need(persistent.CanSave && persistent.Progression.IsAtEventBoundary &&
                !ReferenceEquals(date.State, persistent.ScenarioState) && !ReferenceEquals(date.Progression, persistent.Progression),
                "Publication did not establish independent completed roots");
            VerifySavedOwners(persistent.ScenarioState, persistent.Progression, archiveEvent);
            Reject(() => persistent.PublishCompletedLoverDate(date, baseline));
            var saved = persistent.Save(DateTimeOffset.UnixEpoch.AddDays(1));
            Need(saved.revision == source.revision + 1, "Completed date save revision did not advance once");
            var reloaded = new LovePlusPersistentSession(store, "publish", () => Scheduled);
            Need(reloaded.TryLoad(), "Published date failed to load");
            VerifySavedOwners(reloaded.ScenarioState, reloaded.Progression, archiveEvent);
            Need(JsonConvert.SerializeObject(reloaded.Progression.LoverMode.Appearance) ==
                JsonConvert.SerializeObject(date.Progression.LoverMode.Appearance), "Publication save lost returned outfit");
        }

        private static LovePlusSaveDocument NewSave()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(Scheduled); appointments.SelectSpot(201); appointments.CommitDraft(false);
            var game = new ScenarioGameState();
            new LovePlusLoverStatisticsState(game).InitializeNewSave();
            new LovePlusLoverFashionHistory(game).InitializeNewSave();
            new LovePlusLoverSpecialItemState(game).InitializeNewSave();
            new LovePlusLoverDateArchiveHistory(game).InitializeNewSave();
            LovePlusLoverDateArchiveStore.InitializeNewSave(game);
            LovePlusLoverDateMailRequests.InitializeNewSave(game);
            new LovePlusLoverMailDateEffects(game).InitializeNewSave();
            new LovePlusLoverDateParentReturn(game).InitializeNewSave();
            new LovePlusQuestOutcomeHistory(game).InitializeNewSave();
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(game).Set(axis, 255);
            var mail = progression.FriendMode.Communications.Receive(0, 0, 0, 0, 0, 237);
            new LovePlusLoverMailDateEffects(game).ObserveDateReplyEnabled(mail, true);
            var document = LovePlusSaveCodec.Capture(progression, game, 1, DateTimeOffset.UnixEpoch);
            document.progression.profile_confession_date = new DateTime(2012, 4, 9).ToString("O");
            return document;
        }

        private static LovePlusLoverDateSession NewSession(LovePlusLoadedSave restored, LovePlusFriendConditionDatabase database)
            => new LovePlusLoverDateSession(restored.ScenarioState, restored.Progression, Profile,
                LovePlusLoverDateEntryContext.FromMainDateTask(restored.Progression.LoverMode.Appointments, Scheduled), database,
                LovePlusLoverDateMailRequests.FromGameState(restored.ScenarioState), _ => false, (_, clock) => false);

        private static void BeginArchive(LovePlusLoverDateSession session)
        {
            //Use production41d7ac logic over THIS session's actual prepared
            //owner. A fixture descriptor from a different outfit would be false evidence.
            var descriptor = LovePlusVisibleFashion.PrepareLover(0, session.Outfit.Prepared.Coordinate.Appearance,
                0, 0, 0, 1, null, session.Progression.LoverMode.Appearance, filterBackground: false);
            session.BeginArchive(descriptor.ToNativeDescriptor());
        }

        private static void VerifySavedOwners(ScenarioGameState game, LovePlusProgressionState progression, ushort archiveEvent)
        {
            Need(new LovePlusLoverDateAngerState(game).Count == 1 && new LovePlusLoverDateNeglectState(game).Count == 1 &&
                new LovePlusLoverDateAngerState(game).TryReadPrevious(out var angerPrevious) && angerPrevious == 0 &&
                new LovePlusLoverDateNeglectState(game).TryReadPrevious(out var neglectPrevious) && neglectPrevious == 0,
                "Date failure increments were lost/repeated across stages, publication or disk save.");
            Need(game.ReadBitFlag(0x0400039a) == 0, "Return story flag not cleared");
            var statistics = new LovePlusLoverStatisticsState(game);
            Need(statistics.TryReadLatestDateResult(out var grade) && grade == 4, "Date result history missing");
            Need(progression.LoverMode.Appointments.Record(0).Status == 6, "Executed appointment lost");
            var mail = new LovePlusLoverMailDateEffects(game);
            Need(mail.TryReadSpecialVisitCount(out var visits) && visits == 3 &&
                mail.TryReadDateReplyEnabled(progression.FriendMode.Communications.Mail[0], out var reply) && !reply,
                "Return mail visit/reply cleanup missing");
            Need(LovePlusLoverDateMailRequests.FromGameState(game).Count == 1, "Queued result mail missing");
            var telephone = new LovePlusLoverDateParentReturn(game);
            Need(telephone.TryReadFlag(41, out var finished) && finished && telephone.TryReadFlag(30, out var dateFlag) && dateFlag &&
                telephone.TryReadFlag(25, out var best) && best, "Return telephone flags missing");
            var quest = new LovePlusQuestOutcomeHistory(game);
            foreach (var index in new uint[] { 2, 6, 7, 9, 10 })
                Need(quest.TryRead(index, out var history) && history == 1, "Return quest history missing");
            Need(new LovePlusLoverDateArchiveHistory(game).CountRecent(3, Scheduled, 30) == 1, "Date entry history missing or duplicated");
            Need(LovePlusLoverDateArchiveStore.TryRead(game, out var archive) && archive.CaptureSnapshot().events[archiveEvent].used != 0 &&
                archive.CaptureSnapshot().words.Any(word => word.sequence != ushort.MaxValue), "Typed date archive missing");
        }

        private static string Capture(LovePlusLoverDateSession session)
            => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(session.Progression, session.State, 1, DateTimeOffset.UnixEpoch));

        private static ScenarioRuntimeStatus StartMini(ScenarioRuntime runtime, params ScenarioOperation[] operations)
            => runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } }
            });

        private static void Reject(Action action)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "Invalid date return was admitted");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
