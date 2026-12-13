using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original186/188 and190/192/194 use the current Process Fashion,
    /// independently of the182-captured FashionCheck. Providers distinguish
    /// observed absence from an unknown owner by returning null or throwing.</summary>
    public static class LovePlusFashionFeedbackPreferenceCommands
    {
        public sealed class FashionRecord
        {
            public byte Context;
            public LovePlusCoordinateAppearance Current, Temporary;
            public Func<LovePlusLoverAppearanceState> AcquireAppearance;
            public LovePlusLoverFashionRelationship Relationship;
            public Func<int> ReadPersonality;
            public bool PreferredStyleSatisfied;
            public Action<bool> SetPreferredStyleSatisfied;
            public Action Synchronize;
        }

        public sealed class Inputs
        {
            public bool? ProcessPresent;
            public byte? Replay;
            //3eaad4 ->41d7ac with the actual Process+25e, not last renderer.
            public Func<uint, LovePlusCoordinateAppearance> ReadEffectiveAppearance;
            //3ee3a0 ->423c28 may allocate its actual manager child.
            public Func<uint, FashionRecord> ReadFashion;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState Game;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Retired;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = inputs, Game = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }

        public static void Retire(ScenarioRuntime runtime)
        { if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true; }
        public static bool IsBound(ScenarioRuntime runtime) => runtime != null && bindings.TryGetValue(runtime, out _);
        public static bool TryExecuteBound(NativeCommandContext context, out ScenarioCommandResult result)
        {
            if (context != null && IsBound(context.Runtime)) { result = Execute(context); return true; }
            result = default; return false;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var native = context.Operation.function_id;
            var argc = (uint)context.Arguments.Count;
            if (native != 186 && native != 188 && native != 190 && native != 192 && native != 194)
                throw new ArgumentOutOfRangeException(nameof(context));
            if (native == 188 && argc == 0 || native >= 190 && argc < 2)
                return ScenarioCommandResult.Completed(argc);
            return ExecuteCore(context, Read(context.Runtime));
        }

        private static Inputs Read(ScenarioRuntime runtime)
        {
            if (bindings.TryGetValue(runtime, out var binding))
            {
                if (binding.Retired || !ReferenceEquals(binding.Game, runtime.GameState) ||
                    !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                    !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext))
                    throw new InvalidOperationException("Fashion feedback belongs to a retired Process.");
                return binding.Input;
            }
            var process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            if (process != null) return new Inputs { ProcessPresent = true, Replay = process.Replay };
            return new Inputs { ProcessPresent = runtime.ScriptInputClock.HasValue || runtime.ScriptClockHour.HasValue ? null : (bool?)false };
        }

        public static ScenarioCommandResult ExecuteCore(NativeCommandContext context, Inputs input)
        {
            if (context == null || input == null) throw new ArgumentNullException();
            var native = context.Operation.function_id;
            var argc = (uint)context.Arguments.Count;
            if (native != 186 && native != 188 && native != 190 && native != 192 && native != 194)
                throw new ArgumentOutOfRangeException(nameof(context));
            if (native == 188 && argc == 0 || native >= 190 && argc < 2)
                return ScenarioCommandResult.Completed(argc);
            input.Validate?.Invoke();
            var present = input.ProcessPresent ?? throw Missing("Process presence");
            if (native == 186 || native == 188)
            {
                if (!present)
                {
                    if (native == 188) throw new NotSupportedException("Original188 dereferences a missing Process for nonempty arguments.");
                    return ScenarioCommandResult.Completed(1);
                }
                //Dispatcher zero-fills all six decoded slots:186() reads girl0.
                var girl = argc == 0 ? 0u : context.RequireLastArgument();
                var visible = girl >= 3 ? null : (input.ReadEffectiveAppearance ?? throw Missing("effective Fashion projection"))(girl);
                return ScenarioCommandResult.Completed(visible == null ? native == 186 ? 1u : 0u :
                    unchecked((uint)(native == 186 ? LovePlusLoverDatePreferences.HairLength(girl, unchecked((short)visible.Hair)) :
                    LovePlusLoverDateAccessories.GetBody(girl, unchecked((short)visible.Cloth[0]))?.style ?? -1)));
            }
            if (native != 190 && native != 192 && native != 194) throw new ArgumentOutOfRangeException(nameof(context));
            if (!present || (input.Replay ?? throw Missing("Process replay byte")) != 0) return ScenarioCommandResult.Completed(argc);
            var target = context.RequireLastArgument();
            var fashion = target >= 3 ? null : (input.ReadFashion ?? throw Missing("actual Fashion manager"))(target);
            if (fashion == null) return ScenarioCommandResult.Completed(argc);
            var answer = context.RequireArgument(context.Arguments.Count - 2);
            if (native == 190)
            {
                if (fashion.Relationship == null || fashion.Temporary == null) return ScenarioCommandResult.Completed(argc);
                var appearance = Acquire(fashion);
                if (appearance == null) return ScenarioCommandResult.Completed(argc);
                if (answer >= 1 && answer <= 3)
                {
                    var setSatisfied = fashion.SetPreferredStyleSatisfied ?? throw Missing("Fashion+87 writer");
                    var personality = fashion.Relationship.flags_84?.Length == 20 && fashion.Relationship.flags_84[5] != 0 ? 0 :
                        (fashion.ReadPersonality ?? throw Missing("actual relationship personality"))();
                    fashion.PreferredStyleSatisfied = LovePlusLoverDatePreferences.ApplyClothing(target, personality, appearance,
                        fashion.Relationship, unchecked((short)fashion.Temporary.Cloth[0]), fashion.PreferredStyleSatisfied, answer);
                    setSatisfied(fashion.PreferredStyleSatisfied);
                }
                fashion.Synchronize?.Invoke();
            }
            else if (native == 192)
            {
                //420804 acquires/lazily initializes the Appearance BEFORE the
                //context/temporary test, including a missing temporary owner.
                var appearance = Acquire(fashion);
                if (appearance == null) return ScenarioCommandResult.Completed(argc);
                var source = fashion.Context == 27 ? fashion.Current ?? throw Missing("context27 base Fashion descriptor") : fashion.Temporary;
                if (source != null) LovePlusLoverDatePreferences.ApplyHair(target, appearance, unchecked((short)source.Hair), answer == 1);
                fashion.Synchronize?.Invoke();
            }
            else
            {
                if (fashion.Temporary == null) return ScenarioCommandResult.Completed(argc);
                var appearance = Acquire(fashion);
                if (appearance == null) return ScenarioCommandResult.Completed(argc);
                LovePlusLoverDatePreferences.ApplyColor(appearance, fashion.Temporary, answer == 1);
                fashion.Synchronize?.Invoke();
            }
            return ScenarioCommandResult.Completed(argc);
        }

        private static LovePlusLoverAppearanceState Acquire(FashionRecord fashion) =>
            (fashion.AcquireAppearance ?? throw Missing("actual mode2 Appearance/lazy acquisition"))();
        private static NotSupportedException Missing(string owner) => new("Fashion feedback requires observed " + owner + ".");
    }
}
