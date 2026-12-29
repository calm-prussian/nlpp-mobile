using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original Reading Month (読書月間 / BookMonth) task & Section 17 sub-record 5 (+0x2A0, ver 1) owner:
    /// - 887 bookMonthStart (0x400ccc -> 0x5b1c70)
    /// - 888 bookMonthCheckEnd (0x40238c / allWait 0x3edcf0)
    /// - 889 bookMonthEnd (0x400cf4)
    /// - 922 bookMonthSetStart (0x400d50 -> 0x49d1a4)
    /// - 936 setBookMonthSelectMenu (0x400d34 -> 0x5b2a54)
    /// - 1086 bookMonthGetSpotIdReading (0x400d0c)
    /// </summary>
    public sealed class LovePlusBookMonthSession
    {
        public const uint KnownKey = 0x4c424d00u;
        public const uint OriginLowKey = 0x4c424d01u;
        public const uint OriginHighKey = 0x4c424d02u;
        public const uint LastLowKey = 0x4c424d03u;
        public const uint LastHighKey = 0x4c424d04u;
        public const uint StateKey = 0x4c424d05u;
        public const uint ValueKey = 0x4c424d06u;
        public const uint SpotIdKey = 0x4c424d07u;

        // Towano Library spot ID (0x93 = 147).
        public const uint DefaultReadingSpotId = 0x93u;
        public const int ReadyTaskState = 13;

        private static readonly ConditionalWeakTable<ScenarioRuntime, LovePlusBookMonthSession> Attached =
            new ConditionalWeakTable<ScenarioRuntime, LovePlusBookMonthSession>();

        public bool IsChildActive { get; private set; }
        public int TaskState { get; private set; }
        public int SelectMenuMode { get; private set; }
        public uint ReadingSpotId { get; set; } = DefaultReadingSpotId;
        public Func<bool> ExternalBusyPredicate { get; set; }

        public static void Attach(ScenarioRuntime runtime, LovePlusBookMonthSession session)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (session == null) throw new ArgumentNullException(nameof(session));
            Attached.Remove(runtime);
            Attached.Add(runtime, session);
        }

        public static void Detach(ScenarioRuntime runtime)
        {
            if (runtime != null)
                Attached.Remove(runtime);
        }

        public static bool TryGet(ScenarioRuntime runtime, out LovePlusBookMonthSession session)
        {
            session = null;
            return runtime != null && Attached.TryGetValue(runtime, out session);
        }

        public bool IsBusy(ScenarioRuntime runtime)
        {
            if (!IsChildActive)
                return false;
            if (ExternalBusyPredicate != null && ExternalBusyPredicate())
                return true;
            return TaskState != ReadyTaskState;
        }

        public void StartChild(ScenarioGameState state, DateTime? now = null)
        {
            IsChildActive = true;
            if (state != null)
            {
                // 0x5b1ca8: synchronize active reading selection flags when 0x040000f6 is set.
                var pendingBook = state.ReadU8Flag(0x040000f6u);
                if (pendingBook != 0)
                    state.WriteU8Flag(0x0400021au, pendingBook);

                if (now.HasValue && IsActiveInSave(state))
                    WriteInt64(state, LastLowKey, LovePlusLplusSharedState.NativeMilliseconds(now.Value));

                if (state.TryReadNativeValue(SpotIdKey, out var savedSpot) && savedSpot != 0)
                    ReadingSpotId = savedSpot;
            }
            TaskState = ExternalBusyPredicate?.Invoke() == true ? 1 : ReadyTaskState;
        }

        public void CompleteSelection(uint selectedSpotId = 0)
        {
            if (selectedSpotId != 0)
                ReadingSpotId = selectedSpotId;
            if (IsChildActive)
                TaskState = ReadyTaskState;
        }

        public void EndChild()
        {
            IsChildActive = false;
            TaskState = 0;
            SelectMenuMode = 0;
        }

        public void Configure(
            NativeCommandRegistry commands,
            ScenarioRuntime runtime,
            Func<DateTime> readClock = null,
            Action<LovePlusLplusReadingMonthContext> onReadingMonthUpdated = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));

            Attach(runtime, this);

            commands.Register(887, context =>
            {
                var now = ResolveClock(runtime, readClock);
                StartChild(context.GameState, now);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            // ScenarioRuntime automatically records 888 in RegisteredAsyncCommands via LovePlusNativeAsyncRegistration.
            commands.Register(888, context =>
                ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);

            commands.Register(889, context =>
            {
                EndChild();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(922, context =>
            {
                var now = ResolveClock(runtime, readClock);
                RecordStart(context.GameState, now);
                onReadingMonthUpdated?.Invoke(ReadReadingMonthContext(context.GameState));
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(936, context =>
            {
                SelectMenuMode = context.Arguments.Count > 0 ? unchecked((int)context.Arguments[0]) : 0;
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);

            commands.Register(1086, context =>
            {
                if (context.GameState != null &&
                    context.GameState.TryReadNativeValue(SpotIdKey, out var savedSpot) &&
                    savedSpot != 0)
                {
                    ReadingSpotId = savedSpot;
                }
                return ScenarioCommandResult.Completed(ReadingSpotId);
            }, replace: true);
        }

        public static void RecordStart(ScenarioGameState state, DateTime startClock, byte status = 1, sbyte value = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var ms = LovePlusLplusSharedState.NativeMilliseconds(startClock);
            WriteInt64(state, OriginLowKey, ms);
            WriteInt64(state, LastLowKey, ms);
            state.WriteNativeValue(StateKey, status);
            state.WriteNativeValue(ValueKey, unchecked((uint)(int)value));
            state.WriteNativeValue(KnownKey, 1u);
        }

        public static void RestoreImportedSection17(ScenarioGameState state, DateTime? startClock, DateTime? lastClock)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (!startClock.HasValue && !lastClock.HasValue)
                return;

            var originMs = startClock.HasValue ? LovePlusLplusSharedState.NativeMilliseconds(startClock.Value) : 0L;
            var lastMs = lastClock.HasValue ? LovePlusLplusSharedState.NativeMilliseconds(lastClock.Value) : originMs;
            WriteInt64(state, OriginLowKey, originMs);
            WriteInt64(state, LastLowKey, lastMs);
            state.WriteNativeValue(StateKey, originMs != 0 ? 1u : 0u);
            state.WriteNativeValue(ValueKey, 0u);
            state.WriteNativeValue(KnownKey, 1u);
        }

        public static bool IsActiveInSave(ScenarioGameState state) =>
            state != null &&
            state.ReadNativeValue(KnownKey) == 1u &&
            state.ReadNativeValue(StateKey) != 0u &&
            ReadInt64(state, OriginLowKey) != 0L;

        public static LovePlusLplusReadingMonthContext ReadReadingMonthContext(ScenarioGameState state)
        {
            if (state == null || state.ReadNativeValue(KnownKey) != 1u)
                return LovePlusLplusReadingMonthContext.NativeConstructor();

            var originMs = ReadInt64(state, OriginLowKey);
            var status = unchecked((byte)(state.ReadNativeValue(StateKey) & 0xffu));
            var val = unchecked((sbyte)(int)state.ReadNativeValue(ValueKey));
            if (originMs == 0L || status == 0)
                return LovePlusLplusReadingMonthContext.NativeConstructor();

            return LovePlusLplusReadingMonthContext.FromOriginalObservation(originMs, status, val);
        }

        private static DateTime ResolveClock(ScenarioRuntime runtime, Func<DateTime> readClock)
        {
            if (readClock != null)
                return readClock();
            if (runtime?.LoverHistoryDate is DateTime historyDate)
                return historyDate;
            return new DateTime(2014, 10, 1, 12, 0, 0);
        }

        private static void WriteInt64(ScenarioGameState state, uint lowKey, long value)
        {
            var raw = unchecked((ulong)value);
            state.WriteNativeValue(lowKey, unchecked((uint)raw));
            state.WriteNativeValue(lowKey + 1u, unchecked((uint)(raw >> 32)));
        }

        private static long ReadInt64(ScenarioGameState state, uint lowKey)
        {
            if (!state.TryReadNativeValue(lowKey, out var low) ||
                !state.TryReadNativeValue(lowKey + 1u, out var high))
                return 0L;
            return unchecked((long)((ulong)low | ((ulong)high << 32)));
        }
    }
}
