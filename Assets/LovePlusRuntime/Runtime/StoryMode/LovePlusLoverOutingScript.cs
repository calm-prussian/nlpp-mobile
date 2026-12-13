using System;

namespace LovePlus.Scenario
{
    /// <summary>Transient RTM outing ScriptProcess. Persistent owners are the
    /// current scheduled-event transaction, never a Skip-session clone.</summary>
    public sealed class LovePlusLoverOutingScript : IDisposable
    {
        private bool disposed;
        public LovePlusLoverShopSession Shop { get; private set; }
        public LovePlusLoverScriptProcessState Process { get; private set; }
        public LovePlusSkipLocationChoice Location { get; private set; }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusProgressionState progression, LovePlusStoryModeState story,
            DateTime clock, Action<LovePlusLoverShopSession> showShop)
        {
            var lover = progression.LoverMode;
            var plan = story.LoverCurrentDay?.Plan;
            if (!lover.IsActive || plan == null || plan.ActiveSlot >= 4 ||
                LovePlusLoverOutingMap.Find(plan.Record(plan.ActiveSlot).Action) == null)
                throw new InvalidOperationException("RTM outing requires its actual active plan tuple.");
            ConfigureCore(commands, runtime, progression, story, clock, showShop,
                LovePlusLoverHomeActionGrade.ReadAtClock(clock, story.LoverCurrentDay, null));
        }

