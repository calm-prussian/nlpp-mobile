using System;

namespace LovePlus.Scenario
{
    /// <summary>4b7d4c → 3b38bc → 3b3d50 (refine kind0, wakeup_soon, type4) and
    /// 4b8630 message7 → 3b3cc8 → 3b4420 (refine kind3, rtc_event_interrupt, type5).
    /// Wakeup-soon runs before RTC interrupts on Home entry/wakeup, dispatching the
    /// post-confession first date ([tka]142:208) and post-Retrospect follow-ups ([tka]143)
    /// ahead of the priority-127 skinship/kiss tutorial (p091).</summary>
    public static class LovePlusLoverHomeInterruptResolver
    {
        public const uint TutorialStartedFlag = 0x90000d1a;
        public const ulong TutorialToken = 0x10005b000a000000UL;
        public const string WakeupSoonRefineQuery = "refine_condition_wakeup_soon";
        public const string RefineQuery = "refine_condition_rtc_event_interrupt";
        public const uint RetrospectFollowupFlag = 0x040003a5u;

        public static uint FirstDateSeenFlag(int girlId) => girlId switch
        {
            0 => 0x940030f6u,
            1 => 0x8b003129u,
            2 => 0x810030d6u,
            _ => throw new ArgumentOutOfRangeException(nameof(girlId))
        };

        public static ulong FirstDateToken(int girlId) => girlId switch
        {
            0 => 0x14008e0141000000UL,
            1 => 0x0b008e0141000000UL,
            2 => 0x01008e0141000000UL,
            _ => throw new ArgumentOutOfRangeException(nameof(girlId))
        };

        /// <summary>Helper for synthetic test fixtures that start at Lover Home after
        /// initial post-confession onboarding ([tka]142:208 + p091).</summary>
        public static void MarkInitialFirstDateSeen(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteBitFlag(0x940030f6u, 1);
            state.WriteBitFlag(0x8b003129u, 1);
            state.WriteBitFlag(0x810030d6u, 1);
        }

        public static bool CanRequest(bool clockFrozen, int parentTask, byte activeEventType) =>
            !clockFrozen && parentTask != 0x6c && activeEventType == 0;

        public static LovePlusLoverScheduleEvent ResolveWakeupSoon(ScenarioGameState state, DateTime now,
            int parentTask, byte activeEventType, LovePlusLoverSleepEventResolver picker,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, Func<int, int> randomIndex)
        {
            if (state == null || picker == null || evaluate == null) throw new ArgumentNullException();
            if (!CanRequest(LovePlusFriendTimeFlags.IsClockFrozen(state), parentTask, activeEventType)) return null;
            // 3b38bc -> 3b3d50 (kind0) sets EventState.Type = 4 and copies the RBIN subtype (0, 4, or 31).
            var selected = LovePlusLoverSleepEventResolver.Pick(
                picker.CollectRefine(WakeupSoonRefineQuery, evaluate, state.ReadBitFlag), null, randomIndex);
            return selected == null || selected.Result.Token == 0 ? null :
                new LovePlusLoverScheduleEvent(4, selected.Subtype, selected.Result.Token, now);
        }

        public static LovePlusLoverScheduleEvent Resolve(ScenarioGameState state, DateTime now,
            int parentTask, byte activeEventType, LovePlusLoverSleepEventResolver picker,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, Func<int, int> randomIndex)
        {
            if (state == null || picker == null || evaluate == null) throw new ArgumentNullException();
            if (!CanRequest(LovePlusFriendTimeFlags.IsClockFrozen(state), parentTask, activeEventType)) return null;
            //4b8630 constructs fresh40d58c ->4b9c60 writes source+b0=0.
            //40625c copies that to backend+b4: Home supplies no recent owner.
            var selected = LovePlusLoverSleepEventResolver.Pick(picker.CollectRefine(RefineQuery, evaluate, state.ReadBitFlag), null, randomIndex);
            return selected == null || selected.Result.Token == 0 ? null :
                new LovePlusLoverScheduleEvent(5, selected.Subtype, selected.Result.Token, now);
        }

        // This proves only the mandatory winner. A false result does not mean
        // that no ordinary RTC interruption is eligible.
        public static bool TryResolveMandatoryTutorial(ScenarioGameState state,
            int selectedGirl, DateTime now, int parentTask, byte activeEventType,
            out LovePlusLoverScheduleEvent result)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (selectedGirl < -1 || selectedGirl > 2) throw new ArgumentOutOfRangeException(nameof(selectedGirl));
            result = null;
            if (!CanRequest(LovePlusFriendTimeFlags.IsClockFrozen(state), parentTask, activeEventType) ||
                selectedGirl == -1 || state.ReadBitFlag(TutorialStartedFlag) != 0) return false;
            // Refine117/STAT405: selector13 native default=true, selected
            // partner != -1, and tutorial flag clear. No date/level threshold.
            // 3b3cc8 sets type5; 3b4420 copies winner subtype27.
            result = new LovePlusLoverScheduleEvent(5, 27, TutorialToken, now);
            return true;
        }
    }
}
