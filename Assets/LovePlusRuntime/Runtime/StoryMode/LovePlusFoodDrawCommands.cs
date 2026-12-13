using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail FoodDraw messages against the actual global/child and
    /// current Process. Request results belong to that Process's KVS.</summary>
    public static class LovePlusFoodDrawCommands
    {
        public const uint EatableCountHash = 0x138e5521, EatableFieldHash = 0x08abcef8;
        private static readonly uint[] ids = { 564, 565, 566, 567, 568, 569, 570, 571, 572, 573,
            582, 623, 624, 625, 661, 697, 698, 700, 741, 742, 743, 744, 745, 753, 754, 755, 756, 827, 828 };
        private static readonly uint[] resultKeys = { 0xb6fa3d11, 0xb13d7c9b, 0x5135b61b,
            0x138e5521, 0x08abcef8, 0x846c2350, 0x4ec036ab, 0x8bd11494 };
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            //Unknown is different from an observed NULL global or child.
            public bool? ManagerPresent, FoodChildPresent;
            public LovePlusLoverFoodManagerState Manager;
            public bool? ProcessKvsPresent = true;
            public LovePlusProcessKvs ProcessKvs;
            //Resolved on each zero-argument564; never the renderer's previous
            //girl or the last explicit initialization argument.
            public Func<uint> ReadPlayerGirl;
            public bool? RecipeTextManagerPresent;
            public bool? BitOwnerPresent;
            public ScenarioGameState BitState;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public long ManagerGeneration;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private sealed class LoadWait
        {
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public LovePlusProcessKvs Kvs;
            public Binding Owner;
            public ScenarioAsyncTicket Ticket;
            public uint[] Keys;
            public bool Active = true;
        }
        private static readonly ConditionalWeakTable<ScenarioRuntime, LoadWait> loadWaits = new();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            if (input.ManagerPresent == false && input.Manager != null)
                throw new ArgumentException("An absent FoodDraw cannot have a live manager.");
            if (input.ProcessKvsPresent == true) input.ProcessKvs ??= runtime.ProcessKvs;
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext,
                ManagerGeneration = input.Manager?.CommandBindingGeneration ?? 0
            });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            if (!ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("FoodDraw commands belong to a retired or replaced Process.");
            binding.Input.Manager?.ValidateCommandGeneration(binding.ManagerGeneration);
            input = binding.Input;
            return true;
        }

        //Configuration builders may append their final scene lifetime without
        //replacing the actual manager or its registered/guarded command bodies.
        public static void AppendValidate(ScenarioRuntime runtime, Action validate)
        {
            if (validate == null) return;
            if (!TryGetBoundInputs(runtime, out var input))
                throw Unknown("actual FoodDraw binding");
            var previous = input.Validate;
            input.Validate = () => { previous?.Invoke(); validate(); };
        }

        public static bool HasFoodManager(ScenarioRuntime runtime)
        {
            if (!TryGetBoundInputs(runtime, out var input)) throw Unknown("global FoodDraw observation");
            input.Validate?.Invoke();
            return Known(input.ManagerPresent, "global FoodDraw") && Known(input.FoodChildPresent, "FoodDraw+5c");
        }

        public static void BindProcessOwners(ScenarioRuntime runtime, LovePlusLoverModeState player,
            ScenarioGameState bitState)
        {
            if (player == null || bitState == null) throw new ArgumentNullException();
            if (!TryGetBoundInputs(runtime, out var input)) throw Unknown("actual FoodDraw binding");
            input.ReadPlayerGirl = () => player.NativeMode is 2 or 3
                ? unchecked((uint)player.GirlId) : uint.MaxValue;
            input.BitOwnerPresent = true;
            input.BitState = bitState;
        }

        //The native1 completion predicate reads the Process KVS, not the
        //existence of a Unity FoodPresenter. A missing receiver leaves this
        //registered request pending. Existing real UI wait consumers can use
        //the predicate directly; pure VM hosts may retain this scoped ticket.
        public static bool IsFoodsetLoadPending(ScenarioRuntime runtime)
            => IsResultPending(runtime, LovePlusLoverFoodManagerState.FoodsetHash);
        public static bool IsInitializationPending(ScenarioRuntime runtime)
            => IsResultPending(runtime, LovePlusLoverFoodManagerState.InitializedHash);
        private static bool IsResultPending(ScenarioRuntime runtime, uint key)
        {
            var kvs = WaitKvs(runtime);
            //742618 returns1 for a missing slot;3ec80c keeps waiting.
            return kvs == null || !kvs.TryReadPending(key, out var pending) || pending;
        }
        public static bool IsLoadPending(ScenarioRuntime runtime) => IsFoodsetLoadPending(runtime);

        private static LovePlusProcessKvs WaitKvs(ScenarioRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags)) flags.Validate?.Invoke();
            LovePlusProcessKvs kvs;
            if (TryGetBoundInputs(runtime, out var input))
            {
                input.Validate?.Invoke();
                if (!input.ProcessPresent) throw Unknown("required Process for native1 (original unsafe input)");
                //3ec80c returns incomplete for a genuinely absent+18c.
                if (!Known(input.ProcessKvsPresent, "Process+18c")) return null;
                kvs = input.ProcessKvs ?? throw Unknown("actual Process KVS");
            }
            else
            {
                if (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext != null)
                    throw Unknown("actual FoodDraw Process KVS binding");
                //An isolated VM explicitly owns this component KVS. No global
                //FoodDraw or child existence is inferred from that fact.
                kvs = runtime.ProcessKvs;
            }
            return kvs;
        }

        public static bool TryCreateRegisteredLoadWait(ScenarioRuntime runtime, out ScenarioAsyncTicket ticket)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            ticket = null;
            var registered = runtime.RegisteredAsyncCommands;
            var keys = new System.Collections.Generic.List<uint>();
            foreach (var native in registered)
            {
                var key = native == 564 ? LovePlusLoverFoodManagerState.InitializedHash :
                    native is 569 or 661 ? LovePlusLoverFoodManagerState.FoodsetHash : 0;
                if (key != 0 && !keys.Contains(key)) keys.Add(key);
            }
            if (keys.Count == 0) return false;
            //A specialized final audio/model wait keeps its own original VM
            //slice selection. This fallback must not replace that contract.
            var last = registered[registered.Count - 1];
            if (last is 20 or 21 or 50 or 51) return false;
            foreach (var native in registered)
                if (native is not (564 or 569 or 661) && !ScenarioRegisteredAllWait.IsState6Immediate(native))
                    throw new NotSupportedException("A mixed native1 wait requires its actual completion consumers; FoodDraw cannot poll native " + native + ".");
            var kvs = WaitKvs(runtime);
            if (!Pending(kvs, keys)) return false;
            bindings.TryGetValue(runtime, out var owner);
            if (!loadWaits.TryGetValue(runtime, out var wait) || !wait.Active ||
                !ReferenceEquals(wait.State, runtime.GameState) ||
                !ReferenceEquals(wait.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(wait.Stage, runtime.LoverDateStageContext) || !ReferenceEquals(wait.Kvs, kvs) ||
                !ReferenceEquals(wait.Owner, owner) || wait.Keys.Length != keys.Count ||
                Array.Exists(wait.Keys, key => !keys.Contains(key)))
            {
                wait = new LoadWait
                {
                    State = runtime.GameState, Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                    Stage = runtime.LoverDateStageContext, Kvs = kvs, Owner = owner,
                    Ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "fooddraw-registered-load"),
                    Keys = keys.ToArray()
                };
                loadWaits.Remove(runtime); loadWaits.Add(runtime, wait);
            }
            ticket = wait.Ticket;
            return true;
        }

        public static bool IsRegisteredLoadWaitComplete(ScenarioRuntime runtime, ScenarioAsyncTicket ticket)
        {
            if (runtime == null || ticket == null || !loadWaits.TryGetValue(runtime, out var wait) ||
                !ReferenceEquals(ticket, wait.Ticket)) return false;
            bindings.TryGetValue(runtime, out var owner);
            if (!ReferenceEquals(wait.State, runtime.GameState) ||
                !ReferenceEquals(wait.Process, runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process) ||
                !ReferenceEquals(wait.Stage, runtime.LoverDateStageContext) || wait.Stage?.IsDisposed == true ||
                !ReferenceEquals(wait.Kvs, WaitKvs(runtime)) || !ReferenceEquals(wait.Owner, owner))
                throw new InvalidOperationException("FoodDraw wait belongs to a retired Process.");
            var complete = !Pending(wait.Kvs, wait.Keys);
            if (complete) wait.Active = false;
            return complete;
        }

        private static bool Pending(LovePlusProcessKvs kvs, System.Collections.Generic.IEnumerable<uint> keys)
        {
            foreach (var key in keys)
                if (kvs == null || !kvs.TryReadPending(key, out var pending) || pending) return true;
            return false;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var native in ids) commands.Register(native, Execute, replace: true);
        }

        internal static void ConfigureManager(NativeCommandRegistry commands,
            LovePlusLoverFoodManagerState manager, ScenarioRuntime runtime, long generation)
        {
            var input = new Inputs
            {
                ManagerPresent = true, FoodChildPresent = true, Manager = manager,
                ProcessKvsPresent = manager.CommandProcessKvs != null,
                ProcessKvs = manager.CommandProcessKvs,
                ReadPlayerGirl = () =>
                {
                    //Only isolated component owners use the explicit ctor
                    //Player. Real hosts bind their live/private Player below.
                    if (runtime?.LoverScriptProcess != null || runtime?.LoverDateStageContext != null)
                        throw Unknown("actual Process+74 Player girl");
                    return manager.ComponentPlayerGirl;
                },
                Validate = () => manager.ValidateCommandGeneration(generation)
            };
            if (runtime != null) Bind(runtime, input);
            foreach (var native in ids)
                commands.Register(native, c =>
                {
                    manager.ValidateCommandGeneration(generation);
                    if (runtime == null) return Execute(c, input); //Explicit isolated component owner.
                    if (!ReferenceEquals(c.Runtime, runtime))
                        throw new InvalidOperationException("FoodDraw command belongs to another VM.");
                    return Execute(c);
                }, replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (!NeedsRequest(c)) return Done((uint)c.Arguments.Count);
            if (!TryGetBoundInputs(c.Runtime, out var input)) throw Unknown("actual global FoodDraw binding");
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(c.Runtime, out var flags)) flags.Validate?.Invoke();
            return Execute(c, input);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, Inputs input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            var argc = (uint)c.Arguments.Count;
            if (!NeedsRequest(c)) return Done(argc);
            input?.Validate?.Invoke();
            if (input == null) throw Unknown("actual global FoodDraw inputs");
            var native = c.Operation.function_id;
            if (!input.ProcessPresent)
            {
                if (native is 567 or 568 or 569 or 570 or 571 or 573)
                    throw Unknown("required Process (original unsafe input)");
                return Done(argc);
            }
            //Reject unknown inputs before changing the request word/dirty bit.
            //A known absent receiver still takes the original pending path.
            var present = Known(input.ManagerPresent, "global FoodDraw");
            var child = present && Known(input.FoodChildPresent, "FoodDraw+5c");
            var manager = child ? input.Manager ?? throw Unknown("actual FoodDraw model/query consumer") : null;
            //No KVS dependency for pure transform/visibility messages.565
            //also checks the global before unregistering any Process keys.
            var usesKvs = native is 564 or 567 or 568 or 569 or 570 or 571 or 573 or 661 || native == 565 && present;
            var kvs = usesKvs && Known(input.ProcessKvsPresent, "Process+18c")
                ? input.ProcessKvs ?? c.Runtime.ProcessKvs : null;
            if (usesKvs && manager != null && !ReferenceEquals(kvs, manager.CommandProcessKvs))
                throw new InvalidOperationException("FoodDraw result belongs to another Process KVS.");
            if (native == 564)
            {
                var girl = c.Arguments.Count > 0 ? c.RequireLastArgument() : ReadPlayerGirl(c, input);
                foreach (var slot in resultKeys) kvs?.Register(slot);
                return manager == null ? Done(argc) : manager.RequestInitialize(c, girl);
            }
            if (native == 565)
            {
                if (!present) return Done(argc);
                foreach (var slot in resultKeys) kvs?.Remove(slot);
                manager?.Release();
                return Done(argc);
            }
            var key = native switch
            {
                567 => 0x4ec036abu, 568 => 0xb13d7c9bu, 573 => 0x846c2350u,
                570 => EatableCountHash, 571 => EatableFieldHash,
                569 or 661 => LovePlusLoverFoodManagerState.FoodsetHash, _ => 0u
            };
            //Preflight unsupported observations before mutating old words.
            if (native == 567 && manager != null)
            {
                var textPresent = input.RecipeTextManagerPresent ??
                    (manager.HasRecipeTextConsumer ? true : throw Unknown("actual TextManager presence"));
                manager.ValidateRecipeMenuRequest(textPresent);
                var bit = textPresent ? RecipeBit(c, input) : null;
                return Done(manager.GenerateRecipeMenu(bit, c.GameState, textPresent));
            }
            if (native == 568 && manager != null)
                return Done(manager.SelectRecipeMenu(c.RequireLastArgument()));
            if (native == 569 && manager != null) manager.ValidateFoodsetRequest(c.RequireLastArgument());
            if (native == 661 && manager != null) manager.ValidateLunchBoxRequest();
            //3f46e4 dirties only an existing slot and keeps its previous word.
            if (key != 0 && kvs?.ContainsKey(key) == true) kvs.Register(key);
            if (manager == null) return Done(native is 567 or 568 ? kvs?.Read(key) ?? 0 : argc);
            switch (native)
            {
                case 566: manager.SetRecipeMenuSelector(c.RequireLastArgument()); break;
                case 569:
                    return manager.RequestFoodset(c, c.RequireLastArgument(), argc == 1 ? 1u : c.RequireArgument(0));
                case 570:
                    manager.PublishEatableCount();
                    return Done(argc);
                case 571:
                    manager.PublishEatableField(c.RequireLastArgument() & 65535,
                        c.Arguments.Count == 1 ? 1u : c.RequireArgument(c.Arguments.Count - 2) & 65535);
                    return Done(argc);
                case 661:
                    return manager.RequestLunchBox(c, c.RequireLastArgument(),
                        c.Arguments.Count == 1 ? 1u : c.RequireArgument(0));
                case 572: manager.Consume(c.RequireLastArgument(), argc == 1 ? 1u : c.RequireArgument(0)); break;
                case 573: manager.PublishRemainingPieces(c.RequireLastArgument()); break;
                case 582: manager.SetFoodsetTransform(c.RequireLastArgument(), c.RequireArgument(1), c.RequireArgument(0), 0, 0, 0); break;
                case 623:
                    manager.BeginTemporaryFood(c.RequireLastArgument() != 0,
                        argc > 1 ? c.RequireArgument((int)argc - 2) : 0,
                        argc > 2 ? c.RequireArgument((int)argc - 3) : 0); break;
                case 624: manager.SetPieceVisible(c.RequireLastArgument() != 0); break;
                case 625: manager.SetFoodsetVisible(c.RequireLastArgument() != 0); break;
                case 697: manager.LinkFoodset(c.RequireLastArgument()); break;
                case 698: manager.LinkFoodset(0); break;
                case 700: manager.SetFoodsetTransform(Float(c, 0), Float(c, 1), Float(c, 2), Float(c, 3), Float(c, 4), Float(c, 5)); break;
                case 741: manager.SetFoodPartsVisible(c.RequireLastArgument(), c.RequireArgument(0) != 0); break;
                case 742: manager.SaveDishTransform(c.RequireLastArgument()); break;
                case 743: manager.RestoreDishTransform(c.RequireLastArgument()); break;
                case 744: manager.CreateBodyClone(c.RequireLastArgument()); break;
                case 745: manager.ReleaseBodyClone(c.RequireLastArgument()); break;
                case 753: manager.SetDishParent(c.RequireLastArgument(), unchecked((int)c.RequireArgument(0))); break;
                case 754: manager.SetBodyMeshVisible(c.RequireLastArgument(), c.RequireArgument(1), c.RequireArgument(0) != 0); break;
                case 755: manager.SetDishTransform(c.RequireLastArgument(), false, Float(c, 1), Float(c, 2), Float(c, 3)); break;
                case 756: manager.SetDishTransform(c.RequireLastArgument(), true, Float(c, 1), Float(c, 2), Float(c, 3)); break;
                case 827: manager.ChangePieceLength(unchecked((int)c.RequireLastArgument()), unchecked((int)c.RequireArgument(0))); break;
                case 828: manager.SetPieceType(c.RequireLastArgument()); break;
                default: throw new ArgumentOutOfRangeException(nameof(c));
            }
            return Done(argc);
        }

        private static bool NeedsRequest(NativeCommandContext c) => c.Operation.function_id switch
        {
            564 or 565 or 567 or 570 or 698 => true,
            566 or 568 or 573 or 624 or 625 or 697 or 742 or 743 or 744 or 745 or 828 => c.Arguments.Count == 1,
            569 or 572 or 661 => c.Arguments.Count == 1 || c.Arguments.Count == 2,
            571 => c.Arguments.Count >= 1,
            582 or 754 => c.Arguments.Count == 3,
            623 => c.Arguments.Count >= 1 && (c.RequireLastArgument() == 0 || c.Arguments.Count == 3),
            700 => c.Arguments.Count == 6,
            741 or 753 or 827 => c.Arguments.Count == 2,
            755 or 756 => c.Arguments.Count == 4,
            _ => throw new ArgumentOutOfRangeException(nameof(c))
        };
        private static uint ReadPlayerGirl(NativeCommandContext c, Inputs input)
        {
            if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(c.Runtime, out var player))
            {
                player.Validate?.Invoke();
                if (!player.ProcessPresent || !player.PlayerPresent) throw Unknown("required Process+74 Player");
                return player.Lover?.NativeMode is 2 or 3 ? unchecked((uint)player.Lover.GirlId) : uint.MaxValue;
            }
            return (input.ReadPlayerGirl ?? throw Unknown("actual Process+74 Player girl"))();
        }
        private static ScenarioGameState RecipeBit(NativeCommandContext c, Inputs input)
        {
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(c.Runtime, out var flags))
            {
                flags.Validate?.Invoke();
                if (!flags.ProcessPresent || !Known(flags.BitOwnerPresent, "Process+78 Bit"))
                    throw Unknown("required Bit owner (original unsafe input)");
                return flags.BitState ?? throw Unknown("actual Bit bank");
            }
            if (input.BitOwnerPresent.HasValue)
            {
                if (!input.BitOwnerPresent.Value) throw Unknown("required Bit owner (original unsafe input)");
                return input.BitState ?? throw Unknown("actual Process+78 Bit bank");
            }
            if (c.Runtime.LoverScriptProcess != null || c.Runtime.LoverDateStageContext != null)
                throw Unknown("actual Process+78 Bit binding");
            return c.GameState; //Explicit isolated VM component, no gameplay owner inferred.
        }
        private static float Float(NativeCommandContext c, int offset) => BitConverter.Int32BitsToSingle(
            unchecked((int)c.RequireArgument(c.Arguments.Count - 1 - offset)));
        private static bool Known(bool? value, string name) => value ?? throw Unknown(name);
        private static NotSupportedException Unknown(string name) => new("Food command has no observed " + name + ".");
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);
    }
}