        public void ConfigureDeferred(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDeferredEventSession activity, Action<LovePlusLoverShopSession> showShop)
        {
            if (commands == null || runtime == null || activity == null || activity.IsComplete || activity.IsPublished ||
                activity.ActionCategory != 2 || !ReferenceEquals(runtime.GameState, activity.State) ||
                runtime.LoverScriptProcess?.Replay != 0 || activity.Story.LoverCurrentDay?.HasClockOwner != true)
                throw new InvalidOperationException("Deferred outing requires its actual private ordinary activity.");
            //Historical Type7 reads the retained Home map and Diary category /
            //grade. It must not borrow today's Plan or reconstruct an old tuple.
            var collected = new NativeCommandRegistry();
            ConfigureCore(collected, runtime, activity.Progression, activity.Story, activity.Clock, showShop,
                activity.ActionGrade);
            collected.CopyHandlersTo(commands, c =>
            {
                if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverOutingScript));
                if (activity.IsComplete || activity.IsPublished || !ReferenceEquals(c.Runtime, runtime) ||
                    !ReferenceEquals(c.GameState, activity.State))
                    throw new InvalidOperationException("Deferred outing command belongs to a retired activity.");
            });
        }

        private void ConfigureCore(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusProgressionState progression, LovePlusStoryModeState story,
            DateTime clock, Action<LovePlusLoverShopSession> showShop, byte? grade)
        {
            if (disposed || Shop != null) throw new InvalidOperationException("Outing services belong to one live activity.");
            var lover = progression.LoverMode;
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, grade);
            var state = runtime.GameState;
            var date = new LovePlusOriginalCalendarDate(clock.Year, clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id);
            var visit = new LovePlusFriendSpotVisitContext(date, grade: grade ?? 5, extra: true,
                lover: lover, nativeDateContextPresent: false);
            if (runtime.LoverScriptProcess?.HasInteractionOwner == true)
                LovePlusLoverQuizContext.ConfigureScheduled(commands, runtime, lover, visit, progression.ProfileConfessionDate, progression.Relationship);
            else
                LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit, progression.ProfileConfessionDate, sharedMapPresent: true, friendRelationships: progression.Relationship);
            new LovePlusLoverRelationshipReadContext(lover, progression.Relationship).Configure(commands);
            LovePlusLoverShopSession.Register(commands);
            Shop = new LovePlusLoverShopSession(lover.Inventory, clock, lover.GirlId,
                shop => LovePlusFriendSpotHistory.ReadLevel(state, ShopSpot(shop)),
                state.ReadU8Flag(0x0400081e), 1f, lover.Wallet.TrySpend, showShop,
                new LovePlusLoverSharedStock(state, lover.Inventory));
            LovePlusLoverShopSession.Attach(runtime, Shop);
            LovePlusLoverItemSession.Register(commands);
            LovePlusLoverItemSession.AttachForDate(runtime, lover.Inventory, LovePlusLoverDateStageRules.Clock.FromDateTime(clock));
            LovePlusLoverFoodSession.Register(commands);
            var food = new LovePlusLoverFoodSession(clock, story.LoverCurrentDay.ElapsedDays, () => runtime.ScriptBackground);
            food.BindCookingOwners(() => (uint)lover.GirlId, lover.Inventory);
            LovePlusLoverFoodSession.Attach(runtime, food);
            runtime.BindScriptInputs(clock, story.Profile);
            runtime.ScriptWeather = state.NativeWeather.weather;
            runtime.LoverHistoryGirl = lover.GirlId;
            runtime.LoverHistoryDate = clock;
            runtime.QuestCompletionDate = clock;
            //The scheduled interaction has already installed this scene's
            //guarded process. Replacing it disconnects interrupt/resource waits.
            Process = runtime.LoverScriptProcess;
            if (Process == null)
            {
                Process = new LovePlusLoverScriptProcessState(contextClockMode: 1);
                Process.Configure(commands);
                runtime.LoverScriptProcess = Process;
            }
            LovePlusFriendSpotVisitCommands.BindMapHost(runtime, state, Process.Replay,
                clock, grade, (Process.ContextClockMode ?? 1) != 0, false, () =>
                {
                    if (disposed)
                        throw new ObjectDisposedException(nameof(LovePlusLoverOutingScript));
                });
            // Native321 retains the selected location on this Process.
            Location = new LovePlusSkipLocationChoice();
            Location.ConfigureLocation(commands, clock, () => runtime.ScriptBackground);
            LovePlusLoverDateSpotLevel.Configure(commands);
            new LovePlusLoverCouponInventory(state).ConfigureOutingCommands(commands, () => clock);
            void ValidateSharedOwners()
            {
                if (disposed || !ReferenceEquals(runtime.GameState, state) || !ReferenceEquals(runtime.LoverScriptProcess, Process))
                    throw new InvalidOperationException("Outing shared commands belong to a retired activity.");
            }
            LovePlusLoverRtcEventCommands.BindHistory(runtime, ValidateSharedOwners);
            LovePlusSharedFlagProcessOwners.BindProgression(runtime, progression, 0, Process.Replay, ValidateSharedOwners);
            LovePlusFoodProgressionCommands.BindProcess(runtime, () =>
            {
                if (disposed || !ReferenceEquals(runtime.GameState, state) || !ReferenceEquals(runtime.LoverScriptProcess, Process))
                    throw new InvalidOperationException("Outing cooking commands belong to a retired activity.");
            });
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = 0, Lover = lover, Friends = progression.Relationship,
                PlayerState = state, PlayerAxes = progression.FriendMode.MailCallbacks,
                Validate = () =>
                {
                    if (disposed || !ReferenceEquals(runtime.GameState, state) || !ReferenceEquals(runtime.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Outing relationship parameters belong to a retired activity.");
                }
            });
            var process = Process;
            LovePlusGiftInventoryCommands.Configure(commands, runtime,
                LovePlusGiftInventoryCommands.ForProcess(runtime, progression, Process.Replay, 0, 1, () =>
                {
                    if (disposed || !ReferenceEquals(runtime.LoverScriptProcess, process))
                        throw new InvalidOperationException("The outing gift Process has retired.");
                }));
            foreach (var id in new uint[] { 56, 128, 129, 130, 1018 })
            {
                var native = id;
                commands.Register(native, c =>
                {
                    if (disposed || !ReferenceEquals(c.Runtime, runtime) ||
                        !ReferenceEquals(runtime.LoverScriptProcess, process))
                        throw new InvalidOperationException("The outing environment Process has retired.");
                    return LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, native);
                }, replace: true);
            }
        }
        private static int ShopSpot(int shop) => shop == 0 ? 10 : shop <= 2 ? 9 : shop <= 6 ? 602 :
            shop == 7 ? 104 : shop == 8 ? 105 : shop <= 15 ? 302 : 1;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Shop?.Retire();
            //Process belongs to the scene interaction owner, not this adapter.
        }
    }
}
