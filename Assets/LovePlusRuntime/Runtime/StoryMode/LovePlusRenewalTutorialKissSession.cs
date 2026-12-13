using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Native56b3c0 tutorial branch (+27c=1, budget forced to1 by56e878).
    /// Voice events are original scene tokens and must run on the scene owner.
    /// The owner supplies actual animation and voice readiness on every tick.
    /// </summary>
    public class LovePlusRenewalTutorialKissSession
    {
        private readonly int girl;
        private readonly LovePlusRenewalVoiceCatalog voices;
        private readonly LovePlusRenewalOrdinaryContext ordinary;
        private readonly int environmentClass;
        private readonly int touchScore;
        private readonly float romanticGauge;
        private int roundAccepted;
        private double cameraUntil;
        private int nextState;
        private double clock;
        private double idleReset;
        private double waitUntil;
        private double cueStart;
        private double cueEnd;
        private double cueEndReset;
        private double feedbackUntil;
        private int accepted;
        private bool published;
        private bool closeCamera;
        private bool eyesClosed;
        private int chargedHeart = -1;
        private const float ChargeEndSeconds = 1.6f; // 56b86c, timer7.

        public LovePlusRenewalTutorialKissSession(int girl, LovePlusRenewalVoiceCatalog voices)
            : this(girl, voices, null, 1, 0, 0, 0) { }

        protected LovePlusRenewalTutorialKissSession(int girl, LovePlusRenewalVoiceCatalog voices,
            LovePlusRenewalOrdinaryContext ordinary, int initialHearts, int environmentClass, int touchScore, float romanticGauge, bool shortSession = false, byte shortSceneKind = 0)
        {
            if (initialHearts < 0 || initialHearts > 5) throw new ArgumentOutOfRangeException(nameof(initialHearts));
            IsShort = shortSession;
            ShortSceneKind = shortSceneKind;
            this.ordinary = ordinary; Budget = initialHearts; this.environmentClass = environmentClass;
            this.touchScore = touchScore; this.romanticGauge = romanticGauge;
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            this.girl = girl;
            this.voices = voices ?? throw new ArgumentNullException(nameof(voices));
        }
        public int AttemptCount => accepted;
        public int Budget { get; private set; }
        public int RemainingHearts => Math.Max(0, Budget - (ordinary == null ? accepted : roundAccepted));
        public int Rounds { get; private set; }
        public int ChainCount { get; private set; }
        public int HighestMode { get; private set; }
        public bool BonusMode { get; private set; }
        public bool IsTutorial => ordinary == null;
        public bool IsShort { get; }
        public byte ShortSceneKind { get; }
        public int NativeState { get; private set; }
        public int Cue { get; private set; }
        public int TutorialResult { get; private set; }
        public int Feedback { get; private set; }
        public int Score { get; private set; }
        public int GoodCount { get; private set; }
        public int BadCount { get; private set; }
        public uint Result { get; private set; }
        public bool Completed => published;
        public bool AcceptingInput => NativeState == 1;

        // Preview a new tap or mouth hold that can finish in the scoring
        // window. The ordinary mouth hold refreshes the end timer on charge.
        public bool CanStartScoringGesture(byte region)
        {
            if (!AcceptingInput || RemainingHearts == 0 ||
                clock - idleReset >= P(0x2dc)) return false;
            var longHold = Cue == 4;
            var kind = LovePlusRenewalKissInput.ClassifyAttempt(Cue, region, longHold ? 4 : 6);
            if (kind < 0) return false;
            if (!IsShort && ordinary != null)
            {
                if (OrdinaryAttemptReward(accepted + 1) != 0) return true;
                if (OrdinaryAttemptForcesExit) return false;
            }
            var finish = clock + (longHold ? LovePlusRenewalKissInput.LongHoldSeconds : 0);
            var end = longHold ? clock + LovePlusRenewalKissInput.ShortHoldSeconds + ChargeEndSeconds : cueEnd;
            return (IsShort || (finish >= cueStart && finish < end)) &&
                LovePlusRenewalKissJudgement.Evaluate(kind, Cue, true, false, IsShort).ScoreDelta > 0;
        }
        public event Action<ulong> VoiceRequested;
        public event Action<uint> MotionRequested;
        public event Action<uint> SoundRequested;
        public event Action AcceptedInput;
        public event Action<int> FriendshipChanged;
        public event Action SessionStarted;
        public event Action<uint> Finished;
        public event Action<double> ResponseTimerStarted;
        public event Action<int, float> CameraRequested;
        public event Action PresentationEndRequested;
        public event Action ShortPresentationHoldRequested;
        public event Action<bool> EyelidsRequested;
        public event Action ContactMotionRequested;
        public event Action<uint> ContactVoiceRequested;
        public event Action<int, bool> HeartChargeChanged;
        public event Action<int, int> HeartSpent;
        public event Action<int> TouchEffectRequested;
        public event Action TouchChargeEnded;
        public event Action<int, bool> RoundHeartsChanged;
        private static readonly uint[] ContactVoices =
        {
            92391, 92392, 92393, 92588, 92589, 92590, 92591, 92592, 92593, 92594,
            92088, 92089, 92090, 92295, 92296, 92297, 92298, 92299, 92300, 92301,
            91784, 91785, 91786, 91991, 91992, 91993, 91994, 91995, 91996, 91997
        }; // 564030 reads 30 selectors at 7da550.

        public void CancelContact()
        {
            TouchChargeEnded?.Invoke();
            if (chargedHeart >= 0)
            {
                HeartChargeChanged?.Invoke(chargedHeart, false);
                chargedHeart = -1;
            }
            if (closeCamera)
            {
                closeCamera = false;
                CameraRequested?.Invoke(0, 0.5f);
            }
            SetContactEyes(false);
        }

        private void SetContactEyes(bool closed)
        {
            if (eyesClosed == closed) return;
            eyesClosed = closed;
            EyelidsRequested?.Invoke(closed);
        }

        public void Step(double seconds, LovePlusRenewalKissInput input,
            bool sceneMatches, bool animationReady, bool voicePlaying)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (published) return;
            clock += seconds;
            switch (NativeState)
            {
                case 0:
                    NativeState = 5;
                    idleReset = clock;
                    ResetCueWindow();
                    PickCue();
                    voices.ResetSpecial();
                    FriendshipChanged?.Invoke(IsShort ? 2 : 5); //56b3c0 state0 ->561848 ->26c0b4.
                    SessionStarted?.Invoke(); //56b3c0 state0 ->3e6264(player,1).
                    break;
                case 5:
                    if (animationReady) NativeState = 0x12;
                    break;
                case 0x12:
                    QueueVoice(14, 0, 0, 0, 0x10);
                    break;
                case 0x10:
                    // The tutorial skips native camera motion and timer13.
                    if (ordinary == null) NativeState = 1;
                    else
                    {
                        CameraRequested?.Invoke(0, 3f);
                        cameraUntil = clock + 3;
                        NativeState = 0x11;
                    }
                    break;
                case 0x11:
                    if (clock >= cameraUntil)
                    { NativeState = 1; idleReset = clock; ResetCueWindow(); }
                    break;
                case 1:
                    if (clock - idleReset >= LovePlusRenewalParameters.At(0x2dc))
                    { NativeState = 0x19; break; }
                    if ((ordinary == null ? accepted : roundAccepted) >= Budget) { NativeState = 0x13; break; }
                    if (!sceneMatches || input == null) break;
                    if (input.Region == 0 || input.Gesture == 0 || input.Gesture == 5)
                    {
                        SetContactEyes(clock >= cueStart && clock < cueEnd);
                        break;
                    }
                    idleReset = clock;
                    if (input.Region == 3 || input.Region == 4)
                    {
                        if (input.Gesture == 2)
                        {
                            cueEndReset = clock; cueEnd = clock + ChargeEndSeconds;
                            chargedHeart = RemainingHearts - 1;
                            HeartChargeChanged?.Invoke(chargedHeart, true);
                            TouchEffectRequested?.Invoke(2);
                        }
                        if (input.Pressed)
                        {
                            SetContactEyes(true);
                            ContactMotionRequested?.Invoke();
                            closeCamera = true;
                            CameraRequested?.Invoke(2, 1.5f);
                            var voice = ContactVoices[girl * 10 + (int)(voices.NextRandom() % 10)];
                            if (!voicePlaying) ContactVoiceRequested?.Invoke(voice);
                        }
                    }
                    var kind = input.ClassifyAttempt(Cue);
                    if (kind < 0) break;
                    accepted++;
                    roundAccepted++;
                    AcceptedInput?.Invoke();
                    feedbackUntil = clock + 0.5;
                    NativeState = 0x1c;
                    SoundRequested?.Invoke(0x1000352);
                    if (!IsShort && ordinary != null && ApplyOrdinaryAttempt())
                    {
                        if (NativeState != 2)
                        {
                            SoundRequested?.Invoke(0x1000350);
                            PresentAttempt(0);
                        }
                        break;
                    }
                    var judgement = LovePlusRenewalKissJudgement.Evaluate(kind, Cue, clock >= cueStart, clock >= cueEnd, IsShort);
                    Feedback = judgement.Feedback;
                    if (judgement.TutorialResult >= 0) TutorialResult = judgement.TutorialResult;
                    Score += judgement.ScoreDelta;
                    GoodCount = judgement.ReplaceGoodWithThree ? 3 : GoodCount + judgement.GoodIncrement;
                    BadCount += judgement.BadIncrement;
                    SoundRequested?.Invoke(Feedback == 0 ? 0x1000350u : Feedback == 1 ? 0x1000351u : 0x100034cu);
                    PresentAttempt(Feedback == 2 ? 3 : Feedback);
                    break;
                case 0x1c:
                    if (clock >= feedbackUntil) NativeState = 0x17;
                    break;
                case 0x17:
                    if (Feedback == 3) QueueVoice(19, 0, 0, 0, 1);
                    else QueueVoice(16, 0, 0, Feedback == 0 ? 21 : Feedback == 1 ? 20 : 22, 1);
                    break;
                case 3:
                    if (clock >= waitUntil && !voicePlaying)
                    {
                        NativeState = nextState;
                        idleReset = clock;
                        ResetCueWindow();
                        if (nextState == 2) Result = 2;
                        PickCue();
                    }
                    break;
                case 0x19:
                    if (sceneMatches && !voicePlaying) NativeState = 6;
                    break;
                case 6:
                    QueueVoice(15, 0, 0, RemainingHearts >= 3 ? 18 : 19, 1);
                    break;
                case 0x13:
                    if (ordinary != null) { FinishOrdinaryRound(); break; }
                    // With original tutorial budget1, Score is at most1: both
                    // chain gates at parameters2e4=5 and2f0=4 are unreachable.
                    if (Score >= LovePlusRenewalParameters.At(0x2f0))
                        throw new InvalidOperationException("Tutorial kiss exceeded its original one-attempt budget.");
                    NativeState = 0x1b;
                    StartResponseTimer();
                    break;
                case 0x14:
                    NativeState = 0x15;
                    RoundHeartsChanged?.Invoke(Budget, false);
                    SoundRequested?.Invoke(0x10003c9);
                    break;
                case 0x15:
                    if (animationReady)
                    {
                        NativeState = 0x16;
                        RoundHeartsChanged?.Invoke(Budget, true);
                    }
                    break;
                case 0x16:
                    if (animationReady)
                    { NativeState = 1; GoodCount = BadCount = 0; ResetCueWindow(); PickCue(); }
                    break;
                case 0x1a:
                    if (sceneMatches && !voicePlaying) NativeState = 0x18;
                    break;
                case 0x18:
                    QueueVoice(18, 0, 0, 0, 0x14);
                    break;
                case 0x1b:
                    if (sceneMatches && !voicePlaying) NativeState = 0x1d;
                    break;
                case 0x1d:
                    QueueVoice(21, 0, 0, IsShort ? 25 : GoodCount >= 5 || HighestMode != 0 ? 26 : GoodCount == 0 ? 27 : GoodCount < 3 ? 24 : 25, 2);
                    break;
                case 2:
                    // Original state2 publishes its completed lifecycle after
                    // final voice, distinct from tutorial success/miss result.
                    published = true;
                    CancelContact();
                    if (ordinary != null) CameraRequested?.Invoke(1, 10f);
                    PresentationEndRequested?.Invoke();
                    Finished?.Invoke(Result);
                    break;
                default: throw new InvalidOperationException("Unknown tutorial kiss state.");
            }
            if (input != null && NativeState != 0 && NativeState != 3 && NativeState != 5 &&
                NativeState != 0x10 && NativeState != 0x11 && NativeState != 0x12 &&
                (input.Gesture == 7 || input.Gesture == 6 || input.Gesture == 4))
                // 56c6d0 sets timer7 duration to zero without restarting it.
            {
                cueEnd = cueEndReset;
                TouchChargeEnded?.Invoke();
                if (closeCamera || ordinary != null) CameraRequested?.Invoke(0, 0.5f);
                closeCamera = false;
                SetContactEyes(false);
                if (chargedHeart >= 0)
                {
                    HeartChargeChanged?.Invoke(chargedHeart, false);
                    chargedHeart = -1;
                }
            }
            // 0x56c6c0 runs on the transition into state2, and again after
            // state2 restores the ordinary model gates on its final tick.
            if (NativeState == 2 && IsShort && ShortSceneKind == 3)
                ShortPresentationHoldRequested?.Invoke();
        }

        private void PresentAttempt(int effect)
        {
            chargedHeart = -1;
            HeartSpent?.Invoke(RemainingHearts, Feedback);
            TouchEffectRequested?.Invoke(effect);
        }

        private static float P(int offset) => LovePlusRenewalParameters.At(offset);

        private static int OrdinaryAttemptReward(int attempt) =>
            attempt == 50 ? 10 : attempt == 100 ? 20 : attempt == 200 ? 30 :
            attempt == 300 ? 40 : attempt == 400 ? 50 : attempt == 500 ? 70 : attempt == 1000 ? 250 : 0;

        private bool OrdinaryAttemptForcesExit =>
            ordinary.ListedBackground && !ordinary.SpecialSpot && ordinary.TimeBand >= 2 &&
            ordinary.TimeBand != 5 && ordinary.TimeBand != 6 && touchScore >= P(0x34c) &&
            Score >= P(0x350) && environmentClass == 0;

        private bool ApplyOrdinaryAttempt()
        {
            // Native56ba14 milestone rewards precede the forced-exit gate.
            var reward = OrdinaryAttemptReward(accepted);
            if (reward != 0)
            {
                Score = (int)(Score + P(0x2e0)); Feedback = 3; TutorialResult = 0; GoodCount++;
                FriendshipChanged?.Invoke(reward);
                return true;
            }
            if (OrdinaryAttemptForcesExit)
            { NativeState = 2; Result = 3; TutorialResult = 1; return true; }
            return false;
        }

        private void FinishOrdinaryRound()
        {
            if (BonusMode)
            {
                if (Score <= P(0x308)) { BonusMode = false; Rounds = 0; }
                Budget = (int)P(0x304); roundAccepted = Score = 0; NativeState = 0x14;
                return;
            }
            if (Score >= P(0x2e4) || Score >= P(0x2f0))
            {
                if (Rounds > 0) Budget = (int)(Budget - P(Score >= P(0x2e4) ? 0x2ec : 0x2f8));
                Score = roundAccepted = 0; Rounds++; ChainCount++; HighestMode = Math.Max(1, HighestMode);
                NativeState = 0x1a;
                if (HighestMode == 1) FriendshipChanged?.Invoke(10);
                return;
            }
            if (Rounds >= P(0x30c) && ordinary.AbilityLevelTotal >= P(0x314) && ordinary.GirlFeeling >= P(0x318) &&
                touchScore >= P(0x31c) && romanticGauge >= P(0x320) && ordinary.SpecialSpot)
            {
                BonusMode = true; Budget = (int)P(0x304); Score = roundAccepted = 0;
                HighestMode = Math.Max(2, HighestMode); NativeState = 0x1a;
                return;
            }
            NativeState = 0x1b; StartResponseTimer();
        }

        private void QueueVoice(int category, int region, int context, int reaction, int resumeState)
        {
            NativeState = 3;
            nextState = resumeState;
            StartResponseTimer();
            var token = voices.Select(girl, category, region, context, reaction);
            if (token != 0) VoiceRequested?.Invoke(token);
        }

        private void StartResponseTimer()
        {
            waitUntil = clock + 2; // ARM56bfb4/56c070/56c5a0, timer2.
            ResponseTimerStarted?.Invoke(2);
        }

        private void PickCue()
        {
            // 56fabc selects cue 3 directly in short mode, without a draw.
            if (IsShort) Cue = 3;
            else
            {
                var selected = Cue;
                for (var retry = 0; retry < 5; retry++)
                {
                    selected = (int)(voices.NextRandom() % 5);
                    if (selected != Cue) break;
                    if (retry == 4) selected = (int)(voices.NextRandom() % 5);
                }
                Cue = selected;
            }
            MotionRequested?.Invoke(new uint[] { 0x20d, 0x20f, 0x20e, 0x20a, 0x20c }[Cue]);
        }

        private void ResetCueWindow()
        {
            cueEndReset = clock;
            cueStart = clock + (Cue == 3 ? 4.5 : Cue == 4 ? 4 : 3);
            cueEnd = clock + (Cue >= 3 ? 6.5 : 5);
        }
    }
}
