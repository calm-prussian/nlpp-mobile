using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateMeetingSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateSessionSmokeTest
    {
        //Optional observer for the separate full replay journey. Capture is
        //made before Date preparation consumes ability or changes relationship.
        public static Action<LovePlusLoverDateSession, LovePlusSaveDocument, ushort, LovePlusPlayerProfile> ReplayObserver;
        public static Func<LovePlusLoverDateSession, IReadOnlyList<SceneChoiceCandidate>, int?> ReplayChoiceSelector;
        public static Func<LovePlusLoverDateSession, LovePlusSaveDocument, byte[], bool> ReplayArchiveStarter;
        public static Action<LovePlusProgressionState> ReplayEntryFixtureSetup;
        public static Func<LovePlusLoverDateSession, int[]> ReplayPreparationSelection;
        public static Func<int, LovePlusSaveDocument> ReplayEntrySaveProvider;
        private static bool IsReplayCafeGate(LovePlusLoverDateSession session)
            => ((LovePlusLoverDatePresentationRecording)typeof(LovePlusLoverDateSession)
                .GetField("presentationRecording", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).GetValue(session))?.IsCafeCallActive == true;
        public static void RunFromCommandLine() => RunForGirl(0);
        public static void RunSkipFromCommandLine() => RunForGirl(0, skipDate: true);
        public static void RunSingleGirl(int girl)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            RunForGirl(girl);
        }

        public static void RunAllGirlsFromCommandLine()
        {
            var failures = new List<Exception>();
            for (var girl = 0; girl < 3; girl++)
            {
                try { RunForGirl(girl); }
                catch (Exception error) { failures.Add(error); }
            }
            if (failures.Count > 0) throw new AggregateException("Three-girl Date sequence regressions", failures);
            Debug.Log("LOVEPLUS_LOVER_DATE_ALL_GIRLS_OK: complete original sequences with girl-specific scripts and saved owners; case filter=" +
                (Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE") ?? "all13"));
        }

        private static void VerifyLiveSpotMood(LovePlusLoverDateScriptState date, ScenarioRuntime runtime,
            NativeCommandRegistry commands, NativeCommandContext context)
        {
            if (!commands.TryGetHandler(859, out var mood))
                throw new InvalidOperationException("The actual Date owner is missing spot mood.");
            var original = date.CaptureSnapshot();
            var rawBackground = LovePlusReviewedStateQueryCommands.RawBackground(runtime);
            var backgroundOverride = LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime);
            try
            {
                // Supply the post-minigame part only to probe the active Date
                // handler. The surrounding complete sequence is still original.
                date.SetPart(13);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, rawBackground, 0x10000 + 489);
                date.SetSelectedSkills(new[] { 20, -1, -1 });
                if (mood(context).ReturnValue != 1)
                    throw new InvalidOperationException("Date skill20 failed to override the current spot.");
                date.SetSelectedSkills(new[] { 20, 19, -1 });
                if (mood(context).ReturnValue != 0)
                    throw new InvalidOperationException("Date skill19 did not take priority over20.");
                date.SetPart(19);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, rawBackground, 0x10000 + 483);
                if (mood(context).ReturnValue != 1)
                    throw new InvalidOperationException("Outside the Date effect stages, the current signed spot must win.");
            }
            finally
            {
                date.SetPart(original.stage);
                date.SetSelectedSkills(original.selected_skills);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, rawBackground, backgroundOverride);
            }
            Debug.Log("LOVEPLUS_DATE_LIVE_SPOT_MOOD_OK");
        }

        private static void RunForGirl(int girl, bool skipDate = false)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                "resource/animations/runtime/unity_backgrounds_v1.json")));
            var failures = new List<Exception>();
            for (var index = 0; index < 13; index++)
            {
                if (skipDate && index != 0 && index != 4 && index != 6) continue;
                var portableCommands = new HashSet<uint>();
                GameObject touchObject = null;
                try
                {
                    var filter = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE");
                    if (!string.IsNullOrEmpty(filter) && index != int.Parse(filter)) continue;
                    var requestedMenu = index >= 7 ? index + 5 : -1;
                    Debug.Log("LOVEPLUS_DATE_SEQUENCE_BEGIN: girl=" + girl + " case=" + index + " topic=" + requestedMenu);
                    var menuSelected = false;
                    var nameChoice = 2;
                    var selectedHairLength = -1;
                    var topicCommands = new HashSet<uint>();
                    var textSlots = new Dictionary<int, string>();
                    var scheduled = index == 3 ? new DateTime(2012, 6, 10, 18, 0, 0) : new DateTime(2012, 4, 15, 12, 0, 0);
                    if (index == 6) scheduled = scheduled.Date.AddHours(16);
                    var dateOverride = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_DATE");
                    if (!string.IsNullOrEmpty(dateOverride)) scheduled = DateTime.Parse(dateOverride,
                        System.Globalization.CultureInfo.InvariantCulture);
                    var spotOverride = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_SPOT");
                    var appointmentSpot = string.IsNullOrEmpty(spotOverride) ? 201 : int.Parse(spotOverride);
                    var executed = scheduled.AddMinutes(index == 0 ? -10 : index == 2 ? 20 : 0);
                    var live = new LovePlusProgressionState();
                    live.LoverMode.CompleteConfession(girl, live.Relationship((uint)girl),
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    //This is a newly constructed controlled relationship,
                    //whose original ordinary name record starts at zero.
                    live.LoverMode.SetCallingName(0);
                    if (index >= 7) { live.LoverMode.ApplyDateFeelingLevel(4); live.LoverMode.AddFriendshipDelta(10000); }
                    if (requestedMenu == 14) Array.Fill(live.LoverMode.Inventory.secondaryOwned, true);
                    var source = new ScenarioGameState();
                    LovePlusCameraWork.InitializeNewPlayer(source);
                    LovePlusSharedMapState.InitializeNewPlayer(source);
                    LovePlusLoverCouponInventory.InitializeNewPlayer(source);
                    LovePlusLoverHerNameSession.InitializeNewPlayer(source);
                    LovePlusRenewalKissStatistics.InitializeNewPlayer(source);
                    LovePlusLoverPlayerNameSession.InitializeNewPlayer(source,
                        new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14));
                    new LovePlusLoverStatisticsState(source).InitializeNewSave();
                    //Statistics+24 is independent of the root Calendar and
                    //must be supplied by this fresh-mode fixture itself.
                    new LovePlusProgressDayCounterState(source).InitializeConstructed();
                    new LovePlusProgressDayCounterState(source).ResetForMode();
                    LovePlusLoverSharedStock.InitializeNewPlayer(source);
                    new LovePlusLoverFashionHistory(source).InitializeNewSave();
                    new LovePlusLoverSpecialItemState(source).InitializeNewSave();
                    new LovePlusLoverDateArchiveHistory(source).InitializeNewSave();
                    LovePlusLoverDateArchiveStore.InitializeNewSave(source);
                    LovePlusLoverDateMailRequests.InitializeNewSave(source);
                    new LovePlusLoverMailDateEffects(source).InitializeNewSave();
                    new LovePlusLoverDateParentReturn(source).InitializeNewSave();
                    new LovePlusQuestOutcomeHistory(source).InitializeNewSave();
                    for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(source).Set(axis, 255);
                    ReplayEntryFixtureSetup?.Invoke(live);
                    LovePlusStoryModeState sourceStory = null;
                    var continued = ReplayEntrySaveProvider?.Invoke(girl);
                    if (continued != null)
                    {
                        var loaded = LovePlusSaveCodec.Restore(continued);
                        live = loaded.Progression; source = loaded.ScenarioState; sourceStory = loaded.StoryMode;
                    }
                    var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
                    if (skipDate) sourceStory = new LovePlusStoryModeState(profile);
                    var initial = LovePlusSaveCodec.Capture(live, source, 1, DateTimeOffset.UnixEpoch, sourceStory);
                    initial.progression.profile_confession_date = new DateTime(2012, 4, 9).ToString("O");
                    if (skipDate)
                        initial.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(scheduled).CaptureSnapshot();
                    live = LovePlusSaveCodec.Restore(initial).Progression;
                    var baseline = LovePlusSaveCodec.Serialize(initial);
                    var transaction = LovePlusSaveCodec.Restore(initial);
                    var appointments = transaction.Progression.LoverMode.Appointments;
                    appointments.BeginDraft(index == 5 || index >= 7 ? 1 : 0); appointments.SelectDate(scheduled); appointments.SelectSpot(appointmentSpot); appointments.CommitDraft(index == 4 || index == 6);
                    var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, executed);
                    var replayEntry = ReplayObserver == null ? null : LovePlusSaveCodec.Capture(
                        transaction.Progression, transaction.ScenarioState, 1, DateTimeOffset.UnixEpoch, sourceStory);
                    var calendar = new LovePlusLoverCalendar(profile,
                        transaction.Progression.ProfileConfessionDate, girl);
                    bool SpecialSpot(int selector, DateTime time) => LovePlusRenewalEnvironment.ResolveWithoutReputation(selector, time,
                        query => calendar.TryIsDay(time, query, out var value) ? value :
                            throw new InvalidOperationException("Missing original calendar query"),
                        LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(time)).SpecialSpot;
                    LovePlusSkipSession skip = null;
                    string skipBefore = null;
                    int skipSlot = -1;
                    if (skipDate)
                    {
                        var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                        var planClock = index == 0 ? scheduled : scheduled.AddDays(1);
                        skip = new LovePlusSkipSession(initial, planClock, resolver, () => scheduled);
                        skip.Appointments.BeginDraft(0);
                        skip.Appointments.SelectDate(scheduled);
                        skip.Appointments.SelectSpot(appointmentSpot);
                        skip.Appointments.CommitDraft(index != 0);
                        skipSlot = LovePlusLoverTelephoneRules.TimeBandForHour(scheduled.Hour) - 2;
                        for (var slot = 0; slot < skipSlot; slot++) { skip.Plan.Begin(skip.State); skip.Plan.CompleteSlot(); }
                        skipBefore = JsonConvert.SerializeObject(skip.State.CaptureSnapshot());
                        entry = skip.CaptureDateEntry();
                        var abandoned = skip.BeginReservedDate(database, SpecialSpot);
                        Reject(() => skip.CompleteReservedDate(abandoned, 1));
                        skip.CancelReservedDate();
                        if (skipBefore != JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) ||
                            !skip.IsDateSlotLocked(skipSlot) || !entry.IsSkip || entry.SourceSlot != -1 ||
                            entry.DateType != (index == 0 ? 0 : index == 4 ? 2 : 1) || entry.ExecutedAt != scheduled)
                            throw new InvalidOperationException("Skip admission or cancellation changed the plan or draft.");
                    }
                    using (var session = skipDate ? skip.BeginReservedDate(database, SpecialSpot) :
                        new LovePlusLoverDateSession(transaction.ScenarioState, transaction.Progression,
                        profile, entry, database,
                        new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                            { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() }), _ => false,
                        SpecialSpot))
                    using (var freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => { }, generation => { }))
                    {
                        var initialDescriptor = VisibleAppearance(session).ToNativeDescriptor();
                        if (!skipDate && ReplayArchiveStarter?.Invoke(session, replayEntry, initialDescriptor) != true)
                            session.BeginArchive(initialDescriptor);
                        var clock = LovePlusLoverDateStageRules.ScriptClock(
                            LovePlusLoverDateStageRules.Clock.FromDateTime(executed), (byte)scheduled.Hour);
                        var background = new ResolvedBackground(backgrounds, clock.month, clock.hour, session.Progression);
                        var presentation = new Presentation();
                        presentation.SelectChoiceIndex = candidates =>
                        {
                            var replaySelection = ReplayChoiceSelector?.Invoke(session, candidates);
                            if (replaySelection.HasValue) return replaySelection.Value;
                            // Deliberate visible choices, following t900 objects30/31/33.
                            // The first choice can keep the current appearance and skip its setter.
                            if (requestedMenu == 12 && candidates.Any(c => c.Text.Contains("刚认识") && c.Text.Contains("发型")))
                                return 2;
                            if (requestedMenu == 13 && candidates.Any(c => c.Text.Contains("短发")))
                            {
                                var current = LovePlusLoverDatePreferences.HairLength((uint)girl, VisibleAppearance(session).Hair);
                                selectedHairLength = current == 0 ? 2 : 0;
                                return selectedHairLength == 2 ? 0 : 2;
                            }
                            if (requestedMenu == 15 && candidates.Any(c => c.Text.Contains("款式") || c.Text.Contains("按廓形")))
                                return 2;
                            return 0;
                        };
                        ulong foodTime = 0;
                        double touchTime = 0;
                        touchObject = new GameObject("Date smoke test touch");
                        var touch = touchObject.AddComponent<UnityScenarioTouchSink>();
                        touch.ConfigureProcessInput(() => false, () => true, () => false, null, () => touchTime);
                        bool IsOwnedWait(ScenarioAsyncTicket pending) =>
                            pending.Kind == ScenarioTicketKind.Touch || pending == session.AccessoryConversation.PendingTicket ||
                            pending == session.FoodMenu?.PendingTicket || pending == freeTime.CreateAllWaitTicket() ||
                            pending.Label == "lover-name" || pending.Label.StartsWith("food-input", StringComparison.Ordinal);
                        var spotMoodChecked = false;
                        for (var step = 0; step < 40 && !session.AtReturnBoundary; step++)
                        {
                            var token = session.ResolveNextToken();
                            Debug.Log("LOVEPLUS_DATE_SEQUENCE_STAGE: case=" + index + " part=" + session.Date.Stage + " token=" + token.ToString("x16"));
                            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                            var commands = LovePlusNativeCommands.CreateDefault(presentation, background: background,
                                sceneDataCatalog: route.Presentations, touch: touch,
                                createAllWaitTicket: () => session.FoodManager?.PendingTicket ?? session.FoodMenu?.PendingTicket ?? session.FoodInput?.CreateAllWaitTicket() ?? session.CurrentStage?.RainyMap?.PendingTicket ?? freeTime.CreateAllWaitTicket());
                            commands.CompatibilityFallbackApplied += (_, fallback) =>
                                throw new InvalidOperationException("Date session fallback: " + fallback.FunctionId);
                            var runtime = new ScenarioRuntime(session.State, commands,
                                new SceneDataPresentationDispatchHandler(route.Presentations, presentation), route.Scripts);
                            runtime.RejectGenericPortableCommands = true;
                            var textCatalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                            using var textScope = new LovePlusLoverDateTextScope(
                                new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), textCatalog);
                            using var scriptText = new LovePlusLoverScriptTextCommands(runtime, textScope, textCatalog,
                                processPresent: true, playerPresent: true, replay: 0, flagOwnerPresent: true, settingsPresent: true);
                            runtime.ScriptTextCommands = scriptText;
                            var familyChecked = false;
                            runtime.NativeCommandStarted += context =>
                            {
                                if (skipDate && step == 0 && !familyChecked)
                                {
                                    familyChecked = true;
                                    var weekday = (DayOfWeek)session.Entry.SkipWeekday.Value;
                                    var expected = LovePlusLoverDateAvailability.FamilyAtHome(session.Entry.RequirementClock, profile,
                                        session.Progression.ProfileConfessionDate, weekday);
                                    if (!commands.TryGetHandler(819, out var family) || family(context).ReturnValue != expected)
                                        throw new InvalidOperationException("The actual Skip Date family query lost its simulated weekday.");
                                    Debug.Log("LOVEPLUS_DATE_SKIP_FAMILY_OK weekday=" + weekday + " clock=" + session.Entry.RequirementClock.DayOfWeek + " result=" + expected);
                                }
                                if (index == 0 && !spotMoodChecked && session.Date.Stage == 2)
                                {
                                    VerifyLiveSpotMood(session.Date, runtime, commands, context);
                                    spotMoodChecked = true;
                                }
                                var id = checked((uint)context.Operation.function_id);
                                if (commands.GetImplementationStatus(id) == NativeCommandImplementationStatus.Portable)
                                    portableCommands.Add(id);
                                if (id >= 203 && id <= 205 || id == 347 || id == 928 || id == 932 || id >= 933 && id <= 938 ||
                                    id >= 943 && id <= 946 || id == 959 || id == 960 || id == 973 || id == 974 || id >= 331 && id <= 336)
                                {
                                    if (commands.GetImplementationStatus(id) != NativeCommandImplementationStatus.Verified)
                                        throw new InvalidOperationException("Conversation still uses an unverified command: " + id);
                                    topicCommands.Add(id);
                                }
                            };
                            session.BindStage(commands, runtime, id =>
                            {
                                if (id != 135) throw new InvalidOperationException("Unexpected preparation selector");
                                var topicGrades = new[] { new[] { 0, 0, 3, 3 }, new[] { 3, 0, 3, 0 }, new[] { 3, 3, 0, 0 },
                                    new[] { 0, 3, 0, 3 }, new[] { 0, 5, 5, 0 }, new[] { 0, 5, 0, 5 } };
                                session.Preparation.SelectAbility(ReplayPreparationSelection?.Invoke(session) ??
                                    (skipDate ? new[] { 0, 3, 0, 0 } : index >= 7 ? topicGrades[index - 7] : new[] { 0, 0, 0, 0 }));
                                return ScenarioCommandResult.Completed();
                            }, menu => { }, labels => { }, freeTime,
                                visibleAppearance: _ => VisibleAppearance(session), lighting: () => 0,
                                showAccessoryMenu: _ => { },
                                setConversationText: (slot, value) =>
                                {
                                    textSlots[slot] = value;
                                    textScope.SetNativeSlot(slot, value);
                                },
                                showHerNameMenu: owner =>
                                {
                                    // Match the presentation host: suspend, then bind a one-based result to argument[0].
                                    var choice = 2;
                                    while (choice <= owner.Candidates.Count && owner.Candidates[choice - 1] >= 9) choice++;
                                    if (choice > owner.Candidates.Count) throw new InvalidOperationException("Original candidate list has no basic name.");
                                    nameChoice = choice;
                                    return ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice,
                                        (uint)owner.Candidates.Count, "lover-name", ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult, choiceListKind: ScenarioChoiceListKind.NativeMenu));
                                },
                                showPlayerNameMenu: owner =>
                                {
                                    nameChoice = 2;
                                    return ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice,
                                        (uint)owner.Candidates.Count, "lover-name", ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult, choiceListKind: ScenarioChoiceListKind.NativeMenu));
                                }, currentDay: LovePlusLoverDayState.CreateFreshClock(executed), showFoodMenu: _ => { },
                                // This VM contract fixture supplies an explicit presentation
                                // seam. Actual model loads are covered by the graphical harness.
                                loadFoodResources: food =>
                                {
                                    foreach (var resource in food.InitialResources) LovePlusFoodPresentationResources.Get(resource);
                                    if (!food.CompleteInitialLoad(food.PendingTicket)) throw new InvalidOperationException("Food load contract rejected.");
                                }, showFoodset: food =>
                                {
                                    foreach (var dish in food.Dishes)
                                    foreach (var part in dish.Parts)
                                    {
                                        LovePlusFoodPresentationResources.Get(part.ModelId);
                                        if (part.MetadataId != 0) LovePlusFoodPresentationResources.Get(part.MetadataId);
                                        if (part.TextureId != 0) LovePlusFoodPresentationResources.Get(part.TextureId);
                                    }
                                    if (!food.CompleteFoodsetPresentation(food.PendingTicket)) throw new InvalidOperationException("Food presentation contract rejected.");
                                }, foodInputClock: () => foodTime);
                            var camera = session.StoryCamera;
                            if ((session.Date.Stage >= 2 && session.Date.Stage <= 38) != (camera != null))
                                throw new InvalidOperationException("Date camera appeared outside the original film stages.");
                            if (camera != null && camera.HasSceneFilm && (camera.Capacity < 0 || camera.Remaining > camera.Capacity))
                                throw new InvalidOperationException("Date camera did not retain its scene film bounds.");
                            if (step == 0)
                                session.FoodManager.TemporaryRequested += () =>
                                {
                                    var temporary = session.FoodManager.TemporaryFood;
                                    foreach (var resource in temporary.ModelIds) LovePlusFoodPresentationResources.Get(resource);
                                    if (temporary.PieceModelId != 0) LovePlusFoodPresentationResources.Get(temporary.PieceModelId);
                                    if (temporary.MetadataId != 0) LovePlusFoodPresentationResources.Get(temporary.MetadataId);
                                    //Explicit renderer service seam in this VM-only contract.
                                    if (!session.FoodManager.CompleteTemporaryPresentation(session.FoodManager.PendingTicket))
                                        throw new InvalidOperationException("Temporary food contract rejected.");
                                };
                            LovePlusLoverItemSession.Register(commands);
                            LovePlusLoverItemSession.AttachForDate(runtime, session.Progression.LoverMode.Inventory,
                                session.CurrentStage.Clock, session.Date.IsReplay);
                            runtime.NativeCommandExecuted += (context, result) =>
                            {
                                if (context.Operation.function_id == 90 && result.ReturnValue != (uint)girl)
                                    throw new InvalidOperationException("Date current-girl command diverged from its transaction owner.");
                                if (ReplayObserver != null && context.Operation.function_id == 203)
                                    Debug.Log("LOVEPLUS_DATE_REPLAY_LIVE_CAFE: girl=" + girl + " part=" + session.Date.Stage +
                                        " token=" + session.Talk.CafeToken.ToString("x16"));
                            };
                            if (ReplayObserver != null)
                                runtime.ScriptCallStarted += (operation, target) =>
                                {
                                    if (session.Talk.CafeToken != 0 && operation.op == "dispatch_token64" &&
                                        (((ulong)operation.target_route_high << 32) | operation.target_route_low |
                                            unchecked((uint)operation.entry_selector)) == session.Talk.CafeToken)
                                        Debug.Log("LOVEPLUS_DATE_REPLAY_LIVE_CAFE_CALL: girl=" + girl +
                                            " token=" + session.Talk.CafeToken.ToString("x16") +
                                            " gate=" + IsReplayCafeGate(session));
                                };
                            Reject(() => session.CompleteStage(runtime));
                            Reject(() => session.ResolveNextToken());
                            Run(runtime, runtime.Start(route.ScenarioObject, 0), false, presentation,
                                () => session.CurrentStage.RainyMap, IsOwnedWait);
                            var waits = 0;
                            while (runtime.Status == ScenarioRuntimeStatus.Suspended)
                            {
                                if (++waits > 256) throw new InvalidOperationException("Date free-time loop did not finish");
                                Reject(() => session.CompleteStage(runtime));
                                var ticket = runtime.PendingTicket;
                                if (ticket.Kind == ScenarioTicketKind.Touch)
                                {
                                    touchTime += ticket.Payload / 1000.0 + 1;
                                    if (!touch.IsComplete(ticket) || touch.GetLastTouchStatus(runtime) != 5)
                                        throw new InvalidOperationException("The Date's actual touch deadline did not publish its timeout.");
                                    Run(runtime, runtime.Resume(ticket, 0), false, presentation,
                                        () => session.CurrentStage.RainyMap, IsOwnedWait);
                                    continue;
                                }
                                if (ticket.Label.StartsWith("food-input", StringComparison.Ordinal))
                                {
                                    var pressed = false;
                                    for (var frame = 0; session.FoodInput.PendingTicket != null; frame++)
                                    {
                                        if (frame > 10000) throw new InvalidOperationException("Original food input deadline did not complete.");
                                        foodTime += 50000000;
                                        var press = !pressed && session.FoodInput.Input?.FromHer == true;
                                        if (session.FoodInput.Input?.FromMe == true)
                                            session.FoodInput.AdvanceTouch(frame == 0, frame == 0, 0, 0);
                                        else session.FoodInput.Advance(true, press);
                                        pressed |= press;
                                    }
                                    Run(runtime, runtime.Resume(ticket, session.FoodInput.ResumeValue), false, presentation,
                                        () => session.CurrentStage.RainyMap, IsOwnedWait);
                                    continue;
                                }
                                if (ticket == session.AccessoryConversation.PendingTicket)
                                {
                                    if (!session.AccessoryConversation.CompleteMenu(ticket, 1))
                                        throw new InvalidOperationException("Original accessory menu rejected its visible choice.");
                                    Run(runtime, runtime.Resume(ticket, 1), false, presentation,
                                        () => session.CurrentStage.RainyMap, IsOwnedWait);
                                    continue;
                                }
                                if (ticket == session.FoodMenu?.PendingTicket)
                                {
                                    var meal = session.FoodMenu.Candidates.FirstOrDefault(session.FoodMenu.CanPurchase);
                                    if (!session.FoodMenu.TryComplete(ticket, meal))
                                        throw new InvalidOperationException("No affordable original meal candidate.");
                                    Run(runtime, runtime.Resume(ticket, session.FoodMenu.ResumeValue), false, presentation,
                                        () => session.CurrentStage.RainyMap, IsOwnedWait);
                                    continue;
                                }
                                if (ticket.Label == "lover-name")
                                {
                                    Run(runtime, runtime.Resume(ticket, (uint)nameChoice), false, presentation,
                                        () => session.CurrentStage.RainyMap, IsOwnedWait);
                                    continue;
                                }
                                var useMenu = requestedMenu >= 0 && !menuSelected && freeTime.Request.Mode == 3;
                                if (!(useMenu ? freeTime.SubmitMenu(freeTime.Generation, requestedMenu)
                                    : freeTime.SubmitBackgroundFeedback(freeTime.Generation, false)) ||
                                    !freeTime.CompleteClose(freeTime.Generation)) throw new InvalidOperationException("Free-time input failed");
                                if (useMenu) menuSelected = true;
                                Run(runtime, runtime.Resume(ticket, 0), false, presentation,
                                    () => session.CurrentStage.RainyMap, IsOwnedWait);
                            }
                            session.CompleteStage(runtime);
                            Reject(() => session.CompleteStage(runtime));
                        }
                        if (index == 0 && !spotMoodChecked)
                            throw new InvalidOperationException("The active Date stage never checked spot mood.");
                        Debug.Log("LOVEPLUS_DATE_SEQUENCE_CHOICES: case=" + index + " " + string.Join(" | ", presentation.Choices));
                        Debug.Log("LOVEPLUS_DATE_SEQUENCE_PREFERENCES: case=" + index + " hairRequest=" + session.Progression.LoverMode.Appearance.hair_request_31e + " hair=" + session.Progression.LoverMode.Appearance.hair_211 + " type=" + session.Progression.LoverMode.Appearance.type_request_320);
                        if (!session.AtReturnBoundary || session.Date.Stage != 39 || session.CompletedStages < (index < 4 ? 8 : 2) ||
                            session.ResolveNextToken() != 0 || !skipDate && index < 4 && session.MailRequests.Count != 1)
                            throw new InvalidOperationException("Date session failed to own complete original stage sequence");
                        if (requestedMenu >= 0 && !menuSelected)
                            throw new InvalidOperationException("Special date never offered its requested original topic: " + requestedMenu);
                        if (requestedMenu >= 0)
                        {
                            var expected = new uint[][] { new uint[] { 943 }, new uint[] { 347 },
                                new uint[] { 933, 935, 937, 938 }, new uint[] { 944 },
                                new uint[] { 334, 335, 336, 973, 974 }, new uint[] { 331, 332, 333, 928, 959, 960 } };
                            foreach (var id in expected[requestedMenu - 12])
                                if (!topicCommands.Contains(id)) throw new InvalidOperationException("Topic " + requestedMenu + " never executed native " + id);
                        }
                        var telephone = LovePlusLoverTelephoneManagerSession.For(source).Capture(executed);
                        if (skipDate)
                        {
                            if (skipBefore != JsonConvert.SerializeObject(skip.State.CaptureSnapshot()))
                                throw new InvalidOperationException("An unfinished Skip date changed its parent.");
                            var realtime = JsonConvert.SerializeObject(skip.Progression.LoverMode.Appointments.CaptureSnapshot());
                            var skipResult = skip.CompleteReservedDate(session, 1);
                            Reject(() => skip.CompleteReservedDate(session, 1));
                            if (!session.ReturnCompleted || skipResult.HasReplayDiary || session.Archive != null ||
                                skip.Appointments.Draft.Status != 6 || skip.Plan.CurrentSlot != skipSlot + 1 ||
                                skip.Plan.Action(skipSlot).Category != 24 ||
                                JsonConvert.SerializeObject(skip.Progression.LoverMode.Appointments.CaptureSnapshot()) != realtime ||
                                !new LovePlusLoverStatisticsState(skip.State).TryReadLatestDateResult(out _))
                                throw new InvalidOperationException("Skip Date return crossed its private appointment or diary boundary.");
                            Debug.Log("LOVEPLUS_SKIP_DATE_SEQUENCE_OK: type=" + entry.DateType + " stages=" + session.CompletedStages);
                            continue;
                        }
                        var returned = session.CompleteReturn(session.Archive, telephone, 1);
                        ReplayObserver?.Invoke(session, replayEntry, returned.ArchiveEvent,
                            new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14));
                        if (!session.ReturnCompleted || !returned.Outfit.VisibleAppearanceRebuilt ||
                            session.Progression.LoverMode.Appointments.Record(entry.SourceSlot).Status != 6)
                            throw new InvalidOperationException("Original date type did not complete its return owners: " + entry.DateType);
                        var saved = LovePlusSaveCodec.Capture(session.Progression, session.State, 2, DateTimeOffset.UnixEpoch);
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                        if (JsonConvert.SerializeObject(restored.Progression.LoverMode) != JsonConvert.SerializeObject(session.Progression.LoverMode) ||
                            !LovePlusLoverDateArchiveStore.TryRead(restored.ScenarioState, out _))
                            throw new InvalidOperationException("Date return changed across serialized reload: " + entry.DateType);
                        var restoredLover = restored.Progression.LoverMode;
                        if (requestedMenu == 12 && restoredLover.Appearance.hair_request_31e != 1 ||
                            requestedMenu == 13 && (selectedHairLength < 0 || restoredLover.Appearance.hair_211 != selectedHairLength) ||
                            requestedMenu == 14 && restoredLover.Appearance.accessory_requested_26e[0] < 0 ||
                            requestedMenu == 15 && restoredLover.Appearance.type_request_320 != 1 ||
                            requestedMenu == 16 && (!LovePlusLoverPlayerNameSession.TryReadCurrent(restored.ScenarioState, out var nameKind, out _) || nameKind != 1) ||
                            requestedMenu == 17 && LovePlusLoverHerNameSession.ReadName(restored.ScenarioState, restoredLover, girl) == 0)
                            throw new InvalidOperationException("Conversation did not persist its selected original preference: " + requestedMenu);
                        if (LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live, source, 1, DateTimeOffset.UnixEpoch, sourceStory)) != baseline)
                            throw new InvalidOperationException("Date session published unfinished source state");
                    }
                }
                catch (Exception error)
                {
                    Debug.LogError("LOVEPLUS_DATE_SEQUENCE_FAILED: case=" + index + " " + error);
                    failures.Add(error);
                }
                finally
                {
                    if (touchObject != null) UnityEngine.Object.DestroyImmediate(touchObject);
                    Debug.Log("LOVEPLUS_DATE_PORTABLE_QUERIES: girl=" + girl + " case=" + index + " ids=" +
                        string.Join(",", portableCommands.OrderBy(value => value)));
                }
            }
            if (failures.Count > 0) throw new AggregateException("Original Date sequence regressions", failures);
            Debug.Log("LOVEPLUS_LOVER_DATE_SESSION_OK: selected complete original sequences; girl=" + girl +
                ", case filter=" + (Environment.GetEnvironmentVariable("LOVEPLUS_DATE_SEQUENCE_CASE") ?? "all13") +
                "; return/archive/serialization and VM END/duplicate/stale/isolation gates. Headless; live UI publication remains separate.");
        }

        private static LovePlusCoordinateAppearance VisibleAppearance(LovePlusLoverDateSession session)
            => LovePlusVisibleFashion.PrepareLover(session.Outfit.Girl, session.Outfit.Prepared.Coordinate.Appearance,
                session.Outfit.Prepared.Context, session.Date.CurrentBackground, 0, 1, null,
                session.Progression.LoverMode.Appearance, filterBackground: false);

        private static void Reject(Action action)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            if (!rejected) throw new InvalidOperationException("Date lifecycle admitted an invalid transition");
        }
    }
}
