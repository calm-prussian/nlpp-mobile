using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>40c7bc/40dc20/40e248 use the common STAT collector and
    /// 729998 mode1 picker. Refinery conditions precede STAT conditions;
    /// neither recent sleep history nor DatePlay grades participate.</summary>
    public sealed class LovePlusLoverCallingTalkResolver
    {
        private readonly LovePlusFriendConditionDatabase database;
        private readonly LovePlusLoverSleepEventResolver refine;
        private static readonly string[] Girls = { "tkn", "kby", "ang" };
        private static readonly ulong[] Banks = { 0x1400000000000000ul, 0x0b00000000000000ul, 0x0100000000000000ul };

        public LovePlusLoverCallingTalkResolver(LovePlusFriendConditionDatabase database, byte[] refineBytes)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
            refine = new LovePlusLoverSleepEventResolver(database, refineBytes);
        }

        public static LovePlusLoverCallingTalkResolver LoadFromResources()
        {
            var raw = LovePlus.Content.LovePlusResources.LoadBytes(LovePlusLoverSleepEventResolver.ResourcePath);
            if (raw == null) throw new InvalidOperationException("Missing original talk refinery resource.");
            return new LovePlusLoverCallingTalkResolver(LovePlusFriendConditionDatabase.LoadFromResources(), raw);
        }

        public IReadOnlyList<LovePlusFriendConditionResult> Collect(string family, int girl,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, Func<uint, uint> readResultFlag = null)
        {
            Validate(family, girl);
            if (family == "home_player" || family == "home_girl")
                return LovePlusFriendConditionSelection.Collect(database,
                    new[] { "condition_107" + Girls[girl] + "_home_date_" + (family == "home_player" ? "player" : "girl") },
                    evaluate, readResultFlag).Select(x => x.Result).ToArray();
            if (family == "move")
            {
                var names = new[] { "condition_013" + Girls[girl] + "_beside_date_move",
                    "condition_084" + Girls[girl] + "_date_move_append" };
                return LovePlusFriendConditionSelection.Collect(database, names, evaluate, readResultFlag).Select(x => x.Result).ToArray();
            }
            return refine.CollectRefine("refine_condition_" + (family == "cafe" ? "face_to_face_talk" : "school_talk"), evaluate, readResultFlag)
                .Select(x => x.Result).ToArray();
        }

        public static ulong Pick(IReadOnlyList<LovePlusFriendConditionResult> candidates, Func<int, int> draw)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (candidates.Count == 0) return 0;
            if (candidates.Count == 1) return candidates[0].Token;
            var eligible = candidates.Where(x => x.NativeFlag == 0).ToArray();
            if (eligible.Length == 1) return eligible[0].Token;
            var pool = eligible.Length == 0 ? candidates : eligible;
            var choice = draw(pool.Count);
            if (choice < 0 || choice >= pool.Count) throw new ArgumentOutOfRangeException(nameof(draw));
            return pool[choice].Token;
        }

        public ulong Resolve(string family, int girl, Func<LovePlusFriendConditionPredicate, bool> evaluate, ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var selected = Pick(Collect(family, girl, evaluate, state.ReadBitFlag), count => checked((int)state.NextRandom((uint)count)));
            return selected == 0 ? Fallback(family, girl) : selected;
        }

        public static ulong Fallback(string family, int girl)
        {
            Validate(family, girl);
            if (family == "home_player" || family == "home_girl") return 0;
            return Banks[girl] | (family == "cafe" ? 0x00150000090000ul : 0x001901f4000000ul);
        }

        public static bool IsNameChange(ulong token)
        {
            //3e84b4: the 27 tokens in7c8218, not the broader Date archive
            //exclusion set (which also contains three unrelated7700c8 events).
            for (var girl = 0; girl < 3; girl++)
                foreach (var group in new ulong[] { 0, 0x1400, 0x6400 })
                    for (var number = 1; number <= 3; number++)
                        if (token == (Banks[girl] | 0x00360000000000ul | group << 16 | (ulong)number << 16)) return true;
            return false;
        }

        private static void Validate(string family, int girl)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (family != "walking" && family != "cafe" && family != "move" && family != "home_player" && family != "home_girl") throw new ArgumentOutOfRangeException(nameof(family));
        }
    }
}
