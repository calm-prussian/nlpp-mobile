using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamSessionSmokeTest
    {
        [MenuItem("LovePlus/Verify Dream Session")]
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_DREAM_SESSION_OK");
        }

        public static void RunAll()
        {
            VerifyTouchRegionsAndWaits();
            VerifySpeechBranches();
            VerifyBarriersAndCleanup();
            VerifyNativeSlices();
            VerifyLastLeafMouth();
            VerifyPlainScriptCommands();
            VerifyPrivateClock();
            VerifyUnsupportedInputs();
        }

        private static void VerifyTouchRegionsAndWaits()
        {
            var visual = new RecordingPresentation();
            using var session = NewSession(visual);
            session.SubmitTouch(149, 17);
            var start = session.Execute(456, new uint[] { 42, 0, 75 });
            Require(start.ReturnValue == 3, "touch setup preserves argument count");
            Require(!session.HasTouch, "a press before touch mode must not leak into its first query");
            Require(visual.MoveX == 75 && visual.MoveY == 0 && visual.MoveFrames == 20,
                "native456 translates the BG for20 frames using original stack order");
            Require(visual.TouchX == -112 && visual.TouchY == -84,
                "native456 initializes a viewport pointer independently of BG translation");
            var mouth = new uint[] { 1, 24, 24, 17, 149 };
            session.SubmitTouch(161.01f, 17);
            Require(session.Execute(448, mouth).ReturnValue == 0, "outside the mouth must not trigger a kiss");
            session.SubmitTouch(161, 29);
            Require(session.Execute(448, mouth).ReturnValue == 1, "native rectangle edges are inclusive");
            Require(session.Execute(448, mouth).ReturnValue == 0, "a press is accepted only once");

            // Actual t042 object0 dress regions, including signed coordinates.
            foreach (var region in new[]
            {
                new uint[] { 0, 175, 89, unchecked((uint)-12), 70 },
                new uint[] { 0, 62, 147, unchecked((uint)-69), 99 },
                new uint[] { 0, 191, 129, unchecked((uint)-64), unchecked((uint)-178) }
            })
            {
                session.SubmitTouch(unchecked((int)region[4]), unchecked((int)region[3]));
                Require(session.Execute(448, region).ReturnValue == 1, "signed dress center must hit");
            }
            var wait = session.Execute(447, new uint[] { 500 }).Ticket;
            session.SubmitTouch(149, 17);
            Require(!session.IsComplete(wait), "a touch must not shorten drWait");
            session.Advance(.499);
            Require(!session.IsComplete(wait), "native wait has not reached its deadline");
            session.Advance(.002);
            Require(session.IsComplete(wait), "native wait finishes at its clock deadline");
            Require(session.Execute(448, mouth).ReturnValue == 1, "press during wait is available to the following poll");
            session.Execute(457, Array.Empty<uint>());
            Require(visual.MoveX == 75 && visual.MoveY == 0 && visual.MoveCalls == 1,
                "native457 disables touch without reverting the BG translation");
            session.SubmitTouch(149, 17);
            Require(session.Execute(448, mouth).ReturnValue == 0, "ended touch mode rejects presses");
            session.Execute(456, Array.Empty<uint>());
            Require(visual.MoveCalls == 1, "argumentless native456 preserves the existing BG translation");
        }

        private static void VerifySpeechBranches()
        {
            var visual = new RecordingPresentation();
            using var session = NewSession(visual);
            Require(session.Execute(451, new uint[] { 17 }).ReturnValue == 0 && !session.MicrophoneInputRequested,
                "idle microphone query never opens the adaptation");
            Require(session.Execute(452, new uint[] { 17 }).ReturnValue == 1 && session.AsrEnabled,
                "initialization preserves argument count");
            Require(session.Execute(453, new uint[] { 7, 11 }).ReturnValue == 2 && visual.SpeechInputActive,
                "starting input preserves argument count and updates its existing hint");
            Require(session.PendingCommands.Count == 0, "speech commands never register waiting work");
            // 37b964: 149 zero results, then 99; no fabricated success for a
            // missing microphone, denied permission, or silence.
            for (var poll = 0; poll < 149; poll++)
                Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 0, "silence waits for the original number of polls");
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 99, "silence reaches original timeout branch");
            session.Execute(453, Array.Empty<uint>());
            session.SubmitSpeechResult(LovePlusDreamSession.WeddingVowSpeechIndex);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 3, "original dictionary item 2 selects vow success");
            session.Execute(453, Array.Empty<uint>());
            session.SubmitSpeechResult(0);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 1, "another actual dictionary entry selects failure");
            Require(session.Execute(455, new uint[] { 7, 11 }).ReturnValue == 2 && !session.AsrListening &&
                !visual.SpeechInputActive && !session.SpeechResultRequested, "quit stops new input and hides its hint");
            Require(session.Execute(454, new uint[] { 17 }).ReturnValue == 1 && session.SpeechPollsRemaining == 150 &&
                !session.SpeechResultRequested, "quit preserves the captured answer without reopening input");
            Expect<InvalidOperationException>(() => session.SubmitSpeechResult(2));
            session.Execute(453, Array.Empty<uint>());
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 0, "a second attempt must not reuse the previous result");
            session.Execute(455, Array.Empty<uint>());
            Require(session.SpeechPollsRemaining == 149 && session.Execute(454, Array.Empty<uint>()).ReturnValue == 0 &&
                session.SpeechPollsRemaining == 148 && !session.SpeechResultRequested,
                "after quit an unanswered query still counts down without a popup");
        }

        private static void VerifyBarriersAndCleanup()
        {
            var visual = new RecordingPresentation { IsBusy = true };
            var session = NewSession(visual);
            session.Execute(446, new uint[] { 7 });
            Require(visual.Action == 7 && visual.Duration == 240, "native action defaults to 60 shifted left by two");
            var barrier = session.CreateAllWaitTicket();
            Require(!session.IsComplete(barrier), "all-wait must include dream presentation work");
            visual.IsBusy = false;
            Require(session.IsComplete(barrier) && session.PendingCommands.Count == 0,
                "all-wait finishes only when dream work has finished");
            session.Execute(446, new uint[] { 100, 5 });
            Require(visual.Action == 5 && visual.Duration == 400, "optional duration precedes selector in IR");
            session.Execute(440, new uint[] { 0, 2 });
            session.Execute(441, new uint[] { 0, 1 });
            Require(visual.Eye == 2 && visual.Mouth == 1, "expression and heroine slot cannot be exchanged");
            session.Execute(445, Array.Empty<uint>());
            var hintTextClearCount = 0;
            session.HintsCleared += () => hintTextClearCount++;
            session.Execute(456, Array.Empty<uint>());
            visual.IsInputFeedbackPlaying = true;
            session.Execute(473, Array.Empty<uint>());
            Require(session.EndCommandObserved && visual.HintsCleared == 0 && hintTextClearCount == 1 &&
                visual.TouchHint && visual.IsInputFeedbackPlaying,
                "clearing help text preserves the cursor and pending feedback");
            var icon = session.Execute(469, new uint[] { 17 });
            Require(icon.IsSuspended && icon.ReturnValue == 1 && !session.IsComplete(icon.Ticket),
                "icon call yields immediately with its own return value");
            visual.IsBusy = true;
            visual.IsInputFeedbackPlaying = false;
            Require(session.IsComplete(icon.Ticket) && !session.IsComplete(icon.Ticket),
                "icon completion is consumed once independently of other visual work");
            var noIcon = session.Execute(469, Array.Empty<uint>());
            Require(noIcon.IsSuspended && session.IsComplete(noIcon.Ticket),
                "absent icon still yields and completes on the next poll");
            session.Execute(459, new uint[] { 0 });
            Require(session.MouthRequested && !visual.MouthPlaying,
                "drStartMouth enables lip sync but cannot animate without voice");
            session.SetVoicePlaying(true);
            Require(visual.MouthPlaying, "active voice animates an enabled mouth");
            session.SetVoicePlaying(false);
            Require(!visual.MouthPlaying && session.MouthRequested,
                "voice completion closes mouth while dialogue still awaits a tap");
            session.SetVoicePlaying(true);
            session.Execute(460, Array.Empty<uint>());
            Require(!visual.MouthPlaying && !session.MouthRequested,
                "drEndMouth closes the mouth even while voice remains active");
            session.Execute(459, new uint[] { 0 });
            var timer = session.Execute(447, new uint[] { 10000 }).Ticket;
            session.Dispose();
            Require(!session.TouchEnabled && !session.AsrListening && !session.MouthRequested && !visual.MouthPlaying &&
                !visual.TouchHint && session.IsComplete(timer), "cancel releases interaction and pending timer");
            session.Dispose();
            Expect<ObjectDisposedException>(() => session.Execute(442, Array.Empty<uint>()));
        }

        private static void VerifyUnsupportedInputs()
        {
            Expect<NotSupportedException>(() => new LovePlusDreamSession(0, new RecordingPresentation()));
            using var session = NewSession(new RecordingPresentation());
            Expect<NotSupportedException>(() => session.Execute(464, new uint[] { 0, 1, 2, 3, 4 }));
            Expect<NotSupportedException>(() => session.Execute(446, new uint[] { 25 }));
            Expect<NotSupportedException>(() => session.Execute(440, new uint[] { 1, 0 }));
            Expect<FormatException>(() => session.Execute(448, new uint[] { 0 }));
            Expect<ArgumentOutOfRangeException>(() => session.Advance(-1));
        }

        private static void VerifyNativeSlices()
        {
            var visual = new RecordingPresentation { IsBusy = true };
            var fading = true;
            using var session = new LovePlusDreamSession(LovePlusDreamSession.ManakaWeddingToken, visual,
                isScreenFading: () => fading);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(6, _ => ScenarioCommandResult.Completed(3), replace: true);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, session);
            var runtime = new ScenarioRuntime(LovePlusDreamGalleryReplayContext.CreateState(new LovePlusDreamGalleryEntry()), commands);

            void StartWait(int id, uint[] args, bool afterFade = false)
            {
                var native = LoverDateScriptSmokeTest.Call(id, args);
                if (afterFade) native.source_offsets = new[] { 2, 3 };
                var result = new ScenarioExpression
                    { kind = "operation_result", operation = "call_native", source_offset = native.source_offsets[0] };
                var operations = afterFade ? new[] { LoverDateScriptSmokeTest.Call(6, 0, 0, 200), native } : new[] { native };
                var status = runtime.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main", operations = operations,
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                });
                Require(status == ScenarioRuntimeStatus.Suspended && runtime.RegisteredAsyncCommands.SequenceEqual(
                    afterFade ? new[] { 6u, (uint)id } : new[] { (uint)id }), "dream native must register and yield in its own slice: " + id);
            }

            void FinishWait(uint value)
            {
                var ticket = runtime.PendingTicket;
                Require(session.IsComplete(ticket) && !session.IsComplete(ticket), "native wait completes exactly once");
                Require(runtime.Resume(ticket, 99) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == value &&
                    runtime.RegisteredAsyncCommands.Count == 0, "resume preserves native value and clears registrations");
            }

            StartWait(442, Array.Empty<uint>(), afterFade: true);
            Require(!session.IsComplete(runtime.PendingTicket), "registered screen fade participates in the dream slice");
            fading = false;
            FinishWait(0);
            fading = true;
            StartWait(443, Array.Empty<uint>());
            FinishWait(0);
            StartWait(439, Array.Empty<uint>());
            Require(!session.IsComplete(runtime.PendingTicket), "next waits for its own stage");
            visual.IsNextStageReady = true;
            FinishWait(0);
            visual.IsWakingUp = true;
            StartWait(444, Array.Empty<uint>());
            Require(!session.IsComplete(runtime.PendingTicket), "wakeup waits for its own fade");
            visual.IsWakingUp = false;
            FinishWait(0);
            StartWait(446, new uint[] { 7 });
            Require(!session.IsComplete(runtime.PendingTicket) && visual.Duration == 240, "action uses its own gate and default duration");
            visual.ActionComplete = true;
            FinishWait(1);
            StartWait(449, new uint[] { unchecked((uint)-12), 34, 888 });
            Require(visual.MoveX == 34 && visual.MoveY == -12 && visual.MoveFrames == 20 &&
                !session.IsComplete(runtime.PendingTicket), "slide uses signed coordinates and waits in state 3");
            visual.MovementState = 2;
            FinishWait(3);
            StartWait(461, Array.Empty<uint>());
            Require(!session.IsComplete(runtime.PendingTicket), "wait-run continues to hold state 2");
            visual.MovementState = 0;
            FinishWait(0);
            StartWait(447, new uint[] { 17 });
            session.Advance(.016);
            Require(!session.IsComplete(runtime.PendingTicket), "wait deadline has not elapsed");
            session.Advance(.001);
            FinishWait(1);
            Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(440, 0, 2)) == 2 &&
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(441, 0, 1)) == 2,
                "expression commands synchronously preserve argc");
            Require(LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(445)) == 0 &&
                session.EndCommandObserved && runtime.RegisteredAsyncCommands.Count == 0,
                "end does not yield or retire the owner before script completion");
        }

        private static void VerifyLastLeafMouth()
        {
            var visual = new RecordingPresentation();
            using var session = new LovePlusDreamSession(0x0b002a0320000000UL, visual);
            Require(session.Execute(459, new[] { uint.MaxValue }).ReturnValue == 1 &&
                !session.MouthRequested && visual.MouthPlaying && visual.MouthShape == 2,
                "negative selector starts the Last Leaf cue without voice or ordinary mouth ownership");
            session.Advance(.09);
            Require(visual.MouthPlaying && visual.MouthShape == 0, "the latter five samples of the cue close the mouth");
            session.Advance(5);
            Require(!visual.MouthPlaying, "the cue retires after 300 ticks");
            session.Execute(459, new[] { uint.MaxValue });
            session.Execute(460, Array.Empty<uint>());
            Require(!visual.MouthPlaying, "stop-mouth retires the cue immediately");
            session.Execute(459, new[] { 0u });
            session.SetVoicePlaying(true, 4);
            Require(session.MouthRequested && visual.MouthPlaying && visual.MouthShape == 4,
                "zero selector still drives the ordinary slot from live voice shape");
        }

        private static void VerifyPlainScriptCommands()
        {
            var game = new ScenarioGameState();
            var runtime = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
            var ids = Enumerable.Range(439, 28).Concat(Enumerable.Range(469, 5));
            foreach (var id in ids)
            {
                var call = LoverDateScriptSmokeTest.Call(id, 7, 11);
                Require(LoverDateScriptSmokeTest.Execute(runtime, call) == 2,
                    "plain script preserves argument count for " + id);
                Require(runtime.RegisteredAsyncCommands.Count == 0, "plain script does not schedule dream waits");
            }
            Require(game.SnapshotNativeValues().Count == 0, "plain dream commands leave generic state untouched");
        }

        private static void VerifyPrivateClock()
        {
            var entry = new LovePlusDreamGalleryEntry { heroine = 0 };
            var first = LovePlusDreamGalleryReplayContext.CreateState(entry);
            var second = LovePlusDreamGalleryReplayContext.CreateState(entry);
            const uint flag = 0x01000005;
            LovePlusFriendTimeFlags.Add(first, flag, 7);
            Require(LovePlusFriendTimeFlags.IsEnabled(first, flag),
                "replay owns a clock so ending time flags execute");
            Require(!LovePlusFriendTimeFlags.IsEnabled(second, flag),
                "each replay starts with independent time flags");
            LovePlusFriendTimeFlags.SetClock(first, 7, 23);
            Require(LovePlusFriendTimeFlags.IsEnabled(first, flag), "seven-day deadline includes hour 23");
            LovePlusFriendTimeFlags.SetClock(first, 8, 0);
            Require(!LovePlusFriendTimeFlags.IsEnabled(first, flag), "private deadline expires after seven days");
        }

        private static LovePlusDreamSession NewSession(RecordingPresentation visual) =>
            new LovePlusDreamSession(LovePlusDreamSession.ManakaWeddingToken, visual);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Dream session smoke failed: " + message);
        }

        private static void Expect<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private sealed class RecordingPresentation : ILovePlusDreamProfilePresentation, ILovePlusDreamInputPresentation,
            ILovePlusDreamSpeechPresentation, ILovePlusDreamCommandPresentation
        {
            public bool IsBusy { get; set; }
            public bool IsNextStageReady { get; set; }
            public bool IsWakingUp { get; set; }
            public int MovementState { get; set; }
            public bool ActionComplete { get; set; }
            public bool SwipeRequested => false;
            public bool IsInputFeedbackPlaying { get; set; }
            public bool SpeechInputActive { get; private set; }
            public int Action, Eye, Mouth, MouthShape, HintsCleared;
            public uint Duration;
            public bool MouthPlaying, TouchHint;
            public float TouchX, TouchY;
            public float MoveX, MoveY;
            public int MoveFrames, MoveCalls;
            public void Start() { }
            public void Next() { }
            public void Wakeup() { }
            public void SetAction(int selector, uint durationMilliseconds) { Action = selector; Duration = durationMilliseconds; }
            public void SetEye(int expression) => Eye = expression;
            public void SetMouth(int expression) => Mouth = expression;
            public void SetMouthPlaying(bool enabled) => MouthPlaying = enabled;
            public void SetEye(int expression, int slot) => SetEye(expression);
            public void SetMouth(int expression, int slot) => SetMouth(expression);
            public void SetMouthPlaying(bool enabled, int slot) => SetMouthPlaying(enabled);
            public void SetMouthShape(int slot, int shape) => MouthShape = shape;
            public bool IsActionComplete(int selector) => ActionComplete;
            public void SetTouchHint(bool enabled, float x, float y) { TouchHint = enabled; TouchX = x; TouchY = y; }
            public void ClearHint() => HintsCleared++;
            public void MoveTo(float x, float y, int frames) { MoveX = x; MoveY = y; MoveFrames = frames; MoveCalls++; MovementState = 3; }
            public void ChangeOther(int selector) { }
            public void ResetPosition() { }
            public void SetWipeEnabled(bool enabled) { }
            public void SetWipeProgress(float squaredDistance) { }
            public void SetPointerPosition(float x, float y) { }
            public void SetPointerPressed(bool pressed) { }
            public void ResetPointerInput() { }
            public void PlayInputAccepted() { }
            public void SetInputType(int type) { }
            public void SetTouchLayoutActive(bool active) { }
            public void SetSpeechInputActive(bool active) => SpeechInputActive = active;
            public void SetHeartPanelState(System.Collections.Generic.IReadOnlyList<int> values, int selected, int feedbackFrames) { }
        }
    }
}
