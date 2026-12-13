using System;

namespace LovePlus.Scenario
{
    // Original automatic per-girl entry branches. The common1866d8 decision
    // supplies the action; this adapter never fabricates a reaction or selection.
    public static partial class LovePlusPhotographyActionEntry
    {
        private static readonly int[] Actions = { 10, 30, 80, 90, 100, 130, 140, 150, 160, 170, 180, 190, 200, 210, 220, 600, 900 };
        private sealed class Post
        {
            public readonly int Next;
            public readonly int? PreviousMotion;
            public readonly int[] Heads;
            public readonly LovePlusPhotographySpeechPlan.Motion[] Motions;
            public readonly float? Timer, FaceTimer;
            public Post(int next, int[] heads, LovePlusPhotographySpeechPlan.Motion[] motions, float? timer, float? faceTimer, int? previousMotion)
            { Next = next; Heads = heads; Motions = motions; Timer = timer; FaceTimer = faceTimer; PreviousMotion = previousMotion; }
        }
        private sealed class Plan
        {
            public readonly bool Baseline, TemporaryFace;
            public readonly LovePlusPhotographySpeechPlan.Motion[] Before;
            public readonly int ExtraCounterSteps, BankOffset;
            public readonly int[] Entries;
            public readonly float? Cooldown;
            public readonly int? Current;
            public readonly Post[] Posts;
            public Plan(bool baseline, LovePlusPhotographySpeechPlan.Motion[] before, int extra, int bank, int[] entries,
                float? cooldown, int? current, bool temporaryFace, Post[] posts)
            {
                Baseline = baseline; Before = before; ExtraCounterSteps = extra; BankOffset = bank; Entries = entries;
                Cooldown = cooldown; Current = current; TemporaryFace = temporaryFace; Posts = posts;
            }
        }
        public static bool Supports(int action) => Array.IndexOf(Actions, action) >= 0;
        public static LovePlusPhotographyIdle.Output Enter(LovePlusPhotographyIdle.State state,
            int girl, int personality, int reaction, int pose, byte awareness, bool headFacing, bool bodyFacing,
            bool rightSide, bool leftSide, bool cameraNear)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || personality < 0 || personality > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9 || awareness > 2)
                throw new ArgumentOutOfRangeException();
            var closePose = pose == 6 || pose == 7;
            var action = state.NextAction - (closePose ? 0 : 1000);
            var actionIndex = Array.IndexOf(Actions, action);
            if (actionIndex < 0) throw new NotSupportedException("This original photography entry is not restored.");
            var counterSelector = state.Counter >= uint.MaxValue - 1 ? 3 + (int)(uint.MaxValue - state.Counter) : (int)(state.Counter % 3);
            var variant = action == 140 ? (cameraNear ? 1 : 0) : action == 600 ? (rightSide ? 2 : 0) + (leftSide ? 1 : 0) : 0;
            var facing = action == 900 ? headFacing : bodyFacing;
            var index = girl;
            index = index * 3 + personality; index = index * 4 + reaction; index = index * 2 + (closePose ? 1 : 0);
            index = index * 17 + actionIndex; index = index * 3 + awareness;
            index = index * 2 + (facing ? 1 : 0); index = index * 4 + variant; index = index * 5 + counterSelector;
            var found = Lookup[index];
            if (found < 0) throw new InvalidOperationException("Missing original photography entry plan.");
            var plan = Plans[found];
            var output = new LovePlusPhotographyIdle.Output();
            if (plan.Baseline)
            {
                var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                    ref state.PreviousMotion, ref state.BaselineDelay, ref state.Counter);
                output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value, 1000, 0));
            }
            output.BeforeVoiceMotions.AddRange(plan.Before);
            state.Counter = unchecked(state.Counter + (uint)plan.ExtraCounterSteps);
            if (plan.Cooldown.HasValue) state.SpeechCooldown = plan.Cooldown.Value;
            if (plan.Current.HasValue) state.CurrentAction = plan.Current.Value;
            var selectedIndex = 0;
            if (plan.BankOffset >= 0)
            {
                if (!state.Banks.TryGetValue(plan.BankOffset, out var bank))
                { bank = new LovePlusPhotographyVoiceBank(); state.Banks.Add(plan.BankOffset, bank); }
                bank.BeginCandidates();
                for (var i = 0; i < plan.Entries.Length; i += 4)
                    bank.Add(new LovePlusPhotographyVoiceBank.Candidate(plan.Entries[i], plan.Entries[i + 1], plan.Entries[i + 2], (byte)plan.Entries[i + 3]));
                var candidate = bank.Select(ref state.Counter);
                output.Voice = candidate.Voice; output.Face = candidate.Face; output.FaceSecondary = candidate.FaceSecondary;
                output.TemporaryFace = plan.TemporaryFace;
                while (plan.Entries[selectedIndex * 4] != candidate.Voice) selectedIndex++;
            }
            var post = plan.Posts[selectedIndex];
            state.NextAction = post.Next;
            if (post.PreviousMotion.HasValue) state.PreviousMotion = (short)post.PreviousMotion.Value;
            if (post.Timer.HasValue) state.ActionTimer = post.Timer.Value;
            if (post.FaceTimer.HasValue) state.FaceTimer = post.FaceTimer.Value;
            if (post.Heads[0] >= 0) state.HeadState = post.Heads[0];
            if (post.Heads[1] >= 0) state.EyeState = post.Heads[1];
            if (post.Heads[2] >= 0) state.BodyState = post.Heads[2];
            if (post.Heads[3] >= 0) state.BodyTurn = post.Heads[3];
            output.Motions.AddRange(post.Motions);
            if (action == 30)
            {
                state.ActionTimer = state.Counter % 4 + 3;
                state.Counter = unchecked(state.Counter + 1);
            }
            return output;
        }
    }
}
