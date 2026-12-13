using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinaryDialogueCacheSmokeTest
    {
        public static void RunFromCommandLine()
        {
            OrdinarySceneCommandsSmokeTest.RunFromCommandLine();
            var cache = new LovePlusOrdinaryDialogueCache();
            var sink = new Sink();
            var studio = new LovePlusOrdinaryScenePresentationState();
            Func<ScenarioRuntime> bind = () =>
            {
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                LovePlusOrdinarySceneCommands.Bind(commands, studio,
                    (_, __) => { }, _ => { }, cache, sink);
                return new ScenarioRuntime(new ScenarioGameState(), commands);
            };
            var vm = bind();
            Execute(vm, 517);
            Require(!cache.Ready && sink.Lines.Count == 0, "Empty cache produced a replay.");
            var original = Line("caller", 123, 83);
            cache.Capture(original);
            Set(original, "Text", "mutated");
            Set(original.VoiceCues[0], "VoiceId", 999u);
            Execute(vm, 516);
            cache.Capture(Line("interaction", 456, 167));
            cache.Capture(Line("silent", 0, 0));
            Require(cache.RecordId == "caller" && !cache.Enabled, "Disabled cache was overwritten or cleared.");
            vm = bind();
            Execute(vm, 517, 0, 800);
            Require(cache.Enabled && cache.Ready && sink.Lines.Count == 0, "Skip replay lost or played the cache.");
            Execute(vm, 517, 1, 800);
            Require(sink.Lines.Count == 1 && sink.Lines[0].Text == "caller" &&
                sink.Cues[0].VoiceId == 123 && sink.Cues[0].TimingValue == 83,
                "Stage rebind lost the copied text/voice/timing.");
            Require(string.Join(",", sink.Order) == "voice,text", "Replay changed voice/text order.");
            Require(cache.TakeReplayWaitTicket(false)?.Kind == ScenarioTicketKind.Dialogue &&
                cache.TakeReplayWaitTicket(false) == null, "Replay did not wait once at the empty all-wait boundary.");
            Set(sink.Lines[0], "Text", "subscriber mutation");
            Set(sink.Cues[0], "VoiceId", 888u);
            Execute(vm, 517, 0, 1, 800);
            Require(sink.Lines.Count == 2 && sink.Lines[1].Text == "caller" && sink.Cues[0].VoiceId == 123,
                "Replay consumed the cache, aliased its output, or applied arity2 skip to arity3.");
            Require(cache.TakeReplayWaitTicket(true) == null && !cache.ReplayWaitPending,
                "Replay overrode the nonempty presentation queue.");
            cache.Capture(Line("silent", 0, 0));
            Execute(vm, 517);
            Require(!cache.Ready && sink.Lines.Count == 2, "Unvoiced dialogue retained a stale cache.");
            // Actual localized corpus contains 90 records with 4..10 cues.
            // This is a safe portable extension, not original buffer overflow.
            var longLine = Line("long voiced line", 101, 0);
            var longCues = new SceneVoiceCue[10];
            for (var index = 0; index < longCues.Length; index++)
                longCues[index] = Line("part", (uint)(101 + index), index * 83).VoiceCues[0];
            Set(longLine, "VoiceCues", longCues);
            cache.Capture(longLine); Execute(vm, 517);
            Require(sink.Cues.Count == 10 && sink.Cues[9].VoiceId == 110 && sink.Cues[9].TimingValue == 747,
                "Long original dialogue lost cues or faulted due to the fixed native allocation.");
            Require(new LovePlusOrdinaryDialogueCache().Ready == false, "A new scene inherited the previous cache.");
            Debug.Log("LOVEPLUS_ORDINARY_DIALOGUE_CACHE_OK: capture isolation, disabled writes, silent clear, rebind, replay order, repeated replay and exact arity skip");
        }

        private static void Execute(ScenarioRuntime vm, int id, params uint[] args) =>
            Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args)) == (uint)args.Length,
                "Cache command suspended the original synchronous native or changed arity.");
        private static SceneDialogueLine Line(string text, uint voice, long delay)
        {
            var line = new SceneDialogueLine();
            Set(line, "RecordId", text); Set(line, "ObjectId", "fixture");
            Set(line, "Text", text); Set(line, "Speaker", "愛花");
            if (voice != 0)
            {
                var cue = new SceneVoiceCue(); Set(cue, "VoiceId", voice); Set(cue, "TimingValue", delay);
                Set(line, "VoiceCues", new[] { cue });
            }
            return line;
        }
        private static void Set(object owner, string property, object value) =>
            owner.GetType().GetProperty(property).SetValue(owner, value);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private sealed class Sink : IScenarioPresentationSink, IScenarioVoiceSequenceSink
        {
            public readonly List<SceneDialogueLine> Lines = new List<SceneDialogueLine>();
            public readonly List<string> Order = new List<string>();
            public IReadOnlyList<SceneVoiceCue> Cues;
            public void ShowDialogue(SceneDialogueLine line) { Order.Add("text"); Lines.Add(line); }
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues) { Order.Add("voice"); Cues = cues; }
            public void StopVoiceSequence() { }
            public void PlayVoice(uint id) { }
            public void PlayMotion(uint selector, bool queued) { }
            public void SetFace(uint selector, bool queued) { }
            public void SetBackground(uint selector) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
