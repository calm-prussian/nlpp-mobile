using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Location commands against the current ScriptProcess and shared Map.</summary>
    public static class LovePlusFriendSpotVisitCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool? C0Present;
            public bool? MapPresent;
            public ScenarioGameState Map;
            public byte Replay;
            public Func<int> Background;
            public Func<DateTime?> Clock;
            public Func<byte?> Grade;
            public Func<bool?> Extra;
            public Func<bool?> DatePresent;
            public Func<uint?> DateTheaterSelection;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Source;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public Action ValidateHost;
            public short? SelectedSpot;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static bool HasBinding(ScenarioRuntime runtime) => bindings.TryGetValue(runtime, out _);

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Source = inputs, State = runtime.GameState, Process = ProcessFor(runtime),
                Stage = runtime.LoverDateStageContext
            });
        }

        public static void AddValidation(ScenarioRuntime runtime, Action validate)
        {
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("The location Process has not been bound.");
            binding.ValidateHost += validate;
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding))
                binding.Retired = true;
        }

        private static LovePlusLoverScriptProcessState ProcessFor(ScenarioRuntime runtime) =>
            runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;

        private static Binding Observed(ScenarioRuntime runtime)
        {
            if (!bindings.TryGetValue(runtime, out var binding)) return null;
            if (binding.Retired || binding.Stage?.IsDisposed == true ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) ||
                !ReferenceEquals(binding.Process, ProcessFor(runtime)) ||
                !ReferenceEquals(binding.State, runtime.GameState))
                throw new InvalidOperationException("The location command's Process has retired or changed.");
            binding.Source.Validate?.Invoke();
            binding.ValidateHost?.Invoke();
            return binding;
        }

        private static bool Present(bool? observed, string owner) => observed ??
            throw new NotSupportedException("The location command has no observation of " + owner + ".");

        internal static Inputs ObserveProcess(ScenarioRuntime runtime) => Observed(runtime)?.Source;

        internal static ScenarioGameState MapFor(Inputs source) =>
            Present(source.MapPresent, "the global Map") ? source.Map ??
                throw new NotSupportedException("The observed global Map has no record store.") : null;

        internal static int BackgroundFor(Inputs source) => unchecked((short)(source.Background?.Invoke() ??
            throw new NotSupportedException("The current Process background is unavailable.")));

        private static DateTime ClockFor(Inputs source) => source.Clock?.Invoke() ??
            throw new NotSupportedException("The current Process clock is unavailable.");

        //The original background observation carries both signed16 fields.
        //The explicit ScriptBackground property is also used by older component
        //hosts that inject a background without dispatching native55.
        public static int ProcessBackground(ScenarioRuntime runtime) =>
            LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime, () => runtime.ScriptBackground);

        internal static void BindMapHost(ScenarioRuntime runtime, ScenarioGameState map, byte replay,
            DateTime clock, byte? grade, bool? extra, bool? datePresent, Action validate = null,
            Func<uint?> dateTheaterSelection = null)
            => Bind(runtime, new Inputs
            {
                C0Present = true, MapPresent = true, Map = map, Replay = replay,
                Background = () => ProcessBackground(runtime), Clock = () => clock,
                Grade = () => grade, Extra = () => extra, DatePresent = () => datePresent,
                DateTheaterSelection = dateTheaterSelection, Validate = validate
            });

        public static ScenarioCommandResult Write(NativeCommandContext command)
        {
            var result = ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            var source = Observed(command.Runtime)?.Source;
            var scene = command.Runtime.SpotVisitContext;
            ScenarioGameState map;
            if (source == null)
            {
                //An explicitly constructed visit context is the established
                //component API. No context means no visit owner.
                if (scene == null || scene.Mode != 0) return result;
                map = command.GameState;
            }
            else
            {
                if (!source.ProcessPresent || source.Replay != 0 || !Present(source.C0Present, "Process+b4")) return result;
                map = MapFor(source);
                if (map == null) return result;
            }

            var background = command.Arguments.Count != 0 ? unchecked((short)command.RequireLastArgument()) :
                source == null ? unchecked((short)scene.CurrentBackground) : BackgroundFor(source);
            var row = Find(LovePlusFriendSpotVisitTable.Backgrounds, 6, background);
            if (background == -1 || row < 0 || command.Arguments.Count == 0 &&
                LovePlusFriendSpotVisitTable.Backgrounds[row + 3] == 0)
                return result;

            var date = command.Arguments.Count == 2 ? command.RequireArgument(0) == 1 :
                Present(source == null ? scene.NativeDateContextPresent : source.DatePresent?.Invoke(), "the DatePlay singleton");
            var extra = Present(source == null ? scene.Extra : source.Extra?.Invoke(), "Process+e5");
            var rows = LovePlusFriendSpotVisitTable.Backgrounds;
            var rawSpot = rows[row + 1];
            if (rows[row + 4] != 0)
            {
                LovePlusSharedMapState.Apply(map, staged => LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(
                    staged, rawSpot, rows[row + 5], date, extra));
                return result;
            }

            var counterSpot = CounterSpot(background, () => source == null ? scene.Date : ToOriginalDate(ClockFor(source)));
            var grade = date ? DateVisitGrade(scene?.Lover, counterSpot) :
                OrdinaryVisitGrade(source == null ? scene.Grade : source.Grade?.Invoke());
            LovePlusSharedMapState.Apply(map, staged => LovePlusLoverActivityStatistics.RecordRegularVisit(
                staged, rawSpot, counterSpot, date, grade, extra));
            return result;
        }

        private static int DateVisitGrade(LovePlusLoverModeState lover, int counterSpot)
        {
            //7268c4 selects the retained partner in modes2/3. Without a
            //matching relationship record, the experience grade stays4.
            if (lover == null || (lover.NativeMode != 2 && lover.NativeMode != 3)) return 4;
            if (!lover.HasNativeRecord || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new NotSupportedException("Native75's selected relationship record is unavailable.");
            return LovePlusLoverActivityStatistics.DateExperienceGrade(
                LovePlusLoverActivityStatistics.SpotPreference(counterSpot, lover.GirlId, lover.CharacterType.Value),
                LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(lover.CharacterType.Value, lover.Feeling.Value));
        }

        private static int OrdinaryVisitGrade(byte? observedGrade)
        {
            var grade = observedGrade ?? throw new NotSupportedException("The current Process action grade is unavailable.");
            return grade > 4 ? 4 : grade < 2 ? 0 : grade == 2 ? 1 : 2;
        }

        public static ScenarioCommandResult Read(NativeCommandContext command)
        {
            var source = Observed(command.Runtime)?.Source;
            var scene = command.Runtime.SpotVisitContext;
            if (source == null && (scene == null || scene.Mode == 1) ||
                source != null && (!source.ProcessPresent || source.Replay == 1 ||
                    !Present(source.C0Present, "Process+b4")))
                return ScenarioCommandResult.Completed();
            var map = source == null ? command.GameState : MapFor(source);
            if (map == null) return ScenarioCommandResult.Completed();
            var background = command.Arguments.Count != 0 ? unchecked((short)command.RequireLastArgument()) :
                source == null ? unchecked((short)scene.CurrentBackground) : BackgroundFor(source);
            var group = command.Arguments.Count < 2 ? 2u :
                command.RequireArgument(command.Arguments.Count - 2) & 255u;
            return ScenarioCommandResult.Completed(LovePlusFriendSpotCounts.Read(map,
                group, CounterSpot(background, () => source == null ? scene.Date : ToOriginalDate(ClockFor(source)))));
        }

        public static ScenarioCommandResult ClearBackgroundPeriodLook(NativeCommandContext command)
        {
            var result = ScenarioCommandResult.Completed((uint)command.Arguments.Count);
            var source = ObserveProcess(command.Runtime);
            if (source == null)
            {
                if (LovePlusScriptProcessCommands.GetProcess(command.Runtime) == null) return result;
                throw new NotSupportedException("Native1180 requires the actual Process+b4 and global Map observations.");
            }
            if (!source.ProcessPresent || source.C0Present == false || source.MapPresent == false) return result;
            Present(source.C0Present, "Process+b4");
            var map = MapFor(source);
            //361410 clears the whole Map+53d byte. It is the same field
            //used by RTC rollback, so no separate script flag is created.
            new LovePlusLoverClockRecoveryState(map).ObserveQuestTimeBits(0);
            return result;
        }

        // 0x003eab44 -> 0x00364178 / 0x003640d4 -> 0x00361a30:
        // Only writes Map+53d when Process+b4 (C0) and global Map are present.
        // Logical selectors (<10000) observe optionMask 0x20/0x40 first; both logical
        // and direct IDs observe BGParam byte+3 (4/6 -> bit 0, 5 -> bit 1) with the
        // original 0x29c6 (10694) evening override -> bit 0.
        internal static void ObserveBackgroundPeriodLook(ScenarioRuntime runtime, uint selector,
            uint optionMask0, uint optionMask1, int resolvedBackgroundId, int? timeBand)
        {
            var source = ObserveProcess(runtime);
            if (source == null || !source.ProcessPresent || source.C0Present != true || source.MapPresent != true)
                return;
            var map = MapFor(source);
            if (map == null) return;
            var recovery = new LovePlusLoverClockRecoveryState(map);
            var isDirectId = selector >= 10000u && selector <= 30000u;
            if (!isDirectId)
            {
                var optionMask = optionMask0 | optionMask1;
                if ((optionMask & 0x20u) != 0) recovery.SetQuestTimeBit(0);
                if ((optionMask & 0x40u) != 0) recovery.SetQuestTimeBit(1);
            }
            else if (resolvedBackgroundId < 0)
            {
                resolvedBackgroundId = unchecked((int)selector);
            }
            if (resolvedBackgroundId == 10694 || timeBand == 4 || timeBand == 6)
                recovery.SetQuestTimeBit(0);
            else if (timeBand == 5)
                recovery.SetQuestTimeBit(1);
        }

        public static ScenarioCommandResult CheckLevel(NativeCommandContext command)
        {
            var source = Observed(command.Runtime)?.Source ??
                throw new NotSupportedException("Native324 requires the actual Map and Process observations.");
            var map = MapFor(source);
            if (map == null) return ScenarioCommandResult.Completed();
            if (!source.ProcessPresent)
                throw new NotSupportedException("Native324 with a Map and no Process is an unsafe original input.");
            var spot = LovePlusMapBackgroundRules.MainMap(unchecked((uint)BackgroundFor(source)));
            return ScenarioCommandResult.Completed(LovePlusFriendSpotHistory.ReadAndClearLevelChangeWithGrade(
                map, spot, source.Grade));
        }

        public static ScenarioCommandResult SetSelectedSpot(NativeCommandContext command)
        {
            if (command.Arguments.Count == 0) return ScenarioCommandResult.Completed();
            var binding = Observed(command.Runtime) ??
                throw new NotSupportedException("Native321 requires its actual location Process.");
            var source = binding.Source;
            if (!source.ProcessPresent)
                throw new NotSupportedException("Nonempty native321 with no Process is an unsafe original input.");
            var spot = LovePlusSkipLocationChoice.Resolve(
                unchecked((uint)BackgroundFor(source)), command.RequireLastArgument(),
                () => ClockFor(source), () => Present(source.DatePresent?.Invoke(), "the DatePlay singleton")
                    ? source.DateTheaterSelection?.Invoke() ??
                        throw new NotSupportedException("The actual DatePlay theater selection is unavailable.")
                    : 1u);
            if (binding.Process == null) binding.SelectedSpot = spot;
            else binding.Process.SelectedOutingSpot = spot;
            return ScenarioCommandResult.Completed((uint)command.Arguments.Count);
        }

        internal static short? ReadSelectedSpot(ScenarioRuntime runtime)
        {
            var binding = Observed(runtime);
            return binding?.Process?.SelectedOutingSpot ?? binding?.SelectedSpot;
        }

        private static LovePlusOriginalCalendarDate ToOriginalDate(DateTime value) =>
            new LovePlusOriginalCalendarDate(value.Year, value.Month, value.Day, LovePlusOriginalCalendarDateSeed.Id);

        public static int OriginalWeek(LovePlusOriginalCalendarDate date)
        {
            if (date == null) throw new ArgumentNullException(nameof(date));
            // 3cd984: Sunday-based weeks, wrapping after 52, not ISO week-year.
            var current = new DateTime(date.Year, date.Month, date.Day);
            return ((current.DayOfYear - 1 + (int)new DateTime(date.Year, 1, 1).DayOfWeek) / 7) % 52 + 1;
        }

        public static int CounterSpot(LovePlusFriendSpotVisitContext scene, int background)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            return CounterSpot(background, () => scene.Date);
        }

        private static int CounterSpot(int background, Func<LovePlusOriginalCalendarDate> date)
        {
            if (background == 54 || background == 55 || background == 100)
            {
                var week = OriginalWeek(date()) - 1;
                var sub = LovePlusFriendSpotVisitTable.Weeks[week * 2 + (background == 100 ? 0 : 1)];
                return CounterSpot(background, unchecked((uint)sub));
            }
            return CounterSpot(background, 0);
        }

        internal static bool IsVisitBackground(int background)
        {
            var rows = LovePlusFriendSpotVisitTable.Backgrounds;
            var row = Find(rows, 6, background);
            return row >= 0 && rows[row + 3] != 0;
        }

        internal static int CounterSpot(int background, uint variant)
        {
            // 36050c has separate explicit cinema, Live House and hall variants.
            if (background >= 19 && background <= 22)
                return LovePlusLoverSpotProgrammes.CinemaMap(variant < 6 ? (int)variant : 0);
            if (background == 54 || background == 55 || background == 100)
            {
                if (variant >= (background == 100 ? 6u : 7u)) variant = 0;
                var variants = LovePlusFriendSpotVisitTable.Variants;
                for (var i = 0; i < variants.Length; i += 3)
                    if (variants[i] == background && variants[i + 1] == variant) return variants[i + 2];
                throw new InvalidOperationException("Generated original spot variant is missing.");
            }
            var rows = LovePlusFriendSpotVisitTable.Backgrounds;
            var row = Find(rows, 6, background);
            return row < 0 ? -1 : rows[row + 2];
        }

        // 3eab44 stores logical +25e and resolved +25c; 7291ec prefers +25e.
        public static int CurrentBackground(uint requested, uint resolved)
        {
            var selector = unchecked((short)requested);
            if (Find(LovePlusFriendSpotVisitTable.DirectBackgrounds, 2, selector) < 0) return selector;
            var image = unchecked((short)resolved);
            var row = Find(LovePlusFriendSpotVisitTable.DirectBackgrounds, 2, image);
            if (row < 0) throw new InvalidOperationException("Original direct background mapping is missing: " + image);
            return LovePlusFriendSpotVisitTable.DirectBackgrounds[row + 1];
        }

        private static int Find(int[] rows, int stride, int key)
        {
            var low = 0;
            var high = rows.Length / stride - 1;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                var value = rows[middle * stride];
                if (value == key) return middle * stride;
                if (value < key) low = middle + 1; else high = middle - 1;
            }
            return -1;
        }
    }
}
