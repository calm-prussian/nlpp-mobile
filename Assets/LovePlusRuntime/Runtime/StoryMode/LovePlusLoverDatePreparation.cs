using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>The real p900 stage 1 host. This is a component of a DatePlay
    /// transaction, not a completed date: the supplied VM and inventory must be
    /// transaction copies, retained across the subsequent stage scripts.</summary>
    public sealed partial class LovePlusLoverDatePreparation
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverItemInventory inventory;
        private readonly int[] biorhythm;
        private readonly Func<int[], bool> meetsRequirements;
        private readonly bool alternateSkills;
        private int[] originalRaw, remainingGrades, selectedGrades;
        private bool scriptCompleted, startEffectsApplied, scriptProcessInitialized;
        private bool abilitySelectionActive;
        private int[] pendingAbilityGrades;
        public int DateType { get; }
        public LovePlusLoverDateScriptState ScriptState { get; }
        public uint Stage => ScriptState.Stage;
        public int PresentToTake => (int)ScriptState.CarriedPresent;
        public bool AbilitySelected { get; private set; }
        public bool AbilitySelectionActive => abilitySelectionActive;
        public bool AbilitySelectionReady => pendingAbilityGrades != null;
        public LovePlusLoverDatePowerRules.Result Power { get; private set; }
        public int[] SelectedGrades { get { RequireAbility(); return (int[])selectedGrades.Clone(); } }
        public int[] Biorhythm => (int[])biorhythm.Clone();

        public static LovePlusLoverDatePreparation CreateOrdinary(ScenarioGameState transactionState,
            LovePlusLoverItemInventory transactionInventory, LovePlusPlayerProfile profile,
            DateTime? profileConfessionDate, LovePlusLoverDateEntryContext entry, LovePlusLoverCalendar calendar)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (entry.DateType < 0 || entry.DateType > 3) throw new ArgumentOutOfRangeException(nameof(entry));
            return CreateOrdinary(transactionState, transactionInventory, profile, profileConfessionDate,
                entry.ExecutedAt, entry.ScheduledAt, entry.MainMap, calendar, entry.DateType);
        }

        // executedAt is the actual event RTC; scheduledAt supplies the appointment hour/minute.
        //3afc1c reads the main task context+3c for all four live date types.
        public static LovePlusLoverDatePreparation CreateOrdinary(ScenarioGameState transactionState,
            LovePlusLoverItemInventory transactionInventory, LovePlusPlayerProfile profile,
            DateTime? profileConfessionDate, DateTime executedAt, DateTime scheduledAt, int spot, LovePlusLoverCalendar calendar, int dateType = 0)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!profileConfessionDate.HasValue)
                throw new InvalidOperationException("The saved profile confession date is required for original date biorhythm.");
            if (calendar == null) throw new ArgumentNullException(nameof(calendar));
            var place = LovePlusLoverAppointmentCatalog.FindOriginalMap(spot);
            var requirementDate = new DateTime(executedAt.Year, executedAt.Month, executedAt.Day,
                scheduledAt.Hour, scheduledAt.Minute, executedAt.Second);
            var required = place.RequiredGradeWithoutReputation(requirementDate, query =>
            {
                if (!calendar.TryIsDay(requirementDate, query, out var result))
                    throw new InvalidOperationException("Original date calendar query is unavailable: " + query);
                return result;
            }, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(requirementDate));
            var rhythms = LovePlusLoverBiorhythm.Grades(profile.BirthMonth, profile.BirthDay,
                profileConfessionDate.Value, executedAt);
            // New DatePlay 3abf3c sets +27=17. Only replay loading changes that
            // byte, so 3afc1c's alternate-table test (+27<16) is false here.
            var scriptState = new LovePlusLoverDateScriptState();
            scriptState.InitializeEntryLocationAndHunger(spot, executedAt);
            scriptState.SampleEntryBitFlags(transactionState);
            var result = new LovePlusLoverDatePreparation(transactionState, transactionInventory, dateType, rhythms,
                grades => place.AbilityAxisAt(requirementDate) < 0 || grades[place.AbilityAxisAt(requirementDate)] >= required, false, scriptState);
            var requirements = new[] { -1, -1, -1, -1 };
            var requiredAxis = place.AbilityAxisAt(requirementDate);
            if (requiredAxis >= 0) requirements[requiredAxis] = required;
            var hasMapText = LovePlusLoverDateTextScope.TryMapResource(spot, out var mapTextTable, out var mapTextIndex);
            result.previewContext = new LovePlusLoverDateAbilityPreview.Context(spot, requirementDate,
                place.AbilityAxis, requirements, hasMapText ? (ushort?)mapTextTable : null,
                hasMapText ? (int?)mapTextIndex : null);
            return result;
        }

        public LovePlusLoverDatePreparation(ScenarioGameState transactionState,
            LovePlusLoverItemInventory transactionInventory, int dateType, int[] biorhythmGrades,
            Func<int[], bool> meetsSpotRequirements, bool alternateSkills, LovePlusLoverDateScriptState scriptState = null)
        {
            state = transactionState ?? throw new ArgumentNullException(nameof(transactionState));
            inventory = transactionInventory ?? throw new ArgumentNullException(nameof(transactionInventory));
            inventory.Validate();
            if (dateType < 0 || dateType > 3) throw new ArgumentOutOfRangeException(nameof(dateType));
            DateType = dateType;
            ScriptState = scriptState ?? new LovePlusLoverDateScriptState();
            if (ScriptState.Stage != 0) throw new InvalidOperationException("Preparation requires a fresh date stage owner.");
            ScriptState.SetPart(1);
            if (biorhythmGrades == null || biorhythmGrades.Length != 4) throw new ArgumentException("Original biorhythm owner is required.");
            foreach (var grade in biorhythmGrades) if (grade < 0 || grade > 8) throw new ArgumentOutOfRangeException(nameof(biorhythmGrades));
            biorhythm = (int[])biorhythmGrades.Clone();
            meetsRequirements = meetsSpotRequirements ?? throw new ArgumentNullException(nameof(meetsSpotRequirements));
            this.alternateSkills = alternateSkills;
        }

        public int[] AvailableGrades()
        {
            var abilities = new LovePlusPlayerAbilityState(state);
            var result = new int[4];
            for (var i = 0; i < 4; i++) result[i] = LovePlusLoverDatePowerRules.Grade(abilities.Get(i));
            return result;
        }

        public bool BeginAbilitySelection()
        {
            if (abilitySelectionActive) return false;
            if (AbilitySelected) throw new InvalidOperationException("Date ability selection already completed.");
            //3f09dc ->3ab5f0 ->4a5888 freezes capacity when135 creates its
            //task. Publication later samples live Player values independently.
            selectionAvailable = AvailableGrades();
            selectionAvailableView = Array.AsReadOnly(selectionAvailable);
            abilitySelectionActive = true;
            return true;
        }

        public bool SubmitAbilitySelection(int[] grades)
        {
            if (!abilitySelectionActive || pendingAbilityGrades != null) return false;
            ValidateAbilityGrades(grades, selectionAvailable);
            pendingAbilityGrades = (int[])grades.Clone();
            return true;
        }

        //3ec80c publishes the retained135 only after its own child becomes ready.
        public bool PollAbilitySelection()
        {
            if (!abilitySelectionActive) return true;
            if (pendingAbilityGrades == null) return false;
            //The child already validated the choice. 3af2fc applies that
            //frozen choice but snapshots the ability owner at publication.
            PublishAbility(pendingAbilityGrades, AvailableGrades());
            RetireAbilitySelection();
            return true;
        }

        public void RetireAbilitySelection()
        {
            abilitySelectionActive = false;
            pendingAbilityGrades = null;
            selectionAvailable = null;
            selectionAvailableView = null;
        }

        private static void ValidateAbilityGrades(int[] grades, int[] available)
        {
            if (grades == null || grades.Length != 4) throw new ArgumentException("Four selected grades are required.");
            for (var axis = 0; axis < 4; axis++)
                if (grades[axis] < 0 || grades[axis] > available[axis]) throw new ArgumentOutOfRangeException(nameof(grades));
        }

        // ScriptProcess completion of native135 ->3af2fc. The original preserves
        // raw values separately and writes chosen grades using 3e0b98's lower bounds.
        public void SelectAbility(int[] grades)
        {
            if (AbilitySelected) throw new InvalidOperationException("Date ability selection already completed.");
            var available = AvailableGrades();
            ValidateAbilityGrades(grades, available);
            PublishAbility(grades, available);
        }

        private void PublishAbility(int[] grades, int[] available)
        {
            if (AbilitySelected) throw new InvalidOperationException("Date ability selection already completed.");
            var selected = (int[])grades.Clone();
            var effects = LovePlusLoverDatePowerRules.Evaluate(selected, biorhythm, DateType,
                meetsRequirements(selected), alternateSkills);
            var abilities = new LovePlusPlayerAbilityState(state);
            originalRaw = abilities.Snapshot();
            remainingGrades = new int[4];
            for (var i = 0; i < 4; i++)
            {
                remainingGrades[i] = Math.Max(0, available[i] - selected[i]);
                abilities.Set(i, LovePlusLoverDatePowerRules.GradeValue(selected[i]));
            }
            Power = effects;
            selectedGrades = selected;
            ScriptState.SetSelectedSkills(effects.Skills);
            ScriptState.SetActionPlan(effects.Effects);
            AbilitySelected = true;
        }

        // These are distinct original calls. The date's eventual host determines
        // when to call each; preparing a date must not consume or restore early.
        public void ApplyRemainingAbility() //3ae7f4
        {
            RequireAbility();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var i = 0; i < 4; i++) abilities.Set(i, LovePlusLoverDatePowerRules.GradeValue(remainingGrades[i]));
        }
        public void RestoreOriginalAbility() //ability portion of replay restore3ae698
        {
            RequireAbility();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var i = 0; i < 4; i++) abilities.Set(i, originalRaw[i]);
        }
        // 3b20f4 waits for p900 to END before 3b2378 invokes3afae0. Callers
        // retain both this owner and the transaction girl until the date finishes.
        public int? CompletePreparation(int? girlFeelingLevel)
        {
            RequireAbility();
            if (!scriptCompleted || (Stage != 2 && Stage != 31 && Stage != 32))
                throw new InvalidOperationException("Original preparation VM must finish at a supported next stage.");
            if (startEffectsApplied) throw new InvalidOperationException("Date start effects already applied.");
            var requestedLevel = ScriptState.ApplyStartEffects(Power.Effects, girlFeelingLevel);
            startEffectsApplied = true;
            return requestedLevel;
        }
        public void CompletePreparation(LovePlusLoverModeState transactionLover)
        {
            if (transactionLover == null || !transactionLover.IsActive || !transactionLover.Feeling.HasValue ||
                !transactionLover.CharacterType.HasValue)
                throw new InvalidOperationException("Date start needs its transaction Lover record.");
            var level = LovePlusGirlFeelingRules.Level(transactionLover.CharacterType.Value, transactionLover.Feeling.Value);
            var requested = CompletePreparation(level);
            if (requested.HasValue) transactionLover.ApplyDateFeelingLevel((uint)requested.Value);
        }
        private void RequireAbility()
        { if (!AbilitySelected) throw new InvalidOperationException("Date ability selection has not completed."); }

        // 997→3f3204 and 968→4ad5d0 use the same owned status1..5 filter.
        public IReadOnlyList<int> GiftCandidates()
            => LovePlusLoverGiftSession.GiftCandidates(inventory);
        public void BeginGiftSelection(DateTime date)
        {
            // 3f0ca4 only: directly opening an empty selector creates item464.
            // p900 normally checks997 before deciding whether to open the menu.
            LovePlusLoverGiftSession.BeginGiftSelection(inventory, date);
        }
        public void SelectGift(int? item)
        {
            LovePlusLoverGiftSession.SelectGift(state, inventory, item);
        }

        public void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            DateTime date, Func<uint, ScenarioCommandResult> selector, Func<ScenarioCommandResult> registeredGiftSelector = null,
            Func<ScenarioCommandResult> registeredAbilitySelector = null)
        {
            if (runtime == null || !ReferenceEquals(runtime.GameState, state)) throw new InvalidOperationException("Preparation needs its date transaction VM.");
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            //3efbec constructs ScriptProcess+294=1 once. DatePlay reuses that
            //process between stages (3b1a94/3f4180), preserving later601 writes.
            //The actual transient Process owner is bound by DateStageCommands.
            if (!scriptProcessInitialized)
            {
                //Live preparation owns the start of this transaction. Rebinding
                //its VM must not count a second date (3b1824..3b18cc).
                var statistics = new LovePlusLoverStatisticsState(state);
                statistics.RecordDateStartCounters((uint)DateType);
                statistics.RecordDateStarted(date);
                scriptProcessInitialized = true;
            }
            runtime.ExecutionCompleted += (_, steps) => { scriptCompleted = true; RetireAbilitySelection(); };
            ScriptState.Configure(commands);
            LovePlusLoverDateStageContext.ConfigureDateTypeQuery(commands, DateType);
            commands.Register(836, _ => ScenarioCommandResult.Completed((uint)DateType), replace: true);
            commands.Register(134, c => ScenarioCommandResult.Completed(Stage), replace: true);
            commands.Register(133, c =>
            {
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var next = c.RequireLastArgument();
                if (next >= 40) return ScenarioCommandResult.Completed();
                var expected = DateType == 1 ? 31u : DateType == 3 ? 32u : 2u;
                if (next != expected) throw new NotSupportedException("Date preparation cannot own this later stage: " + next);
                RequireAbility();
                ScriptState.SetPart(next);
                return ScenarioCommandResult.Completed();
            }, replace: true);
            commands.Register(135, c =>
            {
                var arity = (uint)c.Arguments.Count;
                ScenarioCommandResult Select(Func<ScenarioCommandResult> show)
                {
                    var result = show();
                    return result.IsSuspended
                        ? ScenarioCommandResult.Suspended(result.Ticket, arity, preserveNativeReturnValue: true)
                        : ScenarioCommandResult.CompletedNativeWait(arity);
                }

                if (registeredAbilitySelector == null)
                    return Select(() => selector(135));
                c.CompleteAfterAsyncRegistration = () => Select(registeredAbilitySelector);
                return ScenarioCommandResult.Completed(arity);
            }, replace: true);
            commands.Register(997, c => ScenarioCommandResult.Completed((uint)GiftCandidates().Count), replace: true);
            commands.Register(968, c => LovePlusLoverGiftSession.ExecuteSelection(c, inventory,
                date, () => selector(968), registeredGiftSelector), replace: true);
        }
    }
}
