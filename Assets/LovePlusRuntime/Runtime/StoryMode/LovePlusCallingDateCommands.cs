using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>CallingDate queries and counters use the actual Process's
    /// Schedule, Relationship, Clock and independent statistics pointers.</summary>
    public static class LovePlusCallingDateCommands
    {
        public sealed class Inputs
        {
            //Missing delegates are unobserved pointers. A supplied null is
            //the original absent pointer and follows its native early return.
            public Func<LovePlusLoverAppointmentState> Schedule;
            public Func<LovePlusLoverModeState> Relationship;
            public Func<DateTime?> Clock;
            public Func<LovePlusLoverDateArchiveHistory> History;
            public Func<LovePlusLoverStatisticsState> Statistics;
            public Func<LovePlusLoverStatisticsState> InvitationClock;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly uint[] ids = { 328, 329, 330, 1081 };

        public static bool HasBinding(ScenarioRuntime runtime) =>
            runtime != null && bindings.TryGetValue(runtime, out _);

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            var captured = new Inputs { Schedule = inputs.Schedule, Relationship = inputs.Relationship,
                Clock = inputs.Clock, History = inputs.History, Statistics = inputs.Statistics,
                InvitationClock = inputs.InvitationClock, Validate = inputs.Validate };
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Inputs = captured, State = runtime.GameState,
                Process = LovePlusScriptProcessCommands.GetProcess(runtime), Stage = runtime.LoverDateStageContext });
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in ids) commands.Register(native, Execute, replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            Bind(runtime, inputs);
            foreach (var native in ids)
                commands.Register(native, c =>
                {
                    if (!ReferenceEquals(c.Runtime, runtime))
                        throw new InvalidOperationException("Calling-date commands belong to another VM.");
                    return Execute(c);
                }, replace: true);
        }

        private static Inputs Read(ScenarioRuntime runtime, LovePlusLoverScriptProcessState process)
        {
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (!ReferenceEquals(binding.State, runtime.GameState) || !ReferenceEquals(binding.Process, process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The calling-date command Process has retired or changed.");
            binding.Inputs.Validate?.Invoke();
            return binding.Inputs;
        }

        private static T Pointer<T>(Func<T> read, string name) where T : class =>
            (read ?? throw new NotSupportedException("The calling-date Process's " + name + " pointer is unknown."))();

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            var runtime = command.Runtime;
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            var input = Read(runtime, process);
            var count = (uint)command.Arguments.Count;
            var native = command.Operation.function_id;
            if (native == 1081)
            {
                if (process == null || process.Replay != 0) return ScenarioCommandResult.Completed(count);
                //Preflight both pointers and the additive scalar before the
                //first write so an unknown portable owner cannot partly commit.
                var statistics = Pointer(input?.Statistics, "DateStatistics+90");
                var clock = Pointer(input?.InvitationClock, "Clock+70");
                if (statistics != null && !statistics.TryRead(151, 0, out _))
                    throw new NotSupportedException("The original calling-date count is unknown.");
                clock?.TryReadCallingDateClock(out _);
                if (statistics != null && !statistics.TryIncrementCallingDateCount())
                    throw new InvalidOperationException("The calling-date count owner changed during the command.");
                clock?.ResetInvitationClock();
                return ScenarioCommandResult.Completed(count);
            }
            if (native is not (328 or 329 or 330)) throw new ArgumentOutOfRangeException(nameof(command));
            var absent = native == 330 ? 4u : 1u;
            if (process == null || process.Replay == 1 || native == 330 && count == 0)
                return ScenarioCommandResult.Completed(absent);
            var schedule = Pointer(input?.Schedule, "Schedule+88");
            var appointment = schedule?.SelectNativeRecord(2);
            if (native == 328)
                return ScenarioCommandResult.Completed(appointment == null ? 0u : (uint)((appointment.Flags & 2) >> 1));
            if (native == 329)
                return ScenarioCommandResult.Completed(appointment == null ? 12u : unchecked((uint)(int)appointment.Spot));
            //3a7ef0 is evaluated before3f17d0's separate replay0/history gate.
            var clockValue = input?.Clock?.Invoke() ?? runtime.ScriptInputClock;
            if (!clockValue.HasValue && appointment != null)
                throw new NotSupportedException("The calling-date Process clock is unknown.");
            var result = LovePlusLoverCallingDateRules.CheckTime(command.RequireLastArgument(), appointment,
                clockValue.GetValueOrDefault(), input?.Relationship);
            if (process.Replay == 0)
            {
                var history = Pointer(input?.History, "history+98");
                if (history != null)
                {
                    if (!clockValue.HasValue)
                        throw new NotSupportedException("The calling-date history Process clock is unknown.");
                    if (!history.Append(8, LovePlusLoverDateStageRules.Clock.FromDateTime(clockValue.Value), false))
                        throw new NotSupportedException("The original calling-date history is unknown.");
                }
            }
            return ScenarioCommandResult.Completed(result);
        }
    }
}
