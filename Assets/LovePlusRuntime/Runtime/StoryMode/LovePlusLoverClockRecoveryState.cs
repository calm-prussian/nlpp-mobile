using System;

namespace LovePlus.Scenario
{
    /// <summary>Ordinary4d0a9c/4d10b8 clock recovery fields. Partial known masks
    /// preserve unknown legacy Quest bits when the original clears only one bit.</summary>
    public sealed class LovePlusLoverClockRecoveryState
    {
        private const uint BaseKey = 0x4c540000;
        private readonly ScenarioGameState state;
        public LovePlusLoverClockRecoveryState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }

        public void InitializeNewSave()
        {
            //361360/361410 initialize the original Quest Process+53d byte.
            if (state.TryReadNativeValue(BaseKey, out _) || state.TryReadNativeValue(BaseKey + 1, out _))
                throw new InvalidOperationException("Quest recovery already contains complete or partial history.");
            state.WriteNativeValue(BaseKey, 0);
            state.WriteNativeValue(BaseKey + 1, 255);
        }
        public void ObserveQuestTimeBits(byte value)
        {
            state.WriteNativeValue(BaseKey, value);
            state.WriteNativeValue(BaseKey + 1, 255);
        }
        // 0x00361a30(map, index, 1): sets one sticky period bit on Map+53d while preserving unknown bits.
        public void SetQuestTimeBit(int index)
        {
            if (index < 0 || index > 7) throw new ArgumentOutOfRangeException(nameof(index));
            ReadQuestParts(out var value, out var known);
            state.WriteNativeValue(BaseKey, (uint)(value | (1 << index)));
            state.WriteNativeValue(BaseKey + 1, (uint)(known | (1 << index)));
        }
        public bool TryReadKnownQuestTimeBits(out byte value, out byte known)
        {
            ReadQuestParts(out value, out known);
            return known != 0;
        }
        // 0x00363f44 -> 0x00361a1c: bit 1 forces night look (0x40); otherwise bit 0 forces
        // evening look (0x20) only during 15:00..17:59 (0xe < hour < 0x12).
        public static uint ApplyStickyBackgroundPeriodMask(uint optionMask, byte questTimeBits, int hour)
        {
            if ((questTimeBits & 2) != 0) return optionMask | 0x40u;
            if ((questTimeBits & 1) != 0 && hour > 14 && hour < 18) return optionMask | 0x20u;
            return optionMask;
        }
        public bool TryReadQuestTimeBits(out byte value)
        {
            value = 0;
            if (!state.TryReadNativeValue(BaseKey, out _)) return false;
            value = ReadByte(BaseKey);
            return ReadByte(BaseKey + 1) == 255;
        }
        public byte KnownQuestTimeBits
        {
            get
            {
                if (!state.TryReadNativeValue(BaseKey, out _)) return 0;
                ReadByte(BaseKey);
                return ReadByte(BaseKey + 1);
            }
        }
        public bool TryReadPlayerClockMarker(out byte value)
        {
            value = 0;
            if (state.ReadNativeValue(BaseKey + 3) != 1 || !state.TryReadNativeValue(BaseKey + 2, out _)) return false;
            value = ReadByte(BaseKey + 2); return true;
        }

        // Both the RT Home menu (6cb640) and bedroom lighting read Player+14.
        public bool PlayerHasSlept => TryReadPlayerClockMarker(out var marker) && marker != 0;

        public bool RoomLightsOff(DateTime clock) => IsNightForRoomLighting(clock) && PlayerHasSlept;

        internal static bool IsNightForRoomLighting(DateTime clock) => clock.Hour < 5 || clock.Hour >= 21;

        internal void TurnOffRoomLights() => WritePlayerClockMarker(1);

        public void ClearPlayerClockMarker() => WritePlayerClockMarker(0);

        private void WritePlayerClockMarker(uint value)
        {
            state.WriteNativeValue(BaseKey + 2, value);
            state.WriteNativeValue(BaseKey + 3, 1);
        }

