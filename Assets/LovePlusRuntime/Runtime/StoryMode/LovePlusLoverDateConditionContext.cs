using System;

namespace LovePlus.Scenario
{
    /// <summary>Inputs built by3f1d9c for the four ordinary date event queries.
    /// Reads the current transaction at evaluation time, including RNG, ability
    /// and feeling changes made by earlier commands in this stage.</summary>
    public sealed class LovePlusLoverDateConditionContext : ILovePlusLoverDreamConditionInput
    {
        private readonly ScenarioRuntime runtime;
        private readonly LovePlusLoverDateStageContext stage;
        private readonly LovePlusLoverDateScriptState date;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverCalendar calendar;
        private readonly Func<uint, LovePlusRelationshipState> friends;
        private readonly Func<int, DateTime, bool> specialSpot;
        private readonly LovePlusLoverDreamConditionContext common;

        public LovePlusLoverDateConditionContext(ScenarioRuntime runtime,
            LovePlusLoverDateStageContext stage, LovePlusLoverDateScriptState date,
            LovePlusLoverModeState transactionLover, LovePlusLoverCalendar calendar,
            Func<uint, LovePlusRelationshipState> friendRelationships = null,
            Func<int, DateTime, bool> specialSpotQuery = null)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.stage = stage ?? throw new ArgumentNullException(nameof(stage));
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            lover = transactionLover ?? throw new ArgumentNullException(nameof(transactionLover));
            this.calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            friends = friendRelationships;
            specialSpot = specialSpotQuery;
            common = new LovePlusLoverDreamConditionContext(runtime.GameState, this);
        }

        public DateTime ConditionDate
        {
            get
            {
                var clock = stage.Clock;
                return new DateTime(checked((int)clock.year), clock.month, clock.day,
                    clock.hour, clock.minute, clock.second, clock.millisecond);
            }
        }

        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return Evaluate(predicate.Selector, predicate.Argument, predicate.AuxiliaryArgument, predicate.Operand);
        }

        public bool Evaluate(short selector, uint argument, uint auxiliary, short operand)
        {
            switch (selector)
            {
                case 161:
                    return LovePlusLoverDateLocationConditionRules.MatchesSelectedMap(
                        unchecked((short)date.Destination), argument);
                case 198:
                    // Do not silently choose the absent downloadable-reputation
                    // model. The host must supply the actual SpotMood service.
                    return LovePlusLoverDateLocationConditionRules.EvaluateSpecialSpot(
                        argument, operand, true, date.CheckDateEffect,
                        ConditionDate, specialSpot);
                case 55:
                    if (!runtime.ScriptWeather.HasValue)
                        throw new NotSupportedException("Date condition has no ScriptProcess weather.");
                    var weather = runtime.ScriptWeather.Value;
                    return (argument == 4 ? weather <= 1 : argument == 5 ?
                        weather == 2 || weather == 3 : weather == argument) != (operand != 0);
                case 34: case 35: case 40: case 41:
                case 68: case 69: case 70:
                case 81: case 82: case 83: case 84:
                    return common.Evaluate(selector, argument, auxiliary, operand);
                case 194:
                    // All four original date queries use mode0. Other modes
                    // need Process+e4/e5 inputs that this host does not own yet.
                    if (argument != 0)
                        throw new NotSupportedException("Date random condition needs its additional process flags.");
                    return common.Evaluate(selector, argument, auxiliary, operand);
                default:
                    throw new NotSupportedException("Unbound date event condition " + selector);
            }
        }

        public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
        {
            value = 0;
            switch (field)
            {
                case LovePlusLoverDreamField.CurrentDateTicks:
                    value = ConditionDate.Ticks; return true;
                case LovePlusLoverDreamField.CurrentHour:
                    value = unchecked((sbyte)stage.Clock.hour); return true;
                case LovePlusLoverDreamField.CalendarSpecialDayMatch:
                    if (!calendar.TryMatches(ConditionDate, unchecked((uint)index), out var matches)) return false;
                    value = matches ? 1 : 0; return true;
                case LovePlusLoverDreamField.Owner24Stat0Value:
                    if (index < 0 || index >= 4) return false;
                    value = new LovePlusPlayerAbilityState(runtime.GameState).Get(index); return true;
                case LovePlusLoverDreamField.RelationshipType:
                case LovePlusLoverDreamField.RelationshipFeeling:
                    if (index < 0 || index >= 3) return false;
                    if (lover.NativeMode == 2 && lover.GirlId == index)
                    {
                        var native = field == LovePlusLoverDreamField.RelationshipType ?
                            lover.CharacterType : lover.Feeling;
                        if (!native.HasValue) return false;
                        value = native.Value; return true;
                    }
                    var relationship = friends?.Invoke((uint)index);
                    if (relationship == null) return false;
                    value = field == LovePlusLoverDreamField.RelationshipType ?
                        relationship.CharacterType : relationship.Feeling;
                    return true;
                default: return false;
            }
        }

        public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
    }
}
