using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Retail gift/souvenir bodies bound to the actual Process and
    /// transaction. Presentation, inventory and query archives remain separate.</summary>
    public static partial class LovePlusGiftInventoryCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public byte Replay;
            public bool? ItemMasterPresent = true;
            //48c090 constructs all seven children. Unobserved/imported owners
            //must explicitly return null; known absence returns false.
            public Func<int, bool?> CategoryPresent = _ => true;
            public LovePlusLoverItemInventory Inventory;
            public Func<DateTime?> Clock;
            public LovePlusRelationshipParameterCommands.Inputs Relationship;
            public bool? TodayPresent = true;
            public bool? TodayProfilePresent = true;
            public int? ContextMode;
            public byte? ContextClockMode;
            public Func<DateTime?> ConfessionDate;
            //Process+94 is the shared conversation record.
            //Its presence is separate from category3's receipt/status bank.
            public bool? BirthdayRecordPresent = true;
            public bool? GlobalMapPresent = true;
            public ScenarioGameState MapState;
            //Explicit component inputs when the common Process flag adapter
            //has not been installed. A real binding always takes precedence.
            public bool? U8OwnerPresent = true;
            public ScenarioGameState U8State;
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
        private static readonly uint[] ids =
            { 320, 322, 345, 348, 349, 350, 351, 352, 399, 890, 893, 894, 913, 972, 997, 1000, 1004, 1009 };
        public static IReadOnlyList<uint> Ids => ids;

        public static Inputs ForProcess(ScenarioRuntime runtime, LovePlusProgressionState progression,
            byte replay, int contextMode, byte clockMode, Action validate = null,
            LovePlusLoverItemInventory inventory = null)
        {
            if (runtime == null || progression == null) throw new ArgumentNullException();
            //The root's Today copies Profile+38, rather than consulting a new
            //save/RTC when a delayed or nested command eventually executes.
            var confession = progression.ProfileConfessionDate;
            LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship);
            return new Inputs
            {
                Replay = replay, Inventory = inventory ?? LovePlusLoverItemSession.BoundInventory(runtime) ?? progression.LoverMode.Inventory,
                Clock = () => runtime.ScriptInputClock, ContextMode = contextMode, ContextClockMode = clockMode,
                ConfessionDate = () => confession, MapState = runtime.GameState, Validate = validate,
                Relationship = relationship ?? new LovePlusRelationshipParameterCommands.Inputs
                {
                    Replay = replay, ContextMode = contextMode, Lover = progression.LoverMode,
                    Friends = progression.Relationship, PlayerState = runtime.GameState, Validate = validate
                }
            };
        }

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding { Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process,
                Stage = runtime.LoverDateStageContext });
        }

        public static bool TryGetBoundInputs(ScenarioRuntime runtime, out Inputs input)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!bindings.TryGetValue(runtime, out var binding)) { input = null; return false; }
            if (!ReferenceEquals(runtime.GameState, binding.State) ||
                !ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, binding.Process) ||
                !ReferenceEquals(runtime.LoverDateStageContext, binding.Stage) || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("Gift commands belong to a retired or replaced Process.");
            input = binding.Input;
            return true;
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime, Inputs input)
        {
            Bind(runtime, input);
            foreach (var id in ids) commands.Register(id, c =>
            {
                if (!ReferenceEquals(c.Runtime, runtime)) throw new InvalidOperationException("Gift commands belong to another VM.");
                return Execute(c);
            }, replace: true);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            var id = c.Operation.function_id;
            if (id == 350) return Done(c.Arguments.Count != 0 && c.RequireLastArgument() <= 512 ? 1u : 0u);
            if (!HasRequiredArguments(c)) return Missing(c);
            if (TryGetBoundInputs(c.Runtime, out var input)) return Execute(c, input);
            //1000's actual archive owner is already represented by Process.
            //No other item/profile/relationship input is required by it.
            if (id == 1000) return ReadPresent(c, true);
            if (c.Runtime.LoverScriptProcess != null || c.Runtime.LoverDateStageContext != null)
                throw new NotSupportedException("The actual gift Process/ItemMaster owners have not been bound.");
            return Missing(c);
        }

        public static ScenarioCommandResult Execute(NativeCommandContext c, Inputs input)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            if (c.Operation.function_id == 350)
                return Done(c.Arguments.Count != 0 && c.RequireLastArgument() <= 512 ? 1u : 0u);
            if (!HasRequiredArguments(c)) return Missing(c);
            input?.Validate?.Invoke();
            if (input?.ProcessPresent != true) return Missing(c);
            var id = c.Operation.function_id;
            var arity = (uint)c.Arguments.Count;
            if (id == 1000) return ReadPresent(c, true);
            if (id == 345 || id == 399 || id == 972 || id == 1004) return ExecuteQuery(c, input);
            if (id == 348 || id == 349)
            {
                LovePlusItemSpriteCommands.Present(c);
                return Done(arity);
            }
            if (id == 351 || id == 352)
            {
                if (!Child(input, id == 351 ? 6 : 3)) return Done(arity);
                //3e9368/3eb8d4 request presentation before the replay gate.
                LovePlusItemSpriteCommands.Present(c);
                return ExecuteBusiness(c, input);
            }
            return ExecuteBusiness(c, input);
        }

        //Execute has issued the original presentation request, where needed.
        //Business must not show a second card or reopen a selection UI.
        internal static ScenarioCommandResult ExecuteBusiness(NativeCommandContext c, Inputs input)
        {
            var id = c.Operation.function_id;
            var arity = (uint)c.Arguments.Count;
            if (input?.ProcessPresent != true || !HasRequiredArguments(c)) return Missing(c);
            if (id == 320)
            {
                if (input.Replay != 0 || !Child(input, 4)) return Done(ushort.MaxValue);
                return Done(new LovePlusLoverCouponInventory(c.GameState).ReadOutingSouvenir(c,
                    () => Known(input.GlobalMapPresent, "global Map") ? input.MapState ?? c.GameState : null));
            }
            if (id == 322)
            {
                if (input.Replay == 0 && Child(input, 4))
                {
                    var item = unchecked((short)c.RequireLastArgument());
                    if (item >= 0 && item < 71) new LovePlusLoverCouponInventory(c.GameState).AcquireAndApply(item, Clock(input));
                }
                return Done(arity);
            }
            if (id == 351)
            {
                if (input.Replay != 0 || !Child(input, 6)) return Done(arity);
                var relationship = Relationship(c, input);
                if (!relationship.RelationshipPresent) return Done(arity);
                relationship.Validate?.Invoke();
                new LovePlusLoverGiftSession(c.GameState,
                    relationship.Lover ?? throw Unknown("current gift relationship"),
                    () => LovePlusLoverDateStageRules.Clock.FromDateTime(Clock(input)), Inventory(input))
                    .Give(unchecked((ushort)c.RequireArgument(c.Arguments.Count - 2)),
                        c.Arguments.Count == 2 || c.RequireArgument(c.Arguments.Count - 3) != 0, input.Replay);
                return Done(arity);
            }
            if (id == 352)
            {
                if (input.Replay != 0 || !Child(input, 3)) return Done(arity);
                Receive(c, input, unchecked((short)c.RequireArgument(c.Arguments.Count - 2)), true);
                return Done(arity);
            }
            if (id == 890)
            {
                if (!Known(input.ItemMasterPresent, "ItemMaster")) return Done(0);
                if (!Known(input.CategoryPresent?.Invoke(5), "category5"))
                    throw new NotSupportedException("The original Pledge constructor requires its category5 child.");
                return Done((uint)new LovePlusLoverPledgeState(c.GameState).Select(c.GameState.NextRandom));
            }
            if (id == 893)
                return Done(Known(input.ItemMasterPresent, "ItemMaster") ?
                    (uint)LovePlusLoverPledgeState.Feeling(unchecked((short)c.RequireLastArgument())) : 0u);
            if (id == 913)
                return LovePlusRewardItemCommands.ExecuteAcquisition(c, RewardInputs(input), other =>
                {
                    var category = (byte)other.RequireLastArgument();
                    var item = other.RequireArgument(other.Arguments.Count - 2);
                    if (category == 3) Receive(other, input, (int)item, false);
                    else if (category == 5) new LovePlusLoverPledgeState(other.GameState).AcquireCategory5(item);
                    else throw new InvalidOperationException("Unexpected gift acquisition tail.");
                    return Done((uint)other.Arguments.Count);
                });
            if (id == 894)
                return LovePlusRewardItemCommands.ExecuteChangeStatus(c, RewardInputs(input), other =>
                {
                    var item = unchecked((short)other.RequireArgument(other.Arguments.Count - 2));
                    if (item < 0 || item >= 60) throw new NotSupportedException("Original received-gift metadata is outside the supported domain.");
                    var status = (byte)other.RequireArgument(other.Arguments.Count - 3);
                    var recordBirthday = status == 17 && Known(input.BirthdayRecordPresent, "Process+94 conversation");
                    new LovePlusLoverReceivedGiftState(other.GameState).SetStatus(item, status, recordBirthday);
                    return Done((uint)other.Arguments.Count);
                });
            if (id == 997)
            {
                if (input.Replay != 0 || !Child(input, 6)) return Done(0);
                return Done((uint)LovePlusLoverGiftSession.GiftCandidates(Inventory(input)).Count);
            }
            if (id == 1009)
            {
                //The actual ordinary reader overrides this zero afterwards.
                //No historical+dc query owner is invented for Date/Skip/Home.
                if (input.Replay != 0) return Done(0);
                var girl = c.RequireLastArgument();
                if (girl >= 3) return Done(0);
                if (!Child(input, 3)) return Done(0);
                var kind = c.RequireArgument(c.Arguments.Count - 2);
                var counter = kind == 2 ? EventCounter(c, input) : 0;
                return Done(LovePlusLoverEventGiftSelection.SelectForProcess(c.Runtime, girl, kind,
                    c.Runtime.UniqueRandomSeed, counter, index => Inventory(input).ReadDateAccessoryOwnership(index),
                    () => Inventory(input).ReadDateAccessoryOwnership(0)));
            }
            throw new ArgumentOutOfRangeException(nameof(c), "Not a gift/inventory business command.");
        }

        private static void Receive(NativeCommandContext c, Inputs input, int item, bool collectionReward)
        {
            if (item < 0 || item >= 60)
                throw new NotSupportedException("Original received-gift metadata is outside the supported domain.");
            LovePlusLoverItemSession.ReceiveGift(c.GameState, Inventory(input), item,
                LovePlusLoverDateStageRules.Clock.FromDateTime(Clock(input)), collectionReward);
        }
        private static LovePlusRewardItemCommands.Inputs RewardInputs(Inputs input) => new()
        {
            ProcessPresent = input.ProcessPresent, Replay = input.Replay, ItemMasterPresent = input.ItemMasterPresent,
            CategoryPresent = input.CategoryPresent, Inventory = input.Inventory, Clock = input.Clock
        };
        private static LovePlusRelationshipParameterCommands.Inputs Relationship(NativeCommandContext c, Inputs input)
        {
            if (input.Relationship != null) return input.Relationship;
            if (LovePlusRelationshipParameterCommands.TryGetBoundInputs(c.Runtime, out var relationship)) return relationship;
            throw Unknown("Process relationship");
        }
        private static uint EventCounter(NativeCommandContext c, Inputs input)
        {
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(c.Runtime, out var flags))
            {
                flags.Validate?.Invoke();
                if (!flags.ProcessPresent || !Known(flags.U8OwnerPresent, "Process U8 owner")) return 0;
                return (flags.U8State ?? throw Unknown("Process U8 bank")).ReadU8Flag(0x040001f3);
            }
            return Known(input.U8OwnerPresent, "Process U8 owner") ? (input.U8State ?? c.GameState).ReadU8Flag(0x040001f3) : 0;
        }
        private static bool HasRequiredArguments(NativeCommandContext c) => c.Operation.function_id switch
        {
            322 => c.Arguments.Count == 1,
            345 or 351 or 352 or 913 or 1009 => c.Arguments.Count >= 2,
            894 or 972 => c.Arguments.Count >= 3,
            348 or 893 or 1004 => c.Arguments.Count > 0,
            _ => true
        };
        private static ScenarioCommandResult Missing(NativeCommandContext c) => c.Operation.function_id switch
        {
            320 => Done(ushort.MaxValue), 345 => Done(2), 1000 => Done(464),
            322 or 348 or 349 or 351 or 352 or 894 or 913 => Done((uint)c.Arguments.Count),
            _ => Done(0)
        };
        private static ScenarioCommandResult ReadPresent(NativeCommandContext c, bool processPresent)
        {
            var process = c.Runtime.LoverScriptProcess ?? c.Runtime.LoverDateStageContext?.Process;
            return Done(LovePlusLoverGiftSession.ReadPresentItem(processPresent && process != null,
                process?.Replay ?? 0, process?.HasArchiveReader == true,
                process?.ArchiveReplayReader?.RecordEnabled, c.Arguments.Count, process == null ? null : process.ReadArchivedPresent));
        }
        private static bool Child(Inputs input, int category) => Known(input.ItemMasterPresent, "ItemMaster") &&
            Known(input.CategoryPresent?.Invoke(category), "category" + category);
        private static bool Known(bool? value, string field) => value ?? throw Unknown(field);
        private static DateTime Clock(Inputs input) => input.Clock?.Invoke() ?? throw Unknown("captured Process clock");
        private static LovePlusLoverItemInventory Inventory(Inputs input) => input.Inventory ?? throw Unknown("transaction inventory");
        private static NotSupportedException Unknown(string field) => new("The actual gift " + field + " has not been observed.");
        private static ScenarioCommandResult Done(uint value) => ScenarioCommandResult.Completed(value);
    }
}
