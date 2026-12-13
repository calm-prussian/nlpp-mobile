using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateArrivalRules
    {
        private static readonly int[,] WaitingMinutes =
        { { 45, 0, 60, 30 }, { 60, 15, 0, 30 }, { 45, 30, 60, 0 } }; //7a35bc

        // 3abcb0. The two spot modifiers belong to the original background
        // selected by 360040, not the appointment map ID. They remain explicit
        // until the corresponding background mood/congestion owners are bound.
        public static int PatienceMinutes(int girl, int character, int feelingCategory, bool specialSpot, int congestion)
        {
            if (girl < 0 || girl > 2 || character < 0 || character > 3 || feelingCategory < 0 || feelingCategory > 4 ||
                congestion < 0 || congestion > 2) throw new ArgumentOutOfRangeException();
            var seconds = WaitingMinutes[girl, character] * 60;
            if (feelingCategory == 0) seconds /= 2;
            else if (feelingCategory == 1) seconds = seconds * 3 / 4;
            else if (feelingCategory == 3) seconds += 300;
            else if (feelingCategory == 4) seconds += 600;
            if (specialSpot) seconds += 600;
            if (congestion == 1) seconds = seconds * 8 / 10;
            else if (congestion == 2) seconds = seconds * 6 / 10;
            return Math.Max(5, Math.Min(60, (seconds + 59) / 60));
        }

        // 140→3abf18 in Skip mode. It reads selected ability grades, not raw
        // ability values or the wall clock. Unsupported selectors return1.
        public static uint Skip(int firstSelectedGrade, int secondSelectedGrade, uint selector)
        {
            if (firstSelectedGrade < 0 || firstSelectedGrade > 6 || secondSelectedGrade < 0 || secondSelectedGrade > 6)
                throw new ArgumentOutOfRangeException();
            if (selector >= 3) return 1;
            return secondSelectedGrade == 0 ? firstSelectedGrade == 0 ? 3u : 2u : firstSelectedGrade == 0 ? 0u : 1u;
        }

        // 3aaf90. The caller must supply the original 3abcb0 patience; this
        // primitive does not substitute a guessed constant for that owner.
        public static uint RealTime(int secondsLate, int patienceMinutes)
        {
            if (patienceMinutes < 0 || patienceMinutes > 60) throw new ArgumentOutOfRangeException(nameof(patienceMinutes));
            var seconds = patienceMinutes * 60;
            return secondsLate < -300 ? 0u : secondsLate < seconds * 3 / 10 ? 1u :
                secondsLate < seconds * 7 / 10 ? 2u : secondsLate <= seconds ? 3u : 4u;
        }
    }
}
