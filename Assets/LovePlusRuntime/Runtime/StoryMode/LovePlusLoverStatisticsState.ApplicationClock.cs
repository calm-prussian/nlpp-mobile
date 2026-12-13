using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public void ApplyApplicationAbsence(int absentDays, bool firstObservation)
        {
            if (absentDays < 0) throw new ArgumentOutOfRangeException(nameof(absentDays));
            var known = state.ReadNativeValue(AttendanceKnownKey);
            // Above ushort range the comparison is certain; the real write
            // establishes the narrowed maximum without guessing its past value.
            var updateMaximum = firstObservation && (absentDays > ushort.MaxValue ||
                (known & 4) != 0 && ReadAttendance(3) < absentDays);
            WriteAttendance(2, Math.Min(0x3fffffffu, (uint)absentDays));
            WriteAttendance(6, (uint)absentDays);
            if (updateMaximum)
                WriteAttendance(3, unchecked((ushort)absentDays));
        }
    }
}
