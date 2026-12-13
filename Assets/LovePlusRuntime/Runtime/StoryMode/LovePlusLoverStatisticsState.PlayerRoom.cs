using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint PlayerRoomKnownKey = AvailabilityKey + 1072;
        public const uint PlayerRoomCountKey = PlayerRoomKnownKey + 1;
        public const uint PlayerRoomPreviousKey = PlayerRoomKnownKey + 2;

        //499c04 constructs the eighth78a678 counter at+60 with range0..32767;
        //498ffc sets current+64/previous+66 to the original fresh0 baseline.
        private void InitializePlayerRoomNewSave()
        {
            state.WriteNativeValue(PlayerRoomCountKey, 0);
            state.WriteNativeValue(PlayerRoomPreviousKey, 0);
            state.WriteNativeValue(PlayerRoomKnownKey, 1);
        }

        public bool TryReadPlayerRoomCounter(out ushort current, out ushort previous)
        {
            current = previous = 0;
            if (!TryReadPlayerRoomCurrent(out var value) || !state.TryReadNativeValue(PlayerRoomPreviousKey, out var prior))
                return false;
            if (prior > ushort.MaxValue)
                throw new FormatException("Invalid original player-room counter.");
            current = value; previous = (ushort)prior; return true;
        }
        private bool TryReadPlayerRoomCurrent(out ushort current)
        {
            current = 0;
            if (state.ReadNativeValue(PlayerRoomKnownKey) != 1 || !state.TryReadNativeValue(PlayerRoomCountKey, out var value))
                return false;
            if (value > ushort.MaxValue) throw new FormatException("Invalid original player-room counter.");
            current = (ushort)value;
            return true;
        }
        public ushort ReadPlayerRoomCounter()
        {
            if (!TryReadPlayerRoomCurrent(out var current))
                throw new NotSupportedException("Original player-room visit history is unavailable in this save.");
            return current;
        }
        public void ObservePlayerRoomCounter(ushort current, ushort previous)
        {
            state.WriteNativeValue(PlayerRoomCountKey, current);
            state.WriteNativeValue(PlayerRoomPreviousKey, previous);
            state.WriteNativeValue(PlayerRoomKnownKey, 1);
        }

        internal static ScenarioCommandResult ExecuteUnboundPlayerRoomCommand(NativeCommandContext context)
        {
            var input = LovePlusRelationshipStateWriteCommands.Read(context, rejectUnbound: false);
            var query = context.Operation.function_id == 823;
            var result = query ? 0u : (uint)context.Arguments.Count;
            if (input?.ProcessPresent != true || !input.StatisticsPresent)
                return ScenarioCommandResult.Completed(result);
            var process = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
            var replay = process?.Replay ?? input.Replay;
            if (query ? replay == 1 : replay != 0)
                return ScenarioCommandResult.Completed(result);
            if (context.Runtime.LoverDateStageContext != null)
                throw new InvalidOperationException("The Date stage has no player-room parameter binding.");
            var statistics = new LovePlusLoverStatisticsState(input.StatisticsState ??
                throw new NotSupportedException("The actual player-room statistics owner is unavailable."));
            if (query)
                return ScenarioCommandResult.Completed(statistics.ReadPlayerRoomCounter());
            statistics.IncrementPlayerRoomCounter();
            return ScenarioCommandResult.Completed(result);
        }

        public void ConfigurePlayerRoomCommands(NativeCommandRegistry commands, bool replay,
            Func<ushort> readRecorded, Action<ushort> writeRecorded)
        {
            if (commands == null || readRecorded == null || writeRecorded == null) throw new ArgumentNullException();
            commands.Register(822, context =>
            {
                if (!replay) IncrementPlayerRoomCounter();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(823, context =>
            {
                if (replay) return ScenarioCommandResult.Completed(readRecorded());
                var value = ReadPlayerRoomCounter();
                writeRecorded(value);
                return ScenarioCommandResult.Completed(value);
            }, replace: true);
        }

        //4998ac uses the real counter virtual+8: ushort conversion then cap,
        //and stores previous even at the cap.65535 wraps to0, not32767.
        public void IncrementPlayerRoomCounter()
        {
            var before = ReadPlayerRoomCounter();
            if (state.TryReadNativeValue(PlayerRoomPreviousKey, out var previous) && previous > ushort.MaxValue)
                throw new FormatException("Invalid original player-room counter.");
            ObservePlayerRoomCounter((ushort)Math.Min(32767, (int)unchecked((ushort)(before + 1))), before);
        }
    }
}
