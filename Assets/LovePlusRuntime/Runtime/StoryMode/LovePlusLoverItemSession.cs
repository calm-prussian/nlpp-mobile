using System;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Original gift-owner commands bound to a scenario transaction. An aborted
    /// script discards this session; only full script completion publishes changes.
    /// </summary>
    public sealed class LovePlusLoverItemSession
    {
        private static readonly ConditionalWeakTable<ScenarioRuntime, LovePlusLoverItemSession> Sessions =
            new ConditionalWeakTable<ScenarioRuntime, LovePlusLoverItemSession>();
        private readonly LovePlusLoverItemInventory live;
        private readonly string baseline;
        private readonly bool dateTransactionOwner;
        private ScenarioRuntime attachedRuntime;
        private bool replay;
        private LovePlusLoverDateStageRules.Clock? dateClock;
        public LovePlusLoverItemInventory Inventory { get; }
        public bool IsCommitted { get; private set; }

        public LovePlusLoverItemSession(LovePlusLoverItemInventory inventory)
            : this(inventory, false)
        {
        }

        private LovePlusLoverItemSession(LovePlusLoverItemInventory inventory, bool dateTransactionOwner)
        {
            live = inventory ?? throw new ArgumentNullException(nameof(inventory));
            live.ValidateSavedShape();
            this.dateTransactionOwner = dateTransactionOwner;
            baseline = JsonConvert.SerializeObject(live);
            Inventory = dateTransactionOwner ? live : live.Copy();
        }

        //DatePlay already owns an isolated Lover inventory across its stage
        //VMs. Use that SAME owner as351; a second copy would overwrite gifts.
        //The enclosing Date transaction alone publishes to the live save.
        public static LovePlusLoverItemSession AttachForDate(ScenarioRuntime runtime,
            LovePlusLoverItemInventory transactionInventory, LovePlusLoverDateStageRules.Clock? clock = null, bool replay = false)
        {
            var session = new LovePlusLoverItemSession(transactionInventory, true);
            session.dateClock = clock;
            session.replay = replay;
            Attach(runtime, session);
            return session;
        }

        public static void Attach(ScenarioRuntime runtime, LovePlusLoverItemSession session)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            Sessions.Remove(runtime);
            if (session == null) return;
            if (session.attachedRuntime != null && !ReferenceEquals(session.attachedRuntime, runtime))
                throw new InvalidOperationException("A gift transaction cannot be shared between scripts.");
            session.attachedRuntime = runtime;
            Sessions.Add(runtime, session);
        }

        public static LovePlusLoverItemInventory BoundInventory(ScenarioRuntime runtime) =>
            runtime != null && Sessions.TryGetValue(runtime, out var session) ? session.Inventory : null;

        public static void Register(NativeCommandRegistry commands)
        {
            foreach (var id in new uint[] { 352, 894, 911, 914, 1004 })
                commands.Register(id, Execute, NativeCommandImplementationStatus.Portable, replace: true);
        }

        public void Commit(ScenarioRuntime runtime)
        {
            if (dateTransactionOwner)
                throw new InvalidOperationException("Date inventory is published only by its enclosing DatePlay transaction.");
            if (IsCommitted) throw new InvalidOperationException("Gift transaction already committed.");
            if (!ReferenceEquals(attachedRuntime, runtime) || runtime == null ||
                runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only the completed original script may commit gift changes.");
            Inventory.ValidateSavedShape();
            if (JsonConvert.SerializeObject(live) != baseline)
                throw new InvalidOperationException("Gift inventory changed during the script.");
            Inventory.CopyPrimaryRecordsTo(live);
            live.secondaryOwned = Inventory.secondaryOwned == null ? null : (bool[])Inventory.secondaryOwned.Clone();
            live.secondaryOwnedKnown = Inventory.secondaryOwnedKnown == null ? null : (bool[])Inventory.secondaryOwnedKnown.Clone();
            live.givenRecord = Inventory.givenRecord == null ? null : (byte[])Inventory.givenRecord.Clone();
            live.givenRecordKnown = Inventory.givenRecordKnown == null ? null : (bool[])Inventory.givenRecordKnown.Clone();
            live.specialAccessoryOwned = Inventory.specialAccessoryOwned == null ? null : (bool[])Inventory.specialAccessoryOwned.Clone();
            live.mediaOwned = Inventory.mediaOwned == null ? null : (bool[])Inventory.mediaOwned.Clone();
            live.selected2 = Inventory.selected2; live.selected3 = Inventory.selected3;
            live.selected5 = Inventory.selected5; live.selected7 = Inventory.selected7;
            IsCommitted = true;
        }

        private static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (!Sessions.TryGetValue(context.Runtime, out var session))
                throw new InvalidOperationException("Gift commands require a bound original inventory owner.");
            var id = context.Operation.function_id;
            if (id == 1004)
                return ScenarioCommandResult.Completed(context.Arguments.Count < 1 ? 0u :
                    (uint)LovePlusLoverItemCatalog.Group(unchecked((uint)(short)context.RequireLastArgument())));
            if (id == 352)
            {
                //3eb8d4 always uses ItemMaster+18 (category3). The trailing
                //script argument is a girl, never an inventory category.
                var arity = (uint)context.Arguments.Count;
                if (arity < 2 || session.replay) return ScenarioCommandResult.Completed(arity);
                var receivedItem = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
                if (receivedItem < 0 || receivedItem >= 60) return ScenarioCommandResult.Completed(arity);
                var clock = session.dateClock;
                if (!clock.HasValue)
                {
                    var day = context.Runtime.SpotVisitContext?.Date;
                    if (day == null) throw new NotSupportedException("Original item receipt requires its ScriptProcess calendar date.");
                    clock = new LovePlusLoverDateStageRules.Clock { year = (uint)day.Year, month = (byte)day.Month, day = (byte)day.Day };
                }
                ReceiveGift(context.GameState, session.Inventory, receivedItem, clock.Value, true);
                return ScenarioCommandResult.Completed(arity);
            }
            var count = id == 894 ? 3 : 2;
            if (context.Arguments.Count < count) return ScenarioCommandResult.Completed();
            // Dispatcher local720 is last VM-push argument, local71c precedes it.
            var category = context.RequireLastArgument() & 255;
            if (category == 0 || category == 1 || category == 2)
            {
                var sharedItem = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
                if (sharedItem < 0 || sharedItem >= LovePlusLoverSharedStock.Capacity((int)category))
                    return ScenarioCommandResult.Completed();
                var stock = new LovePlusLoverSharedStock(context.GameState, session.Inventory);
                if (id == 911)
                    return ScenarioCommandResult.Completed(stock.TryIsOwned((int)category, sharedItem, out var owned) && owned ? 1u : 0u);
                if (id == 914 && category == 2 && stock.IsKnown)
                    stock.ConsumeEventTicket(sharedItem);
                return ScenarioCommandResult.Completed();
            }
            if (category == 3)
            {
                var receivedItem = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
                if (receivedItem < 0 || receivedItem >= 60) return ScenarioCommandResult.Completed();
                if (id == 911) return ScenarioCommandResult.Completed(session.Inventory.ReadDateAccessoryOwnership(receivedItem) ? 1u : 0u);
                var received = new LovePlusLoverReceivedGiftState(context.GameState);
                if (id == 894) received.SetStatus(receivedItem, (byte)context.RequireArgument(context.Arguments.Count - 3));
                else if (id == 914) received.Use(receivedItem);
                return ScenarioCommandResult.Completed();
            }
            if (category == 4)
            {
                var couponItem = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
                if (couponItem < 0 || couponItem >= 71) return ScenarioCommandResult.Completed();
                var coupons = new LovePlusLoverCouponInventory(context.GameState);
                if (id == 911)
                    return ScenarioCommandResult.Completed(coupons.IsKnown && coupons.IsOwned(couponItem) ? 1u : 0u);
                if (id == 914 && coupons.IsKnown)
                    coupons.ApplyEffect(couponItem);
                return ScenarioCommandResult.Completed();
            }
            if (category == 5)
            {
                var pledgeItem = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
                if (pledgeItem < 0 || pledgeItem >= 20) return ScenarioCommandResult.Completed();
                if (id == 911)
                    return ScenarioCommandResult.Completed(new LovePlusLoverPledgeState(context.GameState).IsOwned(pledgeItem) ? 1u : 0u);
                return ScenarioCommandResult.Completed();
            }
            if (category != 6)
                return ScenarioCommandResult.Completed();
            var item = unchecked((short)context.RequireArgument(context.Arguments.Count - 2));
            if (id == 911)
                return ScenarioCommandResult.Completed(item >= 0 && item < 513 && session.Inventory.owned[item] ? 1u : 0u);
            if (id == 894)
                session.Inventory.SetStatus(unchecked((uint)item),
                    (int)(context.RequireArgument(context.Arguments.Count - 3) & 255));
            // Category6 itemUse virtual +20 = 48ffb8 = bx lr. It does not consume
            // a gift or increment relationship; scripts perform their own states.
            return ScenarioCommandResult.Completed();
        }

        //352 additionally invokes4bbdd4; plain913(category3) only calls the
        //category's acquisition/effect pair and must not grant special46.
        public static void ReceiveGift(ScenarioGameState state, LovePlusLoverItemInventory inventory,
            int item, LovePlusLoverDateStageRules.Clock clock, bool collectionReward)
        {
            var ownedCount = 0;
            LovePlusLoverSpecialItemState special = null;
            if (collectionReward)
            {
                for (var index = 0; index < 60; index++)
                    if (index == item || inventory.ReadDateAccessoryOwnership(index)) ownedCount++;
                special = new LovePlusLoverSpecialItemState(state);
                if (ownedCount > 9) special.RequireCanAcquire(46);
            }
            new LovePlusLoverReceivedGiftState(state).Receive(inventory, item, clock);
            if (ownedCount > 9) special.Acquire(46);
        }
    }
}
