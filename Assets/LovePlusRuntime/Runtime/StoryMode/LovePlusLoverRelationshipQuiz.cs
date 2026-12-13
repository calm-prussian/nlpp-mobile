using System;

namespace LovePlus.Scenario
{
    /// <summary>Original358e04/3585d8 relationship questions. Eligibility uses
    /// observed persistent owners; unavailable history never shrinks the pool.</summary>
    public static class LovePlusLoverRelationshipQuiz
    {
        public static bool IsAvailable(ScenarioGameState state, LovePlusLoverModeState lover, DateTime? profileConfessionDate = null)
        {
            if (state == null || lover == null || !lover.IsActive || !profileConfessionDate.HasValue) return false;
            var statistics = new LovePlusLoverStatisticsState(state);
            var received = new LovePlusLoverReceivedGiftState(state);
            if (!statistics.IsAvailable || !statistics.TryReadFirstDateLocation(out _) ||
                !statistics.TryReadDateStartCounter(0, out var dates, out _) ||
                !new LovePlusLoverGiftHistory(state).TryReadFirstGift(out _) ||
                !received.TryReadFirstBirthdayGift(out _) || !received.TryReadAlternateFirstMeeting(out _) ||
                !received.TryReadLatestGift(out _)) return false;
            return dates == 0 || statistics.TryReadLatestDateClock(out _);
        }
        public static void RequireAvailable(ScenarioGameState state, LovePlusLoverModeState lover, DateTime? profileConfessionDate)
        {
            if (!IsAvailable(state, lover, profileConfessionDate)) throw new NotSupportedException("Original relationship quiz history is unavailable in this save.");
        }
        public static bool IsEligible(ScenarioGameState state, int index)
        {
            var statistics = new LovePlusLoverStatisticsState(state);
            if (index == 4) return statistics.TryReadFirstDateLocation(out var spot) && spot >= 0;
            if (index == 8) return new LovePlusLoverGiftHistory(state).TryReadFirstGift(out var item) && item <= 512;
            if (index == 9) return new LovePlusLoverReceivedGiftState(state).FirstBirthdayGift < 60;
            if (index == 10) return statistics.TryReadDateStartCounter(0, out var dates, out _) && dates != 0;
            if (index == 11) return new LovePlusLoverReceivedGiftState(state).LatestGift() != -1;
            return true;
        }
        public static string[] Answers(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusLoverQuizCatalog catalog, LovePlusLoverQuizQuestion question, int count, DateTime? profileConfessionDate)
        {
            RequireAvailable(state, lover, profileConfessionDate);
            if (count < 2 || count > 3) throw new ArgumentOutOfRangeException(nameof(count));
            var answers = (string[])question.answers.Clone();
            for (var answer = 0; answer < count; answer++)
            {
                var index = question.index;
                if (index == 1 || index == 10)
                {
                    var day = profileConfessionDate.Value.Date;
                    if (index == 10)
                    {
                        new LovePlusLoverStatisticsState(state).TryReadLatestDateClock(out var clock);
                        day = new DateTime((int)clock.year, clock.month, clock.day);
                    }
                    if (answer != 0) day = day.AddDays((answer == 1 ? 1 : -1) * (1 + (int)state.NextRandom(5)));
                    answers[answer] = catalog.months[day.Month - 1] + catalog.days[day.Day - 1];
                }
                else if (index == 4)
                {
                    var spot = catalog.firstDateSpots[lover.GirlId];
                    if (answer != 0)
                    {
                        var position = Array.IndexOf(catalog.wrongSpotPool, spot);
                        position += (int)state.NextRandom(10) + (answer == 1 ? 1 : 11);
                        if (position > 30) position -= 31;
                        spot = catalog.wrongSpotPool[position];
                    }
                    answers[answer] = catalog.spotNames[SpotTextIndex(spot)];
                }
                else if (index == 8)
                {
                    new LovePlusLoverGiftHistory(state).TryReadFirstGift(out var first);
                    var item = (int)first;
                    if (answer != 0)
                    {
                        item = unchecked((short)(item + (int)state.NextRandom(10) + (answer == 1 ? 1 : 11)));
                        if (item > 87) item %= 88;
                    }
                    answers[answer] = catalog.giftNames[item];
                }
                else if (index == 9 || index == 11)
                {
                    var history = new LovePlusLoverReceivedGiftState(state);
                    var item = index == 9 ? history.FirstBirthdayGift : history.LatestGift();
                    if (answer != 0)
                    {
                        item = unchecked((short)(item + (int)state.NextRandom(5) + (answer == 1 ? 1 : 6)));
                        if (item > 32) item %= 33;
                    }
                    answers[answer] = catalog.receivedGiftNames[item];
                }
                else if (question.category == 6 && index == 3 && answer == 0)
                    answers[answer] = catalog.rinkoFirstMeeting[new LovePlusLoverReceivedGiftState(state).AlternateFirstMeeting ? 1 : 0];
                if (answers[answer] == null) throw new InvalidOperationException("Original relationship quiz answer remains unresolved.");
            }
            return answers;
        }
        public static int SpotTextIndex(int spot)
        {
            if (spot >= 1 && spot <= 21) return spot;
            if (spot >= 101 && spot <= 117) return spot - 100;
            if (spot >= 201 && spot <= 218) return spot - 158;
            if (spot >= 301 && spot <= 318) return spot - 238;
            if (spot >= 401 && spot <= 416) return spot - 318;
            if (spot >= 501 && spot <= 507) return spot - 400;
            if (spot >= 601 && spot <= 615) return spot - 491;
            return 0;
        }
    }
}
