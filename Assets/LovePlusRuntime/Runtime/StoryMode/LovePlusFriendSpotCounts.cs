using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Shared map owner's seven byte-counter sets (361c5c/361560).
    /// Independent of the +3e0 visit-bit/experience records. Callers must
    /// resolve the original background/scene context before recording a spot.
    /// </summary>
    public static class LovePlusFriendSpotCounts
    {
        private const uint CountBase = 0xa5f61000u;
        private const uint CooldownKey = 0xa5f61fffu;

        public static byte Read(ScenarioGameState state, uint group, int spot)
        {
            RequireState(state);
            var index = IndexForSpot(spot);
            return index < 0 ? (byte)0 : ReadByte(state, NormalizeGroup(group), index);
        }

        // 35d010: invalid spots do nothing; counters saturate instead of wrapping.
        public static void Increment(ScenarioGameState state, uint group, int spot)
        {
            RequireState(state);
            var index = IndexForSpot(spot);
            if (index < 0) return;
            var owner = NormalizeGroup(group);
            var value = ReadByte(state, owner, index);
            if (value < byte.MaxValue) WriteByte(state, owner, index, (byte)(value + 1));
        }

        // 361a5c. This is a resolved-spot writer, NOT the whole native75.
        public static void RecordSpotVisit(ScenarioGameState state, int spot, bool date, bool extra)
        {
            LovePlusSharedMapState.Apply(state, staged => RecordSpotVisitCore(staged, spot, date, extra));
        }

        private static void RecordSpotVisitCore(ScenarioGameState state, int spot, bool date, bool extra)
        {
            Increment(state, 0, spot);
            Increment(state, 1, spot);
            if (!date) return;
            Increment(state, 2, spot);
            Increment(state, 3, spot);
            if (extra) Increment(state, 4, spot);
            if (spot == 201) state.WriteNativeValue(CooldownKey, 0); // native 361a5c cmp #201
        }

        // 36160c -> 35ce40: special backgrounds also own aggregate counters.
        public static void RecordSpecialBackgroundVisit(ScenarioGameState state, int spot,
            int aggregate, bool date, bool extra)
        {
            LovePlusSharedMapState.Apply(state, staged => RecordSpecialBackgroundVisitCore(staged, spot, aggregate, date, extra));
        }

        private static void RecordSpecialBackgroundVisitCore(ScenarioGameState state, int spot,
            int aggregate, bool date, bool extra)
        {
            RecordSpotVisit(state, spot, date, extra);
            if (aggregate < 0) return;
            if (aggregate >= 7) throw new ArgumentOutOfRangeException(nameof(aggregate));
            var index = LovePlusFriendSpotCountTable.PayloadSize - 7 + aggregate;
            for (var owner = 0; owner < 5; owner++)
            {
                if (owner >= 2 && (!date || owner == 4 && !extra)) continue;
                var previous = ReadByte(state, owner, index);
                if (previous < byte.MaxValue) WriteByte(state, owner, index, (byte)(previous + 1));
            }
        }

        public static byte ReadDateCooldown(ScenarioGameState state)
        {
            RequireState(state);
            return ReadRequiredByte(state, CooldownKey);
        }

        internal static void WriteDateCooldown(ScenarioGameState state, byte value)
        {
            RequireState(state);
            state.WriteNativeValue(CooldownKey, value);
        }

        public static byte ReadAggregate(ScenarioGameState state, uint group, int aggregate)
        {
            RequireState(state);
            if (aggregate < 0 || aggregate >= 7) throw new ArgumentOutOfRangeException(nameof(aggregate));
            return ReadByte(state, NormalizeGroup(group), LovePlusFriendSpotCountTable.PayloadSize - 7 + aggregate);
        }

        // Original 361ac8. The caller owns date/season policy; this does not
        // introduce a new Friend daily update or manufacture historical visits.
        public static void AdvanceNativeOwner(ScenarioGameState state, int elapsedDays,
            bool clearRecent, bool ageExperience)
        {
            LovePlusSharedMapState.Apply(state, staged => AdvanceNativeOwnerCore(staged, elapsedDays, clearRecent, ageExperience, false));
        }

        // Legacy portable saves may lack individual independent map records.
        // RTC maintenance advances only recorded values; it cannot establish
        // unknown history/cooldowns. Actual visits and queries remain strict.
        public static void AdvanceKnownNativeOwner(ScenarioGameState state, int elapsedDays,
            bool clearRecent, bool ageExperience)
        {
            LovePlusSharedMapState.Apply(state, staged => AdvanceNativeOwnerCore(staged, elapsedDays, clearRecent, ageExperience, true));
        }

        private static void AdvanceNativeOwnerCore(ScenarioGameState state, int elapsedDays,
            bool clearRecent, bool ageExperience, bool preserveUnknown)
        {
            RequireState(state);
            if (elapsedDays < 0) throw new ArgumentOutOfRangeException(nameof(elapsedDays));
            if (ageExperience) AgeNativeExperience(state, elapsedDays, preserveUnknown);
            if (!preserveUnknown || state.TryReadNativeValue(CooldownKey, out _))
            {
                var cooldown = unchecked((sbyte)ReadDateCooldown(state));
                if (cooldown >= 0)
                    state.WriteNativeValue(CooldownKey, (uint)Math.Min(120L, (long)cooldown + elapsedDays));
            }
            if (clearRecent) ClearRecentCounters(state);
        }

        private static void AgeNativeExperience(ScenarioGameState state, int elapsedDays, bool preserveUnknown)
        {
            // 36563c: only bit1 records age. Its helper calls use spot=-1,
            // which 364948/3648f8 reject; no dependency flags are synthesized.
            const uint recordBase = 0xa5f60100u;
            var levels = LovePlusFriendSpotExperienceTable.Levels;
            for (var index = 0; index < LovePlusFriendSpotHistoryTable.InitialRecords.Length; index++)
            {
                if (preserveUnknown && !LovePlusFriendSpotHistory.TryReadRecord(state, index, out _)) continue;
                var record = LovePlusFriendSpotHistory.ReadRecord(state, index);
                if ((record & 2u) == 0) continue;
                var days = unchecked(((record >> 16) & 255u) + (uint)elapsedDays);
                if (days < 30)
                {
                    state.WriteNativeValue(recordBase + (uint)index, (record & 65535u) | (days << 16));
                    continue;
                }
                var previous = (record >> 8) & 255u;
                var reduced = unchecked(previous - unchecked(days * 5u) / 30u);
                var signed = unchecked((int)reduced);
                var next = signed >= 256 ? 255 : signed < 10 && previous >= 10 ? 10 : Math.Max(0, signed);
                var flags = record & 255u;
                if (levels[next] < levels[previous]) flags &= ~4u;
                // The original can only decrease on ordinary positive day deltas.
                // Retain its bit2 rise behavior even for uint arithmetic wrap.
                if (levels[next] > levels[previous]) flags |= 4u;
                state.WriteNativeValue(recordBase + (uint)index,
                    flags | ((uint)next << 8) | ((days % 30u) << 16));
            }
        }

        // 35cf94 overwrites the selected owner. It can establish its actual
        // cleared state without guessing any previous value.
        public static void Clear(ScenarioGameState state, uint group)
        {
            RequireState(state);
            var owner = NormalizeGroup(group);
            for (var index = 0; index < LovePlusFriendSpotCountTable.PayloadSize; index++)
                WriteByte(state, owner, index, 0);
        }

        // Only the count-clearing branch of 361ac8, not its aging/timing rules.
        // Do not call on Friend day advancement without proving that caller.
        public static void ClearRecentCounters(ScenarioGameState state)
        {
            Clear(state, 1);
            Clear(state, 3);
            Clear(state, 4);
        }

        // 35d200/35ca1c: payload only. Preserve the native reserved tail in the
        // caller's buffer; portable game persistence uses NativeValues instead.
        public static void WriteNativePayload(ScenarioGameState state, uint group, byte[] buffer)
        {
            RequireState(state);
            RequireBuffer(buffer);
            var owner = NormalizeGroup(group);
            var values = new byte[LovePlusFriendSpotCountTable.PayloadSize];
            for (var index = 0; index < values.Length; index++) values[index] = ReadByte(state, owner, index);
            Array.Copy(values, buffer, values.Length);
        }

        public static void RestoreNativePayload(ScenarioGameState state, uint group, byte[] buffer)
        {
            RequireState(state);
            RequireBuffer(buffer);
            var owner = NormalizeGroup(group);
            for (var index = 0; index < LovePlusFriendSpotCountTable.PayloadSize; index++)
                WriteByte(state, owner, index, buffer[index]);
        }

        private static int IndexForSpot(int spot)
        {
            if (spot == -1) return -1;
            var offset = (spot % 100 - 1) & 255;
            var group = -1;
            if (spot < 10000)
            {
                var starts = LovePlusFriendSpotCountTable.OrdinaryStarts;
                for (var candidate = 0; candidate < starts.Length; candidate++)
                    if (starts[candidate] >= 0 && spot >= starts[candidate] &&
                        spot - starts[candidate] < LovePlusFriendSpotCountTable.GroupSizes[candidate])
                    {
                        group = candidate;
                        break;
                    }
            }
            else
            {
                // Original signed /100 then low byte; retain helper aliases
                // above the script's signed16 domain (e.g. 35601 -> group 8).
                var special = ((spot - 10000) / 100) & 255;
                if (special < LovePlusFriendSpotCountTable.GroupSizes.Length - 8)
                    group = 8 + special;
            }
            if (group < 0 || offset >= LovePlusFriendSpotCountTable.GroupSizes[group]) return -1;
            var index = offset;
            for (var previous = 0; previous < group; previous++)
                index += LovePlusFriendSpotCountTable.GroupSizes[previous];
            return index;
        }

        private static int NormalizeGroup(uint group)
        {
            return group < LovePlusFriendSpotCountTable.OwnerCount ? (int)group : 0;
        }

        private static byte ReadByte(ScenarioGameState state, int group, int index)
        {
            var flat = group * LovePlusFriendSpotCountTable.PayloadSize + index;
            return ReadRequiredByte(state, CountBase + (uint)flat);
        }

        private static byte ReadRequiredByte(ScenarioGameState state, uint key)
        {
            if (!state.TryReadNativeValue(key, out var value))
                throw new NotSupportedException("Shared map count/cooldown record is unavailable in this save: " + key.ToString("x8"));
            if (value > byte.MaxValue) throw new FormatException("Invalid shared map count/cooldown byte.");
            return (byte)value;
        }

        private static void WriteByte(ScenarioGameState state, int group, int index, byte value)
        {
            state.WriteNativeValue(CountBase + (uint)(group * LovePlusFriendSpotCountTable.PayloadSize + index), value);
        }

        private static void RequireState(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
        }

        private static void RequireBuffer(byte[] buffer)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (buffer.Length < LovePlusFriendSpotCountTable.NativeSaveStride)
                throw new ArgumentException("Native count buffer is smaller than the original save stride.", nameof(buffer));
        }
    }
}
