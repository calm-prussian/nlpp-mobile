using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>355 reads the common Map aggregate;372 reads the matching
    /// Lover's saved style. Neither requires a separate GirlsRoom UI task.</summary>
    public static class LovePlusGirlsRoomQueryCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            //Context+68 -> Process+b4. Null preserves an unobserved owner.
            public bool? SharedMapPresent;
            public bool GlobalMapPresent = true;
            public ScenarioGameState SharedMapState;
            //Null explicitly represents an absent Relationship/Lover owner.
            public LovePlusLoverModeState Lover;
            public Action Validate;
        }

        private sealed class Binding
        {
            public ScenarioGameState State, Map;
            public bool ProcessPresent, GlobalMapPresent;
            public bool? SharedMapPresent;
            public LovePlusLoverModeState Lover;
            public Action ValidateMap, ValidateRelationship, ValidateRelationshipActivity;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                State = runtime.GameState, Map = inputs.SharedMapState,
                ProcessPresent = inputs.ProcessPresent, SharedMapPresent = inputs.SharedMapPresent,
                GlobalMapPresent = inputs.GlobalMapPresent, Lover = inputs.Lover,
                ValidateMap = inputs.Validate, ValidateRelationship = inputs.Validate
            });
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            Bind(runtime, inputs);
            ConfigureHost(commands, runtime, 355, Execute355);
            ConfigureHost(commands, runtime, 372, Execute372);
        }

        //The existing Quiz activity can replace its own relationship lifetime
        //without replacing the common Map observation supplied by its parent.
        public static void ConfigureRelationship(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, Action validate)
        {
            if (runtime == null || commands == null || lover == null) throw new ArgumentNullException();
            var binding = bindings.GetValue(runtime, value => new Binding
            { State = value.GameState, ProcessPresent = true, GlobalMapPresent = true });
            binding.Lover = lover;
            binding.ValidateRelationshipActivity = validate;
            ConfigureHost(commands, runtime, 372, Execute372);
        }

        private static void ConfigureHost(NativeCommandRegistry commands, ScenarioRuntime runtime,
            uint native, NativeCommandHandler handler)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(native, context =>
            {
                if (!ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("Room query belongs to another VM.");
                return handler(context);
            }, replace: true);
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(355, Execute355, replace: true);
            commands.Register(372, Execute372, replace: true);
        }

        //334 passes global Map to its child only when this independent+b4
        //gate exists.331 deliberately does not use that gate. Expose just the
        //observed pointer, without borrowing this binding's private Map copy.
        public static bool? ObserveProcessMapPresence(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (!ReferenceEquals(binding.State, runtime.GameState))
                throw new InvalidOperationException("The observed Process Map belongs to another state.");
            binding.ValidateMap?.Invoke();
            return binding.ProcessPresent ? binding.SharedMapPresent : false;
        }

        private static Binding Read(NativeCommandContext command, bool map)
        {
            if (!bindings.TryGetValue(command.Runtime, out var binding))
                throw new NotSupportedException("Room query requires its actual Process and shared Map/Relationship observations.");
            if (!ReferenceEquals(command.GameState, binding.State))
                throw new InvalidOperationException("Room query cannot borrow another scene state.");
            if (map) binding.ValidateMap?.Invoke();
            else { binding.ValidateRelationship?.Invoke(); binding.ValidateRelationshipActivity?.Invoke(); }
            return binding;
        }

        //Shared by1077: the same actual Process+b4 gate, global Map and guard.
        //This is a read-only observation, never a new owner or visit producer.
        internal static bool TryReadMapForCommand(NativeCommandContext command,out ScenarioGameState map)
        {
            var binding=Read(command,true); map=null;
            if(!binding.ProcessPresent)return false;
            if(!binding.SharedMapPresent.HasValue)throw new NotSupportedException("The Process shared Map owner has not been observed.");
            if(!binding.SharedMapPresent.Value||!binding.GlobalMapPresent)return false;
            map=binding.Map??throw new NotSupportedException("The actual global Map root is unavailable.");
            return true;
        }

        public static ScenarioCommandResult Execute355(NativeCommandContext command)
        {
            //3fbe7c: zero arity clears the result without looking up owners.
            if (command.Arguments.Count == 0) return ScenarioCommandResult.Completed(0);
            var girl = command.RequireLastArgument(); //Full uint32, never byte/short.
            var binding = Read(command, true);
            if (!binding.ProcessPresent) return ScenarioCommandResult.Completed(0);
            if (!binding.SharedMapPresent.HasValue)
                throw new NotSupportedException("The Process shared Map owner has not been observed.");
            if (!binding.SharedMapPresent.Value || !binding.GlobalMapPresent || girl >= 3)
                return ScenarioCommandResult.Completed(0);
            if (binding.Map == null)
                throw new NotSupportedException("The actual global Map counter root is unavailable.");
            return ScenarioCommandResult.Completed(LovePlusFriendSpotCounts.ReadAggregate(binding.Map, 0, (int)girl + 3));
        }

        public static ScenarioCommandResult Execute372(NativeCommandContext command)
        {
            //3fc060 accepts exactly one argument. Do not initialize Fashion:
            //the actual constructor -1 is a true result, not missing history.
            if (command.Arguments.Count != 1) return ScenarioCommandResult.Completed(0);
            var binding = Read(command, false);
            var girl = command.RequireLastArgument();
            var lover = binding.Lover;
            if (!binding.ProcessPresent || lover == null || (lover.NativeMode != 2 && lover.NativeMode != 3) ||
                girl >= 3 || lover.GirlId != (int)girl) return ScenarioCommandResult.Completed(0);
            if (!lover.HasNativeRecord || lover.Appearance == null || !lover.Appearance.style_263.HasValue)
                throw new NotSupportedException("The matching Lover's original style field is unavailable.");
            var style = lover.Appearance.style_263.Value;
            return ScenarioCommandResult.Completed(style == 3 || style == -1 ? 1u : 0u);
        }
    }
}
