using System;

namespace LovePlus.Scenario
{
    /// <summary>Actual0x130 statistics owner current+24. This counter is
    /// independent of the root Clock, login counter and ability Player.</summary>
    public sealed class LovePlusProgressDayCounterState
    {
        public const uint CurrentKey = 0xa5fa1000u;
        public const uint Maximum = 0x3fffffffu;
        private readonly ScenarioGameState state;

        public LovePlusProgressDayCounterState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public uint? ReadNullable()
        {
            if (!state.TryReadNativeValue(CurrentKey, out var value)) return null;
            if (value > Maximum) throw new FormatException("Invalid original statistics progress counter.");
            return value;
        }

        public uint? ReadForFriend(LovePlusProgressionState progression)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            var actual = ReadNullable();
            if (actual.HasValue) return actual;
            //Normal Friend uses zero-based Calendar.Day. Retrospect instead
            //starts Calendar.Day=1 alongside the actual499d44 counter1; its
            //missing independent owner must not inherit the normal +1 rule.
            return progression.IsRetrospectActive ? (uint?)null :
                checked((uint)LovePlusFriendModeNativeRules.FriendProgressDayCounter(progression.Calendar.Day));
        }

        //Only an actual49a7b0 owner constructor establishes zero. A normal
        //new mode then runs499d44, which establishes the one-based value1.
        public void InitializeConstructed()
        {
            if (state.TryReadNativeValue(CurrentKey, out _))
                throw new InvalidOperationException("Statistics progress counter is already present.");
            state.WriteNativeValue(CurrentKey, 0);
        }

        public void ResetForMode() => state.WriteNativeValue(CurrentKey, 1);

        //4cdf24 Friend day-end and4d10b8 accepted effective-day change call
        //the same78a530/78a540 unsigned scalar Add. Preserve uint wrap first.
        public void Advance(uint days)
        {
            var current = ReadNullable() ?? throw new NotSupportedException(
                "Original statistics progress counter is unknown; elapsed time cannot reconstruct it.");
            state.WriteNativeValue(CurrentKey, Math.Min(Maximum, unchecked(current + days)));
        }

        //An explicitly observed Friend calendar has an exact one-based
        //projection. Callers must establish that this is the actual Friend
        //root; this is not a migration rule for a Lover or archive root.
        public void ObserveFriendDay(int zeroBasedGameDay) => state.WriteNativeValue(CurrentKey,
            checked((uint)LovePlusFriendModeNativeRules.FriendProgressDayCounter(zeroBasedGameDay)));
    }
}
