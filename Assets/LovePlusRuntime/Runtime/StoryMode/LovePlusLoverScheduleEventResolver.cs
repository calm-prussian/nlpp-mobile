using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>RTM EventState 3b4600/3b39b4. Condition inputs must be bound at
    /// the selected action's execution timestamp (current or overdue), while
    /// native-clock predicates keep the separate current Home clock.</summary>
    public sealed class LovePlusLoverScheduleEventResolver
    {
        private readonly LovePlusLoverSleepEventResolver collector;
        public LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver collector)
        {
            this.collector = collector ?? throw new ArgumentNullException(nameof(collector));
        }

        // Shared by live Home and offline settlement. The caller stages state,
        // grade and plan first; any missing owner still fails that transaction.
        public LovePlusLoverScheduleEvent ResolveAction(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusLoverDayState day, int slot, DateTime executedAt,
            DateTime nativeClock, LovePlusPlayerProfile profile, IReadOnlyList<ulong> recentTokens)
        {
            if (progression == null || state == null || day == null || profile == null)
                throw new ArgumentNullException();
            var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var weather = LovePlusLoverWeatherResolver.TryApply(state, executedAt, calendar.ForcedSunny(executedAt));
            var input = new LovePlusLoverDreamProgressionInput(progression, executedAt,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: state, playerProfile: profile, weatherAvailable: weather, currentDay: day, calendarEnabled: true)
            {
                NativeClockTime = nativeClock,
                CurrentActionCategory = day.Plan.Record(slot).Category,
                CurrentActionLocation = LovePlusLoverActionLocation.Resolve(day.Plan.Record(slot).Action),
                PreviousActionCategory = slot == 0 ? (byte)0 : day.Plan.Record(slot - 1).Category,
                CurrentActionGrade = day.Plan.Record(slot).Grade,
                IsFriendContext = false, IgnoreFixedStudySessionCapacity = true
            };
            var context = new LovePlusLoverDreamConditionContext(state, input);
            return ResolveMain(executedAt, context.Evaluate, recentTokens, count => (int)state.NextRandom((uint)count), state.ReadBitFlag);
        }

        // 4cf754 -> EventState vt+20=3b3c58 ->3b42b4/refine kind1.
        public LovePlusLoverScheduleEvent ResolveMain(DateTime date,
            Func<LovePlusFriendConditionPredicate, bool> evaluate,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex, Func<uint, uint> readResultFlag = null)
        {
            var selected = Select("refine_condition_schedule_main", evaluate, recentTokens, randomIndex, readResultFlag);
            return selected == null ? new LovePlusLoverScheduleEvent(3, 10, 0, date) : new LovePlusLoverScheduleEvent(3,
                selected.Subtype == 0 ? (byte)10 : selected.Subtype, selected.Result.Token, date);
        }

        public LovePlusLoverScheduleEvent ResolveForced(DateTime date,
            Func<LovePlusFriendConditionPredicate, bool> evaluate,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex, Func<uint, uint> readResultFlag = null)
        {
            // 7a3c2c contains [4,10]; 10 is the terminator, not a second query.
            var selected = Select("refine_condition_fixed_icon", evaluate, recentTokens, randomIndex, readResultFlag);
            return selected == null ? null : new LovePlusLoverScheduleEvent(3,
                selected.Subtype, selected.Result.Token, date);
        }

        public LovePlusLoverScheduleEvent ResolveOptional(DateTime date, byte subtype,
            Func<LovePlusFriendConditionPredicate, bool> evaluate,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex, Func<uint, uint> readResultFlag = null)
        {
            string query;
            switch (subtype)
            {
                case 0x11: query = "refine_condition_add_command_study_session"; break;
                case 0x20: query = "refine_condition_add_command_quest"; break;
                case 0x25: query = "refine_condition_add_command_school_event"; break;
                default: throw new ArgumentOutOfRangeException(nameof(subtype));
            }
            var selected = Select(query, evaluate, recentTokens, randomIndex, readResultFlag);
            // These three requests retain their requested subtype; unlike sleep3
            // they do not overwrite it with the refined result's subtype.
            return selected == null ? null : new LovePlusLoverScheduleEvent(3,
                subtype, selected.Result.Token, date);
        }

        private LovePlusLoverSleepEventResolver.Candidate Select(string query,
            Func<LovePlusFriendConditionPredicate, bool> evaluate,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex, Func<uint, uint> readResultFlag) =>
            LovePlusLoverSleepEventResolver.Pick(collector.CollectRefine(query, evaluate, readResultFlag), recentTokens, randomIndex);
    }
}
