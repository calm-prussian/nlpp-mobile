using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Original-script test inputs, never command-result overrides. Text uses
    /// original dictionary indices; pointer paths use authored query rectangles.
    /// A non-success policy first observes rejection and then permits gestures
    /// for loops with no native timeout.
    /// </summary>
    public sealed class DreamPlaybackInputFixture
    {
        private readonly bool driveText, driveSensors;
        private readonly string policy;
        private readonly int? dictionaryIndexOverride, queryOffsetOverride;
        private readonly List<string> observedQueries = new List<string>();
        public IReadOnlyList<string> ObservedQueries => observedQueries;
        private int touchPolls, wipePolls, acceptedTouches, inputEpisodes;
        private int lastTextAttempt;
        private uint lastJunction;
        private readonly HashSet<uint> junctions = new HashSet<uint>();
        private readonly List<uint> speechResults = new List<uint>();
        public int TouchPolls => touchPolls;
        public int WipePolls => wipePolls;
        public IReadOnlyCollection<uint> Junctions => junctions;
        public IReadOnlyList<uint> SpeechResults => speechResults;
        public int TextEpisodes => inputEpisodes;
        public bool WantsSilence => policy == "timeout";

        public DreamPlaybackInputFixture(string policy = "success", bool driveText = true, bool driveSensors = true,
            int? dictionaryIndexOverride = null, int? queryOffsetOverride = null)
        {
            if (policy != "success" && policy != "negative" && policy != "timeout") throw new ArgumentOutOfRangeException(nameof(policy));
            this.policy = policy; this.driveText = driveText; this.driveSensors = driveSensors;
            this.dictionaryIndexOverride = dictionaryIndexOverride; this.queryOffsetOverride = queryOffsetOverride;
        }

        public void OnNativeCommandStarting(NativeCommandContext context, LovePlusDreamSession session)
        {
            var id = (uint)context.Operation.function_id;
            var a = context.Arguments;
            if (id == 448)
            {
                touchPolls++;
                var outside = policy != "success" && touchPolls <= 180;
                var x = unchecked((int)a[4]); var y = unchecked((int)a[3]);
                if (session.Token == 0x14005602bc000000UL)
                {
                    // Gyaru outfit checklist: each of six body regions sets
                    // a distinct local[4..9]; repeating one cannot finish it.
                    var offsets = new[] { 2358, 2534, 2710, 2888, 3064, 3244 };
                    var index = Array.IndexOf(offsets, context.Operation.source_offsets[0]);
                    if (index >= 0 && context.Runtime.CaptureDebugSnapshot().locals.Any(l => l.slot == index + 4 && l.value != 0)) outside = true;
                }
                if (session.Token == 0x0b002a00c8000000UL)
                {
                    var offsets = new[] { 1160, 1262, 1362, 1462, 1562 };
                    var slots = new[] { 0, 1, 2, 2, 3 };
                    var index = Array.IndexOf(offsets, context.Operation.source_offsets[0]);
                    if (index >= 0 && context.Runtime.CaptureDebugSnapshot().locals.Any(l => l.slot == slots[index] && l.value != 0)) outside = true;
                }
                if (session.Token == 0x0b002a012c000000UL)
                {
                    var offset = context.Operation.source_offsets[0];
                    var flag = offset <= 2084 ? 0 : offset == 2184 ? 1 : 2;
                    if (context.Runtime.CaptureDebugSnapshot().locals.Any(l => l.slot == flag && l.value != 0)) outside = true;
                }
                // Vampire's first region is a repeatable reaction; the second
                // authored rectangle enters the microphone section.
                if (session.Token == 0x01002a0258000000UL && context.Operation.source_offsets[0] != 912) outside = true;
                if (session.Token == LovePlusDreamSession.ManakaWeddingToken)
                { x = acceptedTouches == 0 ? 149 : 70; y = acceptedTouches == 0 ? 17 : -12; }
                session.SubmitTouch(outside ? 10000 : x, outside ? 10000 : y);
            }
            if (id == 464)
            {
                wipePolls++;
                if (session.Token == LovePlusDreamSession.ManakaOilToken &&
                    (unchecked((int)a[4]) != 88 || unchecked((int)a[3]) != 18)) return;
                var outside = policy != "success" && wipePolls <= 180;
                var x = unchecked((int)a[4]); var y = unchecked((int)a[3]);
                var offset = Math.Abs(unchecked((int)a[2])) * .45f;
                session.SubmitPointerBegin(outside ? 10000 : x - offset, outside ? 10000 : y);
                session.SubmitPointerMove(outside ? 11000 : x + offset, outside ? 11000 : y);
            }
        }

        public void OnNativeCommandExecuted(NativeCommandContext context, ScenarioCommandResult result)
        {
            var id = (uint)context.Operation.function_id;
            if (id == 448 && result.ReturnValue == 1) acceptedTouches++;
            if (id == 443) { lastJunction = result.ReturnValue; junctions.Add(result.ReturnValue); }
            if (id == 454 && result.ReturnValue != 0) speechResults.Add(result.ReturnValue);
            if ((id == 454 || id == 451) && result.ReturnValue != 0)
                observedQueries.Add(context.Operation.source_offsets[0] + ":" + result.ReturnValue);
        }

        public int GetPreferredReplyIndex(LovePlusDreamSession session, LovePlusDreamTextPrompt prompt)
        {
            if (dictionaryIndexOverride.HasValue && session.QuerySourceOffset == queryOffsetOverride)
                return prompt.Replies.ToList().FindIndex(r => r.DictionaryIndex == dictionaryIndexOverride.Value);
            if (policy == "negative")
                return prompt.Replies.ToList().FindIndex(r => r.DictionaryIndex == prompt.WrongIndex && r.MicrophoneLevel == 0);
            if (session.Token == 0x0b00560258000000UL && prompt.Kind == LovePlusDreamTextInputKind.Speech)
            {
                // k086 object6 switch(local[1]): original response groups.
                var native = new[] { 15, 17, 18, 19, 22, 19, 18 };
                var index = native[Math.Min(native.Length - 1, session.QueryContextStage)] - 1;
                return prompt.Replies.ToList().FindIndex(r => r.DictionaryIndex == index);
            }
            return 0;
        }

        public void Tick(LovePlusDreamSession session, int frame)
        {
            if (driveText && (session.SpeechResultRequested || session.MicrophoneInputRequested) && lastTextAttempt != session.TextInputAttempt)
            {
                lastTextAttempt = session.TextInputAttempt; inputEpisodes++;
                var prompt = LovePlusDreamTextInput.GetPrompt(session) ?? throw new InvalidOperationException("Unmapped original text query");
                if (prompt.Kind == LovePlusDreamTextInputKind.Speech)
                    foreach (var reply in prompt.Replies)
                        if (reply.Label != LovePlusDreamTextLabels.GetLabel(reply.DictionaryIndex))
                            throw new InvalidOperationException("Actual query prompt bypassed indexed Chinese display labels");
                if (policy != "timeout")
                {
                    var choice = prompt.Replies[GetPreferredReplyIndex(session, prompt)];
                    if (prompt.Kind == LovePlusDreamTextInputKind.Microphone) session.SubmitMicrophoneLevel(choice.MicrophoneLevel);
                    else session.SubmitSpeechResult(choice.DictionaryIndex);
                }
            }
            if (!driveSensors) return;
            if (session.AccelerationEnabled)
            {
                if (policy == "success" || lastJunction >= 2) session.SubmitAcceleration(frame % 2, 0, 0);
                else if (policy == "negative") session.SubmitAcceleration(session.AccelerationFrames > 1 ? 1 : 0, 0, 0);
            }
            if (session.SwipeRequested)
            {
                session.SubmitPointerBegin(-100, 0);
                session.SubmitPointerMove(100, 0);
                session.SubmitPointerEnd(100, 0);
            }
            if (session.ShakeEnabled) session.SubmitOrientation(frame % 2 == 0 ? .1f : -.1f, 0);
            if (session.HeartInputRequested)
            {
                var parts = Enumerable.Range(0, 9).Where(i => i != 4);
                var chosen = policy == "negative" ? parts.OrderByDescending(i => session.HeartValues[i]).First() :
                    parts.OrderBy(i => session.HeartValues[i]).First();
                // These IDs originate from actual native pane hits. The real
                // host fixture maps them back to authored pane coordinates.
                session.SubmitHeartPart(chosen);
            }
        }

        public void AssertExpectedState(LovePlusDreamSession session)
        {
            if (!session.EndCommandObserved) throw new InvalidOperationException("Original drEnd was not reached");
            if (session.Token == LovePlusDreamSession.ManakaHeartToken && session.HeartRounds != 5)
                throw new InvalidOperationException("Heart minigame did not complete its five original rounds");
            if (dictionaryIndexOverride.HasValue && !observedQueries.Contains(queryOffsetOverride + ":" + (dictionaryIndexOverride + 1)))
                throw new InvalidOperationException("Selected original query branch was never observed");
            if (session.Token == LovePlusDreamSession.ManakaHeartToken && !junctions.Contains(policy == "negative" ? 5u : 3u))
                throw new InvalidOperationException("Heart positive/negative ending branch missing");
            if (session.Token == LovePlusDreamSession.ManakaWeddingToken && !dictionaryIndexOverride.HasValue)
            {
                var expected = policy == "success" ? 3u : policy == "negative" ? 1u : 99u;
                if (!speechResults.Contains(expected)) throw new InvalidOperationException("Wedding result branch missing " + expected);
            }
        }
    }
}
