using System;

namespace LovePlus.Scenario
{
    /// <summary>Original appointment acceptance predicates. Inputs are the native
    /// owner results, so the UI cannot replace an unavailable producer with success.</summary>
    public static class LovePlusLoverAppointmentRules
    {
        // Structural accept gate from 5d4c98; the two normal date types inspect
        // the player's four native ability values. Calling-date types inspect feeling.
        public static bool CheckMeeting(int kind, bool anyPlayerAbility, int feelingCategory,
            Func<int, int> nextRandom)
        {
            if (kind < 0 || kind > 3) throw new ArgumentOutOfRangeException(nameof(kind));
            if (kind < 2) return anyPlayerAbility;
            if (feelingCategory == 0) return false;
            if (feelingCategory == 1) return Roll(60, nextRandom);
            return true;
        }

        // 5d3d54: a holiday/time mask is necessary but not sufficient. A slot3
        // appointment blocks slot0/2 and active-slot3 blocks slot1 within 0..1 days.
        public static bool CheckDate(int kind, byte permittedBands, DateTime candidate,
            LovePlusLoverAppointmentRecord slot3, byte draftStatus, bool automatic,
            bool hasLover, int girl, int feelingTier, bool skipMode, Func<int, int> nextRandom)
        {
            if (permittedBands == 0) return false;
            if (kind == 0 || kind == 2 || kind == 1 && slot3?.IsActive == true)
            {
                // The native empty timestamp is 2000-01-01. For a real candidate
                // after that epoch it produces a negative distance and no conflict.
                var special = slot3?.IsActive == true ? slot3.Date : null;
                if (special.HasValue)
                {
                    var difference = (candidate.Date - special.Value.Date).Days;
                    if (difference >= 0 && difference <= 1) return false;
                }
            }
            if (kind == 1 || kind == 3 || automatic || draftStatus != 0) return true;
            if (!hasLover) return false;
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var disfavoredWeekday = !skipMode && (int)candidate.DayOfWeek == (girl == 0 ? 5 : girl == 1 ? 3 : 1);
            var probability = feelingTier == 1 ? 20 : feelingTier == 2 ? disfavoredWeekday ? 20 : 50 :
                feelingTier == 3 ? disfavoredWeekday ? 50 : 100 : 0;
            return Roll(probability, nextRandom);
        }

        // The RNG part of 5d3f5c. Before this, the original checks the valid time
        // band, already accepted/auto flags and effective ability >= travel cost.
        public static bool CheckPlace(bool hasLegalTime, bool automatic, byte draftStatus,
            bool sufficientPlayerAbility, bool hasLover, int spotPreference, int feelingTier,
            int abilityDifference, Func<int, int> nextRandom)
        {
            if (!hasLegalTime) return false;
            if (automatic || draftStatus != 0) return true;
            if (!sufficientPlayerAbility || !hasLover) return false;
            var sign = abilityDifference < 0 ? 0 : abilityDifference == 0 ? 1 : 2;
            int[,] probabilities;
            switch (spotPreference)
            {
                case 0: probabilities = new[,] { { 0, 0, 20 }, { 0, 20, 40 }, { 20, 40, 60 } }; break;
                case 1: probabilities = new[,] { { 20, 40, 60 }, { 40, 60, 80 }, { 60, 100, 100 } }; break;
                case 2: probabilities = new[,] { { 40, 60, 80 }, { 60, 80, 100 }, { 80, 100, 100 } }; break;
                default: return Roll(0, nextRandom);
            }
            return Roll(feelingTier >= 1 && feelingTier <= 3 ? probabilities[feelingTier - 1, sign] : 0, nextRandom);
        }

        private static bool Roll(int probability, Func<int, int> nextRandom)
        {
            if (nextRandom == null) throw new ArgumentNullException(nameof(nextRandom));
            var value = nextRandom(100);
            if (value < 0 || value >= 100) throw new InvalidOperationException("Native RNG result outside 0..99.");
            return value < probability;
        }
    }
}
