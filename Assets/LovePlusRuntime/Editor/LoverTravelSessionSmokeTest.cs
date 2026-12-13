#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelSessionSmokeTest
    {
        public static int Verify(string root, bool runScripts = false, int scriptLimit = 1, bool verifyRecipes = false,
            bool verifyMemorialPresent = true)
        {
            LovePlusCoordinateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusNativeLocationCoordinate.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeFriendLocation.json")));
            LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/TitleNative.json")));
            if (runScripts)
            {
                var calendarType = typeof(LovePlusLoverCalendar).GetNestedType("Supplement", System.Reflection.BindingFlags.NonPublic);
                var calendar = JsonConvert.DeserializeObject(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/LoverCalendarNative.json")), calendarType);
                typeof(LovePlusLoverCalendar).GetField("supplement", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, calendar);
                var motion = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeMotionTiming.json")));
                typeof(LovePlusNativeMotionTiming).GetField("zeroBlendSelectors", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .SetValue(null, new System.Collections.Generic.HashSet<int>(motion["zero_blend_selectors"].ToObject<int[]>()));
                typeof(LovePlusNativeMotionTiming).GetField("maximumFrameMilliseconds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .SetValue(null, (float)motion["maximum_frame_milliseconds"]);
            }
            LovePlusVisibleFashion.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeVisibleFashion.json")));
            var fashion = LovePlusFashionDocument.FromJson(File.ReadAllText(Path.Combine(root, "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root, "resource/animations/runtime/unity_backgrounds_v1.json")));
            var db = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var clock = new DateTime(2012, 4, 15, 8, 0, 0);
            var count = 0;
            for (var girl = 0; girl < 3; girl++) for (var kind = 1; kind <= 3; kind++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                LovePlusCameraWork.InitializeNewPlayer(state);
                var profile = LovePlusPlayerProfile.CreateDefault();
                LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
                LovePlusLoverHerNameSession.InitializeNewPlayer(state);
                state.WriteU8Flag(0x04000885, (uint)kind);
                var appointment = progression.LoverMode.Appointments;
                appointment.BeginDraft(3); appointment.SelectDate(clock.AddMinutes(30)); appointment.CommitDraft(false);
                var source = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, new LovePlusStoryModeState(profile));
                source.progression.profile_confession_date = clock.AddDays(-6).ToString("O");
                source.story_mode.opening_completed = true;
                source.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
                source.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
                source.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
                source.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>(); source.story_mode.lover_diary_separated = true;
                var live = LovePlusSaveCodec.Restore(source);
                var baseline = LovePlusSaveCodec.Serialize(source);
                var session = new LovePlusLoverTravelSession(live.ScenarioState, live.Progression, live.StoryMode, clock, db);
                if (verifyRecipes) LoverRecipeConsumerSmokeTest.VerifyTravel(session);
                Require(live.Progression.LoverMode.Appointments.Record(3).IsActive, "Travel preparation consumed the live appointment.");
                Require(!session.Progression.LoverMode.Appointments.Record(3).IsActive && session.State.ReadU8Flag(0x0400083b) == kind,
                    "Original start did not consume slot3 and activate the travel kind.");
                Require(session.State.ReadU8Flag(0x0400083c) == 0 && session.Archive.Record(girl, session.ArchiveIndex).events.Length == 0,
                    "Start save incorrectly entered TripHome or recorded an unplayed script.");
                Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1,
                    DateTimeOffset.UnixEpoch, live.StoryMode)) == baseline, "Travel preparation changed a live owner.");
                var published = LovePlusSaveCodec.Capture(session.Progression, session.State, 2, DateTimeOffset.UnixEpoch, session.Story);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(published)));
                Require(restored.StoryMode.LoverTravel != null && restored.StoryMode.LoverTravel.Record(girl, session.ArchiveIndex).outfits.Length == 2,
                    "Travel start save did not retain both real outfits.");
                var resumed = LovePlusLoverTravelSession.Resume(restored.ScenarioState, restored.Progression, restored.StoryMode, clock, db);
                Require(resumed.Departure == session.Departure && resumed.ArchiveIndex == session.ArchiveIndex && !resumed.Appointment.HasValue,
                    "Travel resume reran the start or invented its consumed appointment date.");
                resumed.OpenHome(clock);
                session.OpenHome(clock);
                if (verifyMemorialPresent && girl == 0 && kind == 1)
                    TravelMemorialPresentSmokeTest.VerifyTravelOwner(session, db, clock);
                Require(JsonConvert.SerializeObject(session.State.CaptureSnapshot()) == JsonConvert.SerializeObject(resumed.State.CaptureSnapshot()) &&
                    JsonConvert.SerializeObject(session.HomeOutfit.Visible) == JsonConvert.SerializeObject(resumed.HomeOutfit.Visible),
                    "Travel resume did not reproduce the original fresh Home wardrobe/stream.");
                Require(session.Queue.Entries.Count != 0, "Original first travel query produced no scheduled script.");
                var first = session.Queue.Entries[0];
                var dueClock = clock.Date.AddSeconds(first.DueSeconds);
                if (dueClock > clock) Require(session.DueToken(clock) == 0, "Travel started a future script early.");
                var token = session.DueToken(dueClock > clock ? dueClock : clock);
                Require(token == first.Token && token != 0, "Original travel script was not available at its actual due time.");
                if (girl == 0 && kind == 1)
                    VerifyTravelPhotograph(resumed, token, dueClock > clock ? dueClock : clock,
                        new TravelBackground(backgrounds, clock.Month, clock.Hour), girl);
                Console.WriteLine("Travel first girl=" + girl + " kind=" + kind + " token=" + token.ToString("x16"));
                if (runScripts) for (var scriptNumber = 0; scriptNumber < scriptLimit; scriptNumber++)
                {
                    first = session.Queue.Entries[0];
                    dueClock = clock.Date.AddSeconds(first.DueSeconds);
                    token = session.DueToken(dueClock > clock ? dueClock : clock);
                    var scan = LovePlus.Content.LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
                    var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                    var presentation = new LoverDateMeetingSmokeTest.Presentation();
                    var background = new TravelBackground(backgrounds, clock.Month, clock.Hour);
                    var commands = LovePlusNativeCommands.CreateDefault(presentation, background: background, sceneDataCatalog: route.Presentations,
                        createAllWaitTicket: () => session.FoodManager?.PendingTicket ?? session.FoodMenu?.PendingTicket ?? session.FoodInput?.CreateAllWaitTicket());
                    commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Travel fallback " + fallback.FunctionId);
                    var runtime = new ScenarioRuntime(session.State, commands,
                        new SceneDataPresentationDispatchHandler(route.Presentations, presentation), route.Scripts);
                    runtime.RejectGenericPortableCommands = true;
                    var observedCommands = new System.Collections.Generic.SortedDictionary<uint, string>();
                    runtime.NativeCommandStarted += context =>
                    {
                        var id = checked((uint)context.Operation.function_id);
                        observedCommands[id] = commands.GetImplementationStatus(id).ToString();
                        if (id >= 1000) Console.WriteLine("Travel higher native " + id + " " + context.Operation.function + " " + JsonConvert.SerializeObject(context.Arguments));
                        if (id == 43 || id == 91 || id == 190 || id == 199 || id == 952) Console.WriteLine("Travel native " + id + " args=" + JsonConvert.SerializeObject(context.Arguments));
                        if ((id == 43 || id == 91 || id == 190 || id == 198 || id == 199 || id == 215) && commands.GetImplementationStatus(id) != NativeCommandImplementationStatus.Verified)
                            throw new InvalidOperationException("Travel missing original native " + id);
                    };
                    Func<uint, LovePlusCoordinateAppearance> visible = selectedGirl => LovePlusVisibleFashion.PrepareLover(selectedGirl,
                        session.HomeOutfit.Visible, background.CurrentScriptBackground, 27 + (kind - 1) * 2, 0, 1,
                        fashion, session.Progression.LoverMode.Appearance,
                        LovePlusFashionDisplayCommands.ReadSpecialItemMask(runtime, selectedGirl));
                    session.ConfigureCommands(commands, dueClock > clock ? dueClock : clock, visible);
                    session.BindScript(runtime, token, dueClock > clock ? dueClock : clock, background);
                    session.ConfigurePhotography(commands, runtime, _ => { }, _ => { },
                        _ => throw new NotSupportedException("Travel photography requires the graphical capture harness."),
                        () => { }, null, null, null);
                    Require(session.Photography.CanOpenStoryView && session.Photography.Remaining == 5,
                        "The next TripMode script did not initialize an independent film.");
                    var textCatalog = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes")));
                    using var textScope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), textCatalog);
                    session.ConfigureFood(commands, runtime, dueClock > clock ? dueClock : clock, null,
                        food =>
                        {
                            foreach (var resource in food.InitialResources) LovePlusFoodPresentationResources.Get(resource);
                            Require(food.CompleteInitialLoad(food.PendingTicket), "Travel explicit initial renderer seam did not complete.");
                        }, food =>
                        {
                            foreach (var dish in food.Dishes) foreach (var part in dish.Parts)
                            {
                                LovePlusFoodPresentationResources.Get(part.ModelId);
                                if (part.MetadataId != 0) LovePlusFoodPresentationResources.Get(part.MetadataId);
                                if (part.TextureId != 0) LovePlusFoodPresentationResources.Get(part.TextureId);
                            }
                            Require(food.CompleteFoodsetPresentation(food.PendingTicket), "Travel explicit food renderer seam did not complete.");
                        }, menu => Require(menu.PendingTicket != null, "Travel food renderer received no actual menu ticket."), () => 0ul,
                        setTextSlot: textScope.SetNativeSlot, textCatalog: textCatalog);
                    //Retail travel gift scripts call the same 1102 query without a Date singleton.
                    var ratingRuntime = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                    Require(LoverDateScriptSmokeTest.Execute(ratingRuntime, LoverDateScriptSmokeTest.Call(1102, 4)) ==
                        (girl == 0 ? 2u : 0u), "Travel cooking rating must use its real relationship with no Date cache.");
                    Action temporaryRenderer = () =>
                    {
                        var temporary = session.FoodManager.TemporaryFood;
                        foreach (var resource in temporary.ModelIds) LovePlusFoodPresentationResources.Get(resource);
                        if (temporary.PieceModelId != 0) LovePlusFoodPresentationResources.Get(temporary.PieceModelId);
                        if (temporary.MetadataId != 0) LovePlusFoodPresentationResources.Get(temporary.MetadataId);
                        Require(session.FoodManager.CompleteTemporaryPresentation(session.FoodManager.PendingTicket), "Travel temporary renderer seam did not complete.");
                    };
                    session.FoodManager.TemporaryRequested += temporaryRenderer;
                    var scriptClock = dueClock > clock ? dueClock : clock;
                    var beforeRecord = session.Archive.Record(girl, session.ArchiveIndex).events.Length;
                    var beforeInputCount = session.Archive.Record(girl, session.ArchiveIndex).locations.Length;
                    var recordedChoices = 0;
                    runtime.ExecutionResumed += (ticket, result) => { if (ticket.Kind == ScenarioTicketKind.Choice) recordedChoices++; };
                    RunTravelScript(session, runtime, runtime.Start(route.ScenarioObject, (int)(token & 0xffff)), presentation);
                    Require(presentation.DialogueCount > 0, "Travel first script had no actual dialogue.");
                    session.FoodManager.TemporaryRequested -= temporaryRenderer;
                    session.CompleteScript(scriptClock);
                    Require(session.Photography == null, "Completed travel script retained its camera owner.");
                    Require(session.FoodManager == null && session.FoodMenu == null && session.FoodInput == null,
                        "Completed travel script retained process-owned food resources.");
                    var record = session.Archive.Record(girl, session.ArchiveIndex);
                    Require(record.events.Length == beforeRecord + 1 && record.events[beforeRecord].script_index == Array.IndexOf(LovePlusLoverTravelTables.LogIndex(girl, kind), token) &&
                        session.Archive.CurrentToken == token, "Completed travel script was not recorded at its original index.");
                    Require(record.locations.Length == beforeInputCount + recordedChoices, "Travel did not retain the actual selected input bytes.");
                    Require(session.Queue.FirstToken != token, "Completed travel script did not change original queue qualification.");
                    Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1,
                        DateTimeOffset.UnixEpoch, live.StoryMode)) == baseline, "Travel script changed the source save.");
                    Console.WriteLine(JsonConvert.SerializeObject(observedCommands));
                    Console.WriteLine("Travel script dialogue=" + presentation.DialogueCount + " choices=" + recordedChoices + " next=" + session.Queue.FirstToken.ToString("x16"));
                }
                count++;
            }
            return count;
        }

        private static void VerifyTravelPhotograph(LovePlusLoverTravelSession session, ulong token, DateTime clock,
            TravelBackground background, int girl)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
            var runtime = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
            session.ConfigureCommands(commands, clock);
            session.BindScript(runtime, token, clock, background);
            byte[] displayed = null;
            session.ConfigurePhotography(commands, runtime, _ => { }, owner => owner.MarkPresentationReady(),
                _ => throw new InvalidOperationException("The controlled scene must finish synchronously."),
                () => { }, null, null, null, frame => displayed = frame);
            uint Run(int id, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));

            var today = new LovePlusLoverCalendar(session.Story.Profile, session.Progression.ProfileConfessionDate, girl);
            Require(Run(425, 1) == (today.IsTodaySpecial(clock, 1) ? 1u : 0u) &&
                Run(425, 9, 3) == (today.IsTodaySpecial(clock, 3) ? 1u : 0u) && Run(425, 257) == 0,
                "Live B5 birthday/anniversary did not use the travel Process and last word.");
            var frame = new byte[] { 1, 2, 3 };
            Require(Run(947, (uint)girl) == 1 && Run(1108) == 0 && Run(903, (uint)girl) == 1 &&
                session.Photography.CaptureEventPhotograph(frame) && Run(1112) == 4,
                "Travel Task88 missed its temporary frame or actual film count.");
            Require(Run(907) == 0 && Run(1109) == 1 && ReferenceEquals(displayed, frame) &&
                session.Photography.CompletedPhotographs == 0,
                "Travel could not present the temporary frame after Task88 closed.");
            session.Dispose();
            Require(displayed == null && session.Photography == null, "Travel retired with a visible photograph.");
            Debug.Log("LOVEPLUS_TRAVEL_PHOTOGRAPH_OK");
        }

        private static void RunTravelScript(LovePlusLoverTravelSession session, ScenarioRuntime runtime,
            ScenarioRuntimeStatus status, LoverDateMeetingSmokeTest.Presentation sink)
        {
            for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 20000; step++)
            {
                var ticket = runtime.PendingTicket;
                uint result = 0;
                if (ticket.Kind == ScenarioTicketKind.Platform)
                {
                    var menu = session.FoodMenu;
                    if (menu == null || !ReferenceEquals(menu.PendingTicket, ticket))
                        throw new NotSupportedException("Travel has no renderer for required platform ticket " + ticket);
                    var candidate = menu.Candidates.FirstOrDefault(menu.CanPurchase);
                    Require(menu.Candidates.Contains(candidate) && menu.TryComplete(ticket, candidate),
                        "Actual travel food menu has no affordable selectable dish.");
                }
                else if (ticket.Kind == ScenarioTicketKind.Touch)
                    throw new NotSupportedException("Travel touch input has not been rendered: " + ticket);
                else if (ticket.Kind == ScenarioTicketKind.Choice)
                {
                    result = ticket.EncodeChoiceIndex(0);
                    sink.Choices.Add(string.Join("/", sink.Candidates.Select(value => value.Text)) + " => " + result);
                }
                status = runtime.Resume(ticket, result);
            }
            Require(status == ScenarioRuntimeStatus.Completed, "Original travel VM failed: " + runtime.Error +
                "; status=" + status + "; location=" + JsonConvert.SerializeObject(runtime.CaptureDebugSnapshot().location));
        }
        public static void RunFromCommandLine() => Debug.Log("LOVER_TRAVEL_SESSION_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
        public static void RunPhotographyFromCommandLine() =>
            Debug.Log("LOVER_TRAVEL_PHOTOGRAPHY_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory(), verifyMemorialPresent: false));
        public static void RunFirstScriptsFromCommandLine() => Debug.Log("LOVER_TRAVEL_FIRST_SCRIPTS_PASS checks=" + Verify(Directory.GetCurrentDirectory(), true));
        private sealed class TravelBackground : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioBackgroundSituationSource, IScenarioBackgroundOffsetSink
        {
            private readonly LoverDateMeetingSmokeTest.ResolvedBackground inner;
            private readonly LovePlusBackgroundOffsetState offset = new LovePlusBackgroundOffsetState();
            public TravelBackground(LovePlusBackgroundDocument document, int month, int hour)
            { inner = new LoverDateMeetingSmokeTest.ResolvedBackground(document, month, hour); }
            public int CurrentScriptBackground => inner.CurrentScriptBackground;
            public int CurrentSituationBackground => inner.CurrentSituationBackground;
            public void SetBackground(uint selector, uint first, uint second)
            { inner.SetBackground(selector, first, second); offset.Set(0, 0); }
            public void SetBackgroundOffset(byte mode, uint duration) => offset.Set(mode, duration);
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