        //Profile+62=0 ordinary observation, not the explicit synchronization
        //UI's +62=1 transaction. The host owns current/archived Diary changes.
        public void ApplySameDayRollback(DateTime previous, DateTime current)
        {
            if (current.Date != previous.Date)
                throw new ArgumentException("Expected a backward clock observation within one calendar day.");
            ApplyRollback(previous, current);
        }
        public void ApplyRollback(DateTime previous, DateTime current, int? effectiveDays = null)
        {
            if (current >= previous) throw new ArgumentException("Expected a backward clock observation.");
            if (previous.Date < new DateTime(2000, 1, 2) || current.Date < new DateTime(2000, 1, 2))
                throw new NotSupportedException("The original epoch-boundary clock owner is unavailable.");
            var operationalDayChanged = previous.AddHours(-5).Date != current.AddHours(-5).Date;
            //Same-day partial clears read old Quest bytes after shared flag writes.
            //Preflight them before publishing those earlier writes. A full original
            //operational-day reset does not need old values and can establish zero.
            if (!operationalDayChanged && (effectiveDays ?? (current.Date - previous.Date).Days) == 0 && current.Hour < 18)
                ReadQuestParts(out _, out _);
            if (operationalDayChanged)
            {
                //4d0a9c uses operational days (05:00), before4d10b8's
                //calendar-day branch. 25c8f0 clears seven U8 flags, not time deadlines.
                state.WriteNativeValue(BaseKey + 2, 0);
                state.WriteNativeValue(BaseKey + 3, 1);
                foreach (var flag in DailyBits) state.WriteBitFlag(flag, 0);
                foreach (var flag in DailyByteFlags) state.WriteU8Flag(flag, 0);
                ObserveQuestTimeBits(0); //361680
            }
            if (current.Date != previous.Date)
            {
                if (state.ReadBitFlag(0x0400063f) != 0 || state.ReadBitFlag(0x04000640) != 0)
                    foreach (var flag in new uint[] { 0x0400063f, 0x04000640, 0x04000641 }) state.WriteBitFlag(flag, 1);
                //4d0a9c uses the raw date here;4d10b8 only rewinds future
                //Quest windows when its independent effective delta is zero.
                if ((effectiveDays ?? (current.Date - previous.Date).Days) != 0) return;
            }
            if (current.Date == previous.Date && state.ReadBitFlag(0x04000641) == 0)
            {
                state.WriteBitFlag(0x0400063f, 0);
                state.WriteBitFlag(0x04000640, 0);
            }
            if ((effectiveDays ?? (current.Date - previous.Date).Days) != 0) return;
            //4d10b8: rewind only the time windows which are again in the future.
            if (current.Hour < 15) ClearQuestBit(0);
            if (current.Hour < 18) ClearQuestBit(1);
        }
        private void ClearQuestBit(int index)
        {
            ReadQuestParts(out var value, out var known);
            state.WriteNativeValue(BaseKey, (uint)(value & ~(1 << index)));
            state.WriteNativeValue(BaseKey + 1, (uint)(known | (1 << index)));
        }
        private void ReadQuestParts(out byte value, out byte known)
        {
            var hasValue = state.TryReadNativeValue(BaseKey, out _);
            value = hasValue ? ReadByte(BaseKey) : (byte)0;
            known = hasValue ? ReadByte(BaseKey + 1) : (byte)0;
        }
        private byte ReadByte(uint key)
        {
            var value = state.ReadNativeValue(key);
            if (value > 255) throw new FormatException("Invalid saved RTC recovery byte.");
            return (byte)value;
        }
        private static readonly uint[] DailyBits =
        {
            0x0400000b, 0x04000018, 0x0400001a, 0x0400001c,
            0x0400060b, 0x0400060a, 0x0400060c, 0x0400060d,
            0x0400060e, 0x0400060f, 0x04000610, 0x04000611,
            0x04000612, 0x04000613, 0x04000637, 0x04000642
        };
        private static readonly uint[] DailyByteFlags =
        {
            0x01000018, 0x0200001a, 0x03000017, 0x01000019,
            0x0200001b, 0x03000018, 0x0400081b
        };
    }
}
