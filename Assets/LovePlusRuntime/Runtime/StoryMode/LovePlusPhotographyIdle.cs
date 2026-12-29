using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Original per-girl automatic idle states, after20/40/110/120 entry.
    // Voice banks are owned by the same Task88 instance as all other actions.
    public static partial class LovePlusPhotographyIdle
    {
        public sealed class State
        {
            public int NextAction, CurrentAction, HeadState, EyeState, BodyState, BodyTurn;
            public int CloseFadePhase, CloseFadeTicks;
            public bool TurnSide;
            public uint Counter;
            public short PreviousMotion;
            public float ActionTimer, BaselineDelay, SpeechCooldown, FaceTimer;
            public readonly Dictionary<int, LovePlusPhotographyVoiceBank> Banks = new Dictionary<int, LovePlusPhotographyVoiceBank>();
        }
        public sealed class Output
        {
            public int Voice = -1, Face = -1, FaceSecondary = -1;
            public bool TemporaryFace, ReleaseMotion, PollReleaseMotion;
            public bool? SetSuspended, WhiteFadeOut;
            public int WhiteFadeMilliseconds;
            public readonly List<LovePlusPhotographySpeechPlan.Motion> BeforeVoiceMotions = new List<LovePlusPhotographySpeechPlan.Motion>();
            public readonly List<LovePlusPhotographySpeechPlan.Motion> Motions = new List<LovePlusPhotographySpeechPlan.Motion>();
        }
        private sealed class Post
        {
            public readonly int NextAction;
            public readonly int[] Heads;
            public readonly LovePlusPhotographySpeechPlan.Motion[] Motions;
            public readonly bool ModuloTimer, BaselineWhenExpired;
            public readonly float Timer;
            public Post(int next, int[] heads, LovePlusPhotographySpeechPlan.Motion[] motions, bool modulo, float timer, bool baseline)
            { NextAction = next; Heads = heads; Motions = motions; ModuloTimer = modulo; Timer = timer; BaselineWhenExpired = baseline; }
        }
        private sealed class BankPlan
        {
            public readonly int Offset;
            public readonly int[] Entries;
            public readonly Post[] Posts;
            public BankPlan(int offset, int[] entries, Post[] posts) { Offset = offset; Entries = entries; Posts = posts; }
        }
        public static Output Advance(State state, int girl, int personality, int reaction, int pose, byte awareness, bool audioBusy, bool cameraNear = false)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || personality < 0 || personality > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9)
                throw new ArgumentOutOfRangeException();
            var output = new Output();
            var closePose = pose == 6 || pose == 7;
            var bias = closePose ? 0 : 1000;
            var action = state.NextAction - bias;
            if (action == 22)
            {
                if (state.ActionTimer <= 0) { state.HeadState = 20; state.EyeState = 90; state.NextAction = 21 + bias; }
                return output;
            }
            if (action == 122)
            {
                if (state.ActionTimer <= 0 && !audioBusy) state.NextAction = 120 + bias;
                return output;
            }
            var index = action == 21 ? 0 : action == 41 ? 1 : action == 111 ? 2 : action == 121 ? 3 : -1;
            if (index < 0) throw new NotSupportedException("This original photography idle continuation has not been restored.");
            if (state.ActionTimer > 0)
            {
                if (!closePose) ApplyBaseline(state, pose, awareness, reaction, output);
                return output;
            }
            if (action == 21)
            {
                var choice = state.Counter % 3;
                state.Counter = unchecked(state.Counter + 1);
                if (choice == 2)
                {
                    state.HeadState = 30; state.EyeState = 10;
                    state.ActionTimer = state.Counter % 2 + 2;
                    state.Counter = unchecked(state.Counter + 1);
                    state.NextAction = 22 + bias;
                    if (!closePose) ApplyBaseline(state, pose, awareness, reaction, output);
                    return output;
                }
            }
            var plan = Plans[((((girl * 3 + personality) * 4 + reaction) * 2 + (closePose ? 1 : 0)) * 4 + index) * 2 + (cameraNear ? 1 : 0)];
            if (!state.Banks.TryGetValue(plan.Offset, out var bank))
            { bank = new LovePlusPhotographyVoiceBank(); state.Banks.Add(plan.Offset, bank); }
            bank.BeginCandidates();
            for (var i = 0; i < plan.Entries.Length; i += 4)
                bank.Add(new LovePlusPhotographyVoiceBank.Candidate(plan.Entries[i], plan.Entries[i + 1], plan.Entries[i + 2], (byte)plan.Entries[i + 3]));
            var selected = bank.Select(ref state.Counter);
            output.Voice = selected.Voice; output.Face = selected.Face; output.FaceSecondary = selected.FaceSecondary; output.TemporaryFace = true; state.FaceTimer = 2;
            var selectedIndex = 0;
            while (plan.Entries[selectedIndex * 4] != selected.Voice) selectedIndex++;
            var post = plan.Posts[selectedIndex];
            output.Motions.AddRange(post.Motions);
            if (post.Heads[0] >= 0) state.HeadState = post.Heads[0];
            if (post.Heads[1] >= 0) state.EyeState = post.Heads[1];
            if (post.Heads[2] >= 0) state.BodyState = post.Heads[2];
            if (post.Heads[3] >= 0) state.BodyTurn = post.Heads[3];
            state.NextAction = post.NextAction;
            state.ActionTimer = post.Timer;
            if (post.NextAction - bias == 500) state.SpeechCooldown = 60f;
            if (post.ModuloTimer)
            {
                state.ActionTimer = state.Counter % 3 + 2;
                state.Counter = unchecked(state.Counter + 1);
            }
            if (post.BaselineWhenExpired) ApplyBaseline(state, pose, awareness, reaction, output);
            return output;
        }
        private static void ApplyBaseline(State state, int pose, byte awareness, int reaction, Output output)
        {
            if (state.BaselineDelay > 0) return;
            var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                ref state.PreviousMotion, ref state.BaselineDelay, ref state.Counter);
            output.Motions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value, 1000, 0));
        }
    }
}
