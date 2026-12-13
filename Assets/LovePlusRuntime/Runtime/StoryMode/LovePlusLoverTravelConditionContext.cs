using System;

namespace LovePlus.Scenario
{
    /// <summary>5a6548 travel backend and the predicates present in all eighteen
    /// original travel queries. Its time291 is captured by the queue instead of
    /// being evaluated against the clock during qualification.</summary>
    public sealed class LovePlusLoverTravelConditionContext
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverDreamConditionContext common;
        public LovePlusLoverTravelConditionContext(ScenarioGameState state,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile,
            DateTime clock, DateTime departure, bool useDepartureDate)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            if (progression == null || profile == null) throw new ArgumentNullException();
            //4c53f0's queue path replaces Y/M/D but retains the actual time.
            var conditionClock = useDepartureDate ? departure.Date.Add(clock.TimeOfDay) : clock;
            common = new LovePlusLoverDreamConditionContext(state,
                new TravelInput(state, progression, conditionClock));
        }
        // The eighteen shipped travel graphs require these owners only. Do not
        // construct unrelated live-calendar state merely to read a travel flag.
        private sealed class TravelInput : ILovePlusLoverDreamConditionInput
        {
            private readonly ScenarioGameState state;
            private readonly LovePlusProgressionState progression;
            private readonly DateTime clock;
            public TravelInput(ScenarioGameState state, LovePlusProgressionState progression, DateTime clock)
            { this.state = state; this.progression = progression; this.clock = clock; }
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
            {
                value = 0;
                var lover = progression.LoverMode;
                switch (field)
                {
                    case LovePlusLoverDreamField.BitFlagsAvailable:
                    case LovePlusLoverDreamField.U8FlagsAvailable: value = 1; return true;
                    case LovePlusLoverDreamField.CurrentDateTicks: value = clock.Ticks; return true;
                    case LovePlusLoverDreamField.Owner24Stat0Value:
                        if (index < 0 || index >= 4) return false;
                        value = new LovePlusPlayerAbilityState(state).Get(index); return true;
                    case LovePlusLoverDreamField.LoverFriendship:
                        if (!lover.IsActive || !lover.Friendship.HasValue) return false;
                        value = lover.Friendship.Value; return true;
                    case LovePlusLoverDreamField.RelationshipType:
                        if (index < 0 || index >= 3 || !lover.HasNativeRecord) return false;
                        if (lover.NativeMode == 2 && lover.GirlId == index)
                        {
                            if (!lover.CharacterType.HasValue) return false;
                            value = lover.CharacterType.Value;
                        }
                        else value = progression.Relationship((uint)index).CharacterType;
                        return true;
                    default: return false;
                }
            }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }
        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return Evaluate(predicate.Selector, predicate.Argument, predicate.AuxiliaryArgument, predicate.Operand);
        }
        public bool Evaluate(short selector, uint argument, uint auxiliary, short operand)
        {
            if (selector >= 241 && selector <= 253) return false;
            if (selector == 291) return true;
            if (selector != 191) return common.Evaluate(selector, argument, auxiliary, operand);
            int actual;
            switch (auxiliary)
            {
                case 0: actual = (int)(state.ReadU8Flag(0x04000886) + state.ReadU8Flag(0x04000887) + state.ReadU8Flag(0x04000888)); break;
                case 1: case 2: case 3: actual = (int)state.ReadU8Flag(0x04000885 + auxiliary); break;
                case 4: actual = Math.Max(0, (int)state.ReadU8Flag(0x04000886) - (int)state.ReadU8Flag(0x04000892)); break;
                default: actual = 0; break;
            }
            var expected = unchecked((short)argument);
            switch (operand)
            {
                case 0: return actual == expected;
                case 1: return actual != expected;
                case 2: return actual >= expected;
                case 3: return actual <= expected;
                case 4: return actual > expected;
                case 5: return actual < expected;
                default: return false;
            }
        }
    }
}
