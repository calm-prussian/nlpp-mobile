using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        //Conversation+18 previous Quiz count and+78 twelve-byte last clock.
        private const uint QuizRecordKnownKey = AvailabilityKey + 1280;
        private const uint QuizPreviousCountKey = QuizRecordKnownKey + 1;
        private const uint QuizClockKey = QuizRecordKnownKey + 2;
        public const uint CostumeViewCountKey = QuizRecordKnownKey + 10;

        private void InitializeQuizRecordNewSave()
        {
            state.WriteNativeValue(CostumeViewCountKey, 0);
            state.WriteNativeValue(QuizPreviousCountKey, 0);
            for (uint word = 0; word < 3; word++) state.WriteNativeValue(QuizClockKey + word, 0);
            state.WriteNativeValue(QuizRecordKnownKey, 3);
        }
        //3eeb10 ->Conversation+38 vtable+8 increments+3c only for an existing timer owner.
        public void RecordCostumeView()
        {
            if (state.TryReadNativeValue(CostumeViewCountKey, out var count))
                state.WriteNativeValue(CostumeViewCountKey, unchecked(count + 1));
        }
        public bool TryReadQuizPreviousCount(out uint count)
        {
            count = 0;
            return (state.ReadNativeValue(QuizRecordKnownKey) & 2) != 0 && state.TryReadNativeValue(QuizPreviousCountKey, out count);
        }
        private void RecordQuizPreviousCount(uint count)
        {
            state.WriteNativeValue(QuizPreviousCountKey, count);
            state.WriteNativeValue(QuizRecordKnownKey, state.ReadNativeValue(QuizRecordKnownKey) | 2);
        }
        private void ForgetQuizPreviousCount() =>
            state.WriteNativeValue(QuizRecordKnownKey, state.ReadNativeValue(QuizRecordKnownKey) & ~2u);
        public void RecordQuizClock(DateTime date)
        {
            var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(date);
            state.WriteNativeValue(QuizClockKey, clock.year);
            state.WriteNativeValue(QuizClockKey + 1, (uint)(clock.month | clock.day << 8 | clock.weekday << 16 | clock.hour << 24));
            state.WriteNativeValue(QuizClockKey + 2, (uint)(clock.minute | clock.second << 8 | clock.millisecond << 16));
            state.WriteNativeValue(QuizRecordKnownKey, state.ReadNativeValue(QuizRecordKnownKey) | 1);
        }
        public bool TryReadLastQuizClock(out LovePlusLoverDateStageRules.Clock clock)
        {
            clock = default;
            if ((state.ReadNativeValue(QuizRecordKnownKey) & 1) == 0 || !state.TryReadNativeValue(QuizClockKey, out var year) ||
                !state.TryReadNativeValue(QuizClockKey + 1, out var middle) || !state.TryReadNativeValue(QuizClockKey + 2, out var last)) return false;
            clock = new LovePlusLoverDateStageRules.Clock { year = year, month = (byte)middle, day = (byte)(middle >> 8),
                weekday = (byte)(middle >> 16), hour = (byte)(middle >> 24), minute = (byte)last,
                second = (byte)(last >> 8), millisecond = (ushort)(last >> 16) };
            return true;
        }
    }
}
