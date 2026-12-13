using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>FoodDrawProcess 25e274/25ecec/25e738, with explicit resource and model completion.</summary>
    public sealed partial class LovePlusLoverFoodManagerState : IDisposable
    {
        public const uint InitializedHash = 0xb6fa3d11, FoodsetHash = 0x5135b61b;
        private static readonly uint[] ProcessKeys = { InitializedHash, 0xb13d7c9b, FoodsetHash, 0x138e5521, 0x08abcef8, 0x846c2350, 0x4ec036ab };
        private static readonly uint[] ProcessKeysWithoutMenuOwner = ProcessKeys.Concat(new[] { LovePlusLoverFoodMenuSession.ResultHash }).ToArray();
        private LovePlusProcessKvs processKvs = new LovePlusProcessKvs();
        private bool processKvsBound;
        //Failure messages are not registered ScriptProcess result keys.
        private readonly Dictionary<uint, uint> messages = new Dictionary<uint, uint>();
        public void BindProcessKvs(LovePlusProcessKvs kvs)
        {
            CheckAlive();
            if (ReferenceEquals(processKvs, kvs)) return;
            if (processKvsBound && PendingTicket != null)
                throw new InvalidOperationException("A pending FoodDraw request cannot move to another process KVS.");
            if (!processKvsBound && kvs != null)
                foreach (var pair in processKvs)
                    if (!kvs.ContainsKey(pair.Key))
                    {
                        kvs.Register(pair.Key);
                        if (processKvs.TryReadPending(pair.Key, out var pending) && !pending) kvs.Publish(pair.Key, pair.Value);
                    }
            processKvs = kvs; processKvsBound = true;
        }
        public bool TryReadProcessPending(uint hash, out bool pending)
        { pending = false; return OwnedProcessKeys.Contains(hash) && processKvs != null && processKvs.TryReadPending(hash, out pending); }
        private void PublishProcessValue(uint hash, uint value)
        { processKvs?.Publish(hash, value); }
        private bool HasProcessKey(uint hash) => processKvs?.ContainsKey(hash) == true;
        private void MarkProcessPending(uint hash) { if (HasProcessKey(hash)) processKvs.Register(hash); }
        //Date/Travel delegate the eighth key to their actual ShopSequence.
        //A process without that owner must still register its native pending key.
        private readonly bool includeMenuResultKey;
        private IEnumerable<uint> OwnedProcessKeys => processKvsBound || includeMenuResultKey
            ? ProcessKeysWithoutMenuOwner : ProcessKeys;
        private readonly LovePlusLoverItemInventory inventory;
        private readonly Action<LovePlusLoverFoodManagerState> loadInitial, showFoodset;
        private readonly Action clearMenuResult;
        private readonly LovePlusLoverRecipeMenuBank recipeMenuBank;
        private readonly bool ownsRecipeMenuBank;
        private bool disposed;
        private uint girl;
        internal uint ComponentPlayerGirl { get; }
        public bool HasFoodOwner => !disposed && !recipeMenuBank.IsRetired;
        public byte State { get; private set; }
        public uint MenuSelector { get { CheckAlive(); return recipeMenuBank.ReadSelector(this); } }
        public uint Foodset { get; private set; }
        public uint Effect { get; private set; }
        public ScenarioAsyncTicket PendingTicket { get; private set; }
        public uint ResumeValue { get; private set; }
        private Func<LovePlusLoverFoodManagerState, ScenarioAsyncTicket> createLoadWait;

        public void BindRegisteredLoadWait(Func<LovePlusLoverFoodManagerState, ScenarioAsyncTicket> createWait)
        {
            createLoadWait = createWait ?? throw new ArgumentNullException(nameof(createWait));
        }

        private ScenarioCommandResult WaitForLoad(NativeCommandContext context)
        {
            if (createLoadWait == null)
                return PendingTicket == null ? ScenarioCommandResult.Completed(ResumeValue) :
                    ScenarioCommandResult.Suspended(PendingTicket, ResumeValue);

            context.CompleteAfterAsyncRegistration = () =>
            {
                var ticket = createLoadWait(this);
                return ticket == null ? ScenarioCommandResult.CompletedNativeWait(ResumeValue) :
                    ScenarioCommandResult.Suspended(ticket, ResumeValue, preserveNativeReturnValue: true);
            };
            return ScenarioCommandResult.Completed(ResumeValue);
        }
        public IReadOnlyList<LovePlusLoverFoodManagerData.Dish> Dishes { get; private set; } = Array.AsReadOnly(Array.Empty<LovePlusLoverFoodManagerData.Dish>());
        public IReadOnlyList<uint> InitialResources => LovePlusLoverFoodManagerData.InitialResources;
        public int VisibleCount => Dishes.Count(d => d.IsVisible);
        public event Action PortionsChanged;
        public event Action Released;

        public LovePlusLoverFoodManagerState(LovePlusLoverItemInventory inventory, uint currentGirl,
            Action<LovePlusLoverFoodManagerState> loadInitial, Action<LovePlusLoverFoodManagerState> showFoodset,
            Action clearMenuResult, bool includeMenuResultKey = false, LovePlusLoverRecipeMenuBank recipeMenuBank = null)
        {
            if (currentGirl > 2) throw new ArgumentOutOfRangeException(nameof(currentGirl));
            this.inventory = inventory;
            this.includeMenuResultKey = includeMenuResultKey;
            girl = currentGirl;
            ComponentPlayerGirl = currentGirl;
            this.loadInitial = loadInitial ?? throw new ArgumentNullException(nameof(loadInitial));
            this.showFoodset = showFoodset ?? throw new ArgumentNullException(nameof(showFoodset));
            this.clearMenuResult = clearMenuResult ?? throw new ArgumentNullException(nameof(clearMenuResult));
            ownsRecipeMenuBank = recipeMenuBank == null;
            this.recipeMenuBank = recipeMenuBank ?? new LovePlusLoverRecipeMenuBank(0);
            this.recipeMenuBank.Acquire(this);
        }
        public void BeginInitialize(uint? selectedGirl = null)
        {
            CheckAlive();
            ReleaseTemporaryFood();
            if (selectedGirl.HasValue) girl = selectedGirl.Value;
            foreach (var key in OwnedProcessKeys)
                processKvs?.Register(key);
            Dishes = Array.AsReadOnly(Array.Empty<LovePlusLoverFoodManagerData.Dish>());
            ResetFoodsetPresence();
            //25ecec message28 binds process;25e738 states1/2 request resource load.
            FoodsetPresentationReady = false;
            State = 3;
            PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-food-initialize");
            loadInitial(this);
        }
        public bool CompleteInitialLoad(ScenarioAsyncTicket ticket)
        {
            if (!Matches(ticket) || State != 3) return false;
            PublishProcessValue(InitializedHash, 1);
            State = 4;
            PendingTicket = null;
            return true;
        }
        public void BeginFoodset(uint foodset, uint effect = 1)
        {
            ValidateFoodsetRequest(foodset);
            // Mark pending without overwriting the last completed KVS value.
            MarkProcessPending(FoodsetHash);
            //25ecec2d publishes the original failure and does not finish this KVS request.
            if (State == 4) Effect = effect;
            if (State != 4 || unchecked((int)foodset) > 629)
            { messages[0x5fb9cab4] = 0x2d; return; }
            var dishes = LovePlusLoverFoodManagerData.Create(foodset, girl, inventory);
            PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-foodset");
            ReleaseTemporaryFood();
            ResetFoodsetTransform();
            Foodset = foodset;
            Dishes = dishes;
            State = 6; //266038 and2678e8 data/resource request, before actual726614/267414.
            showFoodset(this);
        }
        internal void ValidateFoodsetRequest(uint foodset)
        {
            CheckAlive();
            if (State == 4 && unchecked((int)foodset) <= 629 && girl > 2)
                throw new NotSupportedException("Original food model selection with this raw Player girl has not been restored.");
            if (State == 4 && PendingTicket != null && !ReferenceEquals(PendingTicket, temporaryTicket))
                throw new InvalidOperationException("The original food resource request is still pending.");
        }
        public bool CompleteFoodsetPresentation(ScenarioAsyncTicket ticket)
        {
            if (!Matches(ticket) || State != 6) return false;
            var tableY = TableOffsetY; //Unknown inherited globals must not publish a made-up readiness/zero height.
            if (!PrepareFoodsetPresentationCompletion(ticket)) return false;
            if (!ObserveFoodsetModelCreated(ticket)) return false;
            foreach (var dish in Dishes) dish.PresentationReady = true;
            //25e738 states8/9: renderer exists; reset consumed portions; publish readiness.
            foreach (var dish in Dishes) dish.Consumed = 0;
            FoodsetPresentationReady = true;
            //25e738 state8 reapplies the retained Scene83 offset after loading.
            SetFoodsetTableY(tableY);
            PublishProcessValue(FoodsetHash, 1);
            PendingTicket = null;
            State = 4;
            return true;
        }
        public uint ReadDish(uint visibleIndex, uint field)
        {
            var dish = VisibleDish(visibleIndex);
            if (dish == null) return 0;
            if (field >= 3) throw new ArgumentOutOfRangeException(nameof(field), "Original supported dish metadata has three words.");
            return dish.Metadata[(int)field];
        }
        public void Consume(uint visibleIndex, uint amount)
        {
            CheckAlive();
            //25ecec packs both words to16bits;ffff index is separate overall model node path.
            visibleIndex &= 0xffff;
            amount &= 0xffff;
            if (visibleIndex == 0xffff)
                { ConsumeTemporaryFood(amount); return; }
            var dish = VisibleDish(visibleIndex);
            //2677c4/266a14 require the logical food-part collection and nodes,
            //not the later overall resource-ready publication or a GPU frame.
            if (dish == null || dish.Parts == null || dish.Nodes.Count == 0) return;
            dish.Consumed = EvaluatePortion(dish.Nodes.Count, dish.Consumed, amount, true);
            PortionsChanged?.Invoke();
        }
        public static int EvaluatePortion(int count, int initial, uint amount, bool presentationReady)
        {
            if (count <= 0 || !presentationReady) return initial;
            amount &= 0xffff;
            return amount == 0xffff ? 0 : Math.Min(count, Math.Max(0, initial + (int)amount));
        }
        public bool TryReadProcessValue(uint hash, out uint value)
        {
            if (messages.TryGetValue(hash, out value)) return true;
            if (OwnedProcessKeys.Contains(hash) && processKvs != null && processKvs.TryRead(hash, out value)) return true;
            return !processKvsBound && OwnedProcessKeys.Contains(hash);
        }
        public void Release() => ReleaseCore(true);
        //440120 sends model message2a only; root END is not native565's
        //eight-key unregistration. Subsequent processes retain those values.
        public void ReleaseProcessPresentation() => ReleaseCore(false);
        private void ReleaseCore(bool unregister)
        {
            CheckAlive();
            ReleaseTemporaryFood();
            if (unregister)
            {
                foreach (var key in OwnedProcessKeys) processKvs?.Remove(key);
                messages.Clear(); clearMenuResult();
            }
            ResetFoodsetPresence();
            PendingTicket = null; State = 1;
            Dishes = Array.AsReadOnly(Array.Empty<LovePlusLoverFoodManagerData.Dish>());
            Released?.Invoke();
        }
        public void Configure(NativeCommandRegistry commands, ScenarioRuntime recipeRuntime = null)
        {
            ValidateRecipeConfiguration(recipeRuntime);
            if (recipeRuntime != null) BindProcessKvs(recipeRuntime.ProcessKvs);
            ConfigureRecipeMenu(commands, recipeRuntime);
            LovePlusLoverFoodElementQueries.Configure(commands, () => HasFoodOwner, recipeRuntime);
            ConfigureTemporaryFood(commands);
            ConfigureFoodTransforms(commands);
            ConfigureRemainingPieces(commands);
            ConfigureFoodPartVisibility(commands);
            ConfigureSavedDishTransform(commands);
            ConfigureDishParent(commands);
            ConfigureBodyClone(commands);
            //Install the shared bodies last: no older component registration
            //may bypass the sealed VM/Process/configuration identity.
            LovePlusFoodDrawCommands.ConfigureManager(commands, this, recipeRuntime, recipeBindingGeneration);
            commands.TryGetHandler(563, out var previous);
            commands.Register(563, c =>
            {
                if (processKvsBound) return LovePlusProcessKvsCommands.ExecuteGet(c);
                if (c.Arguments.Count == 1 && TryReadProcessValue(c.RequireLastArgument(), out var value))
                    return ScenarioCommandResult.Completed(value);
                if (previous == null) throw new InvalidOperationException("Original process KVS fallback is unavailable.");
                return previous(c);
            }, replace: true);
        }
        private LovePlusLoverFoodManagerData.Dish VisibleDish(uint index) => Dishes.Where(d => d.IsVisible).Skip(index > int.MaxValue ? int.MaxValue : (int)index).FirstOrDefault();
        internal long CommandBindingGeneration => recipeBindingGeneration;
        internal LovePlusProcessKvs CommandProcessKvs => processKvs;
        internal void ValidateCommandGeneration(long generation)
        {
            CheckAlive();
            if (generation != recipeBindingGeneration)
                throw new InvalidOperationException("FoodDraw command belongs to a retired configuration.");
        }
        internal void PublishEatableCount()
        { CheckAlive(); PublishProcessValue(LovePlusFoodDrawCommands.EatableCountHash, (uint)VisibleCount); }
        internal void PublishEatableField(uint index, uint field)
        { CheckAlive(); PublishProcessValue(LovePlusFoodDrawCommands.EatableFieldHash, ReadDish(index, field)); }
        internal ScenarioCommandResult RequestLunchBox(NativeCommandContext context, uint packed, uint effect)
        {
            CheckAlive();
            ResumeValue = (uint)context.Arguments.Count;
            var oldTicket = PendingTicket;
            BeginLunchBox(packed, effect);
            if (ReferenceEquals(PendingTicket, oldTicket)) return ScenarioCommandResult.Completed(ResumeValue);
            return WaitForLoad(context);
        }
        private bool Matches(ScenarioAsyncTicket ticket) => !disposed && processKvs?.IsDisposed != true &&
            ticket != null && ReferenceEquals(ticket, PendingTicket);
        private void CheckAlive()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFoodManagerState));
            recipeMenuBank.RequireBorrower(this);
        }
        public void Dispose()
        {
            if (disposed) return;
            ResetFoodsetPresence();
            PendingTicket = null; disposed = true;
            try { ReleaseTemporaryFood(); Released?.Invoke(); }
            finally
            {
                recipeMenuBank.Release(this);
                if (ownsRecipeMenuBank) recipeMenuBank.Dispose();
                if (!processKvsBound) processKvs?.Dispose();
            }
        }
    }
}
