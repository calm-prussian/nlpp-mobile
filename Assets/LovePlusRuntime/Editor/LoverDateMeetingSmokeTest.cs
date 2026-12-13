using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original p900 preparation followed by t900 meeting, sharing one
    /// uncommitted transaction. Headless presentation acknowledgements are not
    /// model, outfit, optional touch, or natural DatePlay entry acceptance.</summary>
    public static class LoverDateMeetingSmokeTest
    {
        public static void RunFromCommandLine() => RunScenarios(false);

        public static void RunTravelFromCommandLine() => RunScenarios(true);

        public static void RunWalkingFromCommandLine() => RunScenarios(true, true);

        public static void RunArrivalFromCommandLine() => RunScenarios(true, true, true);

        public static void RunLocationFromCommandLine() => RunScenarios(true, true, true, true);

        public static void RunFreeTimeFromCommandLine() => RunScenarios(true, true, true, true, true);

        public static void AuditFreeTimeContinuationFromCommandLine()
        {
            LoverScriptProcessSmokeTest.RunFromCommandLine();
            LoverFreeTimeSmokeTest.RunFromCommandLine();
            RunFreeTimeFromCommandLine();
        }

        public static void RunReturnFromCommandLine() => RunScenarios(true, true, true, true, true, true);

        public static void AuditAfterFreeTimeFromCommandLine()
        {
            LoverDateResultsSmokeTest.RunFromCommandLine();
            LoverDateQuestHistorySmokeTest.RunFromCommandLine();
            LoverDateOutfitCompletionSmokeTest.RunFromCommandLine();
            LoverDateMailSmokeTest.RunFromCommandLine();
            LoverFreeTimeSmokeTest.RunFromCommandLine();
            LoverDatePreparationSmokeTest.RunFromCommandLine();
            LoverDateWalkRulesSmokeTest.RunUmbrellaFromCommandLine();
            LoverDateStageClockSmokeTest.RunFromCommandLine();
            RunReturnFromCommandLine();
        }

        private static void RunScenarios(bool includeTravel, bool includeWalking = false, bool includeArrival = false,
            bool includeLocation = false, bool completeFreeTime = false, bool afterFreeTime = false)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var preparationRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003840001000000UL);
            var resolver = new LovePlusLoverDateStageResolver(LovePlusFriendConditionDatabase.LoadFromResources());
            var backgroundDocument = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                "resource/animations/runtime/unity_backgrounds_v1.json")));
            var outputs = new List<object>();
            var travelOutputs = new List<object>();
            var travelFailures = new List<string>();
            var walkingOutputs = new List<object>();
            var walkingFailures = new List<string>();
            var arrivalOutputs = new List<object>();
            var arrivalFailures = new List<string>();
            var locationOutputs = new List<object>();
            var locationFailures = new List<string>();
            var choiceCount = 0;
            var arrivalValues = new HashSet<uint>();
            foreach (var caseIndex in Enumerable.Range(0, 4))
            {
                var rainy = caseIndex == 3;
                var minutesLate = rainy ? 0 : new[] { -10, 0, 20 }[caseIndex];
                //2012-06-10: original5d2a94 returnsfalse for this profile;
                //the original seeded weather resolver at18:00 returnsrain2.
                var scheduled = rainy ? new DateTime(2012, 6, 10, 18, 0, 0) : new DateTime(2012, 4, 15, 12, 0, 0);
                var executed = scheduled.AddMinutes(minutesLate);
                var confession = new DateTime(2012, 4, 9);
                var live = new LovePlusProgressionState();
                live.LoverMode.CompleteConfession(0, live.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var liveGame = new ScenarioGameState();
                new LovePlusLoverFashionHistory(liveGame).InitializeNewSave();
                new LovePlusLoverStatisticsState(liveGame).InitializeNewSave();
                new LovePlusQuestOutcomeHistory(liveGame).InitializeNewSave();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(liveGame).Set(axis, 255);
                var baselineGame = JsonConvert.SerializeObject(liveGame.CaptureSnapshot());
                var originalSave = LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch);
                var baselineProgression = JsonConvert.SerializeObject(originalSave.progression);
                var game = ScenarioGameState.FromSnapshot(liveGame.CaptureSnapshot());
                var progression = LovePlusSaveCodec.Restore(originalSave).Progression;
                var lover = progression.LoverMode;
                var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
                var calendar = new LovePlusLoverCalendar(profile, confession, 0);
                var appointments = new LovePlusLoverAppointmentState();
                appointments.BeginDraft(0); appointments.SelectDate(scheduled);
                appointments.SelectSpot(201); appointments.CommitDraft(false);
                var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, executed);
                Require(LovePlusLoverWeatherResolver.TryResolveDateEntry(executed, scheduled,
                    calendar.ForcedSunny(executed), out var weather, out var wind) && weather.selected == (rainy ? 2u : 0u),
                    "Meeting fixture lost its calendar-resolved weather.");
                game.NativeWeather.date = weather;
                game.NativeWeather.ChangeWeather(weather.Weather); game.NativeWeather.ChangeWind(wind);
                // Fixture has no extra-content special-item service unlocks.
                var outfit = LovePlusLoverDateOutfit.PrepareOrdinary(game, lover, entry, _ => false);
                var inventory = new LovePlusLoverItemInventory();
                var preparation = LovePlusLoverDatePreparation.CreateOrdinary(game, inventory, profile,
                    confession, entry, calendar);
                var date = preparation.ScriptState;
                var evaluation = new LovePlusLoverDateEvaluationState();
                //Explicit fixture for the normal Mail owner bank; it is kept
                //in the transaction and is not a claim of inbox delivery.
                var returnMail = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                    { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() });
                var relationship = new LovePlusLoverDateRelationshipContext(lover, date, entry.DateType,
                    girl => progression.Relationship(girl), progression.FriendMode.MailCallbacks);
                var stage = new LovePlusLoverDateStageContext(date, entry);
                var background = new ResolvedBackground(backgroundDocument, stage.Clock.month, stage.Clock.hour);
                var presentation = new Presentation();
                var firstCommands = LovePlusNativeCommands.CreateDefault(presentation,
                    background: background, sceneDataCatalog: preparationRoute.Presentations);
                var first = new ScenarioRuntime(game, firstCommands,
                    new SceneDataPresentationDispatchHandler(preparationRoute.Presentations, presentation), preparationRoute.Scripts);
                stage.Bind(first);
                var selections = 0;
                preparation.Configure(firstCommands, first, executed, native =>
                {
                    if (native != 135) throw new NotSupportedException("Unexpected preparation selector " + native);
                    // Original selectable grades; zero is a legal allocation and
                    // avoids introducing an ability-driven weather/arrival override.
                    preparation.SelectAbility(new[] { 0, 0, 0, 0 }); selections++;
                    return ScenarioCommandResult.Completed();
                });
                evaluation.Configure(firstCommands);
                relationship.Configure(firstCommands);
                RejectFallbacks(firstCommands);
                Run(first, first.Start(preparationRoute.ScenarioObject, 0), false, presentation);
                Require(selections == 1 && date.Stage == 2, "Original preparation did not select once and advance to stage2.");
                preparation.CompletePreparation(lover);
                var prepared = JsonConvert.SerializeObject(date.CaptureSnapshot());
                var token = resolver.Resolve(0, lover.CharacterType.Value, date.Stage);
                var meetingRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                LovePlusLoverDateStageContext meetingStage = null;
                var menuOpens = 0;
                var commands = LovePlusNativeCommands.CreateDefault(presentation,
                    background: background, sceneDataCatalog: meetingRoute.Presentations,
                    createAllWaitTicket: () => meetingStage?.RainyMap?.PendingTicket);
                var runtime = new ScenarioRuntime(game, commands,
                    new SceneDataPresentationDispatchHandler(meetingRoute.Presentations, presentation), meetingRoute.Scripts);
                meetingStage = LovePlusLoverDateStageCommands.Configure(commands, runtime, date, evaluation, entry, lover,
                    calendar, progression.FriendMode.MailCallbacks, progression.Relationship, outfit: outfit,
                    showRainyMap: menu => { menuOpens++; Require(menu.IsPending, "Map menu opened without a pending owner."); });
                runtime.LoverSkinshipHost = new LovePlusLoverSkinshipHost(game, lover,
                    () => date.CurrentBackground,
                    id => throw new NotSupportedException("Mandatory interaction reached: " + id));
                runtime.LoverSkinshipHost.ConfigureRenewalPresentation(request =>
                    throw new NotSupportedException("Mandatory renewal reached: " + request));
                RejectFallbacks(commands);
                var meetingCoordinateRandom = ObserveCoordinateRandom(runtime, game, "meeting");
                var trace = new List<string>();
                var nativeIds = new List<long>();
                uint? observedArrival = null;
                int? arrivalPoints = null;
                runtime.NativeCommandStarted += c =>
                {
                    if (!AllowedMeetingCommands.Contains(c.Operation.function_id))
                        throw new NotSupportedException("Unbound meeting gameplay command " + c.Operation.function_id +
                            " " + c.Operation.function + " args=" + string.Join(",", c.Arguments));
                };
                runtime.NativeCommandExecuted += (c, result) =>
                {
                    nativeIds.Add(c.Operation.function_id);
                    trace.Add(c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                    if (c.Operation.function_id == 124)
                        Require(!result.IsSuspended && meetingStage.RainyMap.IsPending, "124 must open before native1 waits.");
                    if (c.Operation.function_id == 140) observedArrival = result.ReturnValue;
                    if (c.Operation.function_id == 138 && !arrivalPoints.HasValue)
                    {
                        arrivalPoints = evaluation.Points;
                        Require(evaluation.PossiblePoints == 10, "Original arrival did not create ten possible points.");
                    }
                };
                var dialogueBefore = presentation.DialogueCount;
                var choiceBefore = presentation.Choices.Count;
                try { Run(runtime, runtime.Start(meetingRoute.ScenarioObject, 0), false, presentation, () => meetingStage.RainyMap); }
                finally { meetingStage.Dispose(); }
                Require(meetingCoordinateRandom.Count > 0, "Original meeting never executed its outfit reuse command43.");
                Require(observedArrival.HasValue && arrivalPoints.HasValue, "Meeting omitted original arrival/evaluation.");
                var expectedPoints = new[] { 10, 7, 3, 0, 0 }[observedArrival.Value];
                Require(arrivalPoints.Value == expectedPoints, "Arrival branch used the wrong original138 operand order.");
                Require(presentation.DialogueCount > dialogueBefore && background.Resolutions > 0,
                    "Original meeting did not present dialogue/resolved background.");
                Require(date.Stage != 2, "Meeting completed without choosing its original next stage.");
                Require(JsonConvert.SerializeObject(liveGame.CaptureSnapshot()) == baselineGame &&
                    JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch).progression) == baselineProgression,
                    "Meeting published transaction changes before date return.");
                arrivalValues.Add(observedArrival.Value);
                var choiceSignature = string.Join("|", presentation.Choices.Skip(choiceBefore));
                if (!rainy) choiceCount += presentation.Choices.Count - choiceBefore;
                if (rainy)
                {
                    var opened = nativeIds.IndexOf(124);
                    var waited = opened < 0 ? -1 : nativeIds.FindIndex(opened + 1, value => value == 1);
                    var read = waited < 0 ? -1 : nativeIds.FindIndex(waited + 1, value => value == 818);
                    var replaced = read < 0 ? -1 : nativeIds.FindIndex(read + 1, value => value == 840);
                    Require(menuOpens == 1 && opened >= 0 && waited > opened && read > waited && replaced > read,
                        "Original rainy meeting omitted124→1→818→840.");
                    Require(date.MainMap != 201 && date.MainMap == meetingStage.RainyMap.SelectedMap,
                        "Original rainy choice did not replace the date's main map.");
                }
                else Require(menuOpens == 0, "Sunny fixture unexpectedly requested a rainy map.");
                outputs.Add(new { rainy, scheduled, minutesLate, menuOpens, token = token.ToString("x16"), observedArrival,
                    arrivalPoints, nextStage = date.Stage, choices = choiceSignature, trace,
                    prepared = JsonConvert.DeserializeObject(prepared), date = date.CaptureSnapshot(),
                    evaluation = evaluation.CaptureSnapshot(), callbacks = progression.FriendMode.MailCallbacks,
                    coordinateRandom = meetingCoordinateRandom,
                    background = background.CurrentScriptBackground });
                if (includeTravel)
                {
                    Require(date.Stage == 4, "Meeting did not hand off to original travel stage4.");
                    var travelToken = resolver.Resolve(0, lover.CharacterType.Value, date.Stage);
                    Require(travelToken != 0, "Original stage4 STAT has no route for the current Lover personality.");
                    var travelRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, travelToken);
                    LovePlusLoverDateStageContext travelStage = null;
                    var travelCommands = LovePlusNativeCommands.CreateDefault(presentation,
                        background: background, sceneDataCatalog: travelRoute.Presentations,
                        createAllWaitTicket: () => travelStage?.RainyMap?.PendingTicket);
                    var travelRuntime = new ScenarioRuntime(game, travelCommands,
                        new SceneDataPresentationDispatchHandler(travelRoute.Presentations, presentation), travelRoute.Scripts);
                    travelStage = LovePlusLoverDateStageCommands.Configure(travelCommands, travelRuntime, date,
                        evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                        progression.Relationship, outfit: outfit,
                        showRainyMap: menu => Require(menu.IsPending, "Travel map menu has no pending owner."));
                    travelRuntime.LoverSkinshipHost = new LovePlusLoverSkinshipHost(game, lover,
                        () => date.CurrentBackground,
                        id => throw new NotSupportedException("Mandatory travel interaction reached: " + id));
                    travelRuntime.LoverSkinshipHost.ConfigureRenewalPresentation(request =>
                        throw new NotSupportedException("Mandatory travel renewal reached: " + request));
                    RejectFallbacks(travelCommands);
                    var travelCoordinateRandom = ObserveCoordinateRandom(travelRuntime, game, "travel");
                    var travelTrace = new List<string>();
                    string pendingNative = null;
                    travelRuntime.NativeCommandStarted += c =>
                    {
                        pendingNative = c.Operation.function_id + " " + c.Operation.function +
                            " args=" + string.Join(",", c.Arguments);
                        if (!AllowedTravelCommands.Contains(c.Operation.function_id))
                            throw new NotSupportedException("Unbound travel gameplay command " + pendingNative);
                    };
                    travelRuntime.NativeCommandExecuted += (c, result) =>
                    {
                        travelTrace.Add(c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                        pendingNative = null;
                    };
                    var travelChoiceBefore = presentation.Choices.Count;
                    string failure = null;
                    try
                    {
                        Run(travelRuntime, travelRuntime.Start(travelRoute.ScenarioObject, 0), false, presentation,
                            () => travelStage.RainyMap);
                        Require(travelCoordinateRandom.Count > 0, "Original travel never executed its outfit reuse command43.");
                        Require(date.Stage != 4, "Original travel returned without selecting its next stage.");
                        if (rainy) Require(date.Stage == 6, "Rainy map102 travel no longer reaches original stage6.");
                    }
                    catch (Exception error)
                    {
                        failure = error.ToString();
                        travelFailures.Add("case" + caseIndex + ": " + pendingNative + "; " + error.Message);
                    }
                    finally { travelStage.Dispose(); }
                    Require(JsonConvert.SerializeObject(liveGame.CaptureSnapshot()) == baselineGame &&
                        JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch).progression) == baselineProgression,
                        "Travel published transaction changes before date return.");
                    travelOutputs.Add(new { rainy, scheduled, minutesLate, characterType = lover.CharacterType.Value,
                        token = travelToken.ToString("x16"),
                        nextStage = date.Stage, pendingNative, failure, trace = travelTrace,
                        choices = presentation.Choices.Skip(travelChoiceBefore).ToArray(),
                        location = travelRuntime.CaptureDebugSnapshot().location,
                        date = date.CaptureSnapshot(), evaluation = evaluation.CaptureSnapshot(),
                        coordinateRandom = travelCoordinateRandom,
                        background = background.CurrentScriptBackground });
                    if (includeWalking && failure == null)
                    {
                        Require(date.Stage == 6, "Original travel did not select walking stage6.");
                        var walkingToken = resolver.Resolve(0, lover.CharacterType.Value, date.Stage);
                        Require(walkingToken != 0, "Original stage6 STAT has no route for the current Lover personality.");
                        var walkingRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, walkingToken);
                        LovePlusLoverDateStageContext walkingStage = null;
                        var walkingCommands = LovePlusNativeCommands.CreateDefault(presentation,
                            background: background, sceneDataCatalog: walkingRoute.Presentations,
                            createAllWaitTicket: () => walkingStage?.RainyMap?.PendingTicket);
                        var walkingRuntime = new ScenarioRuntime(game, walkingCommands,
                            new SceneDataPresentationDispatchHandler(walkingRoute.Presentations, presentation), walkingRoute.Scripts);
                        walkingStage = LovePlusLoverDateStageCommands.Configure(walkingCommands, walkingRuntime, date,
                            evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                            progression.Relationship, outfit: outfit,
                            showRainyMap: menu => Require(menu.IsPending, "Walking map menu has no pending owner."));
                        walkingRuntime.LoverSkinshipHost = new LovePlusLoverSkinshipHost(game, lover,
                            () => date.CurrentBackground,
                            id => throw new NotSupportedException("Mandatory walking interaction reached: " + id));
                        walkingRuntime.LoverSkinshipHost.ConfigureRenewalPresentation(request =>
                            throw new NotSupportedException("Mandatory walking renewal reached: " + request));
                        RejectFallbacks(walkingCommands);
                        var walkingCoordinateRandom = ObserveCoordinateRandom(walkingRuntime, game, "walking");
                        var umbrellaEvidence = ObserveUmbrellaState(walkingRuntime, game, date, walkingStage.Process);
                        var walkingTrace = new List<string>();
                        string walkingNative = null;
                        uint? walkingBackground = null;
                        var actionPlanQueries = 0;
                        walkingRuntime.NativeCommandStarted += c =>
                        {
                            walkingNative = c.Operation.function_id + " " + c.Operation.function +
                                " args=" + string.Join(",", c.Arguments);
                            if (!AllowedWalkingCommands.Contains(c.Operation.function_id))
                                throw new NotSupportedException("Unbound walking gameplay command " + walkingNative);
                        };
                        walkingRuntime.NativeCommandExecuted += (c, result) =>
                        {
                            walkingTrace.Add(c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                            if (c.Operation.function_id == 61) walkingBackground = result.ReturnValue;
                            if (c.Operation.function_id == 152)
                            {
                                actionPlanQueries++;
                                Require(result.ReturnValue == 0, "Zero-allocation walking unexpectedly acquired an action-plan effect.");
                            }
                            walkingNative = null;
                        };
                        var walkingChoiceBefore = presentation.Choices.Count;
                        string walkingFailure = null;
                        try
                        {
                            Run(walkingRuntime, walkingRuntime.Start(walkingRoute.ScenarioObject, 0), false, presentation,
                                () => walkingStage.RainyMap);
                            Require(walkingCoordinateRandom.Count > 0, "Original walking omitted outfit reuse command43.");
                            Require(walkingBackground == (rainy ? 468u : 474u), "Original walking used the wrong map61 background.");
                            Require(actionPlanQueries > 0, "Original walking did not query its action-plan owner.");
                            if (rainy)
                                foreach (var native in new[] { 1005, 1006, 1007, 601 })
                                    Require(walkingTrace.Any(value => value.StartsWith(native + "(")),
                                        "Original rainy walking omitted umbrella command" + native + ".");
                            Require(date.Stage != 6, "Original walking returned without selecting its next stage.");
                        }
                        catch (Exception error)
                        {
                            walkingFailure = error.ToString();
                            walkingFailures.Add("case" + caseIndex + ": " + walkingNative + "; " + error.Message);
                        }
                        finally { walkingStage.Dispose(); }
                        Require(JsonConvert.SerializeObject(liveGame.CaptureSnapshot()) == baselineGame &&
                            JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch).progression) == baselineProgression,
                            "Walking published transaction changes before date return.");
                        walkingOutputs.Add(new { rainy, scheduled, minutesLate, characterType = lover.CharacterType.Value,
                            token = walkingToken.ToString("x16"), nextStage = date.Stage,
                            pendingNative = walkingNative, failure = walkingFailure, trace = walkingTrace,
                            walkingBackground, actionPlanQueries, umbrellaEvidence,
                            choices = presentation.Choices.Skip(walkingChoiceBefore).ToArray(),
                            location = walkingRuntime.CaptureDebugSnapshot().location,
                            date = date.CaptureSnapshot(), evaluation = evaluation.CaptureSnapshot(),
                            coordinateRandom = walkingCoordinateRandom, background = background.CurrentScriptBackground });
                        if (includeArrival && walkingFailure == null)
                        {
                            Require(date.Stage == 10, "Original walking did not select arrival stage10.");
                            var arrivalToken = resolver.Resolve(0, lover.CharacterType.Value, date.Stage);
                            Require(arrivalToken != 0, "Original stage10 STAT has no route for the current Lover personality.");
                            var arrivalRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, arrivalToken);
                            var spotLabels = Array.Empty<short>();
                            var spotLabelBindings = new List<object>();
                            LovePlusLoverDateStageContext arrivalStage = null;
                            var arrivalCommands = LovePlusNativeCommands.CreateDefault(presentation,
                                background: background, sceneDataCatalog: arrivalRoute.Presentations,
                                createAllWaitTicket: () => arrivalStage?.RainyMap?.PendingTicket);
                            var arrivalRuntime = new ScenarioRuntime(game, arrivalCommands,
                                new SceneDataPresentationDispatchHandler(arrivalRoute.Presentations, presentation), arrivalRoute.Scripts);
                            arrivalStage = LovePlusLoverDateStageCommands.Configure(arrivalCommands, arrivalRuntime, date,
                                evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                                progression.Relationship, outfit: outfit,
                                showRainyMap: menu => Require(menu.IsPending, "Arrival map menu has no pending owner."),
                                setSpotLabels: maps =>
                                {
                                    spotLabels = maps.ToArray();
                                    spotLabelBindings.Add(maps.Select((map, index) => new { slot = 24 + index, map }).ToArray());
                                });
                            arrivalRuntime.LoverSkinshipHost = new LovePlusLoverSkinshipHost(game, lover,
                                () => date.CurrentBackground,
                                id => throw new NotSupportedException("Mandatory arrival interaction reached: " + id));
                            arrivalRuntime.LoverSkinshipHost.ConfigureRenewalPresentation(request =>
                                throw new NotSupportedException("Mandatory arrival renewal reached: " + request));
                            RejectFallbacks(arrivalCommands);
                            var arrivalCoordinateRandom = ObserveCoordinateRandom(arrivalRuntime, game, "arrival");
                            var spotSelectionEvidence = ObserveSpotSelection(arrivalRuntime, game, date, () => spotLabels);
                            var arrivalTrace = new List<string>();
                            string arrivalNative = null;
                            arrivalRuntime.NativeCommandStarted += c =>
                            {
                                arrivalNative = c.Operation.function_id + " " + c.Operation.function +
                                    " args=" + string.Join(",", c.Arguments);
                                if (c.Operation.function_id == 602 ||
                                    c.Operation.function_id == 133 && c.Arguments.Count > 0 &&
                                    (c.RequireLastArgument() == 12 || c.RequireLastArgument() == 21))
                                    throw new NotSupportedException("Minigame handoff is excluded from this ordinary arrival fixture: " + arrivalNative);
                                if (!AllowedArrivalCommands.Contains(c.Operation.function_id))
                                    throw new NotSupportedException("Unbound arrival gameplay command " + arrivalNative);
                            };
                            arrivalRuntime.NativeCommandExecuted += (c, result) =>
                            {
                                arrivalTrace.Add(c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                                arrivalNative = null;
                            };
                            var arrivalChoiceBefore = presentation.Choices.Count;
                            string arrivalFailure = null;
                            try
                            {
                                Run(arrivalRuntime, arrivalRuntime.Start(arrivalRoute.ScenarioObject, 0), false, presentation,
                                    () => arrivalStage.RainyMap);
                                Require(date.Stage != 10, "Original arrival returned without selecting its next stage.");
                                Require(date.Stage != 12 && date.Stage != 21, "Arrival entered an excluded minigame stage.");
                                foreach (var native in new[] { 146, 147, 817 })
                                    Require(arrivalTrace.Any(value => value.StartsWith(native + "(")),
                                        "Original ordinary arrival omitted subspot command" + native + ".");
                                if (!rainy) Require(date.SelectedSpot == 10704, "First real map201 choice did not select original subspot10704.");
                                VerifySpotSnapshotIsolation(date);
                            }
                            catch (Exception error)
                            {
                                arrivalFailure = error.ToString();
                                arrivalFailures.Add("case" + caseIndex + ": " + arrivalNative + "; " + error.Message);
                            }
                            finally { arrivalStage.Dispose(); }
                            Require(JsonConvert.SerializeObject(liveGame.CaptureSnapshot()) == baselineGame &&
                                JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch).progression) == baselineProgression,
                                "Arrival published transaction changes before date return.");
                            arrivalOutputs.Add(new { rainy, scheduled, minutesLate, characterType = lover.CharacterType.Value,
                                token = arrivalToken.ToString("x16"), nextStage = date.Stage,
                                pendingNative = arrivalNative, failure = arrivalFailure, trace = arrivalTrace,
                                choices = presentation.Choices.Skip(arrivalChoiceBefore).ToArray(),
                                location = arrivalRuntime.CaptureDebugSnapshot().location,
                                date = date.CaptureSnapshot(), evaluation = evaluation.CaptureSnapshot(),
                                spotLabelBindings, spotSelectionEvidence,
                                coordinateRandom = arrivalCoordinateRandom, background = background.CurrentScriptBackground });
                            if (includeLocation && arrivalFailure == null)
                            {
                                Require(date.Stage == 11, "Arrival did not select ordinary location stage11.");
                                var locationToken = resolver.Resolve(0, lover.CharacterType.Value, date.Stage);
                                var visits = date.CaptureLocationVisits();
                                var statistics = new LovePlusLoverStatisticsState(game);
                                LovePlusLoverDateLocationVisitHost.BeforeStageScript(date.Stage,
                                    (short)date.Destination, entry, statistics, visits);
                                date.StoreLocationVisits(visits);
                                Require(statistics.TryReadDateLocation(0, out var historyMap, out var historyClock) &&
                                    historyMap == entry.MainMap && historyClock.hour == entry.ExecutedAt.Hour,
                                    "Host must record original appointment map/time, including rain re-selection.");
                                Require(visits.CaptureSnapshot().count == 1 &&
                                    visits.CaptureSnapshot().submaps[0] == date.SelectedSpot,
                                    "Host did not append selected submap before Start.");
                                Require(locationToken != 0, "Original stage11 STAT has no route.");
                                var locationRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, locationToken);
                                var locationCommands = LovePlusNativeCommands.CreateDefault(presentation,
                                    background: background, sceneDataCatalog: locationRoute.Presentations);
                                var locationRuntime = new ScenarioRuntime(game, locationCommands,
                                    new SceneDataPresentationDispatchHandler(locationRoute.Presentations, presentation), locationRoute.Scripts);
                                var locationStage = LovePlusLoverDateStageCommands.Configure(locationCommands, locationRuntime, date,
                                    evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                                    progression.Relationship, outfit: outfit);
                                var conditions = new LovePlusLoverDateConditionContext(locationRuntime, locationStage, date,
                                    lover, calendar, progression.Relationship, (selector, clock) =>
                                        LovePlusRenewalEnvironment.ResolveWithoutReputation(selector, clock,
                                            query => calendar.TryMatches(clock, (uint)query, out var matches) ? matches :
                                                throw new NotSupportedException("Missing calendar query " + query),
                                            LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock)).SpecialSpot);
                                var friendshipBeforeLocation = lover.Friendship.Value;
                                var selectedEvents = new List<string>();
                                LovePlusLoverDateEventCommands.Configure(locationCommands, locationRuntime, date, conditions,
                                    new LovePlusLoverDateEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()),
                                    selected: candidate => selectedEvents.Add((candidate?.Token ?? 0).ToString("x16")));
                                RejectFallbacks(locationCommands);
                                var locationTrace = new List<string>();
                                string locationNative = null, locationFailure = null;
                                locationRuntime.NativeCommandStarted += c =>
                                {
                                    locationNative = c.Operation.function_id + " " + c.Operation.function +
                                        " args=" + string.Join(",", c.Arguments);
                                    if (!AllowedLocationCommands.Contains(c.Operation.function_id))
                                        throw new NotSupportedException("Unbound location gameplay command " + locationNative);
                                };
                                locationRuntime.NativeCommandExecuted += (c, result) =>
                                {
                                    locationTrace.Add(c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                                    locationNative = null;
                                };
                                locationRuntime.ExecutionResumed += (ticket, value) =>
                                {
                                    if (ticket.Kind == ScenarioTicketKind.Choice)
                                        throw new NotSupportedException("Location choice requires its original process replay-recording gate.");
                                };
                                try
                                {
                                    Run(locationRuntime, locationRuntime.Start(locationRoute.ScenarioObject, 0), false, presentation);
                                    Require(selectedEvents.Count > 0 && selectedEvents.All(token => token != "0000000000000000"),
                                        "Location skipped actual event selection.");
                                    Require(date.Stage == 14, "Location event did not select original free-time stage14.");
                                    Require(lover.Friendship == Math.Min(0x183b2, friendshipBeforeLocation + 2) &&
                                        lover.PreviousFriendship == friendshipBeforeLocation,
                                        "Location84 did not update the transaction Lover current/previous.");
                                    var recording = date.CaptureSnapshot().event_recording;
                                    Require(recording.pending == 1 && recording.index == 0 &&
                                        BitConverter.ToUInt64(recording.records, 0).ToString("x16") == selectedEvents.Last(),
                                        "Headless location lost its selected token or committed appearance before it was shown.");
                                    var freeTimeToken = resolver.Resolve(lover.GirlId, lover.CharacterType.Value, date.Stage);
                                    var freeTimeRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, freeTimeToken);
                                    var freeTimeShown = false;
                                    using (var freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => freeTimeShown = true,
                                        generation => { }))
                                    {
                                        var freeCommands = LovePlusNativeCommands.CreateDefault(presentation, background: background,
                                            sceneDataCatalog: freeTimeRoute.Presentations, createAllWaitTicket: freeTime.CreateAllWaitTicket);
                                        var freeRuntime = new ScenarioRuntime(game, freeCommands,
                                            new SceneDataPresentationDispatchHandler(freeTimeRoute.Presentations, presentation), freeTimeRoute.Scripts);
                                        using (var freeStage = LovePlusLoverDateStageCommands.Configure(freeCommands, freeRuntime, date,
                                            evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                                            progression.Relationship, outfit: outfit, freeTime: freeTime))
                                        {
                                            RejectFallbacks(freeCommands);
                                            freeRuntime.NativeCommandStarted += c =>
                                            {
                                                if (!AllowedFreeTimeCommands.Contains(c.Operation.function_id))
                                                    throw new NotSupportedException("Unbound free-time entry command " + c.Operation.function_id);
                                            };
                                            freeRuntime.NativeCommandExecuted += (c, result) => locationTrace.Add(
                                                "free:" + c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                                            Run(freeRuntime, freeRuntime.Start(freeTimeRoute.ScenarioObject, 0), false, presentation,
                                                stopAtTicket: ticket => ticket == freeTime.CreateAllWaitTicket());
                                            Require(freeTimeShown && freeRuntime.Status == ScenarioRuntimeStatus.Suspended &&
                                                freeRuntime.PendingTicket == freeTime.CreateAllWaitTicket() &&
                                                !freeTime.IsComplete(freeRuntime.PendingTicket) && date.Stage == 14,
                                                "Stage14 did not remain suspended for genuine free-time input.");
                                            Require(freeTime.Request.Girl == (uint)lover.GirlId && freeTime.Request.Mode == 4,
                                                "Stage14 free-time arguments were reversed.");
                                            if (completeFreeTime)
                                            {
                                                var inputTicket = freeRuntime.PendingTicket;
                                                Require(freeTime.SubmitBackgroundFeedback(freeTime.Generation, false) &&
                                                    freeTime.CompleteClose(freeTime.Generation), "Explicit free-time feedback/close failed");
                                                Run(freeRuntime, freeRuntime.Resume(inputTicket, 0), false, presentation);
                                                Require(date.Stage != 14, "Free-time stage failed to select its next stage");
                                                if (afterFreeTime)
                                                {
                                                    for (var subsequent = 0; subsequent < 32 &&
                                                        LovePlusLoverDateStageResolver.HasNextStage(date.Stage); subsequent++)
                                                    {
                                                        var nextStage = date.Stage;
                                                        var nextToken = resolver.Resolve(lover.GirlId, lover.CharacterType.Value, nextStage);
                                                        locationTrace.Add("stage" + nextStage + " token=" + nextToken.ToString("x16"));
                                                        var nextRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, nextToken);
                                                        var nextCommands = LovePlusNativeCommands.CreateDefault(presentation, background: background,
                                                            sceneDataCatalog: nextRoute.Presentations);
                                                        var nextRuntime = new ScenarioRuntime(game, nextCommands,
                                                            new SceneDataPresentationDispatchHandler(nextRoute.Presentations, presentation), nextRoute.Scripts);
                                                        using (var nextProcess = LovePlusLoverDateStageCommands.Configure(nextCommands, nextRuntime, date,
                                                            evaluation, entry, lover, calendar, progression.FriendMode.MailCallbacks,
                                                            progression.Relationship, outfit: outfit, mailRequests: returnMail))
                                                        {
                                                            RejectFallbacks(nextCommands);
                                                            nextRuntime.NativeCommandStarted += c =>
                                                            {
                                                                locationNative = "stage" + nextStage + " native" + c.Operation.function_id +
                                                                    " args=" + string.Join(",", c.Arguments);
                                                                if (!AllowedFreeTimeCommands.Contains(c.Operation.function_id))
                                                                    throw new NotSupportedException("Unbound post-free-time command " + locationNative);
                                                            };
                                                            nextRuntime.NativeCommandExecuted += (c, result) => locationTrace.Add(
                                                                "stage" + nextStage + ":" + c.Operation.function_id + "(" + string.Join(",", c.Arguments) + ")=" + result.ReturnValue);
                                                            Run(nextRuntime, nextRuntime.Start(nextRoute.ScenarioObject, 0), false, presentation);
                                                            Require(date.Stage != nextStage, "Post-free-time script did not advance its stage");
                                                        }
                                                    }
                                                    Require(!LovePlusLoverDateStageResolver.HasNextStage(date.Stage),
                                                        "Return chain exhausted its budget without reaching the original completion gate");
                                                    var expectedMailKind = new[] { 7, 8, 8, 7 }[caseIndex];
                                                    var mail = returnMail.CaptureSnapshot();
                                                    Require(date.Stage == 39 && mail.requests.Length == 1 &&
                                                        mail.requests[0].girl == 0 && mail.requests[0].kind == expectedMailKind &&
                                                        mail.category == 12 - expectedMailKind,
                                                        "Original return did not reach39 with its evaluation-selected mail request");
                                                    //Bounded original return effects on the isolated copies.
                                                    //Host+b0=true is explicit fixture input, not inferred from
                                                    //DateType. Archive/quests/mail delivery/display rebuild
                                                    //still block publication of a complete DatePlay event.
                                                    preparation.ApplyRemainingAbility();
                                                    statistics.RecordDateResult(evaluation.Grade, true);
                                                    outfit.CompleteOrdinary(true);
                                                    appointments.ResetDraft();
                                                    appointments.MarkDateExecuted();
                                                    lover.CommitAppointments(appointments);
                                                    var questHistory = new LovePlusQuestOutcomeHistory(game);
                                                    questHistory.RecordDateReturn(date, evaluation);
                                                    Require(questHistory.TryRead(2, out var goodDateHistory) &&
                                                        goodDateHistory == (evaluation.Grade >= 3 ? 1 : 0) &&
                                                        questHistory.TryRead(5, out var additionalSpotHistory) &&
                                                        additionalSpotHistory == (date.Waypoint > 0 ? 1 : 0),
                                                        "Date return did not record original rolling quest outcomes");
                                                    returnMail.StoreInGameState(game);
                                                    Require(statistics.TryReadDateStartCounter(0, out var totalDates, out _) && totalDates == 1 &&
                                                        statistics.TryReadDateStartCounter(1, out var ordinaryDates, out _) && ordinaryDates == 1 &&
                                                        statistics.TryReadLatestDateResult(out var latestResult) && latestResult == evaluation.Grade &&
                                                        game.ReadNativeValue(LovePlusLoverStatisticsState.DateEvaluationKey) == evaluation.Grade &&
                                                        appointments.Record(0).Status == 6 && !appointments.HasDate && outfit.Completed,
                                                        "Bounded date return effects differ from original owners");
                                                    var savedReturn = LovePlusSaveCodec.Capture(progression, game, 2);
                                                    var returned = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                                                        LovePlusSaveCodec.Serialize(savedReturn)));
                                                    Require(returned.Progression.LoverMode.Appointments.Record(0).Status == 6 &&
                                                        new LovePlusQuestOutcomeHistory(returned.ScenarioState).TryRead(2, out var restoredGoodDate) &&
                                                        restoredGoodDate == goodDateHistory &&
                                                        JsonConvert.SerializeObject(LovePlusLoverDateMailRequests.FromGameState(returned.ScenarioState).CaptureSnapshot()) ==
                                                        JsonConvert.SerializeObject(returnMail.CaptureSnapshot()) &&
                                                        JsonConvert.SerializeObject(returned.Progression.LoverMode.Appearance) ==
                                                        JsonConvert.SerializeObject(lover.Appearance),
                                                        "Bounded return owners lost during save/load");
                                                }
                                            }
                                        }
                                    }
                                }
                                catch (Exception error)
                                {
                                    locationFailure = error.ToString();
                                    locationFailures.Add("case" + caseIndex + ": " + locationNative + "; " + error.Message);
                                }
                                finally { locationStage.Dispose(); }
                                Require(JsonConvert.SerializeObject(liveGame.CaptureSnapshot()) == baselineGame &&
                                    JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live, liveGame, 1, DateTimeOffset.UnixEpoch).progression) == baselineProgression,
                                    "Location published unfinished date transaction.");
                                locationOutputs.Add(new { rainy, token = locationToken.ToString("x16"), nextStage = date.Stage,
                                    pendingNative = locationNative, failure = locationFailure, selectedEvents,
                                    trace = locationTrace, date = date.CaptureSnapshot(),
                                    returnMail = returnMail.CaptureSnapshot(),
                                    location = locationRuntime.CaptureDebugSnapshot().location });
                            }
                        }
                    }
                }
            }
            Require(arrivalValues.Contains(0) && arrivalValues.Contains(1) && arrivalValues.Any(value => value >= 2),
                "Meeting did not exercise early, punctual and late arrival.");
            Require(choiceCount == 0, "Zero-allocation meeting unexpectedly introduced a dialogue choice; review its original branch.");
            var directory = Path.Combine(root, "build/lover-implementation-20261024"); Directory.CreateDirectory(directory);
            if (includeLocation)
            {
                File.WriteAllText(Path.Combine(directory, afterFreeTime ? "date-after-free-time-script-smoke.json" :
                    completeFreeTime ? "date-free-time-continuation-script-smoke.json" : "date-location-stage-script-smoke.json"),
                    JsonConvert.SerializeObject(new { meeting = outputs, travel = travelOutputs, walking = walkingOutputs, arrival = arrivalOutputs, locations = locationOutputs }, Formatting.Indented));
                Require(locationOutputs.Count == 4 && locationFailures.Count == 0,
                    "Original location chain has unresolved dependencies (completed=" + locationOutputs.Count + "): " + string.Join(" | ", travelFailures.Concat(walkingFailures).Concat(arrivalFailures).Concat(locationFailures)));
                Debug.Log(afterFreeTime ? "LOVEPLUS_LOVER_DATE_AFTER_FREE_TIME_OK: four original stage14→18→19→24→25→29→39 chains; mail7/8/8/7, start/results/remaining ability/outfit/appointment effects and save roundtrip; headless, incomplete settlement, no publication." :
                    completeFreeTime ? "LOVEPLUS_LOVER_DATE_FREE_TIME_CONTINUATION_OK: four original chains through stage14 input/close to stage18; absent interaction owner, no rendered skinship/date return acceptance." :
                    "LOVEPLUS_LOVER_DATE_LOCATION_STAGE_OK: four original location transactions and stage14 suspended on real input; headless only, no visible appearance or date return acceptance.");
                return;
            }
            if (includeArrival)
            {
                File.WriteAllText(Path.Combine(directory, "date-arrival-stage-script-smoke.json"),
                    JsonConvert.SerializeObject(new { meeting = outputs, travel = travelOutputs, walking = walkingOutputs,
                        arrival = arrivalOutputs }, Formatting.Indented));
                Require(travelFailures.Count == 0 && walkingFailures.Count == 0 && arrivalFailures.Count == 0 && arrivalOutputs.Count == 4,
                    "Original arrival chain has unresolved dependencies: " +
                    string.Join(" | ", travelFailures.Concat(walkingFailures).Concat(arrivalFailures)));
                Debug.Log("LOVEPLUS_LOVER_DATE_ARRIVAL_STAGE_OK: 4 original preparation→meeting→travel→walking→arrival transactions. " +
                    "Headless presentation only; minigames, stage11 producers and date return are not accepted here.");
                return;
            }
            if (includeWalking)
            {
                File.WriteAllText(Path.Combine(directory, "date-walking-script-smoke.json"),
                    JsonConvert.SerializeObject(new { meeting = outputs, travel = travelOutputs, walking = walkingOutputs }, Formatting.Indented));
                Require(travelFailures.Count == 0 && walkingFailures.Count == 0 && walkingOutputs.Count == 4,
                    "Original walking chain has unresolved dependencies: " + string.Join(" | ", travelFailures.Concat(walkingFailures)));
                Debug.Log("LOVEPLUS_LOVER_DATE_WALKING_OK: 4 original p900→meeting→travel→walking transactions. " +
                    "Headless presentation only; dynamic background/model assets and date return are not accepted here.");
                return;
            }
            if (includeTravel)
            {
                File.WriteAllText(Path.Combine(directory, "date-travel-script-smoke.json"),
                    JsonConvert.SerializeObject(new { meeting = outputs, travel = travelOutputs }, Formatting.Indented));
                Require(travelFailures.Count == 0, "Original travel dependencies remain unbound: " + string.Join(" | ", travelFailures));
                Debug.Log("LOVEPLUS_LOVER_DATE_TRAVEL_OK: 4 original p900→meeting→travel transactions. " +
                    "Headless presentation only; no date return or save publication.");
                return;
            }
            File.WriteAllText(Path.Combine(directory, "date-meeting-script-smoke.json"), JsonConvert.SerializeObject(outputs, Formatting.Indented));
            Debug.Log("LOVEPLUS_LOVER_DATE_MEETING_OK: " + outputs.Count +
                " original p900→t900 paths:3 sunny arrival branches and1 calendar-resolved rainy124→1→818→840 choice. " +
                "Sunny zero-allocation fixtures have no dialogue choices. " +
                "Transaction remains uncommitted. " +
                "Presentation acknowledgements only; optional touch/model/outfit/natural entry are not accepted here.");
        }

        // Every non-presentation gameplay command in this fixture has a bound
        // production owner. Unknown callee natives must fail.
        private static readonly HashSet<long> AllowedMeetingCommands = new HashSet<long>
        {
            1, 3, 4, 5, 6, 7, 10, 12, 13, 14, 16, 21, 23, 24, 25, 26, 27, 30,
            33, 34, 43, 50, 51, 52, 53, 54, 55, 56, 59, 66, 67, 76, 77, 82,
            85, 89, 101, 124, 132, 133, 134, 136, 137, 138, 139, 140, 142, 143, 175, 180, 181,
            182, 183, 184, 185, 187, 189, 191, 193,
            522, 523, 586, 587, 590, 592, 596, 818, 836, 837, 838, 840, 857, 867, 868, 1067, 1076, 1085
        };

        // Travel adds voice/dialogue, environment sound and background vibration presentation,
        // plus the original signed-byte area-to-station query. Gameplay calls
        // beyond these still require their real production owners.
        private static readonly HashSet<long> AllowedTravelCommands = new HashSet<long>(AllowedMeetingCommands)
        {
            8, 11, 60, 68
        };

        // Footsteps/background movement/upper-body and face controls are
        // presentation acknowledgements;61/152 require bound date owners.
        // Touch and dynamic movement events remain deliberately unbound.
        private static readonly HashSet<long> AllowedWalkingCommands = new HashSet<long>(AllowedTravelCommands)
        {
            18, 19, 61, 65, 152, 584, 594, 601, 858, 1005, 1006, 1007
        };

        // Additional arrival operations are admitted only after their concrete
        // owner bindings are available; dining and minigames cannot use generic fallbacks.
        private static readonly HashSet<long> AllowedArrivalCommands = new HashSet<long>(AllowedWalkingCommands)
        {
            57, 58, 146, 147, 149, 817
        };

        private static readonly HashSet<long> AllowedLocationCommands = new HashSet<long>(AllowedArrivalCommands)
        { 17, 75, 84, 820, 144, 150, 952 };

        private static readonly HashSet<long> AllowedFreeTimeCommands = new HashSet<long>(AllowedLocationCommands)
        { 1068, 525, 526, 527, 531, 532, 804, 171, 165, 166, 616, 524, 519, 214, 215, 238, 241, 796, 999, 350, 157 };

        private static void RejectFallbacks(NativeCommandRegistry commands)
        {
            commands.CompatibilityFallbackApplied += (_, fallback) =>
                throw new InvalidOperationException("Meeting compatibility fallback " + fallback.FunctionId);
        }

        private static List<object> ObserveCoordinateRandom(ScenarioRuntime runtime, ScenarioGameState game, string stage)
        {
            var observations = new List<object>();
            uint[] before = null;
            runtime.NativeCommandStarted += context =>
            {
                if (context.Operation.function_id == 43) before = game.CaptureRandomState();
            };
            runtime.NativeCommandExecuted += (context, result) =>
            {
                if (context.Operation.function_id != 43) return;
                var after = game.CaptureRandomState();
                Require(before != null && !before.SequenceEqual(after),
                    "Original " + stage + " command43 reused the outfit without consuming its native RNG draws.");
                observations.Add(new { arguments = context.Arguments.ToArray(), before, after });
                before = null;
            };
            return observations;
        }

        private static List<object> ObserveSpotSelection(ScenarioRuntime runtime, ScenarioGameState game,
            LovePlusLoverDateScriptState date, Func<IReadOnlyList<short>> labels)
        {
            var observations = new List<object>();
            LovePlusLoverDateScriptState.Snapshot before = null;
            string frozenBefore = null;
            uint[] randomBefore = null;
            ScenarioGameState expectedRandom = null;
            uint expectedCache = 0;
            runtime.NativeCommandStarted += context =>
            {
                var native = context.Operation.function_id;
                if (native != 146 && native != 147) return;
                before = date.CaptureSnapshot();
                frozenBefore = JsonConvert.SerializeObject(before);
                randomBefore = game.CaptureRandomState();
                if (native == 146)
                {
                    Require(!date.IsReplay && game.ReadBitFlag(0x04000029) == 0,
                        "Ordinary arrival fixture no longer uses the live unblocked subspot RNG producer.");
                    expectedRandom = ScenarioGameState.FromSnapshot(game.CaptureSnapshot());
                    expectedCache = expectedRandom.NextRandom(100);
                }
            };
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var native = context.Operation.function_id;
                if (native == 817)
                {
                    var selected = date.CaptureSnapshot().remembered_map;
                    Require(result.ReturnValue == unchecked((uint)selected) && date.SelectedSpot == selected,
                        "817 did not read the selected Date+e field.");
                    observations.Add(new { native, selected, value = result.ReturnValue });
                    return;
                }
                if (native != 146 && native != 147) return;
                Require(before != null && JsonConvert.SerializeObject(before) == frozenBefore,
                    "Subspot command mutated an already captured source snapshot.");
                var after = date.CaptureSnapshot();
                var randomAfter = game.CaptureRandomState();
                if (native == 146)
                {
                    Require(randomAfter.SequenceEqual(expectedRandom.CaptureRandomState()),
                        "Original146 did not consume exactly its live RNG draw.");
                    Require(after.random_cache[5] == expectedCache, "146 did not write its actual RNG result to cache[5].");
                    for (var index = 0; index < after.random_cache.Length; index++)
                        if (index != 5) Require(after.random_cache[index] == before.random_cache[index], "146 changed another cached random byte.");
                    Require(after.spot_selection.used.SequenceEqual(before.spot_selection.used), "146 cleared or consumed menu history.");
                    Require(result.ReturnValue == after.spot_selection.count, "146 result differs from its real menu count.");
                    if (after.spot_selection.count != 0)
                        Require(labels().SequenceEqual(after.spot_selection.submaps.Take((int)after.spot_selection.count)),
                            "Slots24..29 did not receive the actual subspot map labels.");
                }
                else
                {
                    Require(context.RequireLastArgument() == 1, "Ordinary fixture did not select the first real one-based candidate.");
                    Require(after.remembered_map == before.spot_selection.submaps[0], "147 did not select its original first submap.");
                    var expectedUsed = (byte[])before.spot_selection.used.Clone();
                    var key = before.spot_selection.keys[0];
                    if (before.spot_selection.count != 0 && key >= 1 && key <= 41) expectedUsed[key] = 1;
                    Require(after.spot_selection.used.SequenceEqual(expectedUsed), "147 used mask differs from its chosen menu key.");
                    Require(after.spot_selection.count == before.spot_selection.count &&
                        after.spot_selection.parent_map == before.spot_selection.parent_map &&
                        after.spot_selection.submaps.SequenceEqual(before.spot_selection.submaps) &&
                        after.spot_selection.keys.SequenceEqual(before.spot_selection.keys), "147 unexpectedly rebuilt its menu.");
                    Require(randomAfter.SequenceEqual(randomBefore) && after.random_cache.SequenceEqual(before.random_cache),
                        "147 unexpectedly consumed RNG or rewrote cache.");
                }
                observations.Add(new { native, arguments = context.Arguments.ToArray(), before, after,
                    randomBefore, randomAfter, value = result.ReturnValue });
                before = null;
            };
            return observations;
        }

        private static void VerifySpotSnapshotIsolation(LovePlusLoverDateScriptState date)
        {
            var source = date.CaptureSnapshot();
            var serialized = JsonConvert.SerializeObject(source);
            var restored = LovePlusLoverDateScriptState.Restore(source);
            source.spot_selection.used[0] ^= 1;
            source.spot_selection.submaps[0] ^= 1;
            source.spot_selection.keys[0] ^= 1;
            source.random_cache[5] ^= 1;
            Require(JsonConvert.SerializeObject(date.CaptureSnapshot()) == serialized &&
                JsonConvert.SerializeObject(restored.CaptureSnapshot()) == serialized,
                "Date subspot Capture/Restore retained source-owned menu or random arrays.");
        }

        private static List<object> ObserveUmbrellaState(ScenarioRuntime runtime, ScenarioGameState game,
            LovePlusLoverDateScriptState date, LovePlusLoverScriptProcessState process)
        {
            var observations = new List<object>();
            JObject beforeMark = null;
            var beforeMode = 0u;
            var beforeCompatibility = 0u;
            // Observe the actual ScriptProcess owner, not the retired compatibility key.
            // This is not a mesh,
            // umbrella animation, occlusion or input-hitbox acceptance check.
            var modeKey = unchecked(0xA5000000u + 601u * 65537u);
            runtime.NativeCommandStarted += context =>
            {
                if (context.Operation.function_id == 1006) beforeMark = JObject.FromObject(date.CaptureSnapshot());
                if (context.Operation.function_id == 601) { beforeMode = process.UmbrellaMode; beforeCompatibility = game.ReadNativeValue(modeKey); }
            };
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var native = context.Operation.function_id;
                if (native == 1006)
                {
                    var after = JObject.FromObject(date.CaptureSnapshot());
                    Require(beforeMark != null, "Umbrella mark has no pre-command observation.");
                    var expected = (JObject)beforeMark.DeepClone();
                    expected["umbrella_dialogue_50a"] = 1;
                    Require(JToken.DeepEquals(expected, after),
                        "Original1006 changed more than its dialogue byte50a.");
                    observations.Add(new { native, before = beforeMark, after });
                    beforeMark = null;
                }
                else if (native == 1005 || native == 1007)
                {
                    var snapshot = JObject.FromObject(date.CaptureSnapshot());
                    var pending4ed = snapshot.Value<byte>("pending_4ed");
                    var pending4ee = snapshot.Value<byte>("pending_4ee");
                    var dialogue50a = snapshot.Value<byte>("umbrella_dialogue_50a");
                    var expected = native == 1005
                        ? (pending4ed != 0 ? 2u : 0u) | (pending4ee != 0 ? 1u : 0u)
                        : unchecked((uint)(sbyte)dialogue50a);
                    Require(result.ReturnValue == expected, "Umbrella query did not read its actual date-owner bytes.");
                    observations.Add(new { native, pending4ed, pending4ee, dialogue50a, value = result.ReturnValue });
                }
                else if (native == 601)
                {
                    var requested = context.RequireLastArgument();
                    var after = process.UmbrellaMode;
                    Require(game.ReadNativeValue(modeKey) == beforeCompatibility, "Native601 leaked its process-local mode into saved compatibility state.");
                    Require(after == (requested < 4 ? requested : beforeMode), "Umbrella presentation mode did not retain native601 state.");
                    observations.Add(new { native, requested, before = beforeMode, after });
                }
            };
            return observations;
        }

        internal static void Run(ScenarioRuntime runtime, ScenarioRuntimeStatus status, bool lastChoice, Presentation sink,
            Func<LovePlusLoverDateRainyMapSelection> rainyMenu = null, Func<ScenarioAsyncTicket, bool> stopAtTicket = null)
        {
            for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 20000; step++)
            {
                var ticket = runtime.PendingTicket;
                if (stopAtTicket?.Invoke(ticket) == true) return;
                if (ticket.Kind == ScenarioTicketKind.Touch)
                    throw new NotSupportedException("Unbound required meeting touch " + ticket);
                if (ticket.Kind == ScenarioTicketKind.Platform)
                {
                    var menu = rainyMenu?.Invoke();
                    if (menu == null || menu.PendingTicket != ticket)
                        throw new NotSupportedException("Unbound required meeting platform ticket " + ticket);
                    Require(menu.Candidates.Count > 0, "Original rainy map list has no selectable destination.");
                    //Explicit headless UI selection after native1 has suspended;
                    //production selection never automatically picks the first row.
                    var selected = menu.Candidates[0].Spot;
                    Require(menu.TryComplete(ticket, selected), "Rainy map rejected its real selectable row.");
                    sink.Choices.Add("rainy-map => " + selected);
                }
                var result = 0u;
                if (ticket.Kind == ScenarioTicketKind.Choice)
                {
                    result = ticket.EncodeChoiceIndex(sink.SelectChoiceIndex?.Invoke(sink.Candidates) ?? (lastChoice ? (int)ticket.Payload - 1 : 0));
                    sink.Choices.Add(string.Join("/", sink.Candidates.Select(value => value.Text)) + " => " + result);
                }
                status = runtime.Resume(ticket, result);
            }
            Require(status == ScenarioRuntimeStatus.Completed, "Original date VM failed: " + runtime.Error +
                "; status=" + status + "; location=" + JsonConvert.SerializeObject(runtime.CaptureDebugSnapshot().location));
        }

        internal sealed class ResolvedBackground : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioBackgroundSituationSource, IScenarioOriginalBackgroundIdentitySource
        {
            private readonly LovePlusBackgroundDocument document;
            private readonly uint context;
            private readonly LovePlusBackgroundRuntimeState state;
            public int CurrentScriptBackground { get; private set; } = -1;
            public int CurrentSituationBackground { get; private set; } = -1;
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public int Resolutions { get; private set; }
            public ResolvedBackground(LovePlusBackgroundDocument document, int month, int hour,
                LovePlusProgressionState progression = null)
            {
                this.document = document;
                var variants = progression == null ? new[] {-1,-1,-1} : Enumerable.Range(0,3).Select(g =>
                    LovePlusLoverQuizContext.BackgroundVariant(g, progression.LoverMode.IsActive && progression.LoverMode.GirlId == g
                        ? progression.LoverMode.CharacterType.Value : progression.Relationship((uint)g).CharacterType)).ToArray();
                state = new LovePlusBackgroundRuntimeState(0,variants[0],variants[1],variants[2]);
                var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(month);
                var time = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, hour);
                context = (1u << season) | (0x10u << time);
            }
            public void SetBackground(uint selector, uint option0, uint option1)
            {
                if (selector == uint.MaxValue || selector == ushort.MaxValue)
                {
                    CurrentRawBackground = -1;
                    CurrentBackgroundOverride = -1;
                    return;
                }
                if (!document.TryResolve(selector, option0, option1, context, state, out var resolution))
                    throw new InvalidOperationException("Original meeting background selector unavailable: " + selector);
                CurrentScriptBackground = LovePlusFriendSpotVisitCommands.CurrentBackground(
                    resolution.RequestedSelector, resolution.Resource.background_id); Resolutions++;
                CurrentSituationBackground = unchecked((short)resolution.RequestedSelector);
                CurrentRawBackground = unchecked((short)resolution.Resource.background_id);
                CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(
                    resolution.RequestedSelector, resolution.Resource.background_id);
            }
        }

        internal sealed class Presentation : IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFacePresentationSink
        {
            public readonly LovePlusMotionPlaybackQueue Motions = new LovePlusMotionPlaybackQueue();
            public readonly LovePlusNativeFaceCommandState Faces = new LovePlusNativeFaceCommandState();
            public void EnqueueMotionCommand(uint selector, IReadOnlyList<uint> arguments) => Motions.Request(selector, arguments, true, true);
            public void SetFaceCommand(LovePlusFaceCommand command) => Faces.Request(command, true, false);

            public int DialogueCount;
            public IReadOnlyList<SceneChoiceCandidate> Candidates = Array.Empty<SceneChoiceCandidate>();
            public readonly List<string> Choices = new List<string>();
            public Func<IReadOnlyList<SceneChoiceCandidate>, int> SelectChoiceIndex;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) => Motions.Request(value, null, queued);
            public void SetFace(uint value, bool queued) => SetFaceCommand(new LovePlusFaceCommand(value, queued));
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { Candidates = choices; }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
