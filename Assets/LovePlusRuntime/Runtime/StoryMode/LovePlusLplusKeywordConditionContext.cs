using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original type0 L+ STAT query. Shared predicates and task-local
    /// fields are independent of the existing type1/type2 common owner inputs.</summary>
    public sealed class LovePlusLplusKeywordConditionContext
    {
        public sealed class Inputs
        {
            public Func<uint> KeywordMode;
            public Func<long> InteractionStartedMilliseconds;
            public Func<byte> ResponseCount;
            //1f5afc initializes+1c toFFFFFFFF; actual task writes+18 girl.
            public uint OtherGirl = uint.MaxValue;
            public Func<long> LastTimedRequestMilliseconds;
            public Func<float?> BatteryLevel;
            //An explicit port capability. Unknown game battery data still
            //rejects; an observed unsupported device disables this feature.
            public Func<bool> LowBatteryReminderAvailable;
            public sbyte? ApplicationFlagB0;
            //405b50/40625c copies raw CondContext to backend+4. Actual+50
            //therefore comes from Process+9c, the Home+14c runtime record.
            public bool? ReadingMonthPresent;
            public LovePlusLplusReadingMonthContext ReadingMonth;
            public Func<DateTime> HardwareClock;
            //Explicit direct-backend fixtures only. Production3f1d9c sets
            //raw+58=0, hence backend+5c is always an observed NULL.
            public bool? FixtureBackend5cPresent;
            public Func<short> FixtureBackend5cField30;
            //For the remaining original feature owners, null means genuinely
            //unobserved. A false observation must come from its actual reader.
            public Func<LovePlusFriendConditionPredicate, bool?> AdditionalCondition;
        }
        private readonly int girl;
        private readonly LovePlusLplusObjectConditionContext common;
        private readonly LovePlusLplusSharedConditions shared;
        private readonly Inputs inputs;
        private readonly ScenarioGameState state;
        private readonly LovePlusProgressionState progression;
        private readonly DateTime clock;
        public LovePlusLplusKeywordConditionContext(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusPlayerProfile profile, LovePlusLoverDayState day, DateTime capturedClock,
            byte action, LovePlusLplusSharedState sharedOwner, Inputs inputs)
        {
            if (state == null || progression == null || profile == null || sharedOwner == null || inputs == null)
                throw new ArgumentNullException();
            girl = progression.LoverMode.GirlId;
            this.state = state; this.progression = progression;
            clock = capturedClock;
            this.inputs = inputs;
            common = new LovePlusLplusObjectConditionContext(state, progression, profile, day,
                capturedClock, action, () => sharedOwner.Level, true);
            shared = new LovePlusLplusSharedConditions(sharedOwner, () => capturedClock,
                inputs.KeywordMode, inputs.InteractionStartedMilliseconds, inputs.ResponseCount);
        }
        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            if (shared.TryEvaluate(predicate.Selector, predicate.Argument, predicate.AuxiliaryArgument,
                predicate.Operand, out var result)) return result;
            var arg = predicate.Argument;
            switch (predicate.Selector)
            {
                case 10:
                    if (arg == 0)
                        return inputs.FixtureBackend5cPresent == true && unchecked((uint)(int)(
                            inputs.FixtureBackend5cField30 ?? throw new NotSupportedException("Explicit backend fixture+5c/+30 is unavailable."))()) >= predicate.AuxiliaryArgument;
                    if (arg == 1) return girl != inputs.OtherGirl;
                    if (arg == 2 || arg == 3 || arg == 5) return false; //Original fixed branches.
                    if (arg == 4)
                    {
                        //3f1d9c always clears raw+58.40625c copies raw at
                        //backend+4, so this independent+5c owner is NULL in
                        //the actual Process path, even when Map is present.
                        if(inputs.FixtureBackend5cPresent!=true)return false;
                        throw new NotSupportedException("Explicit backend fixture+5c category availability is unavailable.");
                    }
                    if (arg > 7) return true;
                    if (arg == 6 || arg == 7)
                    {
                        if (!new LovePlusLoverStatisticsState(state).TryRead(arg == 6 ? 183u : 7u, 0, out var count))
                            throw new NotSupportedException("Original L+ condition10 statistics owner is unavailable.");
                        return count >= predicate.AuxiliaryArgument;
                    }
                    break;
                case 11:
                    if (arg != 1 || shared.Shared.ReadBits(0x30, 0x800000) != 0) return false;
                    if (inputs.LowBatteryReminderAvailable?.Invoke() == false) return false;
                    var last = (inputs.LastTimedRequestMilliseconds ?? throw new NotSupportedException("Original Context+50 is unavailable."))();
                    if (last != 0 && unchecked((LovePlusLplusSharedState.NativeMilliseconds(clock) - last) * 1000000L) <
                        unchecked((long)predicate.AuxiliaryArgument * 60000000000L)) return false;
                    var battery = (inputs.BatteryLevel ?? throw new NotSupportedException("Original hardware battery input is unavailable."))();
                    if (!battery.HasValue || float.IsNaN(battery.Value) || battery < 0 || battery > 1)
                        throw new NotSupportedException("Current platform has no observed battery level.");
                    return battery <= .1f;
                case 12:
                    uint value = arg == 1 ? state.ReadBitFlag(0x04000681) : arg == 0 ?
                        unchecked((uint)(int)(inputs.ApplicationFlagB0 ?? throw new NotSupportedException("Original SystemRoot+b0 is unavailable."))) : 0;
                    //78b438 deliberately uses XOR for its boolean operands.
                    return predicate.Operand switch { 0 => value != 0, 1 => (value ^ 1) != 0, 2 => value >= 1, 3 => value <= 1, 4 => value > 1, 5 => value < 1, _ => false };
                case 47:
                    return CompareSigned((inputs.HardwareClock ??
                        throw new NotSupportedException("Original47 hardware clock is unavailable."))().Month,unchecked((int)arg),predicate.Operand);
                case 121: case 122: case 123:
                    var lover = progression.LoverMode;
                    if (!lover.IsActive || lover.GirlId != girl || lover.Appearance == null || !lover.CharacterType.HasValue)
                        throw new NotSupportedException("Original L+ Lover appearance/personality record is unavailable.");
                    var personality = lover.CharacterType.Value;
                    if (personality < 0 || personality > 3) throw new NotSupportedException("Original L+ appearance table index is outside its native domain.");
                    uint actual;
                    if (predicate.Selector == 121)
                    {
                        var style = lover.Appearance.style_263 ?? throw new NotSupportedException("Original style_263 is unavailable.");
                        actual = style == -1 ? LovePlusLplusKeywordConditionRows.InitialStyle(girl, personality) : unchecked((uint)(int)style);
                    }
                    else if (predicate.Selector == 122)
                    {
                        var palette = lover.Appearance.nightwear_palette_268 ?? throw new NotSupportedException("Original nightwear_palette_268 is unavailable.");
                        actual = palette == 0 ? (personality == 0 || personality == 2 ? 1u : 2u) : palette;
                    }
                    else actual = LovePlusLplusKeywordConditionRows.ClothingPreference(girl, personality);
                    return CompareUnsigned(actual, arg, predicate.Operand);
                case 287: case 288: case 289: case 290:
                    var present = inputs.ReadingMonthPresent ?? (inputs.ReadingMonth != null ? true : (bool?)null);
                    if (present.HasValue)
                    {
                        var owner = present.Value ? inputs.ReadingMonth ?? throw new NotSupportedException("Actual Home+14c reading-month runtime record is unavailable.") : null;
                        var rawState = owner?.State ?? 0;
                        if (predicate.Selector == 289)
                            return CompareUnsigned(rawState, arg == 1 ? 1u : arg == 2 ? 2u : 0u, predicate.Operand);
                        if (predicate.Selector == 288)
                        {
                            if (owner == null || rawState == 0) return false;
                            var now = (inputs.HardwareClock ?? throw new NotSupportedException("Original288 hardware clock is unavailable."))();
                            var elapsedDays = LovePlusLplusSharedState.NativeCalendarDayDifference(owner.OriginMilliseconds,
                                LovePlusLplusSharedState.NativeMilliseconds(now));
                            return elapsedDays >= 0 && CompareUnsigned(unchecked((uint)elapsedDays), arg, predicate.Operand);
                        }
                        uint active = rawState == 0 ? 0u : 1u;
                        if (predicate.Selector == 290) active = rawState != 2 ? 0u : unchecked((uint)(int)owner.Value);
                        if (predicate.Operand == 1) active ^= 1;
                        return arg != 0 ? active != 0 : (active ^ 1) != 0;
                    }
                    break;
            }
            var extra = inputs.AdditionalCondition?.Invoke(predicate);
            if (extra.HasValue) return extra.Value;
            return common.Evaluate(predicate);
        }
        private static bool CompareUnsigned(uint actual, uint expected, short operand) => operand switch
        { 0 => actual == expected, 1 => actual != expected, 2 => actual >= expected, 3 => actual <= expected, 4 => actual > expected, 5 => actual < expected, _ => false };
        private static bool CompareSigned(int actual,int expected,short operand) => operand switch
        { 0 => actual == expected, 1 => actual != expected, 2 => actual >= expected, 3 => actual <= expected, 4 => actual > expected, 5 => actual < expected, _ => false };
        public IReadOnlyCollection<ushort> QueryGroup(LovePlusFriendConditionDatabase database, ushort group)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (group > 999) throw new ArgumentOutOfRangeException(nameof(group));
            var girlCode = girl switch { 0 => "tkn", 1 => "kby", 2 => "ang", _ => throw new InvalidOperationException("No actual L+ girl.") };
            var name = "condition_057" + girlCode + "_love_plus_talk_" + group.ToString("D3");
            return database.Evaluate(name, Evaluate, LovePlusFriendConditionDatabase.OriginalResultCount)
                .Select(row => unchecked((ushort)(row.Token >> 24))).ToArray();
        }
    }
}
