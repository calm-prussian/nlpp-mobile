using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Task52 owns an independent four-slot plan, weekday and ordinal.
    /// Shared game owners are transaction copies until return to RTM succeeds.</summary>
    public sealed class LovePlusSkipSession
    {
        private ScenarioRuntime runtime;
        private LovePlusLoverScheduleEvent current;
        private readonly LovePlusLoverScheduleEventResolver resolver;
        private readonly uint oldSkipMode;
        internal uint OriginalMode => oldSkipMode;
        private readonly Func<DateTime> hardwareClock;
        private LovePlusLoverDateSession activeDate;
        private LovePlusSkipPlanState activeDatePlan;
        public ScenarioGameState State { get; private set; }
        public LovePlusProgressionState Progression { get; private set; }
        public LovePlusStoryModeState Story { get; private set; }
        public LovePlusSkipPlanState Plan { get; }
        public LovePlusLoverAppointmentState Appointments { get; private set; } =
            new LovePlusLoverAppointmentState(usesSkipDraft: true);
        public DateTime EntryClock { get; private set; }
        //4c150c uses732bec to replace only the hour on the captured Home clock.
        //The terminal slot has native band6 (21:00).
        public DateTime ActionClock => new DateTime(EntryClock.Year, EntryClock.Month, EntryClock.Day,
            LovePlusLoverAppointmentTime.BandStartHours[Plan.CurrentSlot + 2], EntryClock.Minute,
            EntryClock.Second, EntryClock.Millisecond);
        public bool HasPendingScript => current != null && current.Token != 0;
        public ulong Token => current?.Token ?? 0;
        public bool ReturnCompleted { get; private set; }
        public LovePlusSkipMailHost Mail { get; }
        public bool IsAtHomeBoundary => !ReturnCompleted && current == null && runtime == null && activeDate == null;
        public void AdoptHomeState(LovePlusProgressionState progression, ScenarioGameState state, LovePlusStoryModeState story)
        {
            if (!IsAtHomeBoundary || !progression.IsAtEventBoundary || !progression.LoverMode.IsActive)
                throw new InvalidOperationException("Skip Home no longer owns an idle state.");
            Progression = progression; State = state; Story = story;
        }

        public void SetDebugClock(DateTime entryClock, int? weekday = null, int? slot = null)
        {
            if (!IsAtHomeBoundary)
                throw new InvalidOperationException("Skip clock debug edit requires an idle Skip Home boundary.");
            EntryClock = entryClock;
            if (weekday.HasValue || slot.HasValue)
            {
                var snap = Plan.Capture();
                if (weekday.HasValue) snap.weekday = checked((byte)Math.Max(0, Math.Min(6, weekday.Value)));
                if (slot.HasValue) snap.current_slot = checked((byte)Math.Max(0, Math.Min(3, slot.Value)));
                Plan.RestoreFrom(snap);
            }
        }
        public LovePlusLoverActionResult LastResult { get; private set; }
        public LovePlusLoverScriptProcessState ScriptProcess { get; private set; }

        public LovePlusNormalActionResult CreateCompletedActionEstimate()
        {
            if (!IsAtHomeBoundary || Plan.CurrentSlot == 0 || LastResult == null) return null;
            var category = Plan.Action(Plan.CurrentSlot - 1).Category;
            // Skip Estimate 4e4234 enters the shared display only for 200cd0's
            // ordinary categories. A reservation has no committed action result.
            if (!LovePlusNormalActionResult.HasLoverEstimate(category, LastResult.Grade)) return null;
            return LovePlusNormalActionResult.ForLover(category, LastResult);
        }

        public LovePlusLoverInvitationTransaction BeginDateInvitation(Func<DateTime, int, bool> calendar,
            Func<DateTime, bool> eveningParkOpen)
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null || Appointments.HasDate)
                throw new InvalidOperationException("Skip cannot open a new date invitation at this boundary.");
            return new LovePlusLoverInvitationTransaction(this, hardwareClock(), calendar, eveningParkOpen);
        }

        public LovePlusLoverCancellationTransaction BeginDateCancellation()
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null || !Appointments.HasDate)
                throw new InvalidOperationException("Skip cannot cancel a date at this boundary.");
            return new LovePlusLoverCancellationTransaction(this, hardwareClock());
        }

        internal void PublishTelephoneAppointments(LovePlusLoverAppointmentState appointments) => Appointments = appointments;

        public bool IsDateSlotLocked(int slot)
        {
            if (slot < Plan.CurrentSlot || slot >= 4 || !Appointments.HasDate) return false;
            var draft = Appointments.Draft;
            //5494e4 admits the slot on Sunday or with the native bit0 override.
            //54b930 then maps the actual draft hour to one of the four slots.
            return (Plan.Weekday == 0 || draft.IsGirlInvited) && draft.Date.HasValue &&
                LovePlusLoverTelephoneRules.TimeBandForHour(draft.Date.Value.Hour) - 2 == slot;
        }

        public LovePlusLoverDateEntryContext CaptureDateEntry()
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null || !IsDateSlotLocked(Plan.CurrentSlot))
                throw new InvalidOperationException("Skip DatePlay requires the current reserved slot.");
            return LovePlusLoverDateEntryContext.FromSkipDateTask(Appointments, Plan.Weekday);
        }

        public LovePlusLoverDateSession BeginReservedDate(LovePlusFriendConditionDatabase database,
            Func<int, DateTime, bool> specialSpot, LovePlusLoverRecipeMenuBank recipeMenuBank = null)
        {
            var entry = CaptureDateEntry();
            var staged = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(Progression, State, 0, storyMode: Story));
            var plan = LovePlusSkipPlanState.Restore(Plan.Capture());
            plan.BeginDate(staged.ScenarioState);
            activeDate = new LovePlusLoverDateSession(staged.ScenarioState, staged.Progression, staged.StoryMode.Profile,
                entry, database, LovePlusLoverDateMailRequests.FromGameState(staged.ScenarioState),
                specialSpot, recipeMenuBank);
            activeDatePlan = plan;
            Mail.SetDatePaused(true);
            activeDate.Progression.FriendMode.Communications.PendingMail.ClearForDate();
            return activeDate;
        }

        public LovePlusLoverDateSession.ReturnResult CompleteReservedDate(LovePlusLoverDateSession date, byte equipment)
        {
            if (date == null || !ReferenceEquals(date, activeDate) || activeDatePlan.CurrentSlot != Plan.CurrentSlot ||
                activeDatePlan.Weekday != Plan.Weekday)
                throw new InvalidOperationException("Skip DatePlay no longer owns the current slot.");
            var telephone = LovePlusLoverTelephoneManagerSession.For(State);
            var appointments = LovePlusLoverAppointmentState.Restore(Appointments.CaptureSnapshot(), usesSkipDraft: true);
            var result = date.CompleteSkipReturn(appointments, telephone.CaptureState(), equipment);
            activeDatePlan.CompleteSlot();
            State.RestoreSnapshot(date.State.CaptureSnapshot());
            Progression = date.Progression;
            Appointments = appointments;
            Plan.RestoreFrom(activeDatePlan.Capture());
            telephone.ApplyReturnedManager(result.Telephone);
            LastResult = null;
            activeDate = null; activeDatePlan = null;
            Mail.SetDatePaused(false);
            return result;
        }

        public void CancelReservedDate()
        {
            activeDate?.Dispose();
            activeDate = null; activeDatePlan = null;
            Mail.SetDatePaused(false);
        }

        public LovePlusSkipSession(LovePlusSaveDocument baseline, DateTime entryClock,
            LovePlusLoverScheduleEventResolver resolver, Func<DateTime> hardwareClock = null)
        {
            if (baseline == null) throw new ArgumentNullException(nameof(baseline));
            var restored = LovePlusSaveCodec.Restore(baseline);
            State = restored.ScenarioState; Progression = restored.Progression; Story = restored.StoryMode;
            var lover = Progression.LoverMode;
            if (lover?.IsActive != true || Story.LoverCurrentDay?.HasClockOwner != true ||
                !lover.Feeling.HasValue || !lover.Friendship.HasValue || !lover.CharacterType.HasValue)
                throw new NotSupportedException("Original Skip shared Lover/Clock owners are unavailable.");
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            EntryClock = DateTime.SpecifyKind(entryClock, DateTimeKind.Unspecified);
            this.hardwareClock = hardwareClock ?? (() => DateTime.Now);
            Plan = new LovePlusSkipPlanState((byte)EntryClock.DayOfWeek);
            oldSkipMode = State.ReadNativeValue(0x534b4950);
            State.WriteNativeValue(0x534b4950, 1);
            for (var slot = 0; slot < 4; slot++) Plan.Select(slot, LovePlusSkipPlanState.Categories(Plan.Weekday, slot)[0]);
            Mail = new LovePlusSkipMailHost(this);
        }

        public void BeginAction()
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null || Plan.IsDayComplete)
                throw new InvalidOperationException("Skip is not at an action boundary.");
            var slot = Plan.CurrentSlot;
            if (IsDateSlotLocked(slot))
                throw new NotSupportedException("Skip 约会需要专用的赴约流程。");
            //An outing must already contain the original map-selection tuple.
            LovePlusSkipActionResolver.SourceEffects(Plan.Action(slot));
            var rollback = State.CaptureSnapshot(); var plan = Plan.Capture();
            try
            {
                Plan.Begin(State);
                LovePlusSkipWeather.Apply(State, ActionClock, Story.LoverCurrentDay.ElapsedDays);
                var input = new LovePlusLoverDreamProgressionInput(Progression, ActionClock, Plan.Weekday,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: State, playerProfile: Story.Profile, weatherAvailable: true,
                    currentDay: Story.LoverCurrentDay, calendarEnabled: false)
                {
                    PreviousActionOwner = Plan.Capture().previous, AppointmentOwner = Appointments, NativeClockTime = EntryClock, IsFriendContext = false, IgnoreFixedStudySessionCapacity = false,
                    CurrentActionCategory = Plan.Action(slot).Category, CurrentActionLocation = LovePlusLoverActionLocation.Resolve(Plan.Action(slot)),
                    PreviousActionCategory = slot == 0 ? (byte)0 : Plan.Action(slot - 1).Category,
                    CurrentActionGrade = Plan.Grade(slot)
                };
                current = resolver.ResolveMain(ActionClock, new LovePlusLoverDreamConditionContext(State, input).Evaluate,
                    null, count => (int)State.NextRandom((uint)count), State.ReadBitFlag);
                Plan.RecordEvent(slot, current);
                if (current.Token == 0) CompleteActionCore();
            }
            catch
            {
                State.RestoreSnapshot(rollback); RestorePlan(plan); current = null; runtime = null;
                throw;
            }
        }

        public LovePlusLoverShopSession Shop { get; private set; }
        public LovePlusSkipLocationChoice LocationChoice { get; private set; }

        public void BindRuntime(NativeCommandRegistry commands, ScenarioRuntime vm,
            Action<LovePlusLoverShopSession> showShop = null, Action<ScenarioAsyncTicket> showElectronicsMenu = null)
        {
            if (!HasPendingScript || runtime != null || vm == null || !ReferenceEquals(vm.GameState, State))
                throw new InvalidOperationException("Skip requires its actual pending original script VM.");
            runtime = vm;
            var lover = Progression.LoverMode;
            var clock = ActionClock;
            var grade = (byte)Plan.Grade(Plan.CurrentSlot);
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, grade);
            var visit = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(clock.Year,
                clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id), grade: grade, mode: 0, lover: lover,
                nativeDateContextPresent: false);
            LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit, Progression.ProfileConfessionDate, sharedMapPresent: true, friendRelationships: Progression.Relationship);
            LovePlusLoverShopSession.Register(commands);
            Shop = new LovePlusLoverShopSession(lover.Inventory, clock, lover.GirlId,
                shop => LovePlusFriendSpotHistory.ReadLevel(State, shop == 0 ? 10 : shop <= 2 ? 9 : shop <= 6 ? 602 :
                    shop == 7 ? 104 : shop == 8 ? 105 : shop <= 15 ? 302 : 1),
                State.ReadU8Flag(0x0400081e), 1f, lover.Wallet.TrySpend,
                showShop ?? (_ => throw new InvalidOperationException("Skip shop needs its actual player interface.")),
                new LovePlusLoverSharedStock(State,lover.Inventory));
            LovePlusLoverShopSession.Attach(runtime, Shop);
            LovePlusLoverItemSession.Register(commands);
            LovePlusLoverItemSession.AttachForDate(runtime, lover.Inventory, LovePlusLoverDateStageRules.Clock.FromDateTime(clock));
            LovePlusLoverFoodSession.Register(commands);
            var food = new LovePlusLoverFoodSession(clock, Story.LoverCurrentDay.ElapsedDays,
                () => runtime.ScriptBackground);
            food.BindCookingOwners(() => (uint)lover.GirlId, lover.Inventory);
            LovePlusLoverFoodSession.Attach(runtime, food);
            runtime.ScriptClockHour = (byte)clock.Hour; runtime.ScriptWeather = State.NativeWeather.weather;
            runtime.LoverHistoryGirl = lover.GirlId; runtime.LoverHistoryDate = clock;
            runtime.QuestCompletionDate = clock;
            // 4c04f4/4c0690 attaches SkinshipControlOwner (0xcf) onto the live Skip
            // ScriptProcess; headless callers without an interaction host create a bare state.
            ScriptProcess = vm.LoverScriptProcess ?? new LovePlusLoverScriptProcessState(contextClockMode: 0);
            ScriptProcess.Configure(commands);
            runtime.LoverScriptProcess = ScriptProcess;
            var appointmentOwner = Appointments;
            var appointmentProcess = ScriptProcess;
            LovePlusFriendSpotVisitCommands.BindMapHost(vm, State, appointmentProcess.Replay,
                clock, grade, false, false, () =>
                {
                    if (!ReferenceEquals(runtime, vm) || !ReferenceEquals(ScriptProcess, appointmentProcess) || !HasPendingScript)
                        throw new InvalidOperationException("The Skip location Process has retired.");
                });
            LovePlusGirlsRoomQueryCommands.Configure(commands, vm, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                SharedMapPresent = true, SharedMapState = State, Lover = lover,
                Validate = () =>
                {
                    if (!ReferenceEquals(runtime, vm) || !ReferenceEquals(ScriptProcess, appointmentProcess) || !HasPendingScript)
                        throw new InvalidOperationException("The Skip room query owner has retired or changed.");
                }
            });
            LovePlusTravelAppointmentCommands.Configure(commands, vm, appointmentOwner, appointmentProcess.Replay, context =>
            {
                if (!ReferenceEquals(runtime, vm) || !ReferenceEquals(ScriptProcess, appointmentProcess) ||
                    !ReferenceEquals(Appointments, appointmentOwner) || !HasPendingScript)
                    throw new InvalidOperationException("The Skip appointment owner has retired or changed.");
            });
            LocationChoice = new LovePlusSkipLocationChoice();
            LocationChoice.ConfigureLocation(commands, clock, () => runtime.ScriptBackground);
            LovePlusLoverDateSpotLevel.Configure(commands);
            LovePlusElectronicsOutingMenu.ConfigureLive(commands, vm, showElectronicsMenu);
            new LovePlusLoverCouponInventory(State).ConfigureOutingCommands(commands, () => clock);
            if (!runtime.ScriptInputClock.HasValue) runtime.BindScriptInputs(clock, Story.Profile, Plan.Weekday);
            else runtime.BindScriptClock(runtime.ScriptInputClock.Value, Plan.Weekday);
            void ValidateWriters()
            {
                if (!ReferenceEquals(runtime, vm) || !ReferenceEquals(ScriptProcess, appointmentProcess) ||
                    !ReferenceEquals(vm.LoverScriptProcess, appointmentProcess) || !HasPendingScript)
                    throw new InvalidOperationException("The Skip state/reward owner has retired.");
            }
            LovePlusSpotMoodCommands.BindHost(vm, clock,
                new LovePlusLoverCalendar(Story.Profile, Progression.ProfileConfessionDate, lover.GirlId),
                State, validate: ValidateWriters);
            var encounter = new LovePlusOutingEncounterQuery(clock, Progression);
            commands.Register(341, c =>
            {
                ValidateWriters();
                if (!ReferenceEquals(c.Runtime, vm) || !ReferenceEquals(c.GameState, State))
                    throw new InvalidOperationException("The Skip encounter query belongs to another VM.");
                return encounter.Execute(c);
            }, replace: true);
            foreach (var id in new uint[] { 56, 128, 129, 130, 1018 })
            {
                var native = id;
                commands.Register(native, c =>
                {
                    ValidateWriters();
                    if (!ReferenceEquals(c.Runtime, vm)) throw new InvalidOperationException("The Skip query belongs to another VM.");
                    return LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, native);
                }, replace: true);
            }
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm,
                LovePlusRelationshipStateWriteCommands.ForProcess(vm, Progression, appointmentProcess.Replay, ValidateWriters, true, false));
            LovePlusRewardItemCommands.Configure(commands, vm, new LovePlusRewardItemCommands.Inputs
            {
                Replay = appointmentProcess.Replay, Inventory = LovePlusLoverItemSession.BoundInventory(vm) ?? lover.Inventory,
                Clock = () => vm.ScriptInputClock, Validate = ValidateWriters
            });
            LovePlusLoverRtcEventCommands.BindHistory(vm, ValidateWriters);
            LovePlusSharedFlagProcessOwners.BindProgression(vm, Progression, 0, appointmentProcess.Replay, ValidateWriters);
            LovePlusFoodProgressionCommands.BindProcess(vm, ValidateWriters);
            LovePlusRelationshipParameterCommands.Configure(commands, vm, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = appointmentProcess.Replay, ContextMode = 0, Lover = lover, Friends = Progression.Relationship,
                PlayerState = State, PlayerAxes = Progression.FriendMode.MailCallbacks, Validate = ValidateWriters
            });
            LovePlusGiftInventoryCommands.Configure(commands, vm,
                LovePlusGiftInventoryCommands.ForProcess(vm, Progression, appointmentProcess.Replay, 0, 0, ValidateWriters));
        }

        public void CompleteOriginalScript()
        {
            if (!HasPendingScript || runtime?.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Skip cannot settle before the original VM END.");
            CompleteActionCore();
        }

        private void CompleteActionCore()
        {
            var backup = LovePlusSaveCodec.Capture(Progression, State, 0, storyMode: Story);
            try { ApplyActionResult(); }
            catch
            {
                var restored = LovePlusSaveCodec.Restore(backup);
                LovePlusLoverTelephoneManagerSession.RebindAfterRollback(State, restored.ScenarioState);
                Progression = restored.Progression; State = restored.ScenarioState; Story = restored.StoryMode;
                LastResult = null; throw;
            }
        }

        private void ApplyActionResult()
        {
            var slot = Plan.CurrentSlot; var lover = Progression.LoverMode;
            var statistics = new LovePlusLoverStatisticsState(State);
            if (!statistics.TryReadClockFeelingOwners(out var a4, out var e0, out var f4, out var contact, out var kind))
                throw new NotSupportedException("Original Skip contact/clock owners are unavailable.");
            if (!new LovePlusLoverMailFeelingClock(State).TryDaysSinceSend(hardwareClock(), out var mailDays))
                throw new NotSupportedException("Original Skip mail clock is unavailable.");
            if (lover.Wallet == null) throw new NotSupportedException("Original Skip work counter owner is unavailable.");
            var category = Plan.Action(slot).Category;
            //All dependencies are checked before the first effect write.
            if (category >= 12 && category <= 17 && !lover.Wallet.work_count_2c.HasValue)
                throw new NotSupportedException("This legacy save did not retain the original work counter.");
            LastResult = LovePlusSkipActionResolver.ApplyAbilities(Plan.Action(slot), Plan.Grade(slot), State);
            lover.Wallet.RecordSkipWork(category);
            var input = new LovePlusLoverFeelingTickInput(a4, e0, f4, mailDays, Appointments.HasDate, contact, kind,
                (flag, hour) => LovePlusFriendTimeFlags.IsEnabledWithProgressDay(State, flag,
                    new LovePlusProgressDayCounterState(State).ReadNullable(), hour, 0));
            lover.ApplyClockFeeling(LovePlusLoverFeelingTick.Evaluate(lover.Feeling.Value,
                (uint)lover.Friendship.Value, lover.GirlId, slot + 2, input));
            var reset = LovePlusLoverTelephoneManagerSession.For(State).PrepareClockReset(State, false);
            reset.Publish();
            Plan.CompleteSlot(); current = null; runtime = null;
        }

        public void ReturnToRealTime()
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null)
                throw new InvalidOperationException("Skip can return only at a completed action boundary.");
            if (Plan.CurrentSlot != 0) AdvanceDay();
            State.WriteNativeValue(0x534b4950, oldSkipMode);
            ReturnCompleted = true;
        }

        public T ExecuteExitSettlement<T>(Func<T> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (!IsAtHomeBoundary)
                throw new InvalidOperationException("Skip can exit only at an idle Home boundary.");
            // 0x004cab24 / 0x004ca318 runs 0x004d28bc daily settlement before writing
            // the slot when exiting Skip (Title 5 / RTM Home 0x38) with completed slots.
            // Roll back all Skip owners atomically if slot serialization or I/O fails.
            var backup = LovePlusSaveCodec.Capture(Progression, State, 0, storyMode: Story);
            var planBackup = Plan.Capture();
            var appointmentBackup = Appointments.CaptureSnapshot();
            try
            {
                ReturnToRealTime();
                return action();
            }
            catch
            {
                var restored = LovePlusSaveCodec.Restore(backup);
                LovePlusLoverTelephoneManagerSession.RebindAfterRollback(State, restored.ScenarioState);
                Progression = restored.Progression;
                State = restored.ScenarioState;
                Story = restored.StoryMode;
                Plan.RestoreFrom(planBackup);
                Appointments = LovePlusLoverAppointmentState.Restore(appointmentBackup, usesSkipDraft: true);
                ReturnCompleted = false;
                throw;
            }
        }

        public void AdvanceDay()
        {
            if (ReturnCompleted || current != null || runtime != null || activeDate != null || Plan.CurrentSlot == 0)
                throw new InvalidOperationException("Skip daily helper requires a completed action boundary.");
            //A failure in any original owner leaves the entire completed day
            //available to retry, including RNG and receipt effects.
            var backup = LovePlusSaveCodec.Capture(Progression, State, 0, storyMode: Story);
            var appointmentBackup = Appointments.CaptureSnapshot();
            try { CompleteDailyOwners(); Plan.AdvanceDay(); }
            catch
            {
                var restored = LovePlusSaveCodec.Restore(backup);
                LovePlusLoverTelephoneManagerSession.RebindAfterRollback(State, restored.ScenarioState);
                Progression = restored.Progression; State = restored.ScenarioState; Story = restored.StoryMode;
                Appointments = LovePlusLoverAppointmentState.Restore(appointmentBackup, usesSkipDraft: true);
                throw;
            }
        }

        private void CompleteDailyOwners()
        {
            var lover = Progression.LoverMode; var statistics = new LovePlusLoverStatisticsState(State);
            if (lover.FashionRelationship == null || lover.Appearance == null ||
                !statistics.TryReadClockFeelingOwners(out var a4, out _, out _, out _, out _))
                throw new NotSupportedException("Original Skip daily owners are unavailable.");
            Progression.FriendMode.MailCallbacks.TryAdvancePersonality();
            State.WriteBitFlag(0x0400001b, 0); //25c578(flags,0); weekly/U8 mode0 are no-ops.
            var feeling = lover.DailyRelationship == null
                ? LovePlusLoverRelationshipDaily.EvaluateFeeling(1, lover.Feeling.Value, (uint)lover.Friendship.Value, a4)
                : lover.DailyRelationship.AdvanceDays(1, lover.Feeling.Value, (uint)lover.Friendship.Value, lover.CharacterType.Value, a4);
            lover.ApplyClockFeeling(feeling); lover.FashionRelationship.AdvanceDays(1, false);
            var abilities = new LovePlusPlayerAbilityState(State);
            var mean = (abilities.Get(0) + abilities.Get(1) + abilities.Get(2) + abilities.Get(3)) >> 2;
            var known = lover.TryAdvancePersonality(State, Progression.FriendMode.MailCallbacks,
                LovePlusAbilityDisplay.GetHeartCount(mean), 1, false, (before, after) =>
                    new LovePlusLoverResultMailDelivery(State, Progression).DeliverSkipPersonalityChange(
                        before, after, EntryClock, Plan.CurrentSlot, Plan.Weekday));
            if (known || State.ReadBitFlag(0x04000019) == 0)
            {
                var level = LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value);
                LovePlusLoverPlayerNameSession.TryAdvanceNameDays(State, level, 1);
                if (lover.DailyRelationship != null)
                    LovePlusLoverPlayerNameSession.TryUpdateDailyNameRequests(State, level, (uint)lover.Friendship.Value,
                        lover.DailyRelationship.steady_42c, lover.DailyRelationship.high_438);
            }
            LovePlusKissSessionCounters.TryConsumeCafeThreshold(State, out _);
            LovePlusLoverCasualCoordinate.ResetPersistentDailyOwner(lover.Appearance, State, 1, false, false);
            var progressDay = new LovePlusProgressDayCounterState(State).ReadNullable();
            //Preflight all three before modifying the actual Fashion owner.
            var leg3 = LovePlusFriendTimeFlags.IsEnabledWithProgressDay(State, 0x0400000e, progressDay, 0, 0);
            var leg2 = LovePlusFriendTimeFlags.IsEnabledWithProgressDay(State, 0x0400000f, progressDay, 0, 0);
            var leg1 = LovePlusFriendTimeFlags.IsEnabledWithProgressDay(State, 0x04000010, progressDay, 0, 0);
            lover.Appearance.leg_kind_26a = (byte)(leg1 ? 1 : leg2 ? 2 : leg3 ? 3 : 0);
            if (State.ReadBitFlag(0x94003a46) != 0 || State.ReadBitFlag(0x8b003aa8) != 0 || State.ReadBitFlag(0x81003a32) != 0)
            {
                if (!lover.Appearance.display_accessory_unlock_328.HasValue)
                    throw new NotSupportedException("Original accessory unlock bank is unavailable.");
                lover.Appearance.display_accessory_unlock_328 |= 1;
            }
            statistics.TryAdvanceContactDay(1);
            //Shared Lover+40/+54, independent of hardware dates.
            lover.AdvanceRtcDays(EntryClock.Date, EntryClock.Date.AddDays(1), false);
            Appointments.ClearFinished();
            var telephone = LovePlusLoverTelephoneManagerSession.For(State);
            var manager = telephone.CaptureState();
            manager.skip_79 = new LovePlusLoverIncomingTelephoneState(State).AdvanceSkipDay(1, Plan.Weekday, manager.skip_79);
            statistics.TryAdvanceClockCounters(1); statistics.CompleteSkipAttendance();
            Story.LoverCurrentDay.AdvanceSkipClockDays(1);
            LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(State, 1);
            State.WriteSavedAppearance((uint)lover.GirlId, lover.Appearance.ToSavedAppearance());
            telephone.ApplyReturnedManager(manager);
        }

        private void RestorePlan(LovePlusSkipPlanSnapshot snapshot)
        {
            //Private transaction recovery only; preserve the stable UI-facing owner.
            Plan.RestoreFrom(snapshot);
        }
    }
}
