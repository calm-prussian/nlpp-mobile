using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Live original Date stages produce the actual archive; the
    /// independent host then replays its real tokens from the original stage1.
    /// Rendering waits use the existing explicit headless presentation seam.</summary>
    public static class LoverDateReplayJourneySmokeTest
    {
        public static void RunFromCommandLine() => Run(false);
        public static void RunDailyFromCommandLine() => Run(true);
        private static void Run(bool daily)
        {
            var previous = LoverDateSessionSmokeTest.ReplayObserver;
            var previousSelector = LoverDateSessionSmokeTest.ReplayChoiceSelector;
            var previousStarter = LoverDateSessionSmokeTest.ReplayArchiveStarter;
            var previousSetup = LoverDateSessionSmokeTest.ReplayEntryFixtureSetup;
            var previousPreparation = LoverDateSessionSmokeTest.ReplayPreparationSelection;
            var previousProvider = LoverDateSessionSmokeTest.ReplayEntrySaveProvider;
            var previousCase = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE");
            var previousDate = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_DATE");
            var traces = new List<string>();
            LovePlusSaveDocument continuation = null;
            var replayed = false;
            try
            {
                if (previous != null || previousStarter != null || previousSetup != null || previousPreparation != null || previousProvider != null)
                    throw new InvalidOperationException("A Date replay observer is already active.");
                //The standard ordinary complete Date, independently for three
                //girls. An explicit caller filter is respected for diagnosis.
                if (string.IsNullOrEmpty(previousCase)) Environment.SetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE", "1");
                LoverDateSessionSmokeTest.ReplayObserver = (live, context, first, profile) =>
                {
                    if (live.Date.CaptureSnapshot().choice_replay.choices.Any(value => value == 2))
                    {
                        traces.Add(Replay(live, context, first, profile)); replayed = true;
                    }
                    else
                    {
                        //Some girls have mandatory first conversations with
                        //one eligible token and no choice. Finish and retain
                        //their real writes before another normal appointment.
                        var completed = live.Archive.HasDailyArchive ? PublishAndReloadDaily(live, context) :
                            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(live.Progression, live.State, 1,
                                DateTimeOffset.UnixEpoch, LovePlusSaveCodec.Restore(context).StoryMode));
                        continuation = LovePlusSaveCodec.Capture(completed.Progression, completed.ScenarioState, 1,
                            DateTimeOffset.UnixEpoch, completed.StoryMode);
                        Debug.Log("LOVEPLUS_DATE_REPLAY_PRELUDE_SAVED: girl=" + live.Progression.LoverMode.GirlId +
                            " date=" + live.Entry.ExecutedAt.ToString("yyyy-MM-dd") + " choice2=absent");
                    }
                };
                LoverDateSessionSmokeTest.ReplayEntrySaveProvider = _ => continuation;
                LoverDateSessionSmokeTest.ReplayChoiceSelector = (live, candidates) =>
                    IsCafeRecording(live) && candidates.Count >= 2 ? 1 : (int?)null;
                //The normal preparation menu grants one invitation through
                //Power effect6 and cafe conversation through effect4. The
                //original invitation, stage4 and stage7's152(4/5) gate execute
                //normally; no host stage/qualification is injected.
                LoverDateSessionSmokeTest.ReplayPreparationSelection = _ => new[] { 2, 2, 2, 0 };
                if (daily)
                {
                    //Explicit post-confession fixture input, before any entry
                    //context is captured; this is not a natural Profile test.
                    LoverDateSessionSmokeTest.ReplayEntryFixtureSetup = progression =>
                    {
                        progression.OpeningProfile.SetRoomStyle(1);
                        //This explicit post-confession fixture must also end
                        //Friend mode, as the actual confession transition does.
                        //Otherwise constructing the normal scheduler rightly
                        //initializes its still-active Friend mail/clock owner.
                        progression.FriendMode.Complete(progression.LoverMode.GirlId);
                    };
                    LoverDateSessionSmokeTest.ReplayArchiveStarter = StartDailyArchive;
                }
                var failures = new List<Exception>();
                for (var girl = 0; girl < 3; girl++)
                {
                    continuation = null; replayed = false;
                    var date = string.IsNullOrEmpty(previousDate) ? new DateTime(2012, 4, 15, 12, 0, 0) :
                        DateTime.Parse(previousDate, System.Globalization.CultureInfo.InvariantCulture);
                    try
                    {
                        for (var visit = 0; visit < 8 && !replayed; visit++)
                        {
                            Environment.SetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_DATE", date.AddDays(visit * 7).ToString("O"));
                            LoverDateSessionSmokeTest.RunSingleGirl(girl);
                        }
                        if (!replayed) throw new InvalidOperationException("Eight normal saved Date visits did not produce a recorded Cafe choice2 for girl=" + girl);
                    }
                    catch (Exception error) { failures.Add(error); }
                }
                if (failures.Count != 0) throw new AggregateException("Actual saved Cafe/replay journeys", failures);
                if (traces.Count != 3) throw new InvalidOperationException("The full replay journey did not capture all three girls.");
                Debug.Log((daily ? "LOVEPLUS_DATE_REPLAY_DAILY_JOURNEY_OK " : "LOVEPLUS_DATE_REPLAY_JOURNEY_OK ") + string.Join(" | ", traces));
            }
            finally
            {
                LoverDateSessionSmokeTest.ReplayObserver = previous;
                LoverDateSessionSmokeTest.ReplayChoiceSelector = previousSelector;
                LoverDateSessionSmokeTest.ReplayArchiveStarter = previousStarter;
                LoverDateSessionSmokeTest.ReplayEntryFixtureSetup = previousSetup;
                LoverDateSessionSmokeTest.ReplayPreparationSelection = previousPreparation;
                LoverDateSessionSmokeTest.ReplayEntrySaveProvider = previousProvider;
                Environment.SetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE", previousCase);
                Environment.SetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_DATE", previousDate);
            }
        }

        private static bool StartDailyArchive(LovePlusLoverDateSession live, LovePlusSaveDocument entryContext, byte[] descriptor)
        {
            var entry = LovePlusSaveCodec.Restore(entryContext);
            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
            var homeSource = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_REPLAY_HOME_SOURCE") == "1";
            if (entry.StoryMode.Phase == LovePlusStoryModePhase.NewGameSetup)
                entry.StoryMode.SetProfile(profile);
            if (homeSource && entry.StoryMode.LoverCurrentDay == null)
            {
                //Explicit post-guide Home fixture, established before the real
                //Date capture. Never initialize Home over an existing archive:
                //that fresh-relationship constructor creates an empty Diary.
                entry.StoryMode.BeginOpening();
                entry.StoryMode.CompleteOpening();
                entry.StoryMode.CompleteFriendMode();
                LovePlusLoverResultMailDelivery.InitializeNewSave(live.State);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live.State);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(live.State, live.Progression.LoverMode.GirlId);
                var scheduler = new LovePlusStoryModeSession(live.Progression, live.State,
                    entry.StoryMode, LovePlusStoryModeDemoContent.Create());
                scheduler.InitializeLoverHome(observedTime: live.Entry.ExecutedAt);
                live.State.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(live.State);
            }
            else if (homeSource)
            {
                var scheduler = new LovePlusStoryModeSession(live.Progression, live.State,
                    entry.StoryMode, LovePlusStoryModeDemoContent.Create());
                scheduler.ObserveLoverClock(live.Entry.ExecutedAt);
            }
            var diary = entry.StoryMode.LoverDiary ?? new LovePlusLoverDiaryArchive();
            if (diary.Current != null && diary.Current.Date != live.Entry.ExecutedAt.Date)
                diary.ArchiveCurrentDay();
            diary.BeginCurrentDay(live.Entry.ExecutedAt);
            //The production commit stays internal. This explicit test fixture
            //installs the already-constructed initial day without opening a
            //public business writer solely for an Editor assembly.
            typeof(LovePlusStoryModeState).GetMethod("CommitLoverDiary", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(entry.StoryMode, new object[] { diary });
            entryContext.story_mode = LovePlusSaveCodec.Capture(entry.Progression, entry.ScenarioState,
                entryContext.revision, storyMode: entry.StoryMode).story_mode;
            //All context fields are observed before preparation from the
            //entry copy, exactly as the production StartLoverDate caller does.
            var context = LovePlusLoverDiaryContextSnapshot.Capture(profile, entry.Progression, entry.ScenarioState);
            live.BeginArchive(descriptor, diary, context,
                LovePlusLoverArchiveSummaryState.ReadRealtimeMainAppointmentClock(entry.Progression.LoverMode.Appointments),
                LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(live.Entry.ExecutedAt)));
            return true;
        }

        private static bool IsCafeRecording(LovePlusLoverDateSession live)
        {
            var binding = (LovePlusLoverDatePresentationRecording)typeof(LovePlusLoverDateSession)
                .GetField("presentationRecording", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(live);
            return binding?.IsCafeCallActive == true;
        }

        private static LovePlusLoadedSave PublishAndReloadDaily(LovePlusLoverDateSession live, LovePlusSaveDocument baseline)
        {
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_REPLAY_DAILY_OUTPUT");
            var directory = Path.Combine(string.IsNullOrWhiteSpace(output)
                ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "build/lvr04-replay-host-20261030")
                : Path.GetFullPath(output), "daily-" + live.Progression.LoverMode.GirlId);
            var store = new LovePlusJsonSaveStore(directory);
            const string slot = "daily-replay";
            store.Save(slot, baseline);
            var persistent = new LovePlusPersistentSession(store, slot, localNowProvider: () => live.Entry.ExecutedAt);
            if (!persistent.TryLoad()) throw new InvalidOperationException("Date entry fixture did not survive serialization.");
            persistent.BeginEvent("lover-date");
            persistent.PublishCompletedLoverDate(live, baseline);
            var completed = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                persistent.Revision, DateTimeOffset.UnixEpoch, persistent.StoryMode);
            store.Save(slot, completed);
            return LovePlusSaveCodec.Restore(store.Load(slot));
        }

        private static string Replay(LovePlusLoverDateSession live, LovePlusSaveDocument entryContext,
            ushort first, LovePlusPlayerProfile replayProfile)
        {
            var saved = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.State, 2, DateTimeOffset.UnixEpoch));
            //This legacy archive component fixture carries a full explicit
            //entry copy captured before preparation. Production Daily replay
            //uses3a8804's narrower saved context and keeps the current Profile.
            var entry = LovePlusSaveCodec.Restore(entryContext);
            var ability = new LovePlusPlayerAbilityState(entry.ScenarioState);
            LovePlusLoverDateArchive source;
            LovePlusLoverDiaryReplayContext applied = null;
            var sourceState = entry.ScenarioState;
            var sourceProgression = entry.Progression;
            var context = new LovePlusLoverDateArchiveReplayData.Context(live.Progression.LoverMode.GirlId,
                live.Entry.ExecutedAt, Enumerable.Range(0, 4).Select(i => checked((short)ability.Get(i))).ToArray(), replayProfile);
            byte prefetch = 0, origin = 2;
            if (live.Archive.HasDailyArchive)
            {
                var published = PublishAndReloadDaily(live, entryContext);
                if (published.StoryMode.LoverDiary?.Current == null ||
                    !published.StoryMode.LoverDiary.Current.TryGetArchiveOwners(out var summaries, out source, out var indices) ||
                    indices.Length != 1)
                    throw new InvalidOperationException("Formal Date publication/reload lost its daily summary or typed pools.");
                var summary = summaries.Get(indices[0]);
                if (summary.subtype != 1 || !summary.flags.HasValue || (summary.flags.Value & 1) != 0 ||
                    (summary.flags.Value & (1u << 25)) == 0 || summary.root != first || !summary.prefetch.HasValue)
                    throw new InvalidOperationException("Actual Date daily capture did not produce its original readonly summary.");
                applied = LovePlusLoverDiaryReplayContext.Apply(summary, published.ScenarioState, published.Progression,
                    published.StoryMode.Profile);
                sourceState = applied.State; sourceProgression = applied.Progression; context = applied.CreateDateContext();
                prefetch = summary.prefetch.Value;
                origin = prefetch != 0 ? (byte)2 : unchecked((byte)(summary.flags.Value >> 24));
            }
            else if (!LovePlusLoverDateArchiveStore.TryRead(live.State, out source))
                throw new InvalidOperationException("The completed actual Date did not publish its archive.");
            var originalArchive = JsonConvert.SerializeObject(source.CaptureSnapshot());
            using (applied)
            using (var reader = new LovePlusLoverDateArchiveReader(source))
            {
                if (!reader.Select(first, prefetch)) throw new InvalidOperationException("The actual return archive root is unavailable.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(source, reader, context);
                if (!data.Date.CaptureSnapshot().choice_replay.choices.Any(value => value == 2))
                    throw new InvalidOperationException("Actual cafe did not record its selected non-default choice2.");
                var root = Directory.GetParent(Application.dataPath).FullName;
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                    "resource/animations/runtime/unity_backgrounds_v1.json")));
                using (var replay = new LovePlusLoverDateReplaySession(sourceState, sourceProgression, data, database, 1, origin))
                {
                    var trace = new List<uint>();
                    var called = new List<ulong>();
                    var displays = new Dictionary<uint, LovePlusCoordinateAppearance>
                        { [(uint)data.GirlId] = LovePlusLoverDateReplaySession.DecodeFashion(data.InitialFashionDescriptor) };
                    var clock = LovePlusLoverDateStageRules.ScriptClock(
                        LovePlusLoverDateStageRules.Clock.FromDateTime(live.Entry.ExecutedAt), (byte)live.Entry.ScheduledAt.Hour);
                    var background = new LoverDateMeetingSmokeTest.ResolvedBackground(backgrounds, clock.month, clock.hour, replay.Progression);
                    var presentation = new LoverDateMeetingSmokeTest.Presentation();
                    replay.RecordPrepared += item => called.Add(item.Token);
                    for (var stage = 0; !replay.AtReturnBoundary && stage < 40; stage++)
                    {
                        trace.Add(replay.Date.Stage);
                        var token = replay.ResolveNextToken();
                        var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                        var commands = LovePlusNativeCommands.CreateDefault(presentation, background: background,
                            sceneDataCatalog: route.Presentations);
                        var runtime = new ScenarioRuntime(replay.State, commands,
                            new SceneDataPresentationDispatchHandler(route.Presentations, presentation), route.Scripts)
                            { RejectGenericPortableCommands = true };
                        replay.BindStage(commands, runtime, (girl, appearance) => displays[girl] = appearance,
                            lighting => { }, setSpotLabels: maps => { }, visibleAppearance: girl =>
                                displays.TryGetValue(girl, out var display) ? display : throw new NotSupportedException("Unrecorded replay girl Fashion."));
                        LovePlusLoverItemSession.Register(commands);
                        LovePlusLoverItemSession.AttachForDate(runtime, replay.Progression.LoverMode.Inventory,
                            replay.CurrentStage.Clock, true);
                        var status = runtime.Start(route.ScenarioObject, (int)(token & 0xffff));
                        for (var wait = 0; status == ScenarioRuntimeStatus.Suspended && wait < 20000; wait++)
                        {
                            var ticket = runtime.PendingTicket;
                            if (ticket.Kind == ScenarioTicketKind.Platform || ticket.Kind == ScenarioTicketKind.Touch)
                                throw new NotSupportedException("Replay needs a real input/presentation owner: " + ticket);
                            var result = 0u;
                            if (ticket.Kind == ScenarioTicketKind.Choice && !replay.TryReadChoice(ticket, out result))
                                throw new NotSupportedException("Replay encountered an unrecorded native menu: " + ticket);
                            status = runtime.Resume(ticket, result);
                        }
                        if (status != ScenarioRuntimeStatus.Completed)
                            throw new InvalidOperationException("Original replay stage=" + replay.Date.Stage + " failed: " + runtime.Error +
                                "; " + JsonConvert.SerializeObject(runtime.CaptureDebugSnapshot().location));
                        replay.CompleteStage(runtime);
                    }
                    if (!replay.AtReturnBoundary || replay.Date.Stage != 39 || replay.CompletedStages < 2)
                        throw new InvalidOperationException("Original replay failed to finish naturally: " + string.Join(",", trace));
                    if (called.Count == 0 && data.RecordedEvents.Any(e => e.Token != 0))
                        throw new InvalidOperationException("Actual replay did not consume its recorded event tokens.");
                    if (saved != LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.State, 2, DateTimeOffset.UnixEpoch)) ||
                        originalArchive != JsonConvert.SerializeObject(source.CaptureSnapshot()))
                        throw new InvalidOperationException("Original replay changed the completed Date/archive source.");
                    return "girl=" + data.GirlId + " stages=" + string.Join(",", trace) + " recorded=" + called.Count;
                }
            }
        }
    }
}
