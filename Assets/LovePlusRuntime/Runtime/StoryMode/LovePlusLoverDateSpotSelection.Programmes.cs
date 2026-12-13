using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateSpotSelection
    {
        //3b28a4 uses the execution calendar and appointment hour. The programme
        //week is3cd984's Sunday-based cycle, not ISO week or the stage clock.
        private static bool PrepareProgramme(Snapshot next, short map, Input input, int band)
        {
            if (map == 3 || map == 101 || map == 301)
            {
                var date = new DateTime(checked((int)input.ExecutionYear), input.ExecutionMonth, input.ExecutionDay);
                if (map == 3)
                {
                    AddCinemaProgrammes(next, date);
                }
                else
                {
                    var category = LovePlusLoverSpotProgrammes.Category(date, map == 101 ? 1 : 0);
                    next.submaps[0] = category < 0 ? (short)11001 : (short)((map == 101 ? 10401 : 11001) + category);
                }
                return true;
            }
            var month = input.ExecutionMonth;
            switch (map)
            {
                case 303:
                    next.submaps[0] = (short)((band == 2 || band == 4) &&
                        (month >= 3 && month <= 5 || month >= 10 && month <= 12) ? 11202 : 11201);
                    return true;
                case 401:
                    next.submaps[0] = (short)(month == 1 || month == 2 || month >= 6 && month <= 8 || month == 12 ? 11502 : 11501);
                    return true;
                case 404:
                    next.submaps[0] = (short)(month >= 9 && month <= 11 ? 11702 : month == 1 || month == 2 || month == 12 ? 11703 : 11701);
                    return true;
                default: return false;
            }
        }

        private static void AddCinemaProgrammes(Snapshot next, DateTime date)
        {
            for (var slot = 0; slot < 2; slot++)
            {
                if (next.used[slot + 1] != 0) continue;
                var category = LovePlusLoverSpotProgrammes.Category(date, slot + 2);
                next.submaps[next.count] = LovePlusLoverSpotProgrammes.CinemaMap(category);
                next.keys[next.count++] = (uint)slot + 1;
            }
        }

        //3b2784 resets only the temporary list, retains all42 used bytes and
        //the parent map, and enumerates the two weekly cinema programmes.
        //Unlike146 this has no RNG, weather gate or text-slot publication.
        public void RebuildRemainingCinema(DateTime executionDate)
        {
            var next = new Snapshot { used = (byte[])state.used.Clone(), parent_map = state.parent_map };
            AddCinemaProgrammes(next, executionDate);
            state = next;
        }

        public short SoleRemainingCinema => state.count == 1 ? state.submaps[0] : (short)-1;
    }
}
