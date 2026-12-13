using System;

namespace LovePlus.Scenario
{
    /// <summary>Original Home SD model selector2255f4 and motion selector2259b0.</summary>
    public static class LovePlusHomeSdRules
    {
        public readonly struct Selection
        {
            public readonly int Model, EntryState, IdleState;
            public Selection(int model, int entryState, int idleState)
            { Model = model; EntryState = entryState; IdleState = idleState; }
        }
        public static Selection Select(int girl, DateTime clock, int activity, bool schoolHoliday,
            bool winterUniformSeen, bool notice, Func<uint, uint> random)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var model = 21;
            var work = false;
            if (girl == 0 && (activity == 12 || activity == 15)) model = 27;
            else if (girl == 1 && (activity == 13 || activity == 16))
            { model = clock.Month >= 6 && clock.Month <= 9 ? 28 : 30; work = true; }
            else if (girl == 2 && (activity == 14 || activity == 17)) { model = 29; work = true; }
            else if (clock.Hour < 8 || clock.Hour >= 21) model = girl + 3;
            else if (clock.Hour < 18 && !schoolHoliday)
            {
                if (clock.Month <= 2 || clock.Month == 12) model = girl;
                else if (clock.Month >= 6 && clock.Month <= 9) model = girl + 21;
                else if ((clock.Month < 4 || clock.Month > 10) && !winterUniformSeen) model = girl + 18;
                else model = girl + 24;
            }
            else
            {
                var season = clock.Month <= 2 || clock.Month == 12 ? 3 : clock.Month < 6 ? 0 : clock.Month < 9 ? 1 : 2;
                model = girl + 6 + season * 3;
            }
            // Native bounded generator6ebcb4(2000), after activity overrides.
            var special = random(2000) < 10;
            if (special) { model = girl + 31; work = false; }
            var entry = clock.Hour < 8 ? 15 : clock.Hour >= 21 ? 1 : 0;
            var idle = 15;
            if (clock.Hour >= 8)
            {
                if (notice) idle = 10;
                else if (work) idle = 4;
                else
                {
                    var draw = random(3);
                    idle = special ? 14 : draw == 0 ? 12 : draw == 1 ? 13 : 11;
                }
            }
            return new Selection(model, entry, idle);
        }
    }
}
