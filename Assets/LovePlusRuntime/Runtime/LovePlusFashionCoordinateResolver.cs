using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Live story inputs for the native date, bit/byte-flag and girl-record
    /// services. Explicit branch fields remain available to isolated inspectors.
    /// </summary>
    public sealed class LovePlusFashionCoordinateEnvironment
    {
        public bool UseContext11AlternateDateBranch { get; set; }
        public bool UseContext19ConditionalBranch { get; set; }
        public bool UseContext21ConditionalBranch { get; set; }
        public byte Context7DateVariant { get; set; }
        public byte Context20ServiceVariant { get; set; }
        // Supplied by the story calendar. A missing date keeps resolver-backed
        // contexts unresolved (standalone inspection has no story calendar).
        public int? FriendMonth { get; set; }
        public Func<uint, int> FriendStoryStage { get; set; }
        public Func<LovePlusOriginalCalendarDate> CurrentDate { get; set; }
        public Func<ScenarioGameState> CurrentState { get; set; }
        public Func<int> CurrentLoverGirl { get; set; }
        // 419320 calls421f7c after the lock guard, before selecting a context.
        // Binding this delegate does not access or initialize a Lover owner.
        public Action<uint> AcquireLoverAppearance { get; set; }
        //1055/421f7c: an installed reader returns null only for known absence;
        //a missing reader does not establish the native no-Lover branch.
        public Func<uint, LovePlusLoverAppearanceState> AcquireDramaHairAppearance { get; set; }
        public Func<uint, LovePlusLoverAppearanceState> CurrentLoverAppearance { get; set; }
        public Func<uint, LovePlusSavedAppearance> ScriptRelationshipAppearance { get; set; }
        // Native 0x726a30 is distinct from Friend contact qualification. Do not
        // substitute a contact stage when a Lover runtime kind is unavailable.
        public Func<uint, int?> CurrentRuntimeKind { get; set; }
        public Func<uint, int> CurrentCharacterType { get; set; }
        public Func<uint, uint> NextRandom { get; set; }
        public Func<int> CurrentBackground { get; set; }
        public Func<int> CurrentResolvedBackground { get; set; }
        public Func<int> CurrentHour { get; set; }
        public Func<uint?> CurrentScriptUmbrellaMode { get; set; }
        public Func<uint?> CurrentScriptWeather { get; set; }
        public Func<byte?> CurrentScriptDateUmbrellaPending { get; set; }
        public Func<bool> IsLplusActive { get; set; }

        // Verified LDR literals at 0x419b30, 0x419ba8 and 0x419c44.
        public const uint Context19BitFlag = 0x94001ddbu;
        public const uint Context20ByteFlag = 0x02000019u;
        public const uint Context21ByteFlag = 0x03000016u;

        public static LovePlusFashionCoordinateEnvironment PortableDefault() =>
            new LovePlusFashionCoordinateEnvironment();

        public LovePlusFashionCoordinateEnvironment ForScript(ScenarioRuntime runtime)
        {
            var clock = runtime.ScriptInputClock ??
                throw new InvalidOperationException("Fashion coordinate requires the actual ScriptProcess clock.");
            var date = LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(clock);
            var result = (LovePlusFashionCoordinateEnvironment)MemberwiseClone();
            result.CurrentDate = () => date;
            result.CurrentHour = () => clock.Hour;
            result.CurrentBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime);
            result.CurrentState = () => runtime.GameState;
            result.NextRandom = runtime.GameState.NextRandom;
            return result;
        }
    }

    public readonly struct LovePlusFashionCoordinateAssignment
    {
        public LovePlusFashionCoordinateAssignment(
            int slot,
            uint selector,
            uint variant)
        {
            Slot = slot;
            Selector = selector;
            Variant = variant;
        }

        public int Slot { get; }
        public uint Selector { get; }
        public uint Variant { get; }
    }

    public sealed class LovePlusFashionCoordinateResult
    {
        internal LovePlusFashionCoordinateResult(
            byte context,
            bool locked,
            bool resolved,
            string branch,
            IEnumerable<LovePlusFashionCoordinateAssignment> assignments,
            uint? hairField02 = null,
            bool restoreFriendDefaults = false)
        {
            RestoreFriendDefaults = restoreFriendDefaults;
            HairField02 = hairField02;
            Context = context;
            Locked = locked;
            Resolved = resolved;
            Branch = branch ?? string.Empty;
            Assignments = (assignments ??
                    Array.Empty<LovePlusFashionCoordinateAssignment>())
                .ToArray();
        }

        public bool RestoreFriendDefaults { get; }
        public LovePlusCoordinateAppearance RestoredClothes { get; internal set; }
        public bool UsedCasualResolver { get; internal set; }
        public uint? HairField02 { get; }
        public byte Context { get; }
        public bool Locked { get; }
        public bool Resolved { get; }
        public string Branch { get; }
        public IReadOnlyList<LovePlusFashionCoordinateAssignment> Assignments
        {
            get;
        }
    }

    /// <summary>
    /// Pure rule layer for native command 0x2b. It never loads a model and
    /// never invents a selector for resolver-backed contexts that have not yet
    /// been closed from code.bin.
    /// </summary>
    public sealed class LovePlusFashionCoordinateResolver
    {
        private readonly LovePlusFashionDocument database;

        public LovePlusFashionCoordinateResolver(
            LovePlusFashionDocument fashionDatabase)
        {
            database = fashionDatabase ??
                throw new ArgumentNullException(nameof(fashionDatabase));
        }

        public LovePlusFashionCoordinateResult Resolve(
            uint storyGirlAxis,
            uint context,
            uint lockMode,
            LovePlusFashionCoordinateEnvironment environment = null,
            uint mp3Equip = 0,
            LovePlusCoordinateHistory history = null)
        {
            if (storyGirlAxis >= LovePlusCharacterAxes.CharacterCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(storyGirlAxis), storyGirlAxis,
                    "LovePlus story girl axis must be 0..2.");
            }
            var contextByte = checked((byte)(context & 0xffu));
            if ((lockMode & 0xffu) != 0)
            {
                return new LovePlusFashionCoordinateResult(
                    contextByte, true, false, "locked", null);
            }
            var inputs = environment ?? LovePlusFashionCoordinateEnvironment.PortableDefault();
            inputs.AcquireLoverAppearance?.Invoke(storyGirlAxis);
            var date = inputs.CurrentDate?.Invoke();
            var gameState = inputs.CurrentState?.Invoke();
            var monthInput = date?.Month ?? inputs.FriendMonth;
            var hasFriendCalendar = monthInput.HasValue &&
                (inputs.CurrentLoverGirl == null || inputs.CurrentLoverGirl() < 0);
            var random = inputs.NextRandom ?? (gameState == null ? (Func<uint, uint>)null : gameState.NextRandom);
            // 0x419ebc recurses into context 1; that nested call also replaces
            // owner+0xa8. Context 9 has no independent resolver in the table.
            if ((contextByte == 9 || contextByte > 32) && hasFriendCalendar)
                contextByte = 1;
            if ((contextByte == 1 || contextByte == 8) && hasFriendCalendar)
            {
                var month = monthInput.Value;
                if (month < 1 || month > 12)
                {
                    throw new ArgumentOutOfRangeException(nameof(environment));
                }
                return new LovePlusFashionCoordinateResult(
                    contextByte, false, true, "native-friend-school",
                    LovePlusNativeFriendCoordinate.Resolve(
                        storyGirlAxis, month, mp3Equip,
                        inputs.FriendStoryStage?.Invoke(storyGirlAxis) ?? 0), restoreFriendDefaults: true);
            }
            if (contextByte == 0 && hasFriendCalendar && date != null &&
                inputs.CurrentBackground != null && inputs.CurrentHour != null)
            {
                var route = LovePlusNativeLocationCoordinate.Resolve(storyGirlAxis,
                    inputs.CurrentBackground(), date.SeasonIndex == 3, inputs.CurrentHour());
                if (route.DelegateContext == 0)
                    return new LovePlusFashionCoordinateResult(contextByte, false, true, "native-friend-location",
                        route.Assignments, route.HairField02, restoreFriendDefaults: true);
                if (route.DelegateContext == 1)
                    return new LovePlusFashionCoordinateResult(contextByte, false, true, "native-friend-location-school",
                        LovePlusNativeFriendCoordinate.Resolve(storyGirlAxis, date.Month, mp3Equip,
                            inputs.FriendStoryStage?.Invoke(storyGirlAxis) ?? 0), restoreFriendDefaults: true);
                if (inputs.CurrentCharacterType != null && (inputs.NextRandom != null || gameState != null))
                    return ResolveFriendCasual(storyGirlAxis, contextByte, date, inputs, random, mp3Equip, history);
            }
            if ((contextByte == 2 || contextByte == 3 || contextByte == 22 || contextByte == 23 || contextByte == 26) &&
                hasFriendCalendar && date != null && inputs.CurrentCharacterType != null &&
                (inputs.NextRandom != null || gameState != null))
            {
                return ResolveFriendCasual(storyGirlAxis, contextByte, date, inputs, random, mp3Equip, history);
            }
            if (hasFriendCalendar && date != null && inputs.CurrentHour != null &&
                inputs.CurrentCharacterType != null && random != null &&
                (contextByte == 4 || contextByte == 6 || contextByte == 10 ||
                 contextByte >= 12 && contextByte <= 18 || contextByte == 25))
            {
                var special = LovePlusNativeSpecialCoordinate.ResolveFriend(storyGirlAxis, contextByte, date,
                    inputs.CurrentHour(), inputs.CurrentCharacterType(storyGirlAxis), random, history, database);
                return special ?? Resolve(storyGirlAxis, 1, 0, inputs, mp3Equip, history);
            }
            // 0x419b00..0x419c84 encodes one fixed selector for each of
            // contexts 19/20/21, with no owner-girl guard. The legacy catalog
            // stores each under its normal script caller's girl axis.
            var compositionGirl = contextByte >= 19 && contextByte <= 21 ? (uint)(contextByte - 19) : storyGirlAxis;
            if (!database.TryGetCoordinateFixedComposition(
                    compositionGirl, contextByte, out var composition))
            {
                return new LovePlusFashionCoordinateResult(
                    contextByte,
                    false,
                    false,
                    contextByte > 32 ? "unresolved-context-1-fallback" :
                    "unresolved-code-bin-resolver",
                    null);
            }

            var conditional = UseConditionalSelector(contextByte, inputs, date, gameState);
            if (!conditional.HasValue)
                return new LovePlusFashionCoordinateResult(contextByte, false, false,
                    "missing-native-lover-runtime-kind", null);
            var dateVariant = date == null ? inputs.Context7DateVariant : WeekVariant(date);
            var serviceVariant = inputs.Context20ServiceVariant;
            if (contextByte == 20 && gameState != null)
            {
                // 0x418d10 enumerates matching FSP rows in source order. The
                // service value is an index into that list, not a variant ID.
                var selector = composition.assignments.First(value => value.slot == 0).selector;
                var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(storyGirlAxis);
                var variants = database.characters.First(value => value.character_axis == axis).records
                    .Where(value => value.family == "cloth" && value.selector == selector).ToArray();
                var index = gameState.ReadU8Flag(LovePlusFashionCoordinateEnvironment.Context20ByteFlag);
                serviceVariant = index != 0 && index < variants.Length
                    ? checked((byte)variants[index].variant) : (byte)0;
            }
            var assignments = composition.assignments.Select(value =>
            {
                var selector = conditional.Value &&
                               value.conditional_selector >= 0
                    ? checked((uint)value.conditional_selector)
                    : checked((uint)value.selector);
                var variant = contextByte == 7
                    ? dateVariant
                    : contextByte == 20 && value.slot == 0
                        ? serviceVariant
                        : checked((byte)value.variant);
                return new LovePlusFashionCoordinateAssignment(
                    value.slot, selector, variant);
            });
            return new LovePlusFashionCoordinateResult(
                contextByte,
                false,
                true,
                conditional.Value
                    ? "conditional"
                    : composition.portable_default_branch,
                assignments, restoreFriendDefaults: hasFriendCalendar);
        }

        private LovePlusFashionCoordinateResult ResolveFriendCasual(uint girl, byte context,
            LovePlusOriginalCalendarDate date, LovePlusFashionCoordinateEnvironment inputs,
            Func<uint, uint> random, uint equip, LovePlusCoordinateHistory history)
        {
            // 0x41aef0 / 0x41efcc prefer a valid temporary descriptor. The
            // shared casual resolver then reuses +0x44 before consuming RNG.
            var restored = (context == 3 || context == 22 || context == 26) && history?.Temporary?.IsValid == true
                ? history.Temporary : history?.Casual?.Cloth[0] >= 0 ? history.Casual : null;
            return new LovePlusFashionCoordinateResult(context, false, true, "native-friend-casual",
                restored != null ? null : LovePlusNativeCasualCoordinate.Resolve(database, girl, date.Month,
                    date.SeasonIndex, inputs.CurrentCharacterType(girl), random, equip,
                    inputs.FriendStoryStage?.Invoke(girl) ?? 0), restoreFriendDefaults: true)
            {
                RestoredClothes = restored?.Copy(),
                UsedCasualResolver = restored != history?.Temporary || restored == null
            };
        }

        internal static byte WeekVariant(LovePlusOriginalCalendarDate date)
        {
            // 0x419840..0x4198b4: days since January 1 plus its Sunday-based
            // weekday, divide by seven, then take parity. Includes partial weeks.
            var current = new DateTime(date.Year, date.Month, date.Day);
            var januaryWeekday = (int)new DateTime(date.Year, 1, 1).DayOfWeek;
            return (byte)(((current.DayOfYear - 1 + januaryWeekday) / 7) & 1);
        }

        private static bool? UseConditionalSelector(
            byte context,
            LovePlusFashionCoordinateEnvironment environment,
            LovePlusOriginalCalendarDate date,
            ScenarioGameState state)
        {
            switch (context)
            {
                case 11:
                    return date != null ? date.SeasonIndex == 3 : environment.UseContext11AlternateDateBranch;
                case 19:
                    if (state == null) return environment.UseContext19ConditionalBranch;
                    if (environment.CurrentLoverGirl?.Invoke() != 0 ||
                        state.ReadBitFlag(LovePlusFashionCoordinateEnvironment.Context19BitFlag) == 0) return false;
                    var saved = state.ReadSavedAppearance(0);
                    if (saved == null || (saved.appearance_flags & 0x40) == 0) return true;
                    var kind = environment.CurrentRuntimeKind?.Invoke(0);
                    return kind.HasValue ? kind.Value == 4 : (bool?)null;
                case 21:
                    return state != null ? environment.CurrentLoverGirl?.Invoke() == 2 &&
                        state.ReadU8Flag(LovePlusFashionCoordinateEnvironment.Context21ByteFlag) != 0 :
                        environment.UseContext21ConditionalBranch;
                default:
                    return false;
            }
        }
    }
}
