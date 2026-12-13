using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// 56d5e0 touch stage. Input is a pressed frame against original character
    /// volumes. Voice tokens and scene/animation readiness remain host services.
    /// </summary>
    public sealed class LovePlusRenewalTouchOwner
    {
        private readonly int girl, voiceContext;
        private readonly bool tutorial;
        private readonly LovePlusRenewalVoiceCatalog voices;
        private readonly uint conditionFlags;
        private readonly LovePlusRenewalTouchState state;
        private double inputSeconds, responseSeconds;
        public event Action<ulong> VoiceRequested;
        public event Action<double> ResponseTimerStarted;
        public event Action<uint> SoundRequested;
        public event Action AcceptedInput;
        public event Action<int> FeelingChanged;
        public event Action<uint> Completed;
        public LovePlusRenewalTouchState Snapshot => state.Copy();
        public bool IsComplete => state.Phase == 2;
        public uint Result => (uint)state.Result;
        public int Score => state.Score;
        public int RemainingAttempts => Math.Max(0, state.Budget - state.Attempts);
        public bool AcceptsInput => state.State == 1 && !IsComplete;
        public bool FilledForPractice { get; private set; }

        public bool TryFinishPracticeRound()
        {
            if (tutorial || IsComplete ||
                !(state.State is 0 or 1 or 5 || state.State == 3 && state.NextState == 1)) return false;
            state.Score = (int)LovePlusRenewalParameters.At(0x208);
            state.Level = LovePlusRenewalTouchState.LevelForScore(state.Score);
            state.State = state.Result = 2;
            FilledForPractice = true;
            return true;
        }

        // Test overlay: all outcomes of the native region-to-part draw must
        // score positively. Evaluate the real rule on a copy, without RNG.
        public bool WouldGainScore(byte region, int personEyes)
        {
            if (!AcceptsInput || state.Attempts >= state.Budget || personEyes == 4) return false;
            var mask = LovePlusRenewalParameters.HitMask(region);
            if (mask == 0) return false;
            for (var part = 0; part < 11; part++)
            {
                if ((mask & (1u << part)) == 0) continue;
                var preview = state.Copy();
                preview.Context = personEyes;
                preview.ApplyAcceptedPart(part, tutorial);
                if (preview.State != 10 || preview.Score <= state.Score) return false;
            }
            return true;
        }

        public LovePlusRenewalTouchOwner(int girl, int characterType, int relationshipStage,
            bool tutorial, LovePlusRenewalVoiceCatalog voices, uint conditionFlags = 0)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            if (characterType < 0 || characterType > 3) throw new ArgumentOutOfRangeException(nameof(characterType));
            if (relationshipStage < 0 || relationshipStage > 4) throw new ArgumentOutOfRangeException(nameof(relationshipStage));
            this.girl = girl;
            this.tutorial = tutorial;
            this.voices = voices ?? throw new ArgumentNullException(nameof(voices));
            this.conditionFlags = conditionFlags;
            var contexts = new[] { 3, -1, 2, 1, 3, 2, -1, 1, 3, 2, 1, -1 };
            voiceContext = contexts[girl * 4 + characterType];
            if (voiceContext < 0) throw new ArgumentException("Excluded original heroine character type.");
            var stageIndex = tutorial ? 0 : 4 - relationshipStage;
            var score = (int)LovePlusRenewalParameters.At(0x220 + stageIndex * 4);
            state = new LovePlusRenewalTouchState
            {
                Score = score, Level = LovePlusRenewalTouchState.LevelForScore(score),
                Budget = (int)LovePlusRenewalParameters.At(0x20c + stageIndex * 4)
            };
        }

        internal void LoadPreparedEntry(int score, int budget)
        {
            state.Score = score;
            state.Budget = budget;
        }

        internal void ResetEntryLevel() => state.Level = 0; // 56d66c

        // Delta is unpaused monotonic time. sceneMatches is 729530 equality;
        // animationReady is the original two-flag 5780ec readiness boundary.
        public void Step(double deltaSeconds, bool pressed, byte hitRegion, int contextIndex,
            bool sceneMatches, bool animationReady, bool voicePlaying)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (hitRegion > 24) throw new ArgumentOutOfRangeException(nameof(hitRegion));
            if (contextIndex < 0 || contextIndex > 4) throw new ArgumentOutOfRangeException(nameof(contextIndex));
            if (IsComplete) return;
            inputSeconds += deltaSeconds;
            responseSeconds += deltaSeconds;
            state.Context = contextIndex;
            switch (state.State)
            {
                case 0:
                    state.State = 5; state.NextState = 2;
                    inputSeconds = responseSeconds = 0;
                    break;
                case 5:
                    if (animationReady) state.State = 1;
                    break;
                case 1:
                    if (inputSeconds >= LovePlusRenewalParameters.At(0xcc)) { state.TutorialResult = 3; state.State = 6; break; }
                    if (state.Attempts >= state.Budget)
                    {
                        if (state.Score >= LovePlusRenewalParameters.At(0x208))
                        { state.State = 2; state.Result = 2; }
                        else { state.TutorialResult = 1; state.State = 13; state.PendingResult = 1; }
                        break;
                    }
                    if (!sceneMatches || !pressed || hitRegion == 0)
                    {
                        if (state.Score < 0) { state.TutorialResult = 2; state.State = 12; state.FailureReason = 3; }
                        break;
                    }
                    inputSeconds = 0;
                    var mask = LovePlusRenewalParameters.HitMask(hitRegion);
                    var count = 0;
                    for (var bit = 0; bit < 11; bit++) if ((mask & (1u << bit)) != 0) count++;
                    var selected = count == 0 ? 0 : (int)(voices.NextRandom() % count);
                    var part = 0;
                    for (var bit = 0; bit < 11; bit++)
                        if ((mask & (1u << bit)) != 0 && selected-- == 0) { part = bit; break; }
                    var previousScore = state.Score;
                    state.ApplyAcceptedPart(part, tutorial);
                    PlayTouchSounds(previousScore);
                    AcceptedInput?.Invoke();
                    if (state.FeelingDelta != 0) FeelingChanged?.Invoke(state.FeelingDelta);
                    break;
                case 2:
                    state.Phase = 2;
                    state.FailureFlag = state.Result == 1 && state.HardFailure;
                    Completed?.Invoke((uint)state.Result);
                    break;
                case 3:
                    if (responseSeconds >= LovePlusRenewalParameters.At(0x234) &&
                        (state.NextState != 2 || !voicePlaying))
                    {
                        state.State = state.NextState;
                        inputSeconds = 0;
                        if (state.State == 2) state.Result = state.PendingResult;
                    }
                    break;
                case 6:
                    Speak(state.Timeouts == 2 ? 8 : 7, 0, 0, 0, sceneMatches);
                    state.NextState = state.Timeouts == 2 ? 2 : 1;
                    if (state.Timeouts == 2) state.PendingResult = 1;
                    else state.Timeouts++;
                    break;
                case 7:
                    SpeakToken(UnsafeContextVoices[girl * 4 + (voices.NextRandom() & 3)], sceneMatches);
                    state.NextState = 12;
                    break;
                case 8:
                    state.SavedScore = state.Score; state.Score = 0;
                    SpeakToken(RepeatedPartVoices[girl * 2 + (voices.NextRandom() & 1)], sceneMatches);
                    state.NextState = 2; state.PendingResult = 1;
                    break;
                case 9:
                    state.SavedScore = state.Score; state.Score = 0;
                    if (state.FailureReason == 0 || state.FailureReason == 2)
                        Speak(3, state.Part, 0, 10, sceneMatches);
                    else if (state.FailureReason == 1)
                        Speak(5, 0, 0, state.Level + 1, sceneMatches);
                    else if (state.FailureReason == 3)
                        Speak(4, 0, voiceContext, 1, sceneMatches);
                    else Speak(3, state.Part, 0, 9, sceneMatches);
                    state.NextState = 2; state.PendingResult = 1;
                    break;
                case 10:
                    Speak(3, state.Part, 0, 6 + state.Reaction, sceneMatches);
                    state.NextState = 1;
                    break;
                case 11:
                    var level = state.Reaction < 3 && state.Level < 2 ? 2 : state.Level;
                    Speak(4, 0, voiceContext, level + 1, sceneMatches);
                    state.NextState = 2; state.PendingResult = 1;
                    break;
                case 12:
                    if (sceneMatches && !voicePlaying) state.State = 9;
                    break;
                case 13:
                    if (sceneMatches && !voicePlaying) state.State = 11;
                    break;
                default: throw new InvalidOperationException("Unsupported original touch state.");
            }
        }

        // 56d5e0 submits the base contact, spent-star, result and score
        // cues separately. The final cue reads its own signed accumulator.
        private void PlayTouchSounds(int previousScore)
        {
            SoundRequested?.Invoke(state.Part == 7 ? (girl == 1 ? 0x41000008u : 0x4100000au) : 0x01000347u);
            SoundRequested?.Invoke(0x41000009);
            SoundRequested?.Invoke(state.State != 10 || state.Reaction == 4 ? 0x0100034au :
                state.Reaction == 3 ? 0x4100000cu : PositiveTouchSounds[RemainingAttempts]);
            var delta = (int)LovePlusRenewalParameters.At(0xcc + state.Context * 40 + state.Part * 4);
            if (state.State == 10 && state.Reaction >= 3 || state.State == 12 && state.FailureReason == 2)
                delta = state.Score - previousScore;
            if (delta != 0) SoundRequested?.Invoke(delta > 0 ? 0x010003ccu : 0x010003cdu);
        }

        private static readonly uint[] PositiveTouchSounds =
            { 0x4100001c, 0x4100001b, 0x4100001a, 0x41000019, 0x4100000d };

        private void Speak(int category, int part, int context, int reaction, bool sceneMatches) =>
            SpeakToken(voices.Select(girl, category, part, context, reaction, conditionFlags), sceneMatches);
        private void SpeakToken(ulong token, bool sceneMatches)
        {
            state.State = 3;
            responseSeconds = 0;
            ResponseTimerStarted?.Invoke(LovePlusRenewalParameters.At(0x234));
            // 56b268 skips a request while a different script owns the scene.
            if (sceneMatches && token != 0) VoiceRequested?.Invoke(token);
        }

        private static readonly ulong[] UnsafeContextVoices =
        {
            0x14001102d5000000UL, 0x14009e000a030000UL, 0x14001102d5000000UL, 0x14009e000a030000UL,
            0x0b001102d5000000UL, 0x0b009e000a030000UL, 0x0b001102d5000000UL, 0x0b009e000a030000UL,
            0x01001102d5000000UL, 0x01009e0000030000UL, 0x01001102d5000000UL, 0x01009e0000030000UL
        };
        private static readonly ulong[] RepeatedPartVoices =
        {
            0x1400800070000000UL, 0x1400800071000000UL,
            0x0b0080006f000000UL, 0x0b00800070000000UL,
            0x010080006e030000UL, 0x010080006f000000UL
        };
    }
}
