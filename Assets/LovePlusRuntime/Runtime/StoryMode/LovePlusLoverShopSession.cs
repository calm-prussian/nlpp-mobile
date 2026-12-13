using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // Host-owned transaction; attach the runtime's cloned owner, not live save
    // data. Successful script completion commits that clone through its host.
    public sealed class LovePlusLoverShopSession
    {
        private static readonly ConditionalWeakTable<ScenarioRuntime, LovePlusLoverShopSession> Sessions =
            new ConditionalWeakTable<ScenarioRuntime, LovePlusLoverShopSession>();
        private readonly LovePlusLoverItemInventory inventory;
        private readonly LovePlusLoverSharedStock stock;
        private readonly DateTime date;
        private readonly int girl;
        private readonly Func<int, int> skillForShop;
        private readonly uint access;
        private readonly float priceMultiplier;
        private float activePriceMultiplier;
        private readonly Func<int, bool> trySpend;
        private readonly Action<LovePlusLoverShopSession> show;
        private Func<LovePlusLoverShopSession, ScenarioAsyncTicket> createRegisteredWait;
        private ScenarioRuntime processRuntime;
        private bool selectionActive, resultPublished, retired;
        private uint pendingCategory, pendingItem;
        private const uint CategoryKey = 0x27ff18cc;
        private const uint ItemKey = 0x05fea77b;
        private LovePlusProcessKvs selectionKvs;
        private LovePlusLoverScriptProcessState selectionProcess;
        public ScenarioAsyncTicket Ticket { get; private set; }
        public IReadOnlyList<LovePlusLoverShopCatalog.Product> Offers { get; private set; }
        public bool IsPending { get; private set; }
        public int RequestGeneration { get; private set; }
        public int ShopIndex { get; private set; } = -1;
        public LovePlusLoverItemInventory Inventory => inventory;

        public LovePlusLoverShopSession(LovePlusLoverItemInventory inventory, DateTime date, int girl,
            Func<int, int> skillForShop, uint accessLevel, float priceMultiplier,
            Func<int, bool> trySpend, Action<LovePlusLoverShopSession> show, LovePlusLoverSharedStock stock = null)
        {
            this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            inventory.ValidateSavedShape();
            this.stock = stock;
            if (girl < -1 || girl > 2 || float.IsNaN(priceMultiplier) || float.IsInfinity(priceMultiplier))
                throw new ArgumentOutOfRangeException();
            this.date = date; this.girl = girl; this.skillForShop = skillForShop ?? throw new ArgumentNullException(nameof(skillForShop));
            access = accessLevel; this.priceMultiplier = Math.Abs(priceMultiplier);
            activePriceMultiplier = this.priceMultiplier;
            this.trySpend = trySpend ?? throw new ArgumentNullException(nameof(trySpend));
            this.show = show ?? throw new ArgumentNullException(nameof(show));
        }
        public static void Attach(ScenarioRuntime runtime, LovePlusLoverShopSession session)
        {
            Sessions.Remove(runtime);
            if (session != null) { Sessions.Add(runtime, session); session.BindProcess(runtime); }
        }
        public static bool TryGet(ScenarioRuntime runtime, out LovePlusLoverShopSession session) => Sessions.TryGetValue(runtime, out session);
        public void BindRegisteredWait(Func<LovePlusLoverShopSession, ScenarioAsyncTicket> createWait) =>
            createRegisteredWait = createWait ?? throw new ArgumentNullException(nameof(createWait));
        public bool OwnsProcess(ScenarioRuntime runtime) => !retired && runtime != null &&
            ReferenceEquals(processRuntime, runtime) &&
            runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted) &&
            TryGet(runtime, out var actual) && ReferenceEquals(actual, this);

        private void BindProcess(ScenarioRuntime runtime)
        {
            if (retired) throw new ObjectDisposedException(nameof(LovePlusLoverShopSession));
            if (ReferenceEquals(processRuntime, runtime)) return;
            RetireProcess(processRuntime);
            processRuntime = runtime;
            runtime.ExecutionCompleted += (_, steps) => RetireProcess(runtime);
            runtime.ExecutionFaulted += error => RetireProcess(runtime);
        }
        private void RetireProcess(ScenarioRuntime runtime)
        {
            if (!ReferenceEquals(processRuntime, runtime)) return;
            //Keep the last binding identity for the established same-VM
            //query/restart API. Status rejects retired executions; rebinding
            //to another VM still prevents the old VM from reading its owner.
            IsPending = selectionActive = resultPublished = false;
            Ticket = null;
            pendingCategory = pendingItem = 0;
            selectionKvs = null;
            selectionProcess = null;
        }
        public void Retire() { RetireProcess(processRuntime); retired = true; }

        public bool PollCompletion()
        {
            if (retired || processRuntime == null ||
                processRuntime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted) return true;
            //Keep the existing portable latch: the original empty-child poll
            //returns busy after releasing908, even if a background still runs.
            if (resultPublished) return true;
            if (!selectionActive) return false;
            if (selectionKvs?.IsDisposed == true || !ReferenceEquals(selectionProcess,
                processRuntime.LoverScriptProcess ?? processRuntime.LoverDateStageContext?.Process))
            {
                RetireProcess(processRuntime);
                return true;
            }
            if (IsPending) return false;
            selectionKvs?.Publish(CategoryKey, pendingCategory);
            selectionKvs?.Publish(ItemKey, pendingItem);
            selectionActive = false;
            resultPublished = true;
            return true;
        }

        //3eb5cc applies the afternoon store promotion before DatePlay modifiers.
        public static float ResolvePriceMultiplier(int shop, int period, float dateMultiplier = 1f) =>
            Math.Abs((shop >= 16 && shop <= 20 && period == 4 ? .75f : 1f) * dateMultiplier);
        public int Price(int index) => (int)(Offers[index].Price * activePriceMultiplier);
        public bool IsOfferOwned(int index)
        {
            if (Offers == null || index < 0 || index >= Offers.Count) return false;
            var row = Offers[index];
            if (row.Category == 6) return row.ItemId >= 0 && row.ItemId < inventory.owned.Length && inventory.owned[row.ItemId];
            return stock != null && stock.TryIsOwned(row.Category, row.ItemId, out var owned) && owned;
        }
        public bool Purchase(int index)
        {
            if (!IsPending || index < 0 || index >= Offers.Count) return false;
            var row = Offers[index];
            if (row.Category == 6) inventory.Validate();
            else
            {
                if (stock == null) throw new NotSupportedException("This shop requires its original stock owner.");
                stock.ValidateAcquisition(row.Category,row.ItemId);
                if ((row.Category == 0 || row.Category == 1) && stock.TryIsOwned(row.Category, row.ItemId, out var owned) && owned)
                    return false;
            }
            if (!trySpend(Price(index))) return false;
            if (row.Category == 6) inventory.RecordPurchase(row.ItemId, date.Year, date.Month, date.Day);
            else stock.Acquire(row.Category,row.ItemId,date);
            CompleteSelection((uint)row.Category, unchecked((uint)row.ItemId));
            return true;
        }
        private void CompleteSelection(uint category, uint item)
        {
            pendingCategory = category; pendingItem = item;
            IsPending = false;
            Ticket = null;
            if (createRegisteredWait == null) PollCompletion();
        }
        public void Cancel() { if (IsPending) CompleteSelection(0, uint.MaxValue); }

        private ScenarioCommandResult Start(NativeCommandContext context)
        {
            BindProcess(context.Runtime);
            var arity = (uint)context.Arguments.Count;
            if (context.Arguments.Count > 0)
            {
                var shop = (int)(context.RequireLastArgument() & 255);
                if (!LovePlusLoverShopCatalog.IsExclusiveCategory(shop, 6) && stock == null)
                    throw new InvalidOperationException("This shop needs its original non-gift inventory owner.");
                ShopIndex = shop;
                selectionProcess = context.Runtime.LoverScriptProcess ?? context.Runtime.LoverDateStageContext?.Process;
                selectionKvs = LovePlusProcessKvsCommands.ForProcess(context.Runtime);
                selectionKvs?.Register(CategoryKey);
                selectionKvs?.Register(ItemKey);
                selectionKvs?.Publish(CategoryKey, 0);
                selectionKvs?.Publish(ItemKey, uint.MaxValue);
                activePriceMultiplier = ResolvePriceMultiplier(shop,LovePlusLoverShopCatalog.TimeBand(date.Hour),priceMultiplier);
                Offers = LovePlusLoverShopCatalog.BuildOffers(shop, date, girl, skillForShop(shop), access,
                    inventory, stock == null ? (Func<int,bool>)null : item => stock.IsOwned(2,item), context.GameState.NextRandom);
                selectionActive = true; resultPublished = false;
                IsPending = true;
                RequestGeneration = unchecked(RequestGeneration + 1);
                Ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-item-shop");
                var result = ScenarioCommandResult.Suspended(Ticket, arity, preserveNativeReturnValue: true);
                show(this);
                if (createRegisteredWait == null) return result;
            }
            if (createRegisteredWait == null) return ScenarioCommandResult.Completed(arity);
            context.CompleteAfterAsyncRegistration = () =>
            {
                var wait = createRegisteredWait(this);
                return wait == null ? ScenarioCommandResult.CompletedNativeWait(arity) :
                    ScenarioCommandResult.Suspended(wait, arity, preserveNativeReturnValue: true);
            };
            return ScenarioCommandResult.Completed(arity);
        }

        internal static void RegisterQueries(NativeCommandRegistry registry)
        {
            foreach (var id in new uint[] { 891, 892, 909, 910 })
                registry.Register(id, ExecuteQuery, replace: true);
        }

        public static void Register(NativeCommandRegistry registry)
        {
            RegisterQueries(registry);
            registry.Register(908, context =>
            {
                if (!TryGet(context.Runtime, out var session) || !session.OwnsProcess(context.Runtime))
                    throw new InvalidOperationException("Item shop requires its current transactional Process.");
                return session.Start(context);
            }, replace: true);
        }

        private static ScenarioCommandResult ExecuteQuery(NativeCommandContext context)
        {
            var runtime = context.Runtime;
            var id = context.Operation.function_id;
            var argc = (uint)context.Arguments.Count;
            if (argc == 0 && id is (891 or 892)) return ScenarioCommandResult.Completed();

            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            TryGet(runtime, out var session);
            if (session != null && !session.OwnsProcess(runtime))
                throw new InvalidOperationException("Shop query belongs to a retired or replaced Process.");
            if (process != null && process.Replay != 0) return ScenarioCommandResult.Completed(argc);
            if (process == null && session == null)
            {
                if (id is 891 or 892) throw new InvalidOperationException("Shop capacity requires its actual Process.");
                return ScenarioCommandResult.Completed(id == 910 ? uint.MaxValue : 0u);
            }

            if (id is 909 or 910)
            {
                var kvs = LovePlusProcessKvsCommands.ForProcess(runtime);
                var key = id == 909 ? CategoryKey : ItemKey;
                var value = kvs?.Read(key) ?? 0;
                kvs?.Remove(key);
                return ScenarioCommandResult.Completed(value);
            }

            var shop = unchecked((byte)context.RequireLastArgument());
            var category = id == 892 ? (LovePlusLoverShopCatalog.IsExclusiveCategory(shop, 6) ? 6 : -1) :
                LovePlusLoverShopCatalog.IsExclusiveCategory(shop, 1) ? 1 :
                LovePlusLoverShopCatalog.IsExclusiveCategory(shop, 0) ? 0 : -1;
            if (category < 0) return ScenarioCommandResult.Completed(id == 891 ? 10u : 0u);

            var inventory = session?.inventory;
            var stock = session?.stock;
            if (LovePlusGiftInventoryCommands.TryGetBoundInputs(runtime, out var input))
            {
                input.Validate?.Invoke();
                var master = input.ItemMasterPresent ?? throw MissingItemMaster();
                if (!master)
                {
                    if (id == 891) throw MissingItemMaster();
                    return ScenarioCommandResult.Completed();
                }
                var hasChild = input.CategoryPresent?.Invoke(category) ?? throw MissingItemMaster();
                if (!hasChild) return ScenarioCommandResult.Completed();
                inventory = session?.inventory ?? input.Inventory;
                stock = session?.stock ?? new LovePlusLoverSharedStock(context.GameState, inventory);
            }
            if (category == 6)
                return ScenarioCommandResult.Completed((inventory ?? throw MissingItemMaster()).CountOwned() >= 30 ? 1u : 0u);
            return ScenarioCommandResult.Completed((uint)(LovePlusLoverSharedStock.Capacity(category) -
                (stock ?? throw MissingItemMaster()).CountOwned(category)));
        }

        private static NotSupportedException MissingItemMaster() =>
            new NotSupportedException("Shop capacity requires its actual ItemMaster and category observation.");
    }
}
