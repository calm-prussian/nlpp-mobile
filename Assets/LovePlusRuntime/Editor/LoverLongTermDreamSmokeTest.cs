using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Accelerated RTC input, actual confession VM/owners/conditions/history; no predicate overrides.</summary>
    public static class LoverLongTermDreamSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContentFull/v1"));
            var scripts = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var gallery = LovePlusDreamGalleryCatalog.LoadResource();
            var resolver = LovePlusLoverSleepEventResolver.LoadFromResources();
            LovePlusDreamTextInput.ConfigureCatalogJson(File.ReadAllText(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/runtime-catalog.json")));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "docs/learning/friend-declaration-evidence-v1.json")));
            var observations = new List<object>();
            var counts = new int[3];
            var output = Path.Combine(root, "build/lover-completion/long-term-dream-report.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            try
            {
                for (var girl = 0; girl < 3; girl++)
                {
                    var start = new DateTime(2026, 1, 1, 23, 0, 0);
                    var progression = new LovePlusProgressionState(originalDate:
                        new LovePlusOriginalCalendarDate(start.Year, start.Month, start.Day, LovePlusOriginalCalendarDateSeed.Id), observedDate: start);
                    var state = new ScenarioGameState();
                    new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                    new LovePlusLoverStatisticsState(state).InitializeNewSave();
                    new LovePlusLoverMailFeelingClock(state).InitializeNewSave();
                    new LovePlusLoverDateParentReturn(state).InitializeNewSave();
                    var confession = proof["cases"].First(row => (int)row["girl"] == girl && (int)row["character_type"] == 0);
                    var token = Convert.ToUInt64(((string)confession["token"]).Substring(2), 16);
                    var story = new LovePlusStoryModeState(); story.BeginOpening(); story.CompleteOpening();
                    story.BeginDayBoundaryEvent(new LovePlusEventState(3, 0, token, girl));
                    FriendModeHeadlessReplaySmokeTest.RunRoute(token, state, progression, scan, scripts, 0, 2, (_, count) => 0);
                    var host = new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create())
                        { CurrentNativeTime = () => start };
                    host.CompleteScheduledEvent(); host.EnterLoverHome();
                    Require(progression.ProfileConfessionDate == start && host.LoverCurrentDay.Date == start.Date,
                        "Confession and Home must observe the same injected RTC source.");
                    var expected = gallery.Entries(girl).Where(entry => entry.Id != "dream:" + girl + ":0").ToArray();
                    var completed = new HashSet<ulong>();
                    var profile = LovePlusPlayerProfile.CreateDefault();
                    for (var day = 1; day <= 550 && completed.Count < 19; day++)
                    {
                        var date = start.AddDays(day);
                        progression.LoginDayCounter.TryObserveDate(date);
                        host.ObserveLoverClock(date);
                        if (day < 365 || date.DayOfWeek != DayOfWeek.Sunday) continue;
                        var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, girl);
                        Require(LovePlusLoverWeatherResolver.TryApply(state, date, calendar.ForcedSunny(date)), "Missing actual weather owner.");
                        var context = new LovePlusLoverDreamConditionContext(state,
                            new LovePlusLoverDreamProgressionInput(progression, date,
                                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                                scenarioState: state, playerProfile: profile, weatherAvailable: true,
                                currentDay: host.LoverCurrentDay, calendarEnabled: true));
                        LovePlusLoverSleepEventResolver.Selection Resolve(byte request) =>
                            resolver.Resolve(context.Evaluate, null, count => (int)state.NextRandom((uint)count), request);
                        var requestEvent = host.BeginOrContinueLoverSleep(date, Resolve);
                        for (var stage = 0; requestEvent != null && stage < 3; stage++)
                        {
                            var pending = progression.LoverMode.CurrentSleep.Pending;
                            if (pending.IsDream)
                            {
                                var entry = expected.Single(value => value.Token == requestEvent.Token);
                                Require(state.ReadBitFlag(entry.UnlockHistoryId) == 0, "Already seen dream was selected again.");
                                using (var transaction = new LovePlusNaturalDreamTransaction(state, entry,
                                    (int)host.LoverCurrentDay.ElapsedDays, date.Hour, 0))
                                {
                                    PlayDream(scan, scripts, entry, transaction.State, progression);
                                    transaction.Commit();
                                }
                                completed.Add(entry.Token); counts[girl] = completed.Count;
                                observations.Add(new { girl, day, date, entry.Id, token = entry.Token.ToString("x16"),
                                    login_days = progression.LoginDayCounter.Value, history = state.ReadBitFlag(entry.UnlockHistoryId) });
                                Debug.Log("LOVEPLUS_LOVER_LONG_TERM_DREAM: " + entry.Id + " day=" + day);
                            }
                            else
                                PlayOrdinary(scan, scripts, requestEvent.Token, state, progression);
                            host.CompleteScheduledEvent();
                            requestEvent = host.ContinueLoverSleep(Resolve);
                        }
                        Require(progression.LoverMode.CurrentSleep.IsComplete, "Actual sleep sequence failed to settle.");
                        var saved = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, day,
                            DateTimeOffset.UnixEpoch, story));
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                        progression = restored.Progression; state = restored.ScenarioState; story = restored.StoryMode;
                        host = new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create());
                        foreach (var seen in expected.Where(entry => completed.Contains(entry.Token)))
                            Require(state.ReadBitFlag(seen.UnlockHistoryId) == 1, "Save restore lost original Dream history.");
                    }
                    Require(completed.Count == 19, "Long-term fallback did not select all 19 dreams for girl " + girl + ": " + completed.Count);
                }
                File.WriteAllText(output, JsonConvert.SerializeObject(new { scope = Scope, counts, observations, success = true }, Formatting.Indented));
            }
            catch (Exception exception)
            {
                File.WriteAllText(output, JsonConvert.SerializeObject(new { scope = Scope, counts, observations,
                    success = false, error = exception.ToString() }, Formatting.Indented));
                throw;
            }
            Debug.Log("LOVEPLUS_LOVER_LONG_TERM_DREAM_OK: 57 original long-term paths, accelerated daily RTC, original Dream VM history, save/restore");
        }

        private const string Scope = "Accelerated deterministic RTC from fresh original confession VM; actual daily/login APIs, refine/STAT picker and complete original Dream VM. Script input is deterministic text/touch. No predicate override or injected history. This is not a naturally played device save or early activity route coverage.";
        private static void PlayOrdinary(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument scripts,
            ulong token, ScenarioGameState state, LovePlusProgressionState progression)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, scripts, token);
            using (var player = new LovePlusScenarioPlayerSession(loaded))
            {
                var commands = player.CreateCommandRegistry();
                LovePlusFriendModePortableCommands.Register(commands, progression, _ => { }, (_, __) => { }, _ => { }, _ => { });
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation), loaded.Scripts);
                var status = runtime.Start(loaded.ScenarioObject, (int)(token & 65535));
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 8192; step++)
                {
                    var ticket = runtime.PendingTicket;
                    status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                }
                Require(status == ScenarioRuntimeStatus.Completed, "Pre-sleep VM failed: " + runtime.Error);
            }
        }

        private static void PlayDream(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument scripts,
            LovePlusDreamGalleryEntry entry, ScenarioGameState state, LovePlusProgressionState progression)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, scripts, entry.Token);
            var visual = new DreamAllPlaybackSmokeTest.ControlledPresentation { Token = entry.Token };
            using (var dream = new LovePlusDreamSession(entry.Token, visual, randomSeed: 1234))
            {
                var commands = LovePlusNativeCommands.CreateDefault(visual, audio: visual, screen: visual,
                    sceneDataCatalog: loaded.Presentations, createAllWaitTicket: dream.CreateAllWaitTicket);
                LovePlusFriendModePortableCommands.Register(commands, progression, _ => { }, (_, __) => { }, _ => { }, _ => { });
                LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Unexpected fallback " + fallback.FunctionId);
                loaded.Presentations.ResetPresentationCursors();
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, visual), loaded.Scripts);
                var fixture = new DreamPlaybackInputFixture("success");
                runtime.NativeCommandStarted += command => fixture.OnNativeCommandStarting(command, dream);
                runtime.NativeCommandExecuted += fixture.OnNativeCommandExecuted;
                var frames = 0; var status = runtime.Start(loaded.ScenarioObject, entry.EntrySelector);
                long timerId = -1; double deadline = 0;
                while (status == ScenarioRuntimeStatus.Suspended && frames++ < 100000)
                {
                    visual.Advance(1.0 / 60); dream.Advance(1.0 / 60); fixture.Tick(dream, frames);
                    var ticket = runtime.PendingTicket;
                    if (ticket.Kind == ScenarioTicketKind.Dialogue) status = runtime.Resume(ticket);
                    else if (ticket.Kind == ScenarioTicketKind.Choice) status = runtime.Resume(ticket, ticket.EncodeChoiceIndex(0));
                    else if (ticket.Kind == ScenarioTicketKind.Timer)
                    {
                        if (timerId != ticket.Id) { timerId = ticket.Id; deadline = visual.Elapsed + ticket.Payload / 1000.0; }
                        if (visual.Elapsed >= deadline) status = runtime.Resume(ticket);
                    }
                    else if (dream.IsComplete(ticket) || visual.IsComplete(ticket)) status = runtime.Resume(ticket);
                }
                Require(status == ScenarioRuntimeStatus.Completed, entry.Id + " failed: " + runtime.Error + " pending=" + runtime.PendingTicket?.Label);
                fixture.AssertExpectedState(dream);
            }
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
