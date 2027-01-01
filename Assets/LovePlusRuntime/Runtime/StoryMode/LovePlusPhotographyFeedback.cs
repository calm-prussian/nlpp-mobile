using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Transient Task88 feedback. Its only permanent effect is the actual emotion
    // value passed to the existing camera completion owner at the END boundary.
    public sealed class LovePlusPhotographyFeedback
    {
        public sealed class Input
        {
            public float Seconds, ActorYawRadians;
            public float[] HeadMatrix, HipPosition, CameraPosition, CameraTarget;
            public bool AudioBusy, HeadHit, ChestHit, HipHit, Shutter, ZoomChanging;
            public bool SustainedAmplitude, EventFifteenWithAmplitude;
            public byte? LoadedDateRecordCount;
            public byte CameraMode = 3;
            public int Cone, DetectionLevel, ShutterReduction;
            public LovePlusPhotographyActionWait.ModelStatus Model;
        }
        public sealed class Output
        {
            public readonly List<LovePlusPhotographySpeechPlan.Motion> BeforeMotions = new List<LovePlusPhotographySpeechPlan.Motion>();
            public readonly List<LovePlusPhotographySpeechPlan.Motion> AfterMotions = new List<LovePlusPhotographySpeechPlan.Motion>();
            public readonly List<LovePlusPhotographyGazeTargets.Command> Gaze = new List<LovePlusPhotographyGazeTargets.Command>();
            public LovePlusPhotographySpeechPlan.Motion? UpperRegion;
            public LovePlusPhotographyFinish.Command[] FinishCommands;
            public int Face = -1, FaceSecondary = -1, Voice = -1;
            public bool ReleaseMotion, PollReleaseMotion;
            public bool RestoreBaselineFace;
            public int BaselineFace;
            public float? FaceColor;
            public bool? WhiteFadeOut;
            public int WhiteFadeMilliseconds;
        }
        public readonly LovePlusPhotographyIdle.State Action = new LovePlusPhotographyIdle.State();
        public readonly LovePlusPhotographyFrameClock Clock = new LovePlusPhotographyFrameClock();
        public readonly LovePlusPhotographyDecision Decision = new LovePlusPhotographyDecision();
        public readonly LovePlusPhotographyVoiceQueue Voices = new LovePlusPhotographyVoiceQueue();
        public readonly LovePlusPhotographyChance Chance = new LovePlusPhotographyChance();
        public readonly LovePlusPhotographyEmotion Emotion;
        public readonly LovePlusPhotographyBody Body = new LovePlusPhotographyBody();
        private readonly LovePlusPhotographyObservation observation = new LovePlusPhotographyObservation();
        private readonly LovePlusPhotographyGazeTargets gaze = new LovePlusPhotographyGazeTargets();
        private readonly int girl, personality, pose;
        private float headTimer = 3, eyeTimer = 4;
        private byte recognized;
        private bool firstFace = true;
        //Observations of the actual dispatched speech plan; transient only.
        public uint RecognitionSequence { get; private set; }
        public int LastRecognitionAction { get; private set; } = -1;
        public int LastRecognitionVoice { get; private set; } = -1;
        public bool Suspended { get; private set; }
        public bool Ended { get; private set; }
        public int ActionNumber => Action.NextAction - Bias;
        private int Bias => pose == 6 || pose == 7 ? 0 : 1000;
        public LovePlusPhotographyFeedback(int girl, int personality, int difficulty, int pose, uint duration, int specialBody = 0, int bodyStrength = 0)
        {
            if (pose < 0 || pose > 9) throw new ArgumentOutOfRangeException(nameof(pose));
            this.girl = girl; this.personality = personality; this.pose = pose;
            if (specialBody < 0 || specialBody > 3 || bodyStrength < 0 || bodyStrength > 3) throw new ArgumentOutOfRangeException();
            Emotion = new LovePlusPhotographyEmotion(girl, personality, difficulty,
                specialBody == 1 ? bodyStrength : 0, specialBody == 2 ? bodyStrength : 0, specialBody == 3 ? bodyStrength : 0);
            Action.Counter = 3; Action.PreviousMotion = -1;
            Clock.Remaining = unchecked((int)duration);
            //1ce0a4 executes one initial baseline using the constructor counter.
            LovePlusPhotographyBaseline.Select(pose, 0, Emotion.Reaction(), true,
                ref Action.PreviousMotion, ref Action.BaselineDelay, ref Action.Counter);
        }
        public void Recognize(int zeroBasedId)
        {
            if (zeroBasedId < 0 || zeroBasedId >= 44) throw new ArgumentOutOfRangeException(nameof(zeroBasedId));
            if (!Suspended) recognized = checked((byte)(zeroBasedId + 1));
        }
        public void Suspend() { Suspended = true; recognized = 0; }
        public void QueueEnding(int action)
        {
            if (action != 400 && action != 410 && action != 420) throw new ArgumentOutOfRangeException(nameof(action));
            Suspend(); Action.NextAction = action + Bias;
        }
        public Output Step(Input input)
        {
            if (input == null || input.Seconds < 0 || float.IsNaN(input.Seconds)) throw new ArgumentException("Invalid original photography frame.");
            //The independent body-region turn owner is still required for3D poses.
            if (pose < 6 && !input.LoadedDateRecordCount.HasValue) throw new InvalidOperationException("Photography body turn requires actual Date+32a.");
            var output = new Output();
            var reaction = Emotion.Reaction();
            var awareness = Decision.Flags[0];
            output.BaselineFace = reaction == 0 ? 5 : reaction == 1 ? (awareness == 2 ? 9 : 0) :
                reaction == 2 ? (awareness == 2 ? 13 : 12) : reaction == 3 ? 7 : (awareness == 2 ? 3 : 2);
            if (firstFace) { output.RestoreBaselineFace = true; firstFace = false; }
            output.FaceColor = reaction == 1 || reaction == 2 ? (float?)null : reaction == 0 ? .5f : 0;
            observation.Prepare(input.HeadMatrix, input.CameraPosition, input.ActorYawRadians);
            output.Gaze.AddRange(gaze.Advance(ref Action.HeadState, ref headTimer, ref Action.EyeState,
                ref eyeTimer, ref Action.Counter, input.Seconds, observation, input.CameraPosition));
            output.UpperRegion = Body.Advance(Action,pose,input.LoadedDateRecordCount.GetValueOrDefault(),input.Seconds,input.ActorYawRadians,observation);
            Dispatch(input, reaction, awareness, output);
            CopyActionToClock();
            observation.Observe(Decision.Flags, Clock, input.HeadMatrix, input.HipPosition,
                input.CameraPosition, input.CameraTarget, input.ActorYawRadians, input.Cone, input.CameraMode, input.Shutter);
            Chance.Advance(input.Seconds, input.DetectionLevel, reaction, input.ShutterReduction,
                Flag(0x55), Flag(0x54), ref Action.Counter);
            Decision.Girl = girl; Decision.Pose = pose; Decision.CurrentAction = Action.CurrentAction;
            Decision.NextAction = Action.NextAction; Decision.Cooldown = Action.SpeechCooldown;
            Decision.Suspended = Suspended; Decision.AudioBusy = input.AudioBusy;
            Decision.RecognizerPresent = true; Decision.RecognizedEvent = recognized;
            Decision.SustainedAmplitude = input.SustainedAmplitude;
            Decision.EventFifteenWithAmplitude = input.EventFifteenWithAmplitude;
            Decision.CameraAutoDetect = input.ZoomChanging; //16fd68 derives global+3e from actual optical-scale change.
            Decision.CameraY = input.CameraPosition[1]; Decision.ReactionFlag = Emotion.ReactionFlag;
            Decision.ShutterChance = Chance.ShutterAccepted; Decision.DetectionChance = Chance.Detected;
            Decision.Timers[0x7c] = Clock.NotFacing; Decision.Timers[0x84] = Clock.UnraisedChest;
            Decision.Timers[0x88] = Clock.CameraModeTime; Decision.Timers[0x8c] = Clock.ActionDelay;
            Decision.Timers[0x90] = Clock.SecondaryDelay;
            Decision.Advance(input.Seconds); recognized = 0;
            Action.NextAction = Decision.NextAction; Suspended = Decision.Suspended;
            foreach (var delta in Decision.EmotionChanges) Emotion.ApplyDelta(delta);
            Clock.UnraisedChest = Decision.Timers[0x84]; Clock.CameraModeTime = Decision.Timers[0x88];
            Clock.ActionDelay = Decision.Timers[0x8c]; Clock.SecondaryDelay = Decision.Timers[0x90];
            var voice = Voices.TakeReady(Clock.Elapsed, input.AudioBusy);
            if (voice.HasValue) output.Voice = voice.Value;
            Clock.Counter = Action.Counter;
            if (Clock.Advance(input.Seconds, Suspended, Flag(0x4a), Flag(0x52),
                input.HeadHit, input.ChestHit, input.HipHit, input.CameraMode)) output.RestoreBaselineFace = true;
            Action.Counter = Clock.Counter; Action.SpeechCooldown = Clock.SpeechCooldown;
            Action.ActionTimer = Clock.ActionTimer; Action.FaceTimer = Clock.FaceTimer; Action.BaselineDelay = Clock.BaselineDelay;
            return output;
        }
        private bool Flag(int offset) => Decision.Flags[offset - 0x48] != 0;
        private void CopyActionToClock()
        {
            Clock.SpeechCooldown = Action.SpeechCooldown; Clock.ActionTimer = Action.ActionTimer;
            Clock.FaceTimer = Action.FaceTimer; Clock.BaselineDelay = Action.BaselineDelay;
        }
        private void Dispatch(Input input, int reaction, byte awareness, Output output)
        {
            if (Action.NextAction == 0) { Action.NextAction = 20 + Bias; return; }
            var action = ActionNumber;
            if (action == 409 || action == 419 || action == 429 || action == 469 || action == 479 || action == 489 || action == 499) return;
            if (action == 20 || action == 40 || action == 110 || action == 120)
            {
                var entry = LovePlusPhotographyIdleEntry.Enter(action, pose, awareness, reaction,
                    ref Action.PreviousMotion, ref Action.BaselineDelay, ref Action.Counter);
                output.BeforeMotions.Add(new LovePlusPhotographySpeechPlan.Motion(entry.Motion,1000,0));
                Action.CurrentAction = entry.CurrentAction; Action.NextAction = entry.NextAction; Action.SpeechCooldown = 0;
                Action.HeadState = entry.HeadState; Action.EyeState = entry.EyeState; Action.ActionTimer = entry.ActionTimer;
                return;
            }
            if (LovePlusPhotographyFinish.Supports(action))
            {
                var finish = LovePlusPhotographyFinish.Advance(Action,girl,personality,reaction,pose,
                    input.CameraPosition[1] < input.HeadMatrix[7],input.AudioBusy);
                output.FinishCommands = finish.Commands;
                if (finish.Ended.HasValue) Ended = finish.Ended.Value;
                if (finish.Voice >= 0) Voices.Enqueue(finish.Voice,Clock.Elapsed);
                return;
            }
            LovePlusPhotographyIdle.Output response;
            if (action == 300 || action == 310 || action == 320 || action == 350 || action == 360 || action == 370)
            {
                var plan = LovePlusPhotographySpeechPlan.Resolve(girl,personality,reaction,pose,action,Flag(0x4e),Action.Counter);
                response = new LovePlusPhotographyIdle.Output { TemporaryFace = true };
                if (plan.RequestsBaseline)
                {
                    var motion = LovePlusPhotographyBaseline.Select(pose,awareness,reaction,true,
                        ref Action.PreviousMotion,ref Action.BaselineDelay,ref Action.Counter);
                    response.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value,1000,0));
                }
                response.BeforeVoiceMotions.AddRange(plan.BeforeVoiceMotions);
                if (!Action.Banks.TryGetValue(plan.BankOffset,out var bank))
                { bank = new LovePlusPhotographyVoiceBank(); Action.Banks.Add(plan.BankOffset,bank); }
                var feedback = plan.Select(ref Action.Counter,bank);
                RecognitionSequence = unchecked(RecognitionSequence + 1);
                LastRecognitionAction = action; LastRecognitionVoice = feedback.Voice;
                response.Voice = feedback.Voice; response.Face = feedback.Face; response.FaceSecondary = feedback.FaceSecondary;
                response.Motions.AddRange(feedback.AfterFaceMotions);
                Action.CurrentAction = action; Action.NextAction = plan.NextAction;
                if(plan.HeadState>=0)Action.HeadState = plan.HeadState; if(plan.EyeState>=0)Action.EyeState = plan.EyeState;
                if(plan.BodyState>=0)Action.BodyState = plan.BodyState; if(plan.BodyTurn>=0)Action.BodyTurn = plan.BodyTurn;
                Action.SpeechCooldown = 60; Action.ActionTimer = 3; Action.FaceTimer = 2;
            }
            else if (LovePlusPhotographyActionEntry.Supports(action))
                response = LovePlusPhotographyActionEntry.Enter(Action,girl,personality,reaction,pose,awareness,
                    Flag(0x4a),Flag(0x4e),Flag(0x50),Flag(0x51),Flag(0x69));
            else if (action == 21 || action == 22 || action == 41 || action == 111 || action == 121 || action == 122)
                response = LovePlusPhotographyIdle.Advance(Action,girl,personality,reaction,pose,awareness,input.AudioBusy,Flag(0x69));
            else if (action == 31 || action == 151)
                response = LovePlusPhotographyActionLoop.Advance(Action,girl,personality,reaction,pose,awareness,
                    Dot(observation.CameraDirection,observation.RightTarget) < Dot(observation.CameraDirection,observation.LeftTarget),input.Model.Completed);
            else
            {
                response = LovePlusPhotographyActionWait.Advance(Action,girl,reaction,pose,awareness,Flag(0x4a),Action.TurnSide,input.AudioBusy,input.Model,Flag(0x4e));
                if (action == 330 && response.Voice >= 0)
                {
                    RecognitionSequence = unchecked(RecognitionSequence + 1);
                    LastRecognitionAction = action;
                    LastRecognitionVoice = response.Voice;
                }
            }
            output.BeforeMotions.AddRange(response.BeforeVoiceMotions); output.AfterMotions.AddRange(response.Motions);
            output.Face = response.Face; output.FaceSecondary = response.FaceSecondary;
            output.ReleaseMotion = response.ReleaseMotion; output.PollReleaseMotion = response.PollReleaseMotion;
            output.WhiteFadeOut = response.WhiteFadeOut; output.WhiteFadeMilliseconds = response.WhiteFadeMilliseconds;
            if (response.SetSuspended.HasValue) Suspended = response.SetSuspended.Value;
            if (response.TemporaryFace && response.Face >= 0)
            { Clock.SavedFace = response.Face; Clock.SavedFaceSecondary = response.FaceSecondary; }
            if (response.Voice >= 0) Voices.Enqueue(response.Voice,Clock.Elapsed);
        }
        private static float Dot(float[] a,float[] b) => a[0]*b[0]+a[1]*b[1]+a[2]*b[2];
    }
}
