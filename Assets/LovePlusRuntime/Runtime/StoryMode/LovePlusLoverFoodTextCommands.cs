using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverFoodTextCommands
    {
        public sealed class Inputs
        {
            //441260/89e180 is the TRB TextManager.8bfacc independently
            //publishes into the current44-slot replacement text bank.
            public bool? TextManagerPresent, OutputPresent;
            public LovePlusFriendMailTextCatalog Catalog;
            public Func<ushort, ushort, string> ReadText;
            public Action<int, string> SetSlot;
            public Action Validate;
        }
        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in new uint[] { 762, 763, 800 }) commands.Register(native, Execute, replace: true);
            commands.Register(801, PreviousCooking, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }

        public static void Bind(ScenarioRuntime runtime, LovePlusLoverDateTextScope scope,
            LovePlusFriendMailTextCatalog catalog, Action validate = null)
        {
            if (scope == null || catalog == null) throw new ArgumentNullException();
            Bind(runtime, new Inputs
            {
                TextManagerPresent = true, OutputPresent = true, Catalog = catalog, SetSlot = scope.SetNativeSlot,
                Validate = () =>
                {
                    if (scope.IsDisposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateTextScope));
                    validate?.Invoke();
                }
            });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Process?.Kvs.IsDisposed == true)
                throw new InvalidOperationException("Food text belongs to a retired or replaced script owner.");
            input = binding.Input;
            return true;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!HasArity(context)) return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            if (!TryGetBoundInputs(context.Runtime, out var input))
                throw Unknown("actual TextManager and replacement text interface");
            return Execute(context, input);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context, Inputs input)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var argc = (uint)context.Arguments.Count;
            if (!HasArity(context)) return ScenarioCommandResult.Completed(argc);
            if (input == null) throw Unknown("actual TextManager and replacement text interface");
            input.Validate?.Invoke();
            var native = context.Operation.function_id;
            var slot = native == 800 ? 34 : unchecked((byte)context.RequireLastArgument());
            var manager = Known(input.TextManagerPresent, "TextManager presence");
            if (!manager)
            {
                //440aec/440fe4 leave the stack buffer uninitialized when the
                //TRB service is absent. It is safe to discard it, never to
                //invent a successful empty-string publication.
                if (slot >= 44 || !Known(input.OutputPresent, "replacement text interface presence"))
                    return ScenarioCommandResult.Completed(argc);
                throw Unknown("initialized food text buffer (original NULL TextManager input is unsafe)");
            }
            var read = input.ReadText ?? (input.Catalog == null ? null :
                new Func<ushort, ushort, string>((category, item) => input.Catalog.Resolve(category, item)));
            if (read == null) throw Unknown("actual TRB reader");
            //The original resolves the TRB before3e846c checks the output
            //pointer/slot. Invalid slots and a proved NULL output still read.
            var value = read(native == 763 ? (ushort)0x6301 : (ushort)0x6300,
                unchecked((ushort)context.RequireArgument(0)));
            var bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length > 254) value = Encoding.UTF8.GetString(bytes, 0, 254);
            if (slot < 44 && Known(input.OutputPresent, "replacement text interface presence"))
                (input.SetSlot ?? throw Unknown("actual44-slot text consumer"))(slot, value);
            return ScenarioCommandResult.Completed(argc);
        }

        private static bool HasArity(NativeCommandContext context) => context.Operation.function_id switch
        {
            762 or 763 => context.Arguments.Count == 2,
            800 => context.Arguments.Count == 1,
            _ => throw new ArgumentOutOfRangeException(nameof(context))
        };
        private static bool Known(bool? value, string field) => value ?? throw Unknown(field);
        private static ScenarioCommandResult PreviousCooking(NativeCommandContext context)
        {
            if (context.Arguments.Count == 0) return ScenarioCommandResult.Completed();
            const uint previousRecipe = 0x0400021c;
            var runtime = context.Runtime;
            var owner = context.GameState;
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var input))
            {
                input.Validate?.Invoke();
                if (!input.ProcessPresent) throw Unknown("active Process for cooking history");
                if (input.U8OwnerPresent == false) return ScenarioCommandResult.Completed();
                if (input.U8OwnerPresent != true || input.U8State == null)
                    throw Unknown("cooking U8 owner");
                owner = input.U8State;
            }
            else if (LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var reviewed) && !reviewed.ProcessPresent)
                throw Unknown("active Process for cooking history");
            var previous = owner.ReadU8Flag(previousRecipe);
            return ScenarioCommandResult.Completed(previous == 0 ? 0u :
                previous == context.RequireLastArgument() ? 1u : 2u);
        }

        private static NotSupportedException Unknown(string field) => new("Food text has no observed " + field + ".");

        //762/763 ->40f94c/40f97c ->message7d ->74467c ->25d7f8 ->3e846c.
        //Arguments are pushed food first, slot last; slot narrows to a byte.
        public static void Configure(NativeCommandRegistry commands, Action<int, string> setSlot,
            LovePlusFriendMailTextCatalog catalog = null, ScenarioRuntime runtime = null, Action validate = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            var input = new Inputs
            {
                TextManagerPresent = true, OutputPresent = setSlot == null ? (bool?)null : true,
                ReadText = (category, item) => (catalog ?? LovePlusFriendMailTextCatalog.LoadFromResources()).Resolve(category, item),
                SetSlot = setSlot, Validate = validate
            };
            if (runtime != null) Bind(runtime, input);
            commands.Register(801, PreviousCooking, replace: true);
            foreach (var native in new uint[] { 762, 763, 800 })
            {
                commands.Register(native, context =>
                {
                    if (runtime == null) return Execute(context, input); //Explicit isolated component.
                    if (!ReferenceEquals(context.Runtime, runtime))
                        throw new InvalidOperationException("Food text belongs to another VM.");
                    return Execute(context);
                }, replace: true);
            }
        }
    }
}
