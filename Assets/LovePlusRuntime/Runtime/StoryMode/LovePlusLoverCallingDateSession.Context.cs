using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCallingDateSession
    {
        public LovePlusLoverCallingConditionContext Conditions { get; private set; }
        public LovePlusPlayerProfile Profile { get; private set; }

        public void ConfigureConditions(LovePlusPlayerProfile profile, LovePlusLoverDayState currentDay = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            Profile = profile;
            //3f1d9c uses the captured ScriptProcess clock and transaction owners.
            //Absent schedule-action and room owners remain unavailable.
            var input = new LovePlusLoverDreamProgressionInput(Progression, ExecutionClock,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: State, playerProfile: profile, weatherAvailable: true, currentDay: currentDay)
            { NativeClockTime = ExecutionClock, IsFriendContext = false };
            Conditions = new LovePlusLoverCallingConditionContext(State, input, () => runtime?.ScriptBackground ??
                throw new InvalidOperationException("Calling-date background owner is not bound."), ExecutionClock, profile, Progression.LoverMode);
        }

        private uint FeelingLevel(uint girl)
        {
            if (girl >= 3) return 0;
            var lover = Progression.LoverMode;
            if (girl == lover.GirlId) return (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value);
            var friend = Progression.Relationship(girl);
            return (uint)LovePlusGirlFeelingRules.Level(friend.CharacterType, friend.Feeling);
        }

        //410254 without DatePlay uses268d84: selected Lover, or that girl's
        //Friend record. No ordinary-date skill, protection flag or grade applies.
        private void AddFeeling(uint girl, uint rawDelta)
        {
            if (girl >= 3) return;
            var delta = unchecked((short)rawDelta);
            if (girl == Progression.LoverMode.GirlId) Progression.LoverMode.ApplyDateFeelingDelta(delta);
            else Progression.Relationship(girl).AddFeeling(delta);
        }

        private void ConfigureBasicCommands(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            var lover = Progression.LoverMode;
            var visit = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(
                ExecutionClock.Year, ExecutionClock.Month, ExecutionClock.Day, LovePlusOriginalCalendarDateSeed.Id),
                mode: 0, lover: lover, nativeDateContextPresent: false);
            LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit, Progression.ProfileConfessionDate, friendRelationships: Progression.Relationship);
            // Task 74 borrows the live Home Process context. Visits belong to
            // this meeting transaction and publish with its successful return.
            LovePlusFriendSpotVisitCommands.BindMapHost(runtime, State, ScriptProcess.Replay,
                ExecutionClock, visit.Grade, visit.Extra, visit.NativeDateContextPresent);
            runtime.ScriptClockHour = (byte)ExecutionClock.Hour;
            runtime.ScriptWeather = State.NativeWeather.weather;
            commands.Register(129, c => ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.TimeBandForHour(ExecutionClock.Hour)), replace: true);
            commands.Register(130, c => ScenarioCommandResult.Completed(ExecutionClock.Hour < 5 || ExecutionClock.Hour >= 18 ? 1u : 0u), replace: true);
            //Task74 never creates DatePlay.3add0c/3ada14 stop at the null
            //global owner; they must not leave synthetic persistent native keys.
            commands.Register(137, c => ScenarioCommandResult.Completed(), replace: true);
            commands.Register(138, c => ScenarioCommandResult.Completed(), replace: true);
        }
    }
}
