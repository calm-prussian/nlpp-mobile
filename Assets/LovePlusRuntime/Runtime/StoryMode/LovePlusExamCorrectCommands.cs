using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Native1078/1079 share ScriptProcess+2f0. Original3f4180
    /// clears it for a new root; nested script calls retain the same value.</summary>
    public static class LovePlusExamCorrectCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public Action Validate;
        }

        private sealed class ProcessValue
        {
            public uint Correct;
            public Inputs Inputs;
            public ProcessValue(ScenarioRuntime runtime)
            {
                runtime.ExecutionStarted += (_, __, ___) => Correct = 0;
            }
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, ProcessValue> values =
            new ConditionalWeakTable<ScenarioRuntime, ProcessValue>();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            Value(runtime).Inputs = inputs;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1078, context =>
            {
                var arity = (uint)context.Arguments.Count;
                //4027bc checks argc before the Process/replay owner. In
                //particular zero args do not validate or inspect a retired host.
                if (arity == 0) return ScenarioCommandResult.Completed(arity);
                var value = Value(context.Runtime);
                if (TryProcess(context.Runtime, value, out var replay) && replay != 1)
                    value.Correct = context.RequireLastArgument();
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(1079, context =>
            {
                var value = Value(context.Runtime);
                return ScenarioCommandResult.Completed(TryProcess(context.Runtime, value, out var replay) && replay != 1
                    ? value.Correct : 0u);
            }, replace: true);
        }

        private static ProcessValue Value(ScenarioRuntime runtime) =>
            values.GetValue(runtime, value => new ProcessValue(value));

        private static bool TryProcess(ScenarioRuntime runtime, ProcessValue value, out byte replay)
        {
            if (value.Inputs != null)
            {
                value.Inputs.Validate?.Invoke();
                replay = value.Inputs.Replay;
                return value.Inputs.ProcessPresent;
            }
            var process = runtime.LoverScriptProcess;
            if (process == null && runtime.LoverDateStageContext != null)
            {
                if (runtime.LoverDateStageContext.IsDisposed)
                    throw new InvalidOperationException("Exam counter belongs to a retired Date stage.");
                process = runtime.LoverDateStageContext.Process;
            }
            if (process == null)
                throw new NotSupportedException("Exam counter requires its actual ScriptProcess or explicitly observed absence.");
            replay = process.Replay;
            return true;
        }
    }
}
