using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail93/996/1046 write this scene's actual relationship,
    /// Player and statistics owners.620 uses its distinct Telephone binding.</summary>
    public static class LovePlusRelationshipStateWriteCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public bool RelationshipPresent = true, PlayerPresent = true, StatisticsPresent = true;
            public LovePlusProgressionState Progression;
            public ScenarioGameState StatisticsState;
            public bool? TelephonePresent, TelephoneRecordPresent;
            public ScenarioGameState TelephoneRecordState;
            public Func<LovePlusLoverDateStageRules.Clock?> Clock;
            public Action Validate;
        }
        private sealed class ProcessBinding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, ProcessBinding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, ProcessBinding>();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(93, Execute93, replace: true);
            commands.Register(620, Execute620, replace: true);
            commands.Register(996, Execute996, replace: true);
            commands.Register(1046, Execute1046, replace: true);
        }
        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new ProcessBinding { Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext });
        }
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            Bind(runtime, inputs);
            foreach (var id in new uint[] { 93, 620, 996, 1046 })
            {
                var native = id;
                commands.Register(native, context =>
                {
                    if (!ReferenceEquals(context.Runtime, runtime))
                        throw new InvalidOperationException("State writer belongs to another VM.");
                    return native == 93 ? Execute93(context) : native == 620 ? Execute620(context) :
                        native == 996 ? Execute996(context) : Execute1046(context);
                }, replace: true);
            }
        }
        public static Inputs ForProcess(ScenarioRuntime runtime, LovePlusProgressionState progression, byte replay,
            Action validate, bool? telephonePresent = null, bool? recordPresent = null) => new Inputs
        {
            Replay = replay, Progression = progression, StatisticsState = runtime.GameState,
            TelephonePresent = telephonePresent, TelephoneRecordPresent = recordPresent,
            TelephoneRecordState = recordPresent == true ? runtime.GameState : null,
            Clock = () => runtime.ScriptInputClock.HasValue ?
                (LovePlusLoverDateStageRules.Clock?)LovePlusLoverDateStageRules.Clock.FromDateTime(runtime.ScriptInputClock.Value) : null,
            Validate = validate
        };
        internal static Inputs Read(NativeCommandContext command, bool rejectUnbound = true)
        {
            if (!bindings.TryGetValue(command.Runtime, out var binding))
            {
                if (rejectUnbound && (command.Runtime.LoverScriptProcess != null || command.Runtime.LoverDateStageContext != null))
                    throw new NotSupportedException("The actual ScriptProcess state-writer owners have not been bound.");
                return null;
            }
            if (!ReferenceEquals(binding.State, command.GameState) ||
                !ReferenceEquals(binding.Process, command.Runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, command.Runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Relationship state writer belongs to a retired ScriptProcess.");
            binding.Inputs.Validate?.Invoke();
            return binding.Inputs;
        }
        private static bool Admitted(Inputs inputs) => inputs?.ProcessPresent == true && inputs.Replay == 0;
        public static ScenarioCommandResult Execute93(NativeCommandContext command)
        {
            var arity = (uint)command.Arguments.Count;
            if (arity == 0) return ScenarioCommandResult.Completed(arity);
            var input = Read(command);
            if (!Admitted(input) || !input.RelationshipPresent) return ScenarioCommandResult.Completed(arity);
            var girl = command.RequireLastArgument();
            if (girl >= 3) return ScenarioCommandResult.Completed(arity);
            var progression = input.Progression ?? throw new NotSupportedException("The actual Relationship owner is unavailable.");
            var lover = progression.LoverMode;
            //268d84 routes only mode2 to its matching Lover. Mode3 retains
            //the selected Friend owner; never substitute a renderer/currentgirl.
            if (lover.NativeMode == 2 && lover.GirlId == girl) lover.ResetCurrentTypeAxes();
            else (progression.Relationship(girl).NativePersonality ??
                throw new NotSupportedException("The actual Friend personality axes are unavailable.")).ResetCurrentTypeAxes();
            return ScenarioCommandResult.Completed(arity);
        }
        public static ScenarioCommandResult Execute996(NativeCommandContext command)
        {
            var arity = (uint)command.Arguments.Count; var input = Read(command);
            if (!Admitted(input) || !input.PlayerPresent) return ScenarioCommandResult.Completed(arity);
            var player = input.Progression?.FriendMode?.MailCallbacks ??
                throw new NotSupportedException("The actual Player personality owner is unavailable.");
            player.ClearPersonalityChange();
            return ScenarioCommandResult.Completed(arity);
        }
        public static ScenarioCommandResult Execute620(NativeCommandContext command)
        {
            var arity = (uint)command.Arguments.Count;
            if (arity < 2) return ScenarioCommandResult.Completed(arity);
            var input = Read(command);
            if (!Admitted(input)) return ScenarioCommandResult.Completed(arity);
            if (!input.TelephonePresent.HasValue)
                throw new NotSupportedException("The actual Process Telephone owner has not been observed.");
            if (!input.TelephonePresent.Value) return ScenarioCommandResult.Completed(arity);
            if (!input.TelephoneRecordPresent.HasValue)
                throw new NotSupportedException("The actual Telephone flag record has not been observed.");
            if (!input.TelephoneRecordPresent.Value) return ScenarioCommandResult.Completed(arity);
            var record = input.TelephoneRecordState ?? throw new NotSupportedException("The actual Telephone flag root is unavailable.");
            var flag = unchecked((sbyte)command.RequireLastArgument());
            if (flag >= 0 && flag < 64)
                new LovePlusLoverDateParentReturn(record).SetFlag(flag, command.RequireArgument(command.Arguments.Count - 2));
            return ScenarioCommandResult.Completed(arity);
        }
        public static ScenarioCommandResult Execute1046(NativeCommandContext command)
        {
            var arity = (uint)command.Arguments.Count; var input = Read(command);
            if (!Admitted(input) || !input.StatisticsPresent) return ScenarioCommandResult.Completed(arity);
            var map = unchecked((short)(command.Arguments.Count == 0 ? 0u : command.RequireLastArgument()));
            if (map == -1) return ScenarioCommandResult.Completed(arity);
            var state = input.StatisticsState ?? throw new NotSupportedException("The actual Process statistics owner is unavailable.");
            var clock = input.Clock?.Invoke() ?? throw new NotSupportedException("The actual Process clock is unavailable for1046.");
            //Independent original499810 invocation. Do not deduplicate equal
            //map/clock rows against Date stage11's separate native producer.
            new LovePlusLoverStatisticsState(state).RecordDateLocation(map, clock);
            return ScenarioCommandResult.Completed(arity);
        }
    }
}
