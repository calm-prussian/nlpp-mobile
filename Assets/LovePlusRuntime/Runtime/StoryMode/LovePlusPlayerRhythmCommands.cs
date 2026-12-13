using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>671 reads the actual Process clock and Profile+38 date.
    /// Profile absence is distinct from an unknown saved Profile field.</summary>
    public static class LovePlusPlayerRhythmCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent;
            public bool? ProfilePresent;
            public LovePlusPlayerProfile Profile;
            public Func<DateTime?> BaseDate;
            public Func<DateTime?> Clock;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            if (bindings.TryGetValue(runtime, out var previous)) previous.Retired = true;
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Input = new Inputs
                {
                    ProcessPresent = input.ProcessPresent,
                    ProfilePresent = input.ProfilePresent,
                    Profile = input.Profile,
                    BaseDate = input.BaseDate,
                    Clock = input.Clock,
                    Validate = input.Validate
                },
                State = runtime.GameState,
                Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext
            });
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding))
                binding.Retired = true;
        }

        public static bool TryExecuteBound(NativeCommandContext command, out ScenarioCommandResult result)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!bindings.TryGetValue(command.Runtime, out _))
            {
                result = default;
                return false;
            }
            result = Execute(command);
            return true;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            //3f9738 preserves argc before reading any Process or Profile.
            if (command.Arguments.Count != 1) return Done(command);
            if (!bindings.TryGetValue(command.Runtime, out var binding))
                throw new NotSupportedException("Player rhythm has no observed ScriptProcess binding.");
            if (binding.Retired || !ReferenceEquals(binding.State, command.Runtime.GameState) ||
                !ReferenceEquals(binding.Process, command.Runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, command.Runtime.LoverDateStageContext) ||
                binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Player rhythm's ScriptProcess has retired or been replaced.");
            return Execute(command, binding.Input);
        }

        //Existing component hosts can supply their explicit captured inputs;
        //the main runtime path uses the sealed binding above.
        public static ScenarioCommandResult Execute(NativeCommandContext command, Inputs input)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.Arguments.Count != 1) return Done(command);
            if (input == null) throw new ArgumentNullException(nameof(input));
            input.Validate?.Invoke();
            if (!Present(input.ProcessPresent, "ScriptProcess")) return Done(command);
            //3e1b98 returns raw0 for a genuinely absent Profile;3e1b50
            //converts it to grade4 without requiring a saved base date.
            if (!Present(input.ProfilePresent, "Process Profile"))
                return ScenarioCommandResult.Completed((uint)LovePlusLoverBiorhythm.Grade(0));
            if (input.Profile == null)
                throw new NotSupportedException("Player rhythm's present Profile has no observed birthday record.");
            var baseDate = Required(input.BaseDate, "Profile+38 date");
            var clock = Required(input.Clock, "captured Process clock");
            var selector = command.RequireLastArgument();
            //The original compares the complete uint32 selector; values
            //outside0..3 select the28-day period, exactly axis1.
            var value = LovePlusLoverBiorhythm.Value(input.Profile.BirthMonth, input.Profile.BirthDay,
                baseDate, clock, selector < 4 ? (int)selector : 1);
            return ScenarioCommandResult.Completed((uint)LovePlusLoverBiorhythm.Grade(value));
        }

        private static bool Present(bool? value, string owner) => value ??
            throw new NotSupportedException("Player rhythm has no observed " + owner + " presence.");

        private static DateTime Required(Func<DateTime?> read, string field) => read?.Invoke() ??
            throw new NotSupportedException("Player rhythm has no observed " + field + ".");

        private static ScenarioCommandResult Done(NativeCommandContext command) =>
            ScenarioCommandResult.Completed((uint)command.Arguments.Count);
    }
}
