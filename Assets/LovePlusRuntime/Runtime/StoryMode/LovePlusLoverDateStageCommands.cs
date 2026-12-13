using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Bind one stage VM to the existing live date transaction. This
    /// does not start the event, select maps, publish results or render outfits.</summary>
    public static class LovePlusLoverDateStageCommands
    {
        public static LovePlusLoverDateStageContext Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateScriptState date, LovePlusLoverDateEvaluationState evaluation,
            LovePlusLoverDateEntryContext entry, LovePlusLoverModeState transactionLover,
            LovePlusLoverCalendar calendar, LovePlusFriendMailCallbackState playerCallbacks,
            Func<uint, LovePlusRelationshipState> friendRelationships = null, byte scriptReplay = 0,
            LovePlusLoverDateOutfit outfit = null,
            Action<LovePlusLoverDateRainyMapSelection> showRainyMap = null,
            Action<IReadOnlyList<short>> setSpotLabels = null, LovePlusLoverFreeTimeSession freeTime = null,
            LovePlusLoverScriptProcessState process = null, LovePlusLoverDateMailRequests mailRequests = null,
            Action<LovePlusLoverDateCoordinate.PreparedOutfit> presentOutfit = null,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance = null,
            Func<uint, bool> fashionLocked = null)
        {
            if (commands == null || runtime == null || date == null || evaluation == null || entry == null)
                throw new ArgumentNullException();
            if (evaluation.IsReplay != date.IsReplay)
                throw new InvalidOperationException("Date counters and script state must share the Date context replay flag.");
            var relationship = new LovePlusLoverDateRelationshipContext(transactionLover, date, entry.DateType,
                friendRelationships, playerCallbacks);
            var stage = new LovePlusLoverDateStageContext(date, entry);
            void ValidateStageOwner(NativeCommandContext context)
            {
                if (stage.IsDisposed || !ReferenceEquals(context.Runtime, runtime) ||
                    !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                    !ReferenceEquals(date.LiveProcess, stage.Process) ||
                    !ReferenceEquals(runtime.LoverScriptProcess ?? stage.Process, stage.Process))
                    throw new InvalidOperationException("Date command belongs to a retired or different stage.");
            }
            //857/1076 test ==1;89/101/137/138 test !=0. The two gates cannot
            //be flattened into one boolean at this shared binding boundary.
            date.Configure(commands, scriptReplay == 1, relationship.FeelingLevel, scriptReplay, ValidateStageOwner);
            LovePlusLoverFoodSession.ConfigureDateCookingRating(commands, transactionLover, scriptReplay, date);
            relationship.Configure(commands, scriptReplay != 0, scriptReplay);
            evaluation.Configure(commands, scriptReplay != 0);
            LovePlusLoverDateMailRequests.Configure(commands, mailRequests, scriptReplay, runtime);
            new LovePlusLoverDateWeatherContext(date, runtime.GameState, entry, calendar).Configure(commands, runtime,
                () => new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(stage.Process != null, calendar));
            new LovePlusLoverDateArrivalContext(date, entry, transactionLover, calendar).Configure(commands);
            commands.Register(1093, _ => ScenarioCommandResult.Completed(entry.DateType == 3 &&
                LovePlusReviewedStateQueryCommands.IsPremiumTwilightMap(unchecked((short)entry.MainMap)) ? 1u : 0u), replace: true);
            stage.ConfigureHunger(commands);
            stage.Bind(runtime);
            var scriptClock = new DateTime((int)stage.Clock.year, stage.Clock.month, stage.Clock.day,
                stage.Clock.hour, stage.Clock.minute, stage.Clock.second, stage.Clock.millisecond);
            runtime.BindScriptClock(scriptClock, stage.Clock.weekday);
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
            {
                Replay = scriptReplay,
                CalendarMode = process?.ContextClockMode ?? (scriptReplay == 0 ? (byte?)1 : null),
                Clock = () => scriptClock,
                Weekday = () => stage.Clock.weekday,
                Calendar = calendar,
                ActionCategory = () => 0,
                RawBackground = () => LovePlusReviewedStateQueryCommands.RawBackground(runtime),
                EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                FavoriteFashion = (girl, preference) => LovePlusLoverFavoriteFashion.Apply(girl, preference, transactionLover),
                Validate = () =>
                {
                    if (!ReferenceEquals(runtime.LoverDateStageContext, stage))
                        throw new InvalidOperationException("The date query owner has retired.");
                }
            });
            LovePlusTravelPreparationCommands.Bind(runtime, new LovePlusTravelPreparationCommands.Inputs
            {
                Replay = scriptReplay,
                Lover = transactionLover,
                Validate = () =>
                {
                    if (!ReferenceEquals(runtime.LoverDateStageContext, stage))
                        throw new InvalidOperationException("The date preparation owner has retired.");
                }
            });
            LovePlusFashionSeasonCommands.Bind(runtime, new LovePlusFashionSeasonCommands.Inputs
            {
                Month = () => unchecked((sbyte)stage.Clock.month),
                Validate = () =>
                {
                    if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage))
                        throw new InvalidOperationException("The seasonal fashion Process has retired.");
                }
            });
            //3f7ef8/410304: e5==0 or absent Today uses only raw weekday;
            //RTM with Today uses the captured date and its original calendar.
            commands.Register(958, c =>
            {
                if (LovePlusLightweightQueryCommands.TryExecuteBound(c, 958, out var bound)) return bound;
                if (stage.IsDisposed) throw new InvalidOperationException("The school-day query's Date stage has retired.");
                //The admitted task76 context explicitly supplies e5: Skip0,
                //normal1. A caller's observed raw Process field takes priority.
                var mode = stage.Process?.ContextClockMode ?? (entry.IsSkip ? (byte)0 : (byte)1);
                return ScenarioCommandResult.Completed(LovePlusLightweightQueryCommands.IsSchoolHolidayTomorrow(
                    mode, calendar != null, () => stage.Clock.weekday, () => scriptClock, calendar) ? 1u : 0u);
            }, replace: true);
            process = process ?? date.LiveProcess;
            if (runtime.LoverSkinshipHost != null && (process == null || !process.HasInteractionOwner))
                throw new InvalidOperationException("A rendered date interaction requires its initialized ScriptProcess state.");
            // Without +110, original 3f3968 retains the constructor's zero
            // interrupt byte. A present owner must supply its initialized state.
            process = process ?? new LovePlusLoverScriptProcessState(scriptReplay,
                contextClockMode: entry.IsSkip ? (byte)0 : (byte)1);
            if (process.Replay != scriptReplay || (date.LiveProcess != null && date.LiveProcess != process))
                throw new InvalidOperationException("A date cannot replace its live ScriptProcess between stages.");
            date.LiveProcess = process;
            process.RefreshSituation();
            stage.BindProcess(commands, process);
            commands.Register(4, _ => ScenarioCommandResult.Completed(
                (process.ContextClockMode ?? (entry.IsSkip ? (byte)0 : (byte)1)) == 0 ? 1u : 0u), replace: true);
            LovePlusScriptProcessCommands.BindContextMode(runtime, 0);
            LovePlusLoverDateFailureCommands.Bind(runtime, date, stage);
            LovePlusCinemaDateCommands.Bind(runtime, date, entry.ExecutedAt,
                () => runtime.ScriptInputClock,
                girl => new LovePlusLoverRelationshipReadContext(transactionLover, friendRelationships).CharacterType(girl),
                () =>
                {
                    if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage))
                        throw new InvalidOperationException("The cinema Date Process has retired.");
                });
            LovePlusTravelTicketValidity.Configure(commands, () => new DateTime((int)stage.Clock.year,
                stage.Clock.month, stage.Clock.day, stage.Clock.hour, stage.Clock.minute, stage.Clock.second), scriptReplay, calendarPresent: calendar != null);
            LovePlusLoverRtcEventCommands.BindHistory(runtime);
            runtime.ScriptBackground = process.CurrentBackground;
            var extraVisitStatistics = (process.ContextClockMode ?? (entry.IsSkip ? (byte)0 : (byte)1)) != 0;
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate((int)stage.Clock.year, stage.Clock.month, stage.Clock.day,
                    LovePlusOriginalCalendarDateSeed.Id), mode: scriptReplay, lover: transactionLover,
                extra: extraVisitStatistics,
                nativeDateContextPresent: true) { CurrentBackground = process.CurrentBackground };
            LovePlusFriendSpotVisitCommands.BindMapHost(runtime, runtime.GameState, scriptReplay,
                scriptClock, null, extraVisitStatistics, true,
                dateTheaterSelection: () => date.CinemaSelection);
            LovePlusSpotMoodCommands.BindHost(runtime, scriptClock, calendar, runtime.GameState, date);
            LovePlusGirlsRoomQueryCommands.Configure(commands, runtime, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                SharedMapPresent = true, SharedMapState = runtime.GameState, Lover = transactionLover,
                Validate = () =>
                {
                    if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                        runtime.LoverScriptProcess != null && !ReferenceEquals(runtime.LoverScriptProcess, stage.Process))
                        throw new InvalidOperationException("Date room queries belong to a retired Process.");
                }
            });
            LovePlusLoverDateSpotLevel.Configure(commands);
            LovePlusLoverDateCafeSpot.Configure(commands, date);
            LovePlusLoverDateStateCommands.ConfigureStage(commands, new LovePlusLoverDateStateCommands.Inputs(
                date, entry, evaluation, runtime.GameState, relationship.ParameterInputs(scriptReplay)));
            commands.Register(61, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 467u :
                LovePlusLoverDateWalkRules.WalkingBackground(c.RequireLastArgument(), stage.Clock.month)), replace: true);
            if (outfit != null)
                stage.BindFashion(commands, runtime, outfit, new LovePlusLoverFashionHistory(runtime.GameState),
                    scriptReplay, presentOutfit, fashionLocked);
            // The result belongs to the Process shared with earlier stages.
            commands.Register(818, LovePlusLoverDateRainyMapSelection.ReadProcessResult, replace: true);
            commands.Register(124, c =>
            {
                if (scriptReplay != 0) return ScenarioCommandResult.Completed();
                throw new NotSupportedException("The date stage has no map selection presentation host.");
            }, replace: true);
            if (showRainyMap != null) stage.BindRainyMap(commands, runtime, calendar, showRainyMap, scriptReplay);
            commands.Register(146, c =>
            {
                ValidateStageOwner(c);
                var weather = runtime.GameState.NativeWeather.date;
                if (weather == null) throw new InvalidOperationException("Date subspot selection needs its weather owner.");
                var input = LovePlusLoverDateSpotSelection.Input.FromEntry(entry, true,
                    runtime.GameState.ReadBitFlag(0x04000029) != 0, date.IsReplay ? (byte)1 : (byte)0,
                    date.SpecialSpotRandomCache, date.Stage, weather.selected, weather.baseline);
                var prepared = date.PrepareSpotSelection(c.Arguments.Count == 0 ? 0 :
                    unchecked((int)c.RequireLastArgument()), input, runtime.GameState.NextRandom);
                if (prepared.Count > 0)
                {
                    if (setSpotLabels == null)
                        throw new NotSupportedException("Date subspot text slots24..29 have no presentation binding.");
                    setSpotLabels(prepared.LabelMaps);
                }
                return ScenarioCommandResult.Completed(prepared.Count);
            }, replace: true);
            if (freeTime != null)
            {
                freeTime.BindProcess(process);
                freeTime.Configure(commands, date, entry.DateType, transactionLover.Inventory, visibleAppearance);
            }
            else commands.Register(525, c =>
            {
                if (c.Arguments.Count < 2) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                throw new NotSupportedException("The date stage requires a free-time presentation and input host.");
            }, replace: true);
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, relationship.ParameterInputs(scriptReplay, runtime.GameState, () =>
            {
                if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                    !ReferenceEquals(runtime.LoverScriptProcess ?? stage.Process, stage.Process))
                    throw new InvalidOperationException("Date relationship parameters belong to a retired stage.");
            }));
            LovePlusSharedFlagProcessOwners.BindState(runtime, 0, scriptReplay, () =>
            {
                if (stage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, stage) ||
                    !ReferenceEquals(runtime.LoverScriptProcess ?? stage.Process, stage.Process))
                    throw new InvalidOperationException("Shared commands belong to a retired Date stage.");
            });
            LovePlusLoverDateFlowCommands.Seal(commands, runtime, stage, date);
            return stage;
        }
    }
}
