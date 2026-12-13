using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const int DateLocationCapacity = 30;
        // Same499c04 owner as DateYear/Month/Day. No duplicate latest date.
        public const uint DateLocationKnownMaskKey = AvailabilityKey + 512;
        private const uint DateLocationFirstRecordKey = DateLocationKnownMaskKey + 1;
        private const uint FirstDateLocationKey = DateLocationFirstRecordKey + DateLocationCapacity * 4;
        private const uint DateClockWeekdayHourKey = AvailabilityKey + 26;
        private const uint DateClockMinuteSecondMillisKey = AvailabilityKey + 27;
        private const uint DateClockTailKnownKey = AvailabilityKey + 28;
        private const uint DateLocationSlotsMask = 0x3fffffffu;
        private const uint FirstDateLocationKnownBit = 0x80000000u;

        private void InitializeDateLocationsNewSave()
        {
            for (var i = 0; i < DateLocationCapacity; i++)
                WriteDateLocation(i, -1, default(LovePlusLoverDateStageRules.Clock));
            state.WriteNativeValue(FirstDateLocationKey, 65535);
            state.WriteNativeValue(DateLocationKnownMaskKey, DateLocationSlotsMask | FirstDateLocationKnownBit);
            state.WriteNativeValue(DateClockWeekdayHourKey, 0);
            state.WriteNativeValue(DateClockMinuteSecondMillisKey, 0);
            state.WriteNativeValue(DateClockTailKnownKey, 1);
        }

        public bool TryReadDateLocation(int index, out short map, out LovePlusLoverDateStageRules.Clock clock)
        {
            if (index < 0 || index >= DateLocationCapacity) throw new ArgumentOutOfRangeException(nameof(index));
            map = -1;
            clock = default(LovePlusLoverDateStageRules.Clock);
            if ((state.ReadNativeValue(DateLocationKnownMaskKey) & (1u << index)) == 0) return false;
            var key = DateLocationFirstRecordKey + (uint)(index * 4);
            if (!state.TryReadNativeValue(key, out var place) || !state.TryReadNativeValue(key + 1, out var year) ||
                !state.TryReadNativeValue(key + 2, out var middle) || !state.TryReadNativeValue(key + 3, out var last)) return false;
            map = unchecked((short)place);
            clock = UnpackClock(year, middle, last);
            return true;
        }

        public bool TryReadFirstDateLocation(out short map)
        {
            map = -1;
            if ((state.ReadNativeValue(DateLocationKnownMaskKey) & FirstDateLocationKnownBit) == 0) return false;
            if (!state.TryReadNativeValue(FirstDateLocationKey, out var value)) return false;
            map = unchecked((short)value);
            return true;
        }

        public bool TryReadLatestDateClock(out LovePlusLoverDateStageRules.Clock clock)
        {
            clock = default(LovePlusLoverDateStageRules.Clock);
            if (state.ReadNativeValue(DateHistoryAvailableKey) != 1 || state.ReadNativeValue(DateClockTailKnownKey) != 1)
                return false;
            if (!state.TryReadNativeValue(DateYearKey, out var year) || !state.TryReadNativeValue(DateMonthKey, out var month) ||
                !state.TryReadNativeValue(DateDayKey, out var day) || !state.TryReadNativeValue(DateClockWeekdayHourKey, out var tail) ||
                !state.TryReadNativeValue(DateClockMinuteSecondMillisKey, out var last)) return false;
            clock = UnpackClock(year, month | day << 8 | tail, last);
            return true;
        }

        public void RecordDateStarted(LovePlusLoverDateStageRules.Clock date)
        {
            WriteLatestDateClock(date);
            state.WriteNativeValue(ClockCounterB8Key, 0);
            state.WriteNativeValue(ClockCounterB8AvailableKey, 1);
        }

        //499810: shift30 rows, write the original appointment map and execution
        //clock, update+90, then initialize+ba only if its known value is-1.
        //An old snapshot's unknown first map cannot be inferred from this visit.
        public bool RecordDateLocation(short originalAppointmentMap, LovePlusLoverDateStageRules.Clock executedAt)
        {
            if (originalAppointmentMap == -1) return false;
            uint known = TryReadFirstDateLocation(out _) ? FirstDateLocationKnownBit : 0;
            for (var i = 0; i < DateLocationCapacity; i++)
                if (TryReadDateLocation(i, out _, out _)) known |= 1u << i;
            for (var i = DateLocationCapacity - 1; i > 0; i--)
                for (uint word = 0; word < 4; word++)
                    state.CopyNativeValue(DateLocationFirstRecordKey + (uint)(i - 1) * 4 + word,
                        DateLocationFirstRecordKey + (uint)i * 4 + word);
            WriteDateLocation(0, originalAppointmentMap, executedAt);
            state.WriteNativeValue(DateLocationKnownMaskKey, (known & FirstDateLocationKnownBit) |
                (((known << 1) | 1u) & DateLocationSlotsMask));
            WriteLatestDateClock(executedAt);
            if (TryReadFirstDateLocation(out var first) && first == -1)
                state.WriteNativeValue(FirstDateLocationKey, unchecked((ushort)originalAppointmentMap));
            return true;
        }

        //4996d0 and499810 copy the identical owner+90/+94/+98 three words.
        private void WriteLatestDateClock(LovePlusLoverDateStageRules.Clock clock)
        {
            state.WriteNativeValue(DateYearKey, clock.year);
            state.WriteNativeValue(DateMonthKey, clock.month);
            state.WriteNativeValue(DateDayKey, clock.day);
            state.WriteNativeValue(DateClockWeekdayHourKey, (uint)clock.weekday << 16 | (uint)clock.hour << 24);
            state.WriteNativeValue(DateClockMinuteSecondMillisKey, LastClockWord(clock));
            state.WriteNativeValue(DateHistoryAvailableKey, 1);
            state.WriteNativeValue(DateClockTailKnownKey, 1);
        }

        private void WriteDateLocation(int index, short map, LovePlusLoverDateStageRules.Clock clock)
        {
            var key = DateLocationFirstRecordKey + (uint)(index * 4);
            state.WriteNativeValue(key, unchecked((ushort)map));
            state.WriteNativeValue(key + 1, clock.year);
            state.WriteNativeValue(key + 2, (uint)clock.month | (uint)clock.day << 8 |
                (uint)clock.weekday << 16 | (uint)clock.hour << 24);
            state.WriteNativeValue(key + 3, LastClockWord(clock));
        }

        internal void RestoreImportedDateStats(short totalStarts, short angerCount, ushort seasonalDateCount,
            ushort callingDateCount, byte latestResult, byte evaluation, short firstMap,
            short[] locationMaps, LovePlusLoverDateStageRules.Clock[] locationClocks,
            short? neglectCount = null, ushort? returnCount40 = null, byte? returnMarkerB9 = null,
            ushort? playerRoomCount = null, DateTime? latestDateClock = null,
            byte? callingDateFeeling = null, bool? meetingMailAccepted = null,
            short? ordinaryStarts = null, short? invitationStarts = null, short? alternateStarts = null)
        {
            var clampedStarts = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)totalStarts));
            state.WriteNativeValue(DateStartCounterKey, clampedStarts);
            state.WriteNativeValue(DateStartCounterKey + 1, clampedStarts);
            var resultKnown = state.ReadNativeValue(DateResultKnownKey) | 1u;
            if (ordinaryStarts.HasValue)
            {
                var v = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)ordinaryStarts.Value));
                state.WriteNativeValue(DateStartCounterKey + 2, v);
                state.WriteNativeValue(DateStartCounterKey + 3, v);
                resultKnown |= 2u;
            }
            if (invitationStarts.HasValue)
            {
                var v = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)invitationStarts.Value));
                state.WriteNativeValue(DateStartCounterKey + 4, v);
                state.WriteNativeValue(DateStartCounterKey + 5, v);
                resultKnown |= 4u;
            }
            if (alternateStarts.HasValue)
            {
                var v = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)alternateStarts.Value));
                state.WriteNativeValue(DateStartCounterKey + 6, v);
                state.WriteNativeValue(DateStartCounterKey + 7, v);
                resultKnown |= 8u;
            }
            state.WriteNativeValue(DateResultKnownKey, resultKnown);
            var clampedAnger = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)angerCount));
            state.WriteNativeValue(LovePlusLoverDateAngerState.CountKey, clampedAnger);
            state.WriteNativeValue(LovePlusLoverDateAngerState.PreviousKey, clampedAnger);
            state.WriteNativeValue(LovePlusLoverDateAngerState.AvailabilityKey, 1);
            if (neglectCount.HasValue)
                new LovePlusLoverDateNeglectState(state).RestoreImported(neglectCount.Value);
            if (returnCount40.HasValue && returnMarkerB9.HasValue)
            {
                state.WriteNativeValue(ReturnCount40Key, returnCount40.Value);
                state.WriteNativeValue(ReturnMarkerB9Key, returnMarkerB9.Value);
                state.WriteNativeValue(ReturnAppearanceKnownKey, 1);
            }
            if (playerRoomCount.HasValue)
                ObservePlayerRoomCounter(playerRoomCount.Value, playerRoomCount.Value);
            if (latestDateClock.HasValue)
                WriteLatestDateClock(LovePlusLoverDateStageRules.Clock.FromDateTime(latestDateClock.Value));
            state.WriteNativeValue(DateCountKey, seasonalDateCount);
            state.WriteNativeValue(CallingDateCountKey, callingDateCount);
            if (latestResult < 5)
            {
                state.WriteNativeValue(LatestDateResultKey, latestResult);
                state.WriteNativeValue(DateResultKnownKey, state.ReadNativeValue(DateResultKnownKey) | 16u);
            }
            if (evaluation < 5) RecordDateEvaluation(evaluation);
            if (callingDateFeeling.HasValue && callingDateFeeling.Value < 5)
                RecordCallingDateFeeling(callingDateFeeling.Value);
            if (meetingMailAccepted.HasValue)
            {
                state.WriteNativeValue(MeetingMailAcceptedValue, meetingMailAccepted.Value ? 1u : 0u);
                state.WriteNativeValue(MeetingMailAcceptedKnown, 1);
            }
            state.WriteNativeValue(FirstDateLocationKey, unchecked((ushort)firstMap));
            if (locationMaps != null && locationClocks != null)
            {
                var count = Math.Min(DateLocationCapacity, Math.Min(locationMaps.Length, locationClocks.Length));
                for (var i = 0; i < count; i++) WriteDateLocation(i, locationMaps[i], locationClocks[i]);
            }
            state.WriteNativeValue(DateLocationKnownMaskKey, DateLocationSlotsMask | FirstDateLocationKnownBit);
        }

        internal void RestoreImportedConversation(uint quizCount, uint quizCorrectCount, uint callingNameCount, ushort[] quizHistory,
            ushort? firstGift = null, DateTime? lastQuizDate = null)
        {
            state.WriteNativeValue(QuizCountKey, quizCount);
            state.WriteNativeValue(QuizCorrectCountKey, quizCorrectCount);
            RecordQuizPreviousCount(quizCount);
            state.WriteNativeValue(CallingNameCountValue, callingNameCount);
            state.WriteNativeValue(CallingNameCountPrevious, callingNameCount);
            state.WriteNativeValue(CallingNameCountKnown, 1);
            if (firstGift.HasValue)
                new LovePlusLoverGiftHistory(state).RestoreImportedFirstGift(firstGift.Value);
            if (lastQuizDate.HasValue)
                RecordQuizClock(lastQuizDate.Value);
            if (quizHistory != null)
            {
                var count = Math.Min(20, quizHistory.Length);
                for (var i = 0; i < count; i++) state.WriteNativeValue(QuizHistoryKey + (uint)i, quizHistory[i]);
            }
        }

        private static uint LastClockWord(LovePlusLoverDateStageRules.Clock clock) =>
            (uint)clock.minute | (uint)clock.second << 8 | (uint)clock.millisecond << 16;

        private static LovePlusLoverDateStageRules.Clock UnpackClock(uint year, uint middle, uint last) =>
            new LovePlusLoverDateStageRules.Clock
            {
                year = year, month = (byte)middle, day = (byte)(middle >> 8), weekday = (byte)(middle >> 16),
                hour = (byte)(middle >> 24), minute = (byte)last, second = (byte)(last >> 8), millisecond = (ushort)(last >> 16)
            };
    }
}
