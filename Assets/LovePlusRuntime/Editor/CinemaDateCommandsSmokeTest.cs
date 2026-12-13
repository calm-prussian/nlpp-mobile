using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class CinemaDateCommandsSmokeTest
    {
        private static int checks;
        private static readonly DateTime ExecutionDate = new DateTime(2026, 9, 19, 12, 0, 0);

        public static void RunMovieHostFromCommandLine()
        {
            checks = 0;
            VerifyFormalDateAndMovie(JObject.Parse(File.ReadAllText("tools/data/cinema_date_native.json")),
                verifyProgrammeSelection: false);
            Debug.Log("LOVEPLUS_CINEMA_MOVIE_HOST_PASS checks=" + checks);
        }

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/cinema_date_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong cinema original input.");
            foreach (var row in proof["rows"])
            {
                var native = (int)row["native"];
                var sample = Build((int)row["choice"], row["date"] == null || (bool)row["date"],
                    row["process"] == null || (bool)row["process"], (byte)row["replay"],
                    row["character"] == null ? 0u : (uint)row["character"]);
                Compare(sample.Date, proof["states"][(int)row["before"]]);
                var before = JsonConvert.SerializeObject(sample.Runtime.GameState.CaptureSnapshot());
                var args = native == 179 ? new[] { (uint)row["girl"] } : row["arguments"].Values<uint>().ToArray();
                Need(Execute(sample.Runtime, Call(native, args)) == (uint)row["result"], "Original cinema opcode result differs: " + native);
                Compare(sample.Date, proof["states"][(int)row["after"]]);
                Need(JsonConvert.SerializeObject(sample.Runtime.GameState.CaptureSnapshot()) == before &&
                    sample.Runtime.RegisteredAsyncCommands.Count == 0, "Cinema command changed shared state/RNG or registered a wait.");
            }
            var sequence = Build(1, true, true, 0, 3);
            foreach (var row in proof["sequence"])
            {
                Compare(sequence.Date, proof["states"][(int)row["before"]]);
                Need(Execute(sequence.Runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"], "Original sequential cinema result differs.");
                Compare(sequence.Date, proof["states"][(int)row["after"]]);
            }
            foreach (var row in proof["calendars"])
            {
                var sample = Build((int)row["choice"], true, true, 0, 0);
                var clock = row["clock"].Values<int>().ToArray();
                sample.Runtime.BindScriptClock(new DateTime(clock[0], clock[1], clock[2], 12, 0, 0));
                Need(Execute(sample.Runtime, Call(1008)) == (uint)row["result"], "1008 used the Date execution calendar instead of the actual Process calendar.");
            }
            foreach (var row in proof["signed_flags"])
            {
                var sample = Build(1, true, true, 0, 0);
                var snapshot = sample.Date.CaptureSnapshot(); snapshot.cinema_selection_447 = (byte)row["raw"];
                sample.Date = LovePlusLoverDateScriptState.Restore(snapshot); sample.Bind(true, 0);
                Need(Execute(sample.Runtime, Call(597)) == (uint)row["result"], "597 normalized the original signed byte.");
            }
            foreach (var row in proof["abi"])
            {
                var sample = Build(1, (bool)row["date"], true, 0, 3);
                Need(Execute(sample.Runtime, Call(179, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"], "179 argument/absent-owner boundary differs.");
            }
            VerifyDefaultAndRetirement();
            VerifySnapshotsAndCancellation();
            VerifyFormalDateAndMovie(proof);
            Debug.Log("LOVEPLUS_CINEMA_DATE_COMMANDS_PASS checks=" + checks +
                " original396/sequence10/calendars112/signed6/ABI6; actual146/147->179/148->597/1008->73; private snapshot/retirement; no new UI; natural_scene=0 device=0");
        }

        private sealed class Sample
        {
            public LovePlusLoverDateScriptState Date;
            public ScenarioRuntime Runtime;
            public bool Current = true;
            public void Bind(bool datePresent, uint character) => LovePlusCinemaDateCommands.Bind(Runtime,
                datePresent ? Date : null, ExecutionDate, () => Runtime.ScriptInputClock, _ => character,
                () => { if (!Current) throw new InvalidOperationException("Retired cinema fixture owner."); });
        }

        private static Sample Build(int choice, bool datePresent, bool processPresent, byte replay, uint character)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var sample = new Sample { Date = new LovePlusLoverDateScriptState(),
                Runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = processPresent ? new LovePlusLoverScriptProcessState(replay) : null } };
            sample.Runtime.BindScriptClock(ExecutionDate);
            sample.Date.SetPart(10);
            sample.Date.PrepareSpotSelection(3, new LovePlusLoverDateSpotSelection.Input(2026, 9, 19, 12,
                true, false, 0, 0, 10, 0, 0), _ => 59);
            sample.Date.Configure(commands);
            Execute(sample.Runtime, Call(147, (uint)choice)); // Real producer, never inject candidate slots.
            sample.Bind(datePresent, character);
            return sample;
        }

        private static void VerifyDefaultAndRetirement()
        {
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { RejectGenericPortableCommands = true };
            Need(Execute(runtime, Call(597)) == 1 && Execute(runtime, Call(1008)) == 0 &&
                Execute(runtime, Call(148, 17, 19, 0)) == 3 && Execute(runtime, Call(179, 0)) == 0,
                "Default strict registry lost original no-Date/no-Process boundaries.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(); runtime.BindScriptClock(ExecutionDate);
            Need(Execute(runtime, Call(1008)) == 7, "A Process without Date must still read its first weekly movie.");
            var unknown = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            Reject(() => Execute(unknown, Call(1008)), "Missing original Process calendar was invented.");
            var sample = Build(1, true, true, 0, 0);
            var before = JsonConvert.SerializeObject(sample.Date.CaptureSnapshot()); sample.Current = false;
            Reject(() => Execute(sample.Runtime, Call(148)), "Retired cinema VM accepted a state write.");
            Need(JsonConvert.SerializeObject(sample.Date.CaptureSnapshot()) == before, "Retired callback changed a newer Date.");
        }

        private static void VerifySnapshotsAndCancellation()
        {
            var source = Build(1, true, true, 0, 0);
            var frozen = JsonConvert.SerializeObject(source.Date.CaptureSnapshot());
            var working = Build(1, true, true, 0, 0);
            working.Date = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(frozen));
            working.Bind(true, 0); Execute(working.Runtime, Call(148));
            Need(source.Date.SelectedSpot == 10202 && source.Date.CinemaSelection == 1 &&
                JsonConvert.SerializeObject(source.Date.CaptureSnapshot()) == frozen, "Private cancelled cinema transaction changed the source Date.");
            var restored = Build(1, true, true, 1, 0);
            restored.Date = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                JsonConvert.SerializeObject(working.Date.CaptureSnapshot()))); restored.Bind(true, 0);
            Need(Execute(restored.Runtime, Call(597)) == 0 && Execute(restored.Runtime, Call(1008)) == 6 &&
                Execute(restored.Runtime, Call(179, 0)) == 0, "Snapshot/JSON/replay lost cinema selection or used alternatives.");
            var old = source.Date.CaptureSnapshot(); old.spot_selection = null;
            source.Date = LovePlusLoverDateScriptState.Restore(old); source.Bind(true, 0);
            Reject(() => Execute(source.Runtime, Call(148)), "Legacy unknown menu was fabricated.");
        }

        private static void VerifyFormalDateAndMovie(JObject proof, bool verifyProgrammeSelection = true)
        {
            for (uint girl = 0; girl < 3; girl++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var date = new LovePlusLoverDateScriptState(); date.SetPart(10);
                var entry = LovePlusLoverDateEntryContext.FromArchive(0, 3, ExecutionDate, 12, 0);
                var game = new ScenarioGameState(); game.NativeWeather.date = new LovePlusNativeDateWeatherState();
                LovePlusSharedMapState.InitializeNewPlayer(game);
                var sink = new RecordingSink();
                var globals = new LovePlusScriptGlobalInputs();
                var commands = LovePlusNativeCommands.CreateDefault(null, audio: sink, eventBackgroundSprite: sink,
                    scriptGlobals: globals);
                var runtime = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
                using (globals.ObserveDateCreated(runtime))
                using (LovePlusLoverDateStageCommands.Configure(commands, runtime, date, new LovePlusLoverDateEvaluationState(),
                    entry, progression.LoverMode, new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), (int)girl),
                    progression.FriendMode.MailCallbacks, progression.Relationship,
                    setSpotLabels: labels => Need(labels.Count == 2, "Actual146 did not publish both programme labels.")))
                {
                    var firstMovie = 7u;
                    var otherMovie = 6u;
                    if (verifyProgrammeSelection)
                    {
                        Need(Execute(runtime, Call(146, 3)) == 2 && Execute(runtime, Call(147, 1)) == 0 &&
                            Execute(runtime, Call(597)) == 1, "Formal Date binding did not use actual146/147 selection.");
                        firstMovie = Execute(runtime, Call(1008));
                        Need(firstMovie == 7, "Formal first movie differs.");
                        var source = JsonConvert.SerializeObject(game.CaptureSnapshot());
                        var expectedTaste = LovePlusLoverDateDestinationRules.NextSpotTaste(10201, girl,
                            (uint)progression.LoverMode.CharacterType.Value) == 0 ? 0u : 1u;
                        Need(Execute(runtime, Call(179, girl)) == expectedTaste && Execute(runtime, Call(148)) == 0 &&
                            Execute(runtime, Call(597)) == 0, "Formal Date alternative/persistence chain differs.");
                        otherMovie = Execute(runtime, Call(1008));
                        Need(otherMovie == 6, "Formal alternative movie differs.");
                        Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == source, "Cinema queries changed shared state/RNG.");
                    }
                    foreach (var selected in new[] { firstMovie, otherMovie })
                    {
                        var spot = (int)LovePlusMovieEventTable.Rows[(int)selected, 2];
                        var counts = Enumerable.Range(0, 7).Select(group =>
                            LovePlusFriendSpotCounts.Read(game, (uint)group, spot)).ToArray();
                        sink.Events.Clear();
                        Need(Execute(runtime, Call(73, selected)) == 1, "Date movie did not return its arity.");
                        var original = proof["movie_consumers"].Single(row => (uint)row["selector"] == selected);
                        Need(JToken.DeepEquals(sink.Events, original["events"]), "Chosen movie did not reach original73 image/music output.");
                        for (uint group = 0; group < counts.Length; group++)
                            Need(LovePlusFriendSpotCounts.Read(game, group, spot) ==
                                counts[group] + (group < 5 ? 1u : 0u), "Date movie visit group differs: " + group);
                    }
                }
                Reject(() => Execute(runtime, Call(148)), "Disposed Date stage still accepted a cinema writer.");
                Reject(() => Execute(runtime, Call(1178)), "Disposed Date stage still supplied a Process month.");
            }
        }

        private static void Compare(LovePlusLoverDateScriptState date, JToken expected)
        {
            var snapshot = date.CaptureSnapshot(); var menu = snapshot.spot_selection;
            Need(date.SelectedSpot == (short)expected["selected"] && unchecked((int)date.CinemaSelection) == (int)expected["cinema_flag"] &&
                menu.count == (uint)expected["count"] && menu.used.SequenceEqual(expected["used"].Values<byte>()) &&
                menu.submaps.SequenceEqual(expected["submaps"].Values<short>()) && menu.keys.SequenceEqual(expected["keys"].Values<uint>()),
                "Original complete cinema menu/used/selection state differs.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { checks++; return; } throw new InvalidOperationException(message); }

        private sealed class RecordingSink : IScenarioAudioSink, IScenarioEventBackgroundSpriteSink
        {
            public readonly JArray Events = new JArray();
            public void StartEventBackgroundSprite(uint selector)
            { Need(LovePlusEventBackgroundSpriteData.TryResolve(selector, out var entry), "Movie image is unavailable."); Events.Add(new JArray("image", entry.ResourceId)); }
            public void EndEventBackgroundSprite() { }
            public void PlayEventMusic(uint selector, bool independent, uint milliseconds)
            {
                if (independent) { Events.Add(new JArray("stop", milliseconds)); Events.Add(new JArray("independent", selector, 0, 0)); }
                else Events.Add(new JArray("bgm", selector, 0, 1, 127, 0));
            }
            public void Play(ScenarioAudioBus bus, uint selector, IReadOnlyList<uint> args) => throw new InvalidOperationException("Unexpected generic movie audio call.");
            public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> args) => Events.Add(new JArray("stop", args[0]));
            public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> args) { }
            public void StartFootsteps(IReadOnlyList<uint> args) { }
            public void StopFootsteps(IReadOnlyList<uint> args) { }
            public void SetGirlBgm(IReadOnlyList<uint> args) { }
            public void SetSpotBgm() { }
            public void SetLipSync(bool enabled) { }
            public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind) => null;
        }
    }
}
