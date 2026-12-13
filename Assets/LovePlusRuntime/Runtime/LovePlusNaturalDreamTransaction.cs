using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Natural SleepDream runs against a copy of the live scenario state. Only
    /// normal VM completion publishes its flags and time windows. A cancelled,
    /// interrupted or faulted run can restart the saved boundary without leaking
    /// the command-76 history write at the beginning of the script.
    /// </summary>
    public sealed class LovePlusNaturalDreamTransaction : IDisposable
    {
        // Portable pending-owner metadata. Zero means legacy/already advanced;
        // day+1 preserves day zero and survives the existing scenario save codec.
        private const uint PendingSleepDayKey = 0xa5de0000u;
        private readonly ScenarioGameState live;
        private readonly string baseline;
        private bool ended;

        public LovePlusNaturalDreamTransaction(ScenarioGameState live,
            LovePlusDreamGalleryEntry entry, int sleepDay, int sleepHour = 23, byte clockMode = 1)
        {
            this.live = live ?? throw new ArgumentNullException(nameof(live));
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            if (sleepDay < 0) throw new ArgumentOutOfRangeException(nameof(sleepDay));
            if (sleepHour < 0 || sleepHour > 23) throw new ArgumentOutOfRangeException(nameof(sleepHour));
            baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
            State = ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
            SleepDay = sleepDay;
            SleepHour = sleepHour;
            ClockMode = clockMode;
            // Natural clock, unlike the replay's private day-zero clock. The
            // native addTimeFlag writes sleepDay + delta, inclusive through 23h.
            LovePlusFriendTimeFlags.SetClock(State, sleepDay, sleepHour, clockMode);
            State.WriteNativeValue(LovePlusEventGalleryReplayContext.ReplayQueryKey, 0);
        }

        public LovePlusDreamGalleryEntry Entry { get; }
        public ScenarioGameState State { get; }
        public int SleepDay { get; }
        public int SleepHour { get; }
        public byte ClockMode { get; }
        public bool Committed { get; private set; }

        public void BindSharedFlags(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            BindSharedFlagsForClock(runtime, State, checked((uint)SleepDay), SleepHour, ClockMode);
        }

        internal static void BindSharedFlagsForClock(ScenarioRuntime runtime, ScenarioGameState state,
            uint day, int hour, byte clockMode)
        {
            LovePlusSharedFlagCommands.Bind(runtime, new LovePlusSharedFlagCommands.Inputs
            {
                ProcessPresent = true,
                Replay = 0,
                BitOwnerPresent = true,
                U8OwnerPresent = true,
                TimeOwnerPresent = true,
                PlayerPresent = true,
                BitState = state,
                U8State = state,
                TimeState = state,
                ContextMode = clockMode,
                PlayerDayCounter = () => day,
                CapturedHour = () => hour
            });
        }

        public void Commit()
        {
            if (ended) throw new InvalidOperationException("Natural dream transaction is already closed.");
            if (JsonConvert.SerializeObject(live.CaptureSnapshot()) != baseline)
                throw new InvalidOperationException("Live story changed while its dream was playing.");
            if (State.ReadBitFlag(Entry.UnlockHistoryId) != 1)
                throw new InvalidOperationException("Completed dream did not write its original history identity.");
            live.RestoreSnapshot(State.CaptureSnapshot());
            Committed = true;
            ended = true;
        }

        public void Dispose() => ended = true;

        public static void DeferDayAdvance(ScenarioGameState state, int sleepDay)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (sleepDay < 0 || state.ReadNativeValue(PendingSleepDayKey) != 0)
                throw new InvalidOperationException("Invalid or duplicate natural sleep boundary.");
            state.WriteNativeValue(PendingSleepDayKey, checked((uint)sleepDay + 1));
            LovePlusFriendTimeFlags.SetClock(state, sleepDay, 23);
        }

        public static bool HasDeferredDayAdvance(ScenarioGameState state) =>
            state != null && state.ReadNativeValue(PendingSleepDayKey) != 0;

        public static int ResolveFriendSleepTimeDay(ScenarioGameState state, LovePlusProgressionState progression)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (state != null)
            {
                var nativeDay = new LovePlusProgressDayCounterState(state).ReadForFriend(progression);
                if (nativeDay.HasValue) return checked((int)nativeDay.Value);
            }
            return progression.IsRetrospectActive
                ? Math.Max(1, progression.Calendar.Day)
                : LovePlusFriendModeNativeRules.FriendProgressDayCounter(progression.Calendar.Day);
        }

        public static bool CompleteDeferredDayAdvance(ScenarioGameState state, LovePlusProgressionState progression)
        {
            if (!HasDeferredDayAdvance(state)) return false;
            if (state.ReadNativeValue(PendingSleepDayKey) != checked((uint)progression.Calendar.Day + 1))
                throw new InvalidOperationException("Natural dream sleep day no longer matches the calendar.");
            LovePlusFriendModeDayKindResolver.AdvanceDay(progression.Calendar, state, progression.IsRetrospectActive);
            LovePlusFriendQuestState.ApplyOriginalDayAdvance(state, progression.Calendar.Day);
            LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(state, 1);
            LovePlusFriendTimeFlags.SetClock(state, ResolveFriendSleepTimeDay(state, progression), 0);
            state.WriteNativeValue(PendingSleepDayKey, 0);
            return true;
        }
    }
}
