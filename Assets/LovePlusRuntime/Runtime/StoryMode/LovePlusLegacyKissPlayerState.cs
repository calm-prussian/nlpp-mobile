using System;

namespace LovePlus.Scenario
{
    /// <summary>Five scalar fields on Player+30, each with independent knownness.
    /// These are not the shared conversation/quiz owner.</summary>
    public static class LovePlusLegacyKissPlayerState
    {
        public const uint FirstKey = 0x4c550020;
        public const uint KeyCount = 10; // Known/value pairs: +34, +40, +44, +36, +38.
        //3e66a8 writes all five actual fields to0 for a newly allocated Player.
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var values = state.SnapshotNativeValues();
            for (uint offset = 0; offset < KeyCount; offset++)
                if (values.ContainsKey(FirstKey + offset))
                    throw new InvalidOperationException("Legacy kiss player fields already exist.");
            for (var i = 0; i < 5; i++) Write(state, i, 0);
        }
        public static void RecordAttempt(ScenarioGameState state)
        {
            Write(state, 0, 0); //3e6184: ushort+34
            Write(state, 1, 1); //5585d0: ushort+40
        }
        public static void RecordFinish(ScenarioGameState state, byte result) =>
            Write(state, 2, result >= 1 && result <= 3 ? result : result == 4 || result == 5 ? 4u : 0u);
        // Native267 ->57a1ac->558b6c->3e620c. Renewal chain totals and
        // native268 do not set this independent legacy daily marker.
        public static void RecordRefrain(ScenarioGameState state) => Write(state, 4, 1);

        public static bool TryReadRefrainDays(ScenarioGameState state, out ushort days)
        {
            var known = TryRead(state, 3, out var value);
            if (known && value > ushort.MaxValue) throw new FormatException("Invalid legacy refrain days.");
            days = known ? (ushort)value : (ushort)0;
            return known;
        }

        //3e5bac: the previous day's marker, not this day's number of kisses.
        // More than one elapsed day unconditionally breaks the streak.
        public static void AdvanceRefrainDays(ScenarioGameState state, uint elapsedDays)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (elapsedDays == 0) return;
            var knownDays = TryReadRefrainDays(state, out var days);
            var knownMarker = TryRead(state, 4, out var marker);
            if (knownMarker && marker > ushort.MaxValue) throw new FormatException("Invalid legacy refrain marker.");
            if (elapsedDays > 1 || knownMarker && marker != 1)
                Write(state, 3, 0);
            else if (knownMarker && knownDays)
                Write(state, 3, (uint)Math.Min(65530, (int)unchecked((ushort)(days + 1))));
            else
                state.WriteNativeValue(FirstKey + 6, 0); // Unknown history stays unknown.
            Write(state, 4, 0);
        }

        //55f6bc: shared relationship/feeling/pleasure gates are checked by D6
        //before this no-Date eligibility query. Missing history is not a zero.
        public static bool QualifiesScheduledForever(ScenarioGameState state)
        {
            var ability = new LovePlusPlayerAbilityState(state);
            var sum = 0;
            for (var axis = 0; axis < 4; axis++) sum += LovePlusLoverDatePowerRules.Grade(ability.Get(axis));
            if (sum < 24) return false;
            if (!TryReadRefrainDays(state, out var days))
                throw new NotSupportedException("The saved legacy refrain-day history is unavailable.");
            return days >= 3;
        }

        public static bool TryRead(ScenarioGameState state, int field, out uint value)
        {
            if (field < 0 || field > 4) throw new ArgumentOutOfRangeException(nameof(field));
            value = state.ReadNativeValue(FirstKey + (uint)field * 2 + 1);
            return state.ReadNativeValue(FirstKey + (uint)field * 2) == 1 &&
                state.SnapshotNativeValues().ContainsKey(FirstKey + (uint)field * 2 + 1);
        }
        private static void Write(ScenarioGameState state, int field, uint value)
        {
            state.WriteNativeValue(FirstKey + (uint)field * 2, 1);
            state.WriteNativeValue(FirstKey + (uint)field * 2 + 1, value);
        }

        internal static void RestoreImported(ScenarioGameState state, ushort field34, ushort field40, uint field44, ushort field36, ushort field38)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            Write(state, 0, field34);
            Write(state, 1, field40);
            Write(state, 2, field44);
            Write(state, 3, field36);
            Write(state, 4, field38);
        }
    }
}
