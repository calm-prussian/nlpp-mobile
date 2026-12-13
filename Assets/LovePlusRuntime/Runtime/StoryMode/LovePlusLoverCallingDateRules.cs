using System;

namespace LovePlus.Scenario
{
    /// <summary>Task74 calling-date script/arrival contract, distinct from DatePlay task76.</summary>
    public static partial class LovePlusLoverCallingDateRules
    {
        private static readonly byte[] WaitingMinutes =
        { 30, 0, 40, 20, 40, 20, 0, 30, 30, 20, 40, 0, 15, 0, 20, 10, 20, 10, 0, 15, 15, 10, 20, 0 };
        private static readonly byte[,] Objects = { { 3, 1, 2, 1 }, { 3, 2, 1, 1 }, { 3, 2, 1, 1 } };
        //3b39b4 subtype2 ->3a7fe8 ->7a2f30. This selects t940/k940/a940, never p900.
        public static ulong ResolveToken(int girl, int character)
        {
            if (girl < 0 || girl > 2 || character < 0 || character > 3) throw new ArgumentOutOfRangeException();
            var prefix = girl == 0 ? 0x1403ac0000000000UL : girl == 1 ? 0x0b03ac0000000000UL : 0x0103ac0000000000UL;
            return prefix | ((ulong)Objects[girl, character] << 16);
        }

        //3abaf0 uses the matching native330 girl as its table row after726958
        //has selected the actual mode2/3 Lover record.
        public static int PatienceMinutes(int selector, int character, int feelingCategory, int spot, int month, int hour)
        {
            if (selector < 0 || selector > 2 || character < 0 || character > 3 || feelingCategory < 0 || feelingCategory > 4 ||
                month < 1 || month > 12 || hour < 0 || hour > 23) throw new ArgumentOutOfRangeException();
            if (!Maps.TryGetValue(spot, out var map))
                throw new NotSupportedException("Calling-date map is outside the verified original MapParam table: " + spot);
            if (!map.Valid) return 0;
            var home = map.Kind == 5;
            var seconds = WaitingMinutes[(home ? 12 : 0) + selector * 4 + character] * 60;
            if (feelingCategory == 0) seconds -= 600;
            else if (feelingCategory == 1) seconds -= 300;
            else if (feelingCategory == 3) seconds += 300;
            else if (feelingCategory == 4) seconds += 600;
            if (!home)
            {
                var congestion = map.Congestion[(month - 1) * 24 + hour];
                if (congestion == 1) seconds = seconds * 8 / 10;
                else if (congestion == 2) seconds = seconds * 6 / 10;
            }
            return Math.Max(5, Math.Min(30, (seconds + 59) / 60));
        }

        //3a7ef0. Midnight means an immediate meeting and returns5. Scheduled
        //meetings compare time of day only, and use the appointment's month/hour.
        public static uint CheckTime(int selector, int character, int feeling, LovePlusLoverAppointmentRecord appointment, DateTime now)
        {
            if (appointment?.Date == null) throw new InvalidOperationException("Calling-date appointment clock is unavailable.");
            var scheduled = appointment.Date.Value;
            if (scheduled.Hour == 0) return 5;
            var patience = PatienceMinutes(selector, character, LovePlusLoverTelephoneRules.FeelingCategory(character, feeling),
                appointment.Spot, scheduled.Month, scheduled.Hour);
            var late = now.Hour * 3600 + now.Minute * 60 + now.Second - (scheduled.Hour * 60 + scheduled.Minute) * 60;
            return LovePlusLoverDateArrivalRules.RealTime(late, patience);
        }

        internal static uint CheckTime(uint girl, LovePlusLoverAppointmentRecord appointment, DateTime now,
            Func<LovePlusLoverModeState> relationship)
        {
            if (appointment == null) return 4;
            if (!appointment.TryReadNativeDate(out var scheduled))
                throw new NotSupportedException("The original calling-date appointment clock is unknown.");
            //3a7ef0 checks only the packed hour, before reading Relationship.
            if (scheduled.Hour == 0) return 5;
            var lover = (relationship ?? throw new NotSupportedException(
                "Calling-date timing needs the actual Process relationship pointer."))();
            var patience = 0;
            if (lover != null && (lover.NativeMode == 2 || lover.NativeMode == 3) &&
                girl < 3 && lover.GirlId == (int)girl)
            {
                if (!lover.HasNativeRecord || !lover.CharacterType.HasValue)
                    throw new NotSupportedException("The calling-date Lover personality is unknown.");
                var character = lover.CharacterType.Value;
                if ((uint)character < 4)
                {
                    var feeling = lover.Feeling ?? throw new NotSupportedException("The calling-date Lover feeling is unknown.");
                    patience = PatienceMinutes((int)girl, character,
                        LovePlusLoverTelephoneRules.FeelingCategory(character, feeling),
                        appointment.Spot, scheduled.Month, scheduled.Hour);
                }
            }
            var late = now.Hour * 3600 + now.Minute * 60 + now.Second - (scheduled.Hour * 60 + scheduled.Minute) * 60;
            return LovePlusLoverDateArrivalRules.RealTime(late, patience);
        }

        private sealed class Map
        {
            internal readonly bool Valid;
            internal readonly int Kind;
            internal readonly byte[] Congestion;
            internal Map(bool valid, int kind, byte[] congestion) { Valid = valid; Kind = kind; Congestion = congestion; }
        }
    }
}
