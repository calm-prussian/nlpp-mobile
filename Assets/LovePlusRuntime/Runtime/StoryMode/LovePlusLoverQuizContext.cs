using System;

namespace LovePlus.Scenario
{
    /// <summary>Original937 relationship bindings with explicit task ownership.</summary>
    public static class LovePlusLoverQuizContext
    {
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, LovePlusFriendSpotVisitContext visit, DateTime? profileConfessionDate = null,
            bool? sharedMapPresent = null, Func<uint, LovePlusRelationshipState> friendRelationships = null)
            => ConfigureCore(commands, runtime, lover, visit, profileConfessionDate, sharedMapPresent, friendRelationships);

        private static void ConfigureCore(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, LovePlusFriendSpotVisitContext visit, DateTime? profileConfessionDate, bool? sharedMapPresent,
            Func<uint, LovePlusRelationshipState> friendRelationships)
        {
            if (commands == null || runtime == null || lover == null || visit == null)
                throw new ArgumentNullException();
            if (!lover.IsActive || !lover.CharacterType.HasValue || !lover.Feeling.HasValue ||
                !ReferenceEquals(visit.Lover, lover))
                throw new InvalidOperationException("Quiz requires its actual Lover relationship and clock owner.");
            runtime.SpotVisitContext = visit;
            LovePlusQuizCommands.ConfigureSession(runtime, lover, profileConfessionDate);
            new LovePlusLoverReceivedGiftState(runtime.GameState).BindSharedLoverOwner(lover);
            LovePlusRelationshipParameterCommands.Configure(commands, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = runtime.LoverScriptProcess?.Replay ?? 0, ContextMode = 0,
                Lover = lover, Friends = friendRelationships, PlayerState = runtime.GameState
            }, 88, 90, 91, 92);
            //Home/Skip carry the shared Map in Context+68 -> Process+b4.
            //The room queries use this actual transaction's Map/Relationship,
            //including standalone Quiz's explicitly present script context.
            var state = runtime.GameState;
            var process = runtime.LoverScriptProcess;
            LovePlusGirlsRoomQueryCommands.Configure(commands, runtime, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                SharedMapPresent = sharedMapPresent, SharedMapState = state, Lover = lover,
                Validate = () =>
                {
                    //Bootstrap may rebuild SpotVisitContext after configuring
                    //the actual owner. That display/visit projection is not a
                    //lifetime token. Outing can also install its Process later.
                    if (!ReferenceEquals(runtime.GameState, state) ||
                        process != null && !ReferenceEquals(runtime.LoverScriptProcess, process))
                        throw new InvalidOperationException("Quiz relationship/Map queries belong to a retired context.");
                    process = process ?? runtime.LoverScriptProcess;
                }
            });
        }

        //Telephone, invitation and Skip callers share only the established base
        //getters. Their own transaction/relationship writers must not be replaced.
        public static void ConfigureStandalone(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, LovePlusFriendSpotVisitContext visit, DateTime? profileConfessionDate = null,
            Func<uint, LovePlusRelationshipState> friendRelationships = null)
        {
            if (visit == null || visit.NativeDateContextPresent != false)
                throw new InvalidOperationException("Standalone937 requires its known absent Date singleton.");
            ConfigureCore(commands, runtime, lover, visit, profileConfessionDate, true, friendRelationships);
            ConfigureRelationshipCommands(commands, runtime, lover, friendRelationships);
        }

        //The schedule checkpoint owns the relationship and the already-bound
        //KissProcess. Retain that process and its native263/279 handlers.
        public static void ConfigureScheduled(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, LovePlusFriendSpotVisitContext visit, DateTime? profileConfessionDate = null,
            Func<uint, LovePlusRelationshipState> friendRelationships = null)
        {
            if (visit?.NativeDateContextPresent != false || runtime?.LoverScriptProcess?.HasInteractionOwner != true)
                throw new InvalidOperationException("Scheduled937 requires the active non-Date scene interaction owner.");
            ConfigureCore(commands, runtime, lover, visit, profileConfessionDate, true, friendRelationships);
            ConfigureRelationshipCommands(commands, runtime, lover, friendRelationships);
        }

        private static void ConfigureRelationshipCommands(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverModeState lover, Func<uint, LovePlusRelationshipState> friendRelationships)
        {
            LovePlusRelationshipParameterCommands.Configure(commands, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = runtime.LoverScriptProcess?.Replay ?? 0, ContextMode = 0, Lover = lover,
                Friends = friendRelationships, PlayerState = runtime.GameState
            }, 83, 84, 85, 86, 87, 89);
            //3ac40c has no Date singleton in this standalone Quiz task.
            commands.Register(141, context => ScenarioCommandResult.Completed(0), replace: true);
        }

        // The standalone activity can serve food after the questions (native879).
        // Bind its real Clock+24 and scene background to the transaction VM; other
        // callers reuse Configure only for relationship getters and own their clock.
        public static void AttachActivityClock(ScenarioRuntime runtime, LovePlusLoverDayState day)
        {
            if (runtime == null || day == null || !day.HasClockOwner)
                throw new InvalidOperationException("Quiz meal records require the active Lover clock.");
            if (!runtime.ScriptInputClock.HasValue) runtime.BindScriptClock(day.ObservedAt.Value);
            LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(day.Date, day.ElapsedDays,
                () => runtime.ScriptBackground >= 0 ? runtime.ScriptBackground : runtime.SpotVisitContext?.CurrentBackground ?? -1));
        }

        // 3626e8 reads master+18 ->268d84 girl record+30, then274e60.
        // The table at7bd478 maps personality to a zero-based room variant;
        // it is the verified script-personality number minus one for all12 rows.
        public static int BackgroundVariant(int girl, int characterType) =>
            LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl, characterType) - 1;

        private static void RequireSelectedGirl(NativeCommandContext context, LovePlusLoverModeState lover)
        {
            if (context.RequireLastArgument() != (uint)lover.GirlId)
                throw new NotSupportedException("Standalone quiz requested an unbound relationship owner.");
        }
    }
}
