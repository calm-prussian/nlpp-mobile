using System;

namespace LovePlus.Scenario
{
    /// <summary>Inputs read by 5d6138. Null native ability means the native player
    /// ability owner is absent, not that its value is zero. CalendarBusy must be
    /// evaluated with the correct clock/calendar before resolving a live call.</summary>
    public sealed class LovePlusLoverTelephoneInput
    {
        public int RelationMode;
        public int Girl;
        public int CharacterType;
        public byte OutgoingType;
        public byte IncomingType;
        public int TimeBand;
        public bool IsSkipMode;
        public bool CalendarBusy;
        public bool HasAnswerphone;
        public int? EffectivePlayerAbility;
        public DateTime Now;
        public LovePlusLoverAppointmentState Appointments;
    }

    public static class LovePlusLoverTelephoneRules
    {
        private static readonly ulong[] OutgoingTokens =
        {
            0x1403bb000a030000ul, 0, 0x1403bb000a020000ul, 0x1403bb000a010000ul,
            0x0b03bb000a030000ul, 0x0b03bb000a020000ul, 0, 0x0b03bb000a010000ul,
            0x0103bb000a030000ul, 0x0103bb000a020000ul, 0x0103bb000a010000ul, 0
        };
        private static readonly ulong[] IncomingTokens =
        {
            0x1403bb0014030000ul, 0, 0x1403bb0014020000ul, 0x1403bb0014010000ul,
            0x0b03bb0014030000ul, 0x0b03bb0014020000ul, 0, 0x0b03bb0014010000ul,
            0x0103bb0014030000ul, 0x0103bb0014020000ul, 0x0103bb0014010000ul, 0
        };
        private static readonly ulong[] AnswerphoneTokens =
        { 0x1403bb0000000000ul, 0x0b03bb0000000000ul, 0x0103bb0000000000ul };

        // 70d47c/7e391a: original seven clock bands.
        public static int TimeBandForHour(int hour)
        {
            if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour));
            return hour < 5 ? 0 : hour < 8 ? 1 : hour < 12 ? 2 : hour < 15 ? 3 : hour < 18 ? 4 : hour < 21 ? 5 : 6;
        }

        // 7269fc / 7b9342; same owner used by telGetMeetFeeling.
        public static int FeelingTier(int characterType, int feeling)
        {
            if (characterType < 0 || characterType > 3) throw new ArgumentOutOfRangeException(nameof(characterType));
            int[] low = { 96, 96, 80, 80 }, high = { 172, 188, 188, 204 };
            return feeling < low[characterType] ? 1 : feeling < high[characterType] ? 2 : 3;
        }

        public static int FeelingCategory(int characterType, int feeling)
        {
            if (characterType < 0 || characterType > 3) throw new ArgumentOutOfRangeException(nameof(characterType));
            int[,] thresholds = { { 64, 96, 172, 204 }, { 80, 112, 188, 220 }, { 48, 80, 172, 220 }, { 64, 96, 188, 236 } };
            for (var i = 0; i < 4; i++) if (feeling < thresholds[characterType, i]) return i;
            return 4;
        }

        // 4ad0e4 selection IDs. These are not labels or menu display order.
        public static int OutgoingTypeForSelection(int selection)
        {
            switch (selection)
            {
                case 1: return 2; case 2: return 3; case 3: return 4;
                case 4: return 5; case 6: return 1; case 7: return 9;
                case 8: return 7; default: return 0;
            }
        }

        // 5d29ec. Availability depends on the seven native clock bands, not
        // the four action slots. Special calls 4/5 and 26..28 have explicit gates.
        public static bool IsIncomingTimeAllowed(int type, int band)
        {
            if (band < 0 || band > 6) throw new ArgumentOutOfRangeException(nameof(band));
            if (type == 0) return false;
            if (type == 4) return band == 0;
            if (type == 5) return band != 0;
            if (type == 26 || type == 27) return band == 6;
            if (type == 28) return band == 2;
            return type >= 15 && type <= 23 ? band > 1 : band >= 2 && band < 6;
        }

        public static ulong ResolveToken(LovePlusLoverTelephoneInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.RelationMode != 2 && input.RelationMode != 3) return 0;
            if (input.Girl < 0 || input.Girl > 2 || input.CharacterType < 0 || input.CharacterType > 3)
                throw new ArgumentOutOfRangeException(nameof(input));
            var index = input.Girl * 4 + input.CharacterType;
            var outgoing = input.OutgoingType;
            if (outgoing == 0)
            {
                if (input.IncomingType == 0) return input.HasAnswerphone ? AnswerphoneTokens[input.Girl] : 0;
                if (!IsIncomingTimeAllowed(input.IncomingType, input.TimeBand)) return 0;
                switch (input.IncomingType)
                {
                    case 32: return 0x1000470000000000ul;
                    case 33: return 0x1000470001000000ul;
                    case 34: return 0x1000470002000000ul;
                    default: return IncomingTokens[index];
                }
            }
            if (outgoing != 8 && !input.IsSkipMode && input.CalendarBusy) return 0x1000470006000000ul;
            var appointment = input.Appointments;
            if ((outgoing == 5 && appointment?.Record(0).Status == 3) ||
                (outgoing == 6 && (appointment?.Record(1).Status == 3 || appointment?.Record(3).Status == 3)) ||
                (outgoing == 7 && appointment?.Record(3).Status == 3)) return 0x1000420000000000ul;
            if (outgoing == 1 && appointment?.MainDate?.Date is DateTime mainDate &&
                (mainDate.Date - input.Now.Date).Days <= 0) return 0x10000e0064000000ul;
            if (!input.IsSkipMode)
            {
                if ((outgoing == 1 || outgoing == 2) && input.EffectivePlayerAbility < 8)
                    return 0x10000e0001000000ul;
                if (outgoing == 3 && input.EffectivePlayerAbility < 20)
                    return 0x10000e0001000000ul;
                if ((outgoing == 2 || outgoing == 3) && appointment?.Record(0).Status == 6)
                    return 0x10000e0001000000ul;
            }
            return OutgoingTokens[index];
        }

        // 5d533c: calendar task conflicts. query(q) must be the original Rtm
        // calendar test for the candidate date. The 0x0d test is gated by flags
        // 01000012/02000012/03000012 only when a byte-flag owner exists.
        public static bool IsCalendarBusy(int band, Func<int, bool> query,
            bool outgoingCall, bool schoolTripFlagGate)
        {
            if (band < 0 || band > 6) throw new ArgumentOutOfRangeException(nameof(band));
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (!outgoingCall && ((query(14) && band < 4) || (query(60) && (band == 2 || band == 4)) ||
                ((query(23) || query(122) || query(30)) && band == 5))) return true;
            return (query(32) && band >= 2 && band < 6) || (query(40) && band > 3) ||
                (query(42) && band > 4) || (query(3) && band < 3) || (query(10) && band == 2) ||
                (schoolTripFlagGate && query(13) && band == 2) ||
                ((query(46) || query(47)) && band >= 2 && band < 5) ||
                (query(91) && band >= 4 && band < 6);
        }
    }
}
