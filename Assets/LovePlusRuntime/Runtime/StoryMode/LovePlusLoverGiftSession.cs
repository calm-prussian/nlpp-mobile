using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Live ScriptProcess3e9368 gift transaction. The containing Date
    /// or scheduled checkpoint owns publication and cancellation.</summary>
    public sealed class LovePlusLoverGiftSession
    {
        public static bool CanBeginSelection(NativeCommandContext context)
        {
            if (LovePlusScriptProcessCommands.GetProcess(context.Runtime)?.Replay != 0) return false;
            if (!LovePlusGiftInventoryCommands.TryGetBoundInputs(context.Runtime, out var input))
                return true; // A dedicated selector host supplies its own category-6 inventory.
            input.Validate?.Invoke();
            if (!input.ProcessPresent || input.ItemMasterPresent == false) return false;
            if (input.ItemMasterPresent != true)
                throw new NotSupportedException("The gift selector requires its actual ItemMaster.");
            return input.CategoryPresent?.Invoke(6) ??
                throw new NotSupportedException("The gift selector requires its actual category-6 inventory.");
        }

        internal static ScenarioCommandResult ExecuteSelectionWithoutPresenter(NativeCommandContext context)
        {
            if (CanBeginSelection(context))
                throw new NotSupportedException("The live gift selector requires its gift presentation host.");
            return ScenarioCommandResult.CompletedNativeWait((uint)context.Arguments.Count);
        }

        public static ScenarioCommandResult ExecuteSelection(NativeCommandContext context,
            LovePlusLoverItemInventory inventory, DateTime clock, Func<ScenarioCommandResult> show,
            Func<ScenarioCommandResult> showRegistered = null)
        {
            if (!CanBeginSelection(context)) return ScenarioCommandResult.CompletedNativeWait((uint)context.Arguments.Count);
            BeginGiftSelection(inventory, context.Runtime.ScriptInputClock ?? clock);
            return WaitForSelection(context, show, showRegistered);
        }

        public static ScenarioCommandResult WaitForSelection(NativeCommandContext context,
            Func<ScenarioCommandResult> show, Func<ScenarioCommandResult> showRegistered = null)
        {
            var arity = (uint)context.Arguments.Count;
            ScenarioCommandResult Select(Func<ScenarioCommandResult> selector)
            {
                var result = selector();
                return result.IsSuspended
                    ? ScenarioCommandResult.Suspended(result.Ticket, arity, preserveNativeReturnValue: true)
                    : ScenarioCommandResult.CompletedNativeWait(arity);
            }
            if (showRegistered == null) return Select(show);
            context.CompleteAfterAsyncRegistration = () => Select(showRegistered);
            return ScenarioCommandResult.Completed(arity);
        }

        private readonly ScenarioGameState state;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverDateScriptState date;
        private readonly Func<LovePlusLoverDateStageRules.Clock> clock;
        private readonly LovePlusLoverGiftHistory history;
        private readonly LovePlusLoverItemInventory inventory;

        public LovePlusLoverGiftSession(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusLoverDateScriptState date, Func<LovePlusLoverDateStageRules.Clock> clock)
            : this(state, lover, clock, lover?.Inventory)
        {
            this.date = date ?? throw new ArgumentNullException(nameof(date));
        }

        public LovePlusLoverGiftSession(ScenarioGameState state, LovePlusLoverModeState lover,
            Func<LovePlusLoverDateStageRules.Clock> clock, LovePlusLoverItemInventory transactionInventory)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            inventory = transactionInventory ?? throw new ArgumentNullException(nameof(transactionInventory));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            history = new LovePlusLoverGiftHistory(state);
        }

        public void Give(uint item, bool consume = true, byte scriptReplay = 0)
        {
            if (scriptReplay != 0) return;
            if (!lover.IsActive || lover.Appearance == null)
                throw new NotSupportedException("Original gift transaction owners are unavailable.");
            if (item > 512) throw new NotSupportedException("Gift sender requires an original item0..512.");
            inventory.ValidateSavedShape();
            var special = new LovePlusLoverSpecialItemState(state);
            var unlockSpecial = consume && special.PlanGiftUnlock(inventory, item);
            var now = clock();
            var givenDate = new DateTime(checked((int)now.year), now.month, now.day);
            inventory.RecordGiven(item, givenDate, consume);
            LovePlusLoverGiftEffects.Apply(lover.Appearance, state, (uint)lover.GirlId, item);
            if (!consume) return;
            if (unlockSpecial) special.Acquire(47);
            history.Append(now);
            history.RecordFirstGift((ushort)item);
        }

        public uint Reaction(uint girl, uint item)
        {
            //4104e8 rejects invalid girl/item before looking up a relationship.
            if (girl >= 3 || item > 512) return 2;
            if (!lover.IsActive || lover.GirlId != girl || !lover.CharacterType.HasValue)
                throw new NotSupportedException("Gift evaluation needs the requested girl's original relationship owner.");
            return LovePlusLoverGiftEffects.Reaction(girl, (uint)lover.CharacterType.Value, item);
        }

        public void Configure(NativeCommandRegistry commands, byte scriptReplay = 0)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(351, c =>
            {
                if (c.Arguments.Count >= 2)
                    //3e9368 narrows the inventory ID to signed16 and uses
                    //its low16 for appearance. Valid category6 IDs0..512
                    //therefore ignore every high bit of the VM word.
                    Give(unchecked((ushort)c.RequireArgument(c.Arguments.Count - 2)),
                        c.Arguments.Count == 2 || c.RequireArgument(c.Arguments.Count - 3) != 0, scriptReplay);
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(972, LovePlusLoverGiftEffects.ExecuteScoreQuery, replace: true);
            commands.Register(345, c => ScenarioCommandResult.Completed(c.Arguments.Count < 2 || scriptReplay == 1 ? 2u :
                Reaction(c.RequireLastArgument(), unchecked((ushort)c.RequireArgument(c.Arguments.Count - 2)))), replace: true);
            if (date != null)
            {
                var input = new LovePlusGiftInventoryCommands.Inputs
                {
                    Relationship = new LovePlusRelationshipParameterCommands.Inputs { Lover = lover }
                };
                commands.Register(1092, c => c.Arguments.Count < 2 ? ScenarioCommandResult.Completed(2) :
                    scriptReplay == 1 ? LovePlusGiftInventoryCommands.ReadDateReplayReaction(c, date, input) :
                    LovePlusGiftInventoryCommands.ScoreLiveDateReaction(c, date, input), replace: true);
            }
        }

        //3f55cc/native1000, then3f140c/3a455c only in original replay mode1.
        //The input value is ignored: live events always use fixed item464.
        //ScriptProcess+4c is the shared archive reader, independent of DatePlay.
        public static uint ReadPresentItem(bool processPresent, byte replay, bool archivePresent,
            byte? recordEnabled, int argumentCount, Func<uint> readNextRecordedItem = null)
        {
            if (!processPresent || replay != 1 || !archivePresent || argumentCount == 0) return 464;
            if (!recordEnabled.HasValue)
                throw new NotSupportedException("Original recorded-present availability is unknown.");
            if (recordEnabled.Value == 0) return 464;
            if (readNextRecordedItem == null)
                throw new NotSupportedException("Original recorded-present stream is unavailable.");
            return readNextRecordedItem();
        }

        public static IReadOnlyList<int> GiftCandidates(LovePlusLoverItemInventory inventory)
        {
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            inventory.ValidateSavedShape();
            var result = new List<int>();
            for (var item = 0; item < 513; item++)
                if (inventory.owned[item] && inventory.status[item] >= 1 && inventory.status[item] <= 5) result.Add(item);
            return result.AsReadOnly();
        }

        //997→3f3204 counts category6 owned statuses1..5. The replay gate
        //precedes every ItemMaster/inventory read; this is not a gift selector
        //and must never create item464 merely because the count is zero.
        public static uint CountGiftCandidates(bool processPresent, byte replay,
            bool itemOwnerPresent, LovePlusLoverItemInventory inventory)
        {
            if (!processPresent || replay != 0 || !itemOwnerPresent) return 0;
            if (inventory == null)
                throw new NotSupportedException("The present category6 inventory has no observed data.");
            return (uint)GiftCandidates(inventory).Count;
        }

        //3f0ca4 creates item464 only when the selector is explicitly opened
        //with an empty eligible inventory; the UI never creates inventory.
        public static void BeginGiftSelection(LovePlusLoverItemInventory inventory, DateTime date)
        {
            if (GiftCandidates(inventory).Count == 0) inventory.RecordPurchase(464, date.Year, date.Month, date.Day);
        }

        public static void SelectGift(ScenarioGameState state, LovePlusLoverItemInventory inventory, int? item)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            ValidateGiftSelection(inventory, item);
            PublishGiftSelection(state, item);
        }

        internal static void ValidateGiftSelection(LovePlusLoverItemInventory inventory, int? item)
        {
            if (item.HasValue && !((ICollection<int>)GiftCandidates(inventory)).Contains(item.Value))
                throw new InvalidOperationException("The original gift selector excludes this inventory record.");
        }

        //3ec80c reads the completed child's choice without another inventory query.
        internal static void PublishGiftSelection(ScenarioGameState state, int? item)
        {
            state.WriteGlobal(0, item.HasValue ? (uint)item.Value : 513u);
            state.WriteGlobal(1, item.HasValue ? 0u : 1u);
        }
    }
}
