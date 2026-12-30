using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    //ScriptProcess+140 ShopSequence task7e in food mode1. Keep its result for
    //the lifetime of the process; release on stage/process disposal, never save
    //the temporary KVS hash into the persistent game's native-value bank.
    public sealed class LovePlusLoverFoodMenuSession : IDisposable
    {
        public const uint ResultHash = 0x8bd11494;
        private readonly LovePlusLoverWallet wallet;
        private readonly LovePlusLoverCouponInventory coupons;
        private readonly Func<uint, int> readGlobalDateSkill;
        private readonly Action<LovePlusLoverFoodMenuSession> show;
        private DateTime processClock;
        private bool disposed;
        private ScenarioRuntime processRuntime;
        private bool registeredCompletion, selectionActive;
        private int? pendingFood;
        private LovePlusProcessKvs processKvs;
        private bool processKvsBound;
        private bool dateEditFoodMode;
        public void EnableDateEditFoodMode() => dateEditFoodMode = true;
        public void BindProcessKvs(LovePlusProcessKvs kvs)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFoodMenuSession));
            if (ReferenceEquals(processKvs, kvs) && processKvsBound) return;
            if (processKvsBound && (PendingTicket != null || selectionActive))
                throw new InvalidOperationException("A pending ShopSequence cannot move to another process KVS.");
            processKvs = kvs; processKvsBound = true;
        }
        public ScenarioAsyncTicket PendingTicket { get; private set; }
        public uint ResumeValue { get; private set; }
        public IReadOnlyList<int> Candidates { get; private set; } = Array.AsReadOnly(Array.Empty<int>());
        public int Category { get; private set; }
        public uint Menu { get; private set; }
        public float Multiplier { get; private set; } = 1;
        public int SelectedFood { get; private set; }
        public int Balance => wallet != null ? wallet.balance :
            throw new InvalidOperationException("Original Player wallet is unavailable in this save.");
        public LovePlusLoverFoodMenuSession(ScenarioGameState game, LovePlusLoverWallet wallet,
            DateTime processClock, Func<uint, int> readGlobalDateSkill, Action<LovePlusLoverFoodMenuSession> show)
        {
            coupons = new LovePlusLoverCouponInventory(game);
            this.wallet = wallet;
            wallet?.Validate();
            this.processClock = processClock;
            this.readGlobalDateSkill = readGlobalDateSkill;
            this.show = show ?? throw new ArgumentNullException(nameof(show));
        }
        public LovePlusLoverFoodMenuSession(ScenarioGameState game, LovePlusLoverWallet wallet,
            LovePlusLoverDateStageRules.Clock clock, Func<uint, int> readGlobalDateSkill,
            Action<LovePlusLoverFoodMenuSession> show)
            : this(game, wallet, ToDateTime(clock), readGlobalDateSkill, show) { }
        public void SetProcessClock(LovePlusLoverDateStageRules.Clock clock) => SetProcessClock(ToDateTime(clock));
        private static DateTime ToDateTime(LovePlusLoverDateStageRules.Clock clock) =>
            new DateTime(checked((int)clock.year), clock.month, clock.day, clock.hour, clock.minute, clock.second, clock.millisecond);
        public void SetProcessClock(DateTime clock)
        {
            if (PendingTicket != null) throw new InvalidOperationException("Cannot change an open food menu's clock.");
            processClock = clock;
        }
        public void Begin(int rawBackground, uint menu)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverFoodMenuSession));
            if (PendingTicket != null) throw new InvalidOperationException("Original food task is already open.");
            selectionActive = true;
            pendingFood = null;
            //3f46e4 only marks an existing result slot; native564 is its
            //registration producer. A menu cannot create a missing KVS key.
            if (processKvs?.ContainsKey(ResultHash) == true) processKvs.Register(ResultHash);
            Category = LovePlusMapBackgroundRules.MainMap(unchecked((uint)rawBackground));
            Menu = menu;
            Multiplier = readGlobalDateSkill == null ? 1f : readGlobalDateSkill(21) != 0 ? 1.5f : readGlobalDateSkill(22) != 0 ? .75f : 1f;
            if (coupons.HasDiscount(Category, processClock)) Multiplier *= .5f;
            if (dateEditFoodMode)
            {
                if (Category == -1 || !LovePlusLoverFoodMenuCatalog.CanOpen(Category))
                    Category = 11;
                Multiplier = 0f;
            }
            //4cb7f0 returns state8 before constructing the UI for these inputs.
            if (Category == -1 || menu == 0 || !LovePlusLoverFoodMenuCatalog.CanOpen(Category))
            {
                if (registeredCompletion || processKvsBound) pendingFood = 0; else SelectedFood = 0;
                Candidates = Array.AsReadOnly(Array.Empty<int>());
                return;
            }
            Candidates = LovePlusLoverFoodMenuCatalog.Foods(menu, processClock.Month);
            PendingTicket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "lover-food-menu");
            show(this);
        }
        public int Price(int food) => (int)(LovePlusLoverFoodMenuCatalog.BasePrice(food) * Multiplier);
        public bool CanPurchase(int food) => PendingTicket != null && Candidates.Contains(food) && Balance >= Price(food);
        public bool CanCancel => PendingTicket != null;
        public bool TryCancel(ScenarioAsyncTicket ticket)
        {
            if (disposed || processKvs?.IsDisposed == true || ticket == null || !ReferenceEquals(ticket, PendingTicket)) return false;
            if (registeredCompletion || processKvsBound) pendingFood = 0; else SelectedFood = 0;
            PendingTicket = null;
            return true;
        }
        public bool TryComplete(ScenarioAsyncTicket ticket, int food)
        {
            if (disposed || processKvs?.IsDisposed == true || ticket == null || !ReferenceEquals(ticket, PendingTicket) || !CanPurchase(food)) return false;
            if (!wallet.TrySpend(Price(food))) return false;
            //4cb318 charges at confirmation, while3ec80c publishes the
            //Process KVS only when its retained816 reaches stage7/8.
            if (registeredCompletion || processKvsBound) pendingFood = food; else SelectedFood = food;
            PendingTicket = null;
            return true;
        }
        public bool OwnsProcess(ScenarioRuntime runtime) => !disposed && runtime != null &&
            ReferenceEquals(processRuntime, runtime) &&
            runtime.Status is not (ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted);
        public bool PollCompletion()
        {
            if (disposed || processKvs?.IsDisposed == true || !selectionActive) return true;
            if (PendingTicket != null) return false;
            if (registeredCompletion || processKvsBound) SelectedFood = pendingFood ?? 0;
            processKvs?.Publish(ResultHash, unchecked((uint)SelectedFood));
            pendingFood = null;
            selectionActive = false;
            return true;
        }
        private void BindProcess(ScenarioRuntime runtime)
        {
            if (ReferenceEquals(processRuntime, runtime)) return;
            RetireProcess(processRuntime);
            processRuntime = runtime;
            runtime.ExecutionCompleted += (_, steps) => RetireProcess(runtime);
            runtime.ExecutionFaulted += error => RetireProcess(runtime);
        }
        private void RetireProcess(ScenarioRuntime runtime)
        {
            if (!ReferenceEquals(processRuntime, runtime)) return;
            processRuntime = null;
            PendingTicket = null;
            pendingFood = null;
            selectionActive = false;
        }
        public void ClearProcessResult() { SelectedFood = 0; }
        public void Configure(NativeCommandRegistry commands,
            Func<LovePlusLoverFoodMenuSession, ScenarioAsyncTicket> createRegisteredWait = null)
        {
            commands.Register(816, c =>
            {
                BindProcess(c.Runtime);
                registeredCompletion = createRegisteredWait != null;
                ResumeValue = (uint)c.Arguments.Count;
                if (c.Arguments.Count == 2)
                    Begin(unchecked((short)c.RequireLastArgument()), c.RequireArgument(0));
                else if (createRegisteredWait == null) return ScenarioCommandResult.Completed(ResumeValue);
                if (createRegisteredWait != null)
                {
                    c.CompleteAfterAsyncRegistration = () =>
                    {
                        var ticket = createRegisteredWait(this);
                        return ticket == null ? ScenarioCommandResult.CompletedNativeWait(ResumeValue) :
                            ScenarioCommandResult.Suspended(ticket, ResumeValue, preserveNativeReturnValue: true);
                    };
                    return ScenarioCommandResult.Completed(ResumeValue);
                }
                if (processKvsBound && PendingTicket == null) PollCompletion();
                // 3ec80c polls native816 itself until task7e reaches state7/8.
                // Real t970 reads563 immediately afterward, without native1.
                return PendingTicket == null ? ScenarioCommandResult.Completed(ResumeValue) :
                    ScenarioCommandResult.Suspended(PendingTicket, ResumeValue);
            }, replace: true);
            commands.TryGetHandler(563, out var previousGet);
            commands.Register(563, c =>
            {
                if (processKvsBound) return LovePlusProcessKvsCommands.ExecuteGet(c);
                if (c.Arguments.Count == 1 && c.RequireLastArgument() == ResultHash)
                    return ScenarioCommandResult.Completed(unchecked((uint)SelectedFood));
                if (previousGet == null) throw new InvalidOperationException("KVS command has no underlying process handler.");
                return previousGet(c);
            }, replace: true);
        }
        public void Dispose() { disposed = true; RetireProcess(processRuntime); }
    }
}
