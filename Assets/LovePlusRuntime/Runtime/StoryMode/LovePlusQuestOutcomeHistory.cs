using System;

namespace LovePlus.Scenario
{
    /// <summary>Quest owner+fe4: eleven rolling16-bit outcome histories (487214).
    /// Separate from quest completion flags, action counts and date counters.</summary>
    public sealed class LovePlusQuestOutcomeHistory
    {
        public const uint ValueKey = 0xa5f29000;
        public const uint KnownKey = ValueKey + 16;
        private readonly ScenarioGameState state;

        public LovePlusQuestOutcomeHistory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        //486e40 clears22 bytes. Only new-player construction may infer zeros.
        public void InitializeNewSave()
        {
            for (uint i = 0; i < 11; i++)
            {
                state.WriteNativeValue(ValueKey + i, 0);
                state.WriteNativeValue(KnownKey + i, ushort.MaxValue);
            }
        }

        public bool TryRead(uint index, out ushort history)
        {
            if (index >= 11) throw new ArgumentOutOfRangeException(nameof(index));
            history = ReadWord(ValueKey + index);
            return ReadWord(KnownKey + index) == ushort.MaxValue;
        }

        public ushort KnownBits(uint index)
        {
            if (index >= 11) throw new ArgumentOutOfRangeException(nameof(index));
            return ReadWord(KnownKey + index);
        }

        //Unknown legacy bits shift out naturally. Observing one result cannot
        //invent the other15 results; after16 observations the whole word is known.
        public void Record(uint index, uint value)
        {
            if (index >= 11) return;
            var history = ReadWord(ValueKey + index);
            var known = ReadWord(KnownKey + index);
            state.WriteNativeValue(ValueKey + index, (uint)(((history << 1) | (value != 0 ? 1 : 0)) & 65535));
            state.WriteNativeValue(KnownKey + index, (uint)(((known << 1) | 1) & 65535));
        }

        //3b0b58..3b0c44. Call once on isolated state after the ordinary host's
        //end gate. Date+44c is the actual additional-destination index, not
        //an inferred kiss count. This does not publish the transaction.
        public void RecordDateReturn(LovePlusLoverDateScriptState date,
            LovePlusLoverDateEvaluationState evaluation)
        {
            if (date == null || evaluation == null) throw new ArgumentNullException();
            if (date.IsReplay || evaluation.IsReplay) return;
            //Validate every destination before any write, so a corrupt save
            //cannot leave half of this group applied.
            foreach (uint index in new uint[] { 2, 5, 6, 7, 8, 9, 10 })
            { ReadWord(ValueKey + index); ReadWord(KnownKey + index); }
            Record(2, evaluation.Grade >= 3 ? 1u : 0u);
            Record(6, unchecked((uint)date.GetFlag(1)));
            Record(5, date.Waypoint > 0 ? 1u : 0u);
            for (uint index = 15; index <= 18; index++)
                Record(index - 8, unchecked((uint)date.GetFlag(index)));
        }

        private ushort ReadWord(uint key)
        {
            var value = state.ReadNativeValue(key);
            if (value > ushort.MaxValue) throw new FormatException("Invalid saved quest outcome history.");
            return (ushort)value;
        }
    }
}
