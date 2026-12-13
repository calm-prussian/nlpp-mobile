using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    // Real native schedule selection and script loading, with no persistent save writes.
    public static class LovePlusScheduleLoadingBenchmark
    {
        public static void RunFromCommandLine()
        {
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_SCHEDULE_TIMING_OUTPUT");
            if (string.IsNullOrEmpty(output)) throw new ArgumentException("Set LOVEPLUS_SCHEDULE_TIMING_OUTPUT.");
            var samples = new List<object>();
            double Measure(Action action)
            {
                var clock = Stopwatch.StartNew();
                action();
                return clock.Elapsed.TotalMilliseconds;
            }
            var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            for (uint seed = 1; seed <= 3; seed++)
            {
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                var snapshot = state.CaptureSnapshot();
                snapshot.random_state = seed;
                snapshot.random_state_words = Array.Empty<uint>();
                state.RestoreSnapshot(snapshot);
                state.WriteBitFlag(0x94000005u, 1);
                new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                var story = new LovePlusStoryModeState();
                var session = new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create());
                var planning = Measure(() =>
                {
                    session.BeginOpening();
                    session.CompleteOpeningAndBuildSchedule(1);
                    for (var slot = 0; slot < 4; slot++)
                        session.CommitCandidate(slot, story.CurrentDaySchedule.Slots[slot].Candidates
                            .Select((candidate, index) => new { candidate, index })
                            .OrderBy(value => value.candidate.Action.Category == 0x03 ? 0 : 1)
                            .First(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                                !value.candidate.EventState.IsEvent).index);
                    session.ConfirmSchedule();
                });
                var dispatchClock = Stopwatch.StartNew();
                var execution = session.ExecuteNextSlot();
                samples.Add(new { phase = "execute", seed, milliseconds = dispatchClock.Elapsed.TotalMilliseconds });
                samples.Add(new { phase = "planning", seed, milliseconds = planning });
                if (execution.IsStoryEvent)
                    for (var repeat = 0; repeat < 2; repeat++)
                        samples.Add(new { phase = "selected-route", seed, repeat, token = execution.EventState.Token.ToString("x16"),
                            milliseconds = Measure(() => LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, execution.EventState.Token)) });
            }
            // Alternate actual scenario owners to expose eviction/reparse, not just a single cache hit.
            foreach (var script in new[] { "a055", "k001", "a142", "t051", "a142", "t051" })
                samples.Add(new { phase = script, milliseconds = Measure(() =>
                    LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/" + script))) });
            foreach (var prepare in new[] { false, true })
            {
                LovePlusScenarioPlayerLoader.ClearPreparedContent();
                var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/t920"), 2, 0);
                var preparation = prepare ? Measure(() => LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scan, catalog)) : 0;
                var parseCount = LovePlusScenarioPlayerLoader.PreparedContentParseCount;
                var dispatch = Measure(() =>
                {
                    var operation = loaded.ScenarioObject.blocks.SelectMany(block => block.operations)
                        .First(operation => operation.op == "dispatch_token64");
                    if (!loaded.Scripts.TryResolve(operation.target_route_high, operation.target_route_low, out _))
                        throw new InvalidDataException("Original entry call could not resolve.");
                });
                samples.Add(new { phase = "t920-entry-dispatch", prepare, preparation, milliseconds = dispatch,
                    parsedDuringDispatch = LovePlusScenarioPlayerLoader.PreparedContentParseCount - parseCount });
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            File.WriteAllText(output, JsonConvert.SerializeObject(samples, Formatting.Indented));
            UnityEngine.Debug.Log("LOVEPLUS_SCHEDULE_LOADING_BENCHMARK_OK: " + output);
        }
    }
}
