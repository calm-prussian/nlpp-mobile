using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original148/179/597/1008. The Date execution calendar and
    ///ScriptProcess calendar are different inputs, even within one date.</summary>
    public static class LovePlusCinemaDateCommands
    {
        private sealed class Binding
        {
            public LovePlusLoverDateScriptState Date;
            public DateTime ExecutionDate;
            public Func<DateTime?> ProcessClock;
            public Func<uint, uint?> Personality;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static void Bind(ScenarioRuntime runtime, LovePlusLoverDateScriptState date,
            DateTime executionDate, Func<DateTime?> processClock, Func<uint, uint?> personality,
            Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Date = date, ExecutionDate = executionDate,
                ProcessClock = processClock, Personality = personality, Validate = validate });
        }

        private static Binding Read(ScenarioRuntime runtime)
        {
            if (bindings.TryGetValue(runtime, out var binding))
            {
                binding.Validate?.Invoke();
                return binding;
            }
            if (runtime.LoverDateStageContext != null)
                throw new NotSupportedException("Cinema commands require the actual Date owner and execution calendar.");
            //Without a Date singleton the first programme is selected. A real
            //Process may still read the movie table using its own script clock.
            return new Binding { ProcessClock = () => runtime.ScriptInputClock };
        }

        internal static uint ReadVenueSelection(ScenarioRuntime runtime, LovePlusScriptGlobalInputs globals)
        {
            if (bindings.TryGetValue(runtime, out var binding))
            {
                binding.Validate?.Invoke();
                return binding.Date?.CinemaSelection ?? 1u;
            }
            if (globals != null) return globals.ReadDateCinemaSelection();
            return Read(runtime).Date?.CinemaSelection ?? 1u;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(148, c =>
            {
                var binding = Read(c.Runtime);
                binding.Date?.SelectOtherMovie(binding.ExecutionDate);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(179, c =>
            {
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed(0);
                var binding = Read(c.Runtime);
                return ScenarioCommandResult.Completed(binding.Date?.CheckOtherMovie(
                    binding.ExecutionDate, c.RequireLastArgument(), binding.Personality) ?? 0u);
            }, replace: true);
            commands.Register(597, c => ScenarioCommandResult.Completed(Read(c.Runtime).Date?.CinemaSelection ?? 1u), replace: true);
            commands.Register(1008, c =>
            {
                var process = c.Runtime.LoverScriptProcess ?? c.Runtime.LoverDateStageContext?.Process;
                if (process == null) return ScenarioCommandResult.Completed(0);
                var binding = Read(c.Runtime);
                var clock = binding.ProcessClock?.Invoke() ??
                    throw new NotSupportedException("The actual cinema ScriptProcess calendar is unknown.");
                var first = (binding.Date?.CinemaSelection ?? 1u) != 0;
                return ScenarioCommandResult.Completed(LovePlusSkipLocationChoice.ReadTheaterChoice(clock, first ? 0u : 1u));
            }, replace: true);
        }
    }
}
