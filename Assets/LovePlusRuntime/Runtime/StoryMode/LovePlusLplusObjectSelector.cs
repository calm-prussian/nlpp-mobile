using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>1f16f4/1f1bd8/1f201c: task6c interrupt selection. Conditions,
    /// clocks and appointments belong to the independent L+ process.</summary>
    public static class LovePlusLplusObjectSelector
    {
        public sealed class Selection
        {
            public ushort Row { get; }
            public byte PresentationFlag { get; }
            //Original row+0x0d is copied to selector+1a and multiplied by
            //one minute in1f1840. Keep the old name for existing consumers.
            public byte SegmentMinutes => PresentationFlag;
            public ulong ScriptToken { get; }
            internal Selection(ushort row, byte flag, ulong token)
            { Row = row; PresentationFlag = flag; ScriptToken = token; }
        }

        public static Selection Select(int girl, int activity, DateTime clock, DateTime realTimeClock,
            bool holiday, int feelingLevel, DateTime? lastObject, IReadOnlyCollection<ushort> eligible,
            Func<short, DateTime?> appointmentTime, Func<int, int> random)
        {
            if (girl < 0 || girl > 2 || activity < 0 || activity >= LovePlusLplusObjectRows.ActivityBits.Length)
                throw new ArgumentOutOfRangeException(nameof(activity));
            if (eligible == null || appointmentTime == null || random == null) throw new ArgumentNullException();
            if (lastObject.HasValue && (clock - lastObject.Value).TotalSeconds < 600) return null;
            var candidates = Candidates(girl, activity, clock, realTimeClock, holiday, feelingLevel, eligible, appointmentTime);
            if (candidates.Count == 0) return null;
            var index = random(candidates.Count);
            if (index < 0 || index >= candidates.Count) throw new InvalidOperationException("Invalid L+ object RNG result.");
            var row = candidates[index]; var raw = LovePlusLplusObjectRows.Girls[girl]; var at = row * 10;
            //A zero-token row still consumes its original RNG draw.
            return raw[at + 9] == 0 ? null : new Selection(row, (byte)raw[at + 8], raw[at + 9]);
        }

        public static List<ushort> Candidates(int girl, int activity, DateTime clock, DateTime realTimeClock,
            bool holiday, int feelingLevel, IReadOnlyCollection<ushort> eligible, Func<short, DateTime?> appointmentTime)
        {
            var result = new List<ushort>(); var allowed = new HashSet<ushort>(eligible);
            var raw = LovePlusLplusObjectRows.Girls[girl];
            var day = holiday ? 0 : (int)clock.DayOfWeek;
            var hour = clock.Hour;
            var band = hour < 5 ? 0 : hour < 8 ? 1 : hour < 12 ? 2 : hour < 15 ? 3 : hour < 18 ? 4 : hour < 21 ? 5 : 6; var bandBit = band == 0 || band == 6 ? 5 : band - 1;
            for (var row = 0; row < 79; row++)
            {
                var at = row * 10;
                if (((raw[at + (day == 0 ? 4 : day == 6 ? 3 : 2)] >> bandBit) & 1) == 0 ||
                    ((raw[at] >> LovePlusLplusObjectRows.ActivityBits[activity]) & 1) == 0) continue;
                var kind = (int)raw[at + 5]; var spec = unchecked((short)raw[at + 6]); var width = (byte)raw[at + 7];
                bool matches;
                if (kind == 0)
                {
                    var divisor = feelingLevel == 2 ? 60 : feelingLevel == 3 ? 30 : feelingLevel == 4 ? 15 : 0;
                    matches = divisor != 0 && (clock.Minute + clock.Second + row) % divisor < width;
                }
                else
                {
                    var comparison = kind == 2 ? realTimeClock : clock;
                    DateTime? start = kind == 1 ? clock.Date.AddHours(spec / 100).AddMinutes(spec % 100) :
                        spec == 0 ? realTimeClock : appointmentTime(spec);
                    matches = start.HasValue && comparison >= start.Value && comparison <= start.Value.AddMinutes(width);
                }
                if (matches && allowed.Contains((ushort)raw[at + 1])) result.Add((ushort)raw[at + 1]);
            }
            return result;
        }

        public static DateTime? AppointmentTime(LovePlusLoverAppointmentState appointments, short minutesBefore)
        {
            if (appointments == null) throw new ArgumentNullException(nameof(appointments));
            var record = appointments.Record(1);
            if (record.IsActive) return record.Date.Value.Date.AddHours(LovePlusLplusObjectRows.AppointmentOneHour).AddMinutes(-minutesBefore);
            record = appointments.Record(0);
            if (record.IsActive) return record.Date.Value.AddMinutes(-minutesBefore);
            record = appointments.Record(2);
            return record.IsActive ? record.Date.Value.AddMinutes(-minutesBefore) : (DateTime?)null;
        }
    }
}
