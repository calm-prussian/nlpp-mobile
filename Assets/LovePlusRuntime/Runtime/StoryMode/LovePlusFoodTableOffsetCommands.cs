using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail1080 sends FoodDraw property2b/Y=0 or Scene message83.</summary>
    public static partial class LovePlusFoodTableOffsetCommands
    {
        //The original MessageDistributor exists independently of FoodDraw.
        //Keep its broadcast observable even when no food model is present.
        public sealed class Scene
        {
            private LovePlusLoverFoodManagerState foodDraw;
            public LovePlusLoverFoodManagerState FoodDraw => foodDraw?.HasFoodOwner == true ? foodDraw : null;
            public event Action<uint> CurrentGirlPublished;
            public void ObserveFoodDraw(LovePlusLoverFoodManagerState value) => foodDraw = value;
            public void PublishCurrentGirl(uint girl)
            {
                FoodDraw?.ReceiveTableOffsetGirl(girl);
                CurrentGirlPublished?.Invoke(girl);
            }
        }
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public Func<LovePlusLoverFoodManagerState> FoodDraw;
            public Func<uint> CurrentGirl;
            public Action<uint> PublishCurrentGirl;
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
        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Inputs = inputs, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext });
        }
        private sealed class VisibilityHandler
        {
            public NativeCommandHandler Base, Wrapped;
        }
        private sealed class VisibilityBinding
        {
            public readonly VisibilityHandler Show = new();
            public readonly VisibilityHandler Hide = new();
        }
        private static readonly ConditionalWeakTable<NativeCommandRegistry, VisibilityBinding> visibilityBindings = new();
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs inputs)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            Bind(runtime, inputs);
            var handlers = visibilityBindings.GetValue(commands, _ => new VisibilityBinding());
            Wrap(33, handlers.Show);
            Wrap(34, handlers.Hide);

            void Wrap(uint id, VisibilityHandler slot)
            {
                if (!commands.TryGetHandler(id, out var current))
                    throw new NotSupportedException("Scene83 requires the actual character visibility handler.");
                if (!ReferenceEquals(current, slot.Wrapped)) slot.Base = current;
                var original = slot.Base;
                slot.Wrapped = command =>
                {
                    var arity = (uint)command.Arguments.Count;
                    if (!ReferenceEquals(command.Runtime, runtime))
                        throw new InvalidOperationException("Character visibility Scene83 belongs to another VM.");
                    var input = Read(runtime);
                    if (input?.ProcessPresent != true) return ScenarioCommandResult.CompletedNativeWait(arity);
                    var result = original(command);
                    if (result.IsSuspended || result.ScriptCallToken != 0)
                        throw new NotSupportedException("Scene83 must precede the character visibility wait.");
                    // Show broadcasts even an out-of-range raw argument. Hide
                    // always publishes -1 regardless of its ignored arguments.
                    if (id == 34 || arity != 0)
                        (input.PublishCurrentGirl ?? throw new NotSupportedException("The Scene83 publisher is absent."))(
                            id == 34 ? uint.MaxValue : command.RequireLastArgument());
                    return result;
                };
                commands.Register(id, slot.Wrapped, replace: true);
            }
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(1080, context =>
            {
                var arity = (uint)context.Arguments.Count;
                if (arity != 1) return ScenarioCommandResult.Completed(arity);
                var input = Read(context.Runtime);
                if (input?.ProcessPresent != true) return ScenarioCommandResult.Completed(arity);
                if (context.RequireLastArgument() != 0)
                {
                    if (input.FoodDraw == null) throw new NotSupportedException("The global FoodDraw presence is unknown.");
                    input.FoodDraw()?.SetFoodsetTableY(0);
                }
                else
                {
                    if (input.CurrentGirl == null || input.PublishCurrentGirl == null)
                        throw new NotSupportedException("1080 requires actual7291c0 and the Scene message83 owner.");
                    input.PublishCurrentGirl(input.CurrentGirl());
                }
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
        }
        private static Inputs Read(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding))
            {
                if (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext != null)
                    throw new NotSupportedException("Food table offset has no actual Scene binding.");
                return null;
            }
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Food table offset belongs to a retired ScriptProcess.");
            binding.Inputs.Validate?.Invoke();
            return binding.Inputs;
        }
        public static float OriginalTableOffset(uint girl) => girl == uint.MaxValue ? 0 :
            TableY[girl < 3 ? (int)girl : 0] - 103f;
    }
}
