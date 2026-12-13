using System;

namespace LovePlus.Scenario
{
    // Original Task88 end actions. The outer task remains responsible for its
    // countdown, camera close, voice drain, and final state23 publication.
    public static partial class LovePlusPhotographyFinish
    {
        private static readonly int[] Actions = { 400, 410, 420, 460, 470, 480, 490, 461, 471, 481, 491 };
        public readonly struct Command
        {
            public readonly int NativeAddress;
            private readonly int[] arguments;
            public int[] Arguments => (int[])arguments.Clone();
            internal Command(int nativeAddress, int[] arguments)
            { NativeAddress = nativeAddress; this.arguments = arguments; }
        }
        public sealed class Output
        {
            public int Voice = -1;
            public Command[] Commands = Array.Empty<Command>();
            public bool? Ended;
        }
        private sealed class Post
        {
            public readonly int Next;
            public readonly int? Current, Ended;
            public readonly int[] Heads;
            public readonly float? Timer, Cooldown;
            public readonly Command[] Commands;
            public Post(int next, int? current, int? ended, int[] heads, float? timer, float? cooldown, Command[] commands)
            { Next = next; Current = current; Ended = ended; Heads = heads; Timer = timer; Cooldown = cooldown; Commands = commands; }
        }
        private sealed class Plan
        {
            public readonly int Offset;
            public readonly int[] Entries;
            public readonly Post[] Posts;
            public Plan(int offset, int[] entries, Post[] posts)
            { Offset = offset; Entries = entries; Posts = posts; }
        }
        public static bool Supports(int action) => Array.IndexOf(Actions, action) >= 0;
        public static Output Advance(LovePlusPhotographyIdle.State state, int girl, int personality,
            int reaction, int pose, bool cameraBelowHip, bool audioBusy)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || personality < 0 || personality > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9)
                throw new ArgumentOutOfRangeException();
            var action = state.NextAction - (pose == 6 || pose == 7 ? 0 : 1000);
            var actionIndex = Array.IndexOf(Actions, action);
            if (actionIndex < 0) throw new NotSupportedException("Unknown original photography end entry.");
            var output = new Output();
            if (action == 461 || action == 471 || action == 481 || action == 491)
                if (state.ActionTimer > 0 || audioBusy) return output;
            var index = (((((girl * 3 + personality) * 4 + reaction) * 2 + (pose == 6 || pose == 7 ? 1 : 0)) * Actions.Length + actionIndex) * 2 + (cameraBelowHip ? 1 : 0));
            var plan = Plans[Lookup[index]];
            if (!state.Banks.TryGetValue(plan.Offset, out var bank))
            { bank = new LovePlusPhotographyVoiceBank(); state.Banks.Add(plan.Offset, bank); }
            bank.BeginCandidates();
            for (var i = 0; i < plan.Entries.Length; i += 4)
                bank.Add(new LovePlusPhotographyVoiceBank.Candidate(plan.Entries[i], plan.Entries[i + 1], plan.Entries[i + 2], (byte)plan.Entries[i + 3]));
            var selected = bank.Select(ref state.Counter);
            var selectedIndex = 0;
            while (plan.Entries[selectedIndex * 4] != selected.Voice) selectedIndex++;
            var post = plan.Posts[selectedIndex];
            output.Voice = selected.Voice;
            output.Commands = (Command[])post.Commands.Clone();
            if (post.Ended.HasValue) output.Ended = post.Ended.Value != 0;
            state.NextAction = post.Next;
            if (post.Current.HasValue) state.CurrentAction = post.Current.Value;
            if (post.Timer.HasValue) state.ActionTimer = post.Timer.Value;
            if (post.Cooldown.HasValue) state.SpeechCooldown = post.Cooldown.Value;
            if (post.Heads[0] >= 0) state.HeadState = post.Heads[0];
            if (post.Heads[1] >= 0) state.EyeState = post.Heads[1];
            if (post.Heads[2] >= 0) state.BodyState = post.Heads[2];
            if (post.Heads[3] >= 0) state.BodyTurn = post.Heads[3];
            return output;
        }
    }
}
