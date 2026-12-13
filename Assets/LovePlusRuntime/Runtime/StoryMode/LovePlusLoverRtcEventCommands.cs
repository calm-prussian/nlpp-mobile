using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>853 uses the statistics progress day. 854/855 use the captured
    /// Process RTC and the separate eight dates at History+e64.</summary>
    public static class LovePlusLoverRtcEventCommands
    {
        private sealed class HistoryOwner
        {
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, HistoryOwner> owners = new();

        public static void BindHistory(ScenarioRuntime runtime, Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var process = LovePlusScriptProcessCommands.GetProcess(runtime) ??
                throw new InvalidOperationException("Event history requires an admitted ScriptProcess.");
            owners.Remove(runtime);
            owners.Add(runtime, new HistoryOwner
            {
                State = runtime.GameState, Process = process, Stage = runtime.LoverDateStageContext, Validate = validate
            });
        }

        internal static void ConfigureDefault(NativeCommandRegistry commands)
        {
            foreach (var id in new uint[] { 853, 854, 855 })
                commands.Register(id, Execute, replace: true);
        }

        private static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            var runtime = command.Runtime;
            var id = command.Operation.function_id;
            var count = (uint)command.Arguments.Count;
            var unchanged = id == 854 ? 0u : count;
            if (count == 0 || !owners.TryGetValue(runtime, out var owner))
                return ScenarioCommandResult.Completed(unchanged);
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (!ReferenceEquals(process, owner.Process) || !ReferenceEquals(runtime.GameState, owner.State) ||
                !ReferenceEquals(runtime.LoverDateStageContext, owner.Stage))
                throw new InvalidOperationException("Event history belongs to a retired ScriptProcess.");
            owner.Validate?.Invoke();
            if (process.Replay != 0) return ScenarioCommandResult.Completed(unchanged);

            var index = unchecked((byte)command.RequireLastArgument());
            if (id != 853)
                return ExecuteRtc(command, index, runtime.ScriptInputClock);
            if (index < 8 && LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var statistics) &&
                statistics.ProcessPresent && statistics.PlayerPresent != false)
            {
                if (statistics.PlayerPresent != true)
                    throw new NotSupportedException("The original statistics owner is unknown.");
                var day = LovePlusSharedFlagCommands.ReadProgressDayCounter(runtime) ??
                    throw new NotSupportedException("The original statistics progress day is unknown.");
                new LovePlusLoverEventTotalDays(owner.State).RecordProgress(index, day);
            }
            return ScenarioCommandResult.Completed(count);
        }

        private static ScenarioCommandResult ExecuteRtc(NativeCommandContext command, byte index, DateTime? clock)
        {
            var read = command.Operation.function_id == 854;
            var result = read ? 0u : (uint)command.Arguments.Count;
            if (index >= 8) return ScenarioCommandResult.Completed(read ? uint.MaxValue : result);
            var now = clock ?? throw new NotSupportedException("Event history has no captured Process RTC.");
            var history = new LovePlusLoverGlobalEventHistory(command.GameState);
            if (!read)
                history.RecordTimestamp(index, now);
            else
            {
                if (!history.TryAge(index, now, out var age))
                    throw new NotSupportedException("此存档缺少原事件日期记录。");
                result = unchecked((uint)age);
            }
            return ScenarioCommandResult.Completed(result);
        }

        public static void Configure(NativeCommandRegistry commands, Func<DateTime?> clock,
            byte replay = 0, bool historyPresent = true)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (clock == null) throw new ArgumentNullException(nameof(clock));
            foreach (var id in new uint[] { 854, 855 })
                commands.Register(id, command =>
                {
                    var count = (uint)command.Arguments.Count;
                    if (count == 0 || replay != 0 || !historyPresent)
                        return ScenarioCommandResult.Completed(id == 854 ? 0u : count);
                    //In this independent adapter a missing clock means a missing Process.
                    var now = clock();
                    if (!now.HasValue) return ScenarioCommandResult.Completed(id == 854 ? 0u : count);
                    return ExecuteRtc(command, unchecked((byte)command.RequireLastArgument()), now);
                }, replace: true);
        }
    }
}
