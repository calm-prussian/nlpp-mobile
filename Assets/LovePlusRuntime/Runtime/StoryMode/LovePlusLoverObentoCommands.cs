using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverObentoCommands
    {
        private sealed class Binding
        {
            public ScenarioRuntime Runtime;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public DateTime? Clock;
            public byte? Hour;
            public LovePlusScriptGlobalInputs Globals;
            public Func<NativeCommandContext, LovePlusLoverObentoInput> Input;
            public Action Validate;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(660, Execute, replace: true);
        }

        //The SystemRoot observation is shared by live/private script owners;
        //Date/Standby must never be inferred from a scene or a saved key.
        public static void Bind(ScenarioRuntime runtime, LovePlusScriptGlobalInputs globals, Action validate = null)
        {
            if (runtime == null || globals == null) throw new ArgumentNullException();
            var binding = Capture(runtime, validate);
            binding.Globals = globals;
            bindings.Remove(runtime); bindings.Add(runtime, binding);
        }

        //Isolated components may supply all original inputs explicitly.
        public static void Bind(ScenarioRuntime runtime,
            Func<NativeCommandContext, LovePlusLoverObentoInput> input, Action validate = null)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            var binding = Capture(runtime, validate);
            binding.Input = input;
            bindings.Remove(runtime); bindings.Add(runtime, binding);
        }

        public static void Configure(NativeCommandRegistry commands,
            Func<NativeCommandContext, LovePlusLoverObentoInput> input,
            Action<NativeCommandContext> validate = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            Binding binding = null;
            commands.Register(660, c =>
            {
                //The original arity gate runs before any owner or RNG read.
                if (c.Arguments.Count != 0) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                //Legacy callbacks are sealed on their first actual use. They
                //cannot migrate to another VM/Process or a recaptured clock.
                binding ??= Capture(c.Runtime, null);
                RequireCurrent(c.Runtime, binding);
                validate?.Invoke(c);
                return input == null ? Execute(c) : Execute(c, input(c));
            }, replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (c.Arguments.Count != 0) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            if (bindings.TryGetValue(c.Runtime, out var binding))
            {
                RequireCurrent(c.Runtime, binding);
                binding.Validate?.Invoke();
                return Execute(c, binding.Input != null ? binding.Input(c) : FromRuntime(c, binding.Globals));
            }
            if (c.Runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Obento command belongs to a retired Date stage.");
            //An explicit absent Process still returns0 without global inputs.
            //An unobserved Date/Standby is retained as unknown by FromRuntime.
            return Execute(c, FromRuntime(c, null));
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, LovePlusLoverObentoInput input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            return ScenarioCommandResult.Completed(LovePlusLoverObentoSelection.Execute(c.GameState, input, c.Arguments.Count));
        }

        private static Binding Capture(ScenarioRuntime runtime, Action validate) => new()
        {
            Runtime = runtime, State = runtime.GameState,
            Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
            Stage = runtime.LoverDateStageContext,
            Clock = runtime.ScriptInputClock, Hour = runtime.ScriptClockHour, Validate = validate
        };

        private static void RequireCurrent(ScenarioRuntime runtime, Binding binding)
        {
            if (!ReferenceEquals(runtime, binding.Runtime) || !ReferenceEquals(runtime.GameState, binding.State) ||
                !ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, binding.Process) ||
                !ReferenceEquals(runtime.LoverDateStageContext, binding.Stage) || binding.Stage?.IsDisposed == true ||
                binding.Process?.Kvs.IsDisposed == true || runtime.ScriptInputClock != binding.Clock ||
                runtime.ScriptClockHour != binding.Hour)
                throw new InvalidOperationException("Obento inputs belong to a retired or replaced script owner.");
        }

        private static LovePlusLoverObentoInput FromRuntime(NativeCommandContext c, LovePlusScriptGlobalInputs globals)
        {
            var runtime = c.Runtime;
            if (!LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags))
                throw Missing("actual Process/Bit/U8/TIME binding");
            flags.Validate?.Invoke();
            if (!flags.ProcessPresent) return new LovePlusLoverObentoInput { ProcessPresent = false };

            LovePlusRelationshipParameterCommands.Inputs relationship = null;
            //40f2f4 does not touch relationship/Player fields when e4!=0.
            if (flags.ContextMode.HasValue && unchecked((sbyte)flags.ContextMode.Value) == 0)
            {
                if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out relationship))
                    relationship.Validate?.Invoke();
                else if (LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out var gift))
                {
                    gift.Validate?.Invoke(); relationship = gift.Relationship;
                    relationship?.Validate?.Invoke();
                }
            }
            var lover = relationship?.Lover;
            var input = new LovePlusLoverObentoInput
            {
                ProcessPresent = true,
                ProcessHidden = flags.ContextMode.HasValue ? (bool?)(unchecked((sbyte)flags.ContextMode.Value) != 0) : null,
                RelationshipPresent = relationship?.ProcessPresent == true ? relationship.RelationshipPresent :
                    relationship != null ? (bool?)false : null,
                RelationshipMode = lover == null ? (byte?)null : unchecked((byte)lover.NativeMode),
                CurrentGirl = lover == null ? (uint?)null : unchecked((uint)lover.GirlId),
                CharacterType = lover?.CharacterType, Feeling = lover?.Feeling,
                Friendship = lover?.Friendship.HasValue == true ? unchecked((uint?)lover.Friendship.Value) : null,
                BitOwnerPresent = flags.BitOwnerPresent, ByteOwnerPresent = flags.U8OwnerPresent,
                TimeOwnerPresent = flags.TimeOwnerPresent,
                Month = runtime.ScriptInputClock?.Month,
                ProcessHour = runtime.ScriptClockHour,
                DateOwnerPresent = globals?.DatePresent,
                StandbyActive = globals?.StandbyPhotography.HasValue == true ? (bool?)(globals.StandbyPhotography.Value != 0) : null,
                ReadBitFlag = flag => (flags.BitState ?? throw Missing("Bit bank")).ReadBitFlag(flag),
                ReadByteFlag = flag => unchecked((byte)(flags.U8State ?? throw Missing("U8 bank")).ReadU8Flag(flag)),
                ReadAbility = axis =>
                {
                    if (relationship?.PlayerPresent != true) throw Missing("required ability Player (original unsafe input)");
                    var player = relationship.PlayerState ?? throw Missing("ability Player bank");
                    return player.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var value) ? (uint?)value : null;
                },
                ReadTimeEnabledAtProgressDay = (flag, hour) =>
                {
                    //40f2f4 dereferences statistics+24 before calling7264e4.
                    //A proved absent pointer is an unsafe original input, not0.
                    if (flags.PlayerPresent == false) throw Missing("required statistics pointer (original unsafe input)");
                    if (!flags.PlayerPresent.HasValue) throw Missing("statistics pointer presence");
                    var day = flags.PlayerDayCounter?.Invoke();
                    return LovePlusFriendTimeFlags.IsEnabledWithProgressDay(
                        flags.TimeState ?? throw Missing("TIME bank"), flag, day, hour, 0);
                }
            };
            return input;
        }

        private static NotSupportedException Missing(string field) =>
            new("Obento generation has no observed " + field + ".");

        //Only use this binding for an observed non-hidden live Lover/Home
        //process. Null means an unavailable observation, never an empty save.
        public static LovePlusLoverObentoInput CreateLoverInput(ScenarioGameState state,
            LovePlusLoverModeState lover, DateTime? scriptClock, uint? elapsedDay, LovePlusScriptGlobalInputs globals)
        {
            if (state == null || lover == null) throw new ArgumentNullException();
            var progressDay = new LovePlusProgressDayCounterState(state).ReadNullable();
            return new LovePlusLoverObentoInput
            {
                ProcessPresent = true, ProcessHidden = false, RelationshipPresent = true,
                RelationshipMode = checked((byte)lover.NativeMode), CurrentGirl = unchecked((uint)lover.GirlId),
                BitOwnerPresent = true, ByteOwnerPresent = true, TimeOwnerPresent = true,
                CharacterType = lover.CharacterType, Feeling = lover.Feeling,
                Friendship = lover.Friendship.HasValue ? (uint?)lover.Friendship.Value : null,
                //40f2f4 reads Process+70 -> statistics+24. Keep the legacy
                //elapsedDay parameter for callers; never use it as this input.
                Month = scriptClock?.Month, ProcessHour = scriptClock?.Hour,
                SharedElapsedDay = progressDay,
                DateOwnerPresent = globals?.DatePresent,
                StandbyActive = globals?.StandbyPhotography.HasValue == true ? (bool?)(globals.StandbyPhotography.Value != 0) : null,
                ReadBitFlag = flag => state.ReadBitFlag(flag), ReadByteFlag = flag => unchecked((byte)state.ReadU8Flag(flag)),
                ReadAbility = axis => state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var value) ? (uint?)value : null,
                ReadTimeEnabledMode0 = (flag, day, hour) => LovePlusFriendTimeFlags.IsEnabled(state, flag, day, hour, 0),
                ReadTimeEnabledAtProgressDay = (flag, hour) =>
                    LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, flag, progressDay, hour, 0)
            };
        }
    }
}
