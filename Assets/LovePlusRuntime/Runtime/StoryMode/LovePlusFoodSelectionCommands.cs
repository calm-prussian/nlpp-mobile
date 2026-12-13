using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail automatic selection and Food metadata queries. None
    /// of these commands creates a FoodDraw, menu, input or presentation task.</summary>
    public static class LovePlusFoodSelectionCommands
    {
        public sealed class Inputs
        {
            public LovePlusSharedFlagCommands.Inputs Flags;
            public Func<int?> Month;
            //Read on every invocation: a later Date lease can change presence.
            public Func<bool?> DatePresent;
            public Func<int?> DateHunger;
            public Func<uint, uint> NextRandom;
            public bool? FoodManagerPresent, FoodChildPresent;
            public Action Validate;
            //Existing isolated FoodSession components already observe the
            //Date result; null from that callback means actual absence.
            internal Func<int?> ComponentHunger;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public DateTime? Clock;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly uint[] ids =
            { 603, 604, 605, 606, 607, 611, 612, 613, 614, 701, 702, 740, 941, 1083, 1084, 1179 };
        public static IReadOnlyList<uint> Ids => ids;

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = Process(runtime), Stage = runtime.LoverDateStageContext, Clock = runtime.ScriptInputClock });
        }

        public static void Bind(ScenarioRuntime runtime, LovePlusScriptGlobalInputs globals, Action validate = null)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            Bind(runtime, new Inputs
            {
                Month = () => runtime.ScriptInputClock?.Month,
                DatePresent = () => globals?.DatePresent,
                DateHunger = globals == null ? null : globals.ReadDateHunger,
                NextRandom = runtime.GameState.NextRandom, Validate = validate
            });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            if (!ReferenceEquals(binding.State, runtime.GameState) || !ReferenceEquals(binding.Process, Process(runtime)) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true ||
                binding.Clock != runtime.ScriptInputClock)
                throw new InvalidOperationException("Food selection belongs to a retired or replaced Process.");
            input = binding.Input;
            return true;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs input,
            params uint[] selectedIds)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            Bind(runtime, input);
            foreach (var id in selectedIds == null || selectedIds.Length == 0 ? ids : selectedIds)
            {
                if (Array.IndexOf(ids, id) < 0) throw new ArgumentOutOfRangeException(nameof(selectedIds));
                commands.Register(id, c =>
                {
                    if (!ReferenceEquals(c.Runtime, runtime)) throw new InvalidOperationException("Food query belongs to another VM.");
                    return Execute(c);
                }, replace: true);
            }
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (!HasArity(c)) return Done(Rejected(c));
            if (TryGetBoundInputs(c.Runtime, out var input)) return Execute(c, input);
            //These four are static tables;605/606/607 are retail arity-only.
            //Do not resolve unrelated Process, Date or FoodDraw observations.
            if (IsIndependent(c.Operation.function_id)) return Execute(c, null);
            return Execute(c, FromRuntime(c));
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, Inputs input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (!HasArity(c)) return Done(Rejected(c));
            input?.Validate?.Invoke();
            var native = c.Operation.function_id;
            var argc = c.Arguments.Count;
            if (native == 605 || native == 606 || native == 607) return Done((uint)argc);
            var last = argc == 0 ? 0 : c.RequireLastArgument();
            var prior = argc < 2 ? 0 : c.RequireArgument(argc - 2);
            if (IsIndependent(native)) return Done(LovePlusLoverFoodElementQueries.Query(
                checked((int)native), argc, last, prior, false));

            var flags = ReadFlags(c, input);
            flags.Validate?.Invoke();
            if (!flags.ProcessPresent) return Done(native == 603 || native == 604 || native == 702 ? 1u : 0u);
            if ((native == 603 || native == 604) && flags.Replay == 1) return Done(1);
            if (native == 611 || native == 612 || native == 613 || native == 614 || native == 740)
                return Done(LovePlusLoverFoodElementQueries.Query(checked((int)native), argc,
                    last, prior, HasFoodChild(c.Runtime, input)));

            var monthValue = input?.Month?.Invoke() ?? throw Unknown("captured Process+54 month");
            var month = unchecked((sbyte)monthValue);
            if (native == 701) return Done((uint)LovePlusLoverFoodMenuCatalog.Count(last, month));
            if (native == 702) return Done((uint)LovePlusLoverFoodMenuCatalog.Food(last, unchecked((int)prior), month));
            if (native != 603 && native != 604) throw new ArgumentOutOfRangeException(nameof(c));
            Func<uint, uint> read = null;
            if (Present(flags.BitOwnerPresent, "Process+78 Bit pointer"))
                read = (flags.BitState ?? throw Unknown("actual Bit bank")).ReadBitFlag;
            //Resolve every observation before the first RNG draw. Missing or
            //unknown Date must never consume a partially completed selection.
            var hunger = Hunger(input);
            var random = input.NextRandom ?? throw Unknown("shared global RNG");
            return Done((uint)LovePlusLoverFoodChoice.Select(read, random, last, month, hunger));
        }

        //Compatibility entry for original standalone menu-query components.
        //Real hosts with a final binding retain its actual clock/guard instead.
        internal static ScenarioCommandResult ExecuteWithCapturedMonth(NativeCommandContext c, int month)
        {
            if (!HasArity(c)) return Done(Rejected(c));
            if (TryGetBoundInputs(c.Runtime, out _)) return Execute(c);
            return Execute(c, new Inputs { Flags = ReadFlags(c, null, componentProcess: true), Month = () => month });
        }

        private static Inputs FromRuntime(NativeCommandContext c)
        {
            var runtime = c.Runtime;
            LovePlusLoverFoodSession component = null;
            //A typed host derives sealed flags and its real captured clock.
            //Only selection needs the existing component's Date observation.
            var needsMonth = c.Operation.function_id == 603 || c.Operation.function_id == 604 ||
                c.Operation.function_id == 701 || c.Operation.function_id == 702;
            if (needsMonth && (Process(runtime) == null || c.Operation.function_id == 603 ||
                c.Operation.function_id == 604 || !runtime.ScriptInputClock.HasValue))
                LovePlusLoverFoodSession.TryGetComponent(runtime, out component);
            return new Inputs
            {
                Flags = ReadFlags(c, null, component != null, component?.CommandReplay ?? 0),
                Month = () => runtime.ScriptInputClock?.Month ?? component?.CommandMonth,
                DatePresent = component == null ? null : () => false,
                ComponentHunger = component?.CommandDateHunger,
                NextRandom = c.GameState.NextRandom
            };
        }

        private static LovePlusSharedFlagCommands.Inputs ReadFlags(NativeCommandContext c, Inputs input,
            bool componentProcess = false, byte componentReplay = 0)
        {
            if (input?.Flags != null) return input.Flags;
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(c.Runtime, out var flags)) return flags;
            var process = Process(c.Runtime);
            if (c.Runtime.LoverDateStageContext?.IsDisposed == true)
                throw new InvalidOperationException("Food selection's Date stage has retired.");
            return new LovePlusSharedFlagCommands.Inputs
            {
                ProcessPresent = process != null || componentProcess, Replay = process?.Replay ?? componentReplay,
                BitOwnerPresent = componentProcess ? (bool?)true : null,
                BitState = componentProcess ? c.GameState : null
            };
        }

        private static bool HasFoodChild(ScenarioRuntime runtime, Inputs input)
        {
            if (LovePlusFoodDrawCommands.TryGetBoundInputs(runtime, out var draw))
            {
                draw.Validate?.Invoke();
                if (!draw.ProcessPresent) return false;
                return Present(draw.ManagerPresent, "global FoodManager") && Present(draw.FoodChildPresent, "FoodManager+5c child");
            }
            return Present(input?.FoodManagerPresent, "global FoodManager") &&
                Present(input?.FoodChildPresent, "FoodManager+5c child");
        }

        private static int Hunger(Inputs input)
        {
            if (input.ComponentHunger != null)
            {
                var observed = input.ComponentHunger();
                return observed.HasValue ? unchecked((short)observed.Value) : -1;
            }
            if (!Present(input.DatePresent?.Invoke(), "global Date presence")) return -1;
            var hunger = input.DateHunger?.Invoke() ?? throw Unknown("Date+3f0 hunger");
            return unchecked((short)hunger);
        }
        private static LovePlusLoverScriptProcessState Process(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
        private static bool IsIndependent(long native) =>
            native == 605 || native == 606 || native == 607 || native == 941 || native == 1083 || native == 1084 || native == 1179;
        private static bool HasArity(NativeCommandContext c)
        {
            var native = c.Operation.function_id;
            if (native == 605 || native == 606 || native == 607) return true;
            if (Array.IndexOf(ids, checked((uint)native)) < 0) throw new ArgumentOutOfRangeException(nameof(c));
            return c.Arguments.Count == (native == 611 || native == 702 || native == 941 || native == 1083 ? 2 : 1);
        }
        private static uint Rejected(NativeCommandContext c) => c.Operation.function_id == 603 || c.Operation.function_id == 604 ||
            c.Operation.function_id == 702 ? 1u : c.Operation.function_id == 701 ? 0u :
            c.Operation.function_id == 1179 ? 2u : (uint)c.Arguments.Count;
        private static bool Present(bool? value, string field) => value ?? throw Unknown(field);
        private static NotSupportedException Unknown(string field) => new("Food selection has no observed " + field + ".");
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);
    }
}
