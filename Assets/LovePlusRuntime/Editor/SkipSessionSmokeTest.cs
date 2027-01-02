#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateMeetingSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class SkipSessionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SKIP_SESSION_SMOKE_PASS");
        }
        public static void RunClassBreakInteractionFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            VerifyOwners(root);
            VerifyWinterHolidayClassBreakAndInteraction(root);
            Debug.Log("LOVEPLUS_SKIP_CLASS_BREAK_INTERACTION_OK heroines=3 slots=6");
        }
        public static void RunSkipAuditP1RegressionsFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            VerifySkipAuditP1Regressions(root);
            Debug.Log("LOVEPLUS_SKIP_AUDIT_P1_REGRESSIONS_OK save-return-settlement/kiss-statistics");
        }
        public static void RunAll(string root)
        {
            VerifyOwners(root);
            VerifySkipAuditP1Regressions(root);
            VerifyWinterHolidayClassBreakAndInteraction(root);
            VerifyDay(root, new DateTime(2026,10,25,8,0,0), true, 9);
            for (var offset = 0; offset < 7; offset++)
            {
                var now = new DateTime(2026, 10, 25, 8, 35, 17, 412).AddDays(offset);
                try { VerifyDay(root, now); VerifyDay(root, now, true); }
                catch (Exception error) { throw new InvalidOperationException("Skip weekday " + now.DayOfWeek + " failed.", error); }
            }
        }
        public static void RunAllOutingFromCommandLine()
        {
            VerifyAllOutingDestinations(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SKIP_ALL_OUTING_SESSION_SMOKE_PASS");
        }
        public static void RunProgramOutingsFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var observed = new HashSet<long>();
            foreach (var spot in new[] { 101, 301 })
                VerifyDay(root, new DateTime(2026, 10, 25, 8, 0, 0), true, spot, observed);
            var programme = new long[] { 374, 375, 1002, 1003 };
            Need(programme.All(observed.Contains), "The original Skip performance scripts missed queries " +
                string.Join(",", programme.Except(observed)));
            Debug.Log("LOVEPLUS_SKIP_PROGRAM_OUTINGS_PASS " +
                string.Join(",", programme));
        }
        public static void RunElectronicsOutingsFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            for (var choice = 1; choice <= LovePlusElectronicsOutingMenu.OptionCount; choice++)
                VerifyDay(root, new DateTime(2026, 10, 25, 8, 0, 0), true, 105, electronicsChoice: choice);
            Debug.Log("LOVEPLUS_SKIP_ELECTRONICS_PASS all seven retail branches, return and reload");
        }
        public static void RunSeasideOutingFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var observed = new HashSet<long>();
            VerifyDay(root, new DateTime(2026, 10, 25, 8, 0, 0), true, 303, observed);
            Need(observed.Contains(383), "The retail seaside outing never ran the background query.");
            Debug.Log("LOVEPLUS_SKIP_SEASIDE_OUTING_PASS retail seaside route, return and reload");
        }
        public static void VerifyAllOutingDestinations(string root)
        {
            foreach (var choice in LovePlusSkipOutingMap.Catalogue)
                try { VerifyDay(root, new DateTime(2026,10,25,8,0,0), true, choice.Spot); }
                catch (Exception error) { throw new InvalidOperationException("Skip destination " + choice.Spot + " failed.", error); }
        }
        private static void VerifyDay(string root, DateTime now, bool outing = false, int selectedSpot = -1,
            HashSet<long> observedCommands = null, int electronicsChoice = 0)
        {
            var path = Path.Combine(Path.GetTempPath(), "loveplus-skip-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                persistent.StartNewGame(); //Explicit new-game fixture with complete shared owners.
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var condPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
                var database = File.Exists(condPath)
                    ? LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(condPath))
                    : LovePlusFriendConditionDatabase.LoadFromResources();
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host.InitializeLoverHome(observedTime: now);
                if (selectedSpot >= 0)
                    for (uint i=0;i<112;i++) persistent.ScenarioState.WriteNativeValue(0xa5f60100+i, 1u | (10u << 8));
                var accepted = persistent.Progression.LoverMode.Appointments;
                accepted.BeginDraft(0); accepted.SelectDate(now.AddDays(5)); accepted.SelectSpot(201); accepted.CommitDraft(false);
                var acceptedJson = JsonConvert.SerializeObject(accepted.CaptureSnapshot());
                var fixture = persistent.Save();
                fixture.progression.profile_confession_date = now.ToString("O");
                new LovePlusJsonSaveStore(path).Save(persistent.SlotName, fixture);
                Need(persistent.TryLoad(), "Skip fixture did not restore its original profile confession date.");
                var baseline = persistent.Save(); var baselineJson = JsonConvert.SerializeObject(baseline.scenario_state);
                var sleepPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes");
                var resolver = new LovePlusLoverScheduleEventResolver(File.Exists(sleepPath)
                    ? new LovePlusLoverSleepEventResolver(database, File.ReadAllBytes(sleepPath))
                    : LovePlusLoverSleepEventResolver.LoadFromResources());
                var skip = new LovePlusSkipSession(baseline, now, resolver, () => now);
                Need(!skip.Appointments.HasDate && Enumerable.Range(0,4).All(slot => !skip.Appointments.Record(slot).IsActive),
                    "Skip borrowed accepted RTM appointments instead of constructing its own5d5250.");
                if (!outing && now.DayOfWeek == DayOfWeek.Sunday)
                {
                    var appointments = skip.Appointments;
                    var recordsBefore = JsonConvert.SerializeObject(appointments.CaptureSnapshot().records);
                    appointments.BeginDraft(0);
                    appointments.SelectDate(now.Date.AddHours(12));
                    appointments.SelectSpot(201);
                    appointments.CommitDraft(false);
                    Need(Enumerable.Range(0, 4).Where(skip.IsDateSlotLocked).SequenceEqual(new[] { 1 }),
                        "Sunday's accepted Skip appointment did not lock the original noon slot.");
                    appointments.CommitDraft(true);
                    appointments.CommitDraft(false);
                    Need(appointments.DraftCommitted && appointments.HasDate && appointments.Draft.Status == 1 &&
                        appointments.Draft.Flags == 1 && appointments.Draft.Spot == 201 &&
                        appointments.MainDate == null && JsonConvert.SerializeObject(appointments.CaptureSnapshot().records) == recordsBefore,
                        "Skip did not commit exclusively to its own +50 draft.");
                    appointments.ClearFinished();
                    Need(appointments.HasDate, "Skip day cleanup retired an active draft.");
                    appointments.MarkDateExecuted();
                    Need(!appointments.HasDate && !skip.IsDateSlotLocked(1) && appointments.Draft.Status == 6 &&
                        appointments.Draft.Date == now.Date.AddHours(12),
                        "Skip date completion did not retain the finished draft until day cleanup.");
                    appointments.ClearFinished();
                    Need(!appointments.DraftCommitted && appointments.DraftKind == -1 && appointments.Draft.Status == 0 &&
                        appointments.Draft.Flags == 0 && appointments.Draft.TryReadNativeDate(out var resetDate) &&
                        resetDate == new DateTime(1900, 1, 1) &&
                        JsonConvert.SerializeObject(appointments.CaptureSnapshot().records) == recordsBefore &&
                        JsonConvert.SerializeObject(skip.Progression.LoverMode.Appointments.CaptureSnapshot()) == acceptedJson,
                        "Skip cleared or copied the wrong appointment owner.");
                }
                if (!outing && now.DayOfWeek == DayOfWeek.Monday)
                {
                    var appointments = skip.Appointments;
                    appointments.BeginDraft(0);
                    appointments.SelectDate(now.Date.AddHours(9));
                    appointments.SelectSpot(201);
                    appointments.CommitDraft(false);
                    Need(!skip.IsDateSlotLocked(0), "Skip locked a weekday slot without the original flag.");
                    appointments.CommitDraft(true);
                    Need(skip.IsDateSlotLocked(0), "Skip did not lock the weekday override slot.");
                    var before = JsonConvert.SerializeObject(skip.State.CaptureSnapshot());
                    var rejected = false;
                    try { skip.BeginAction(); }
                    catch (NotSupportedException) { rejected = true; }
                    Need(rejected && !skip.HasPendingScript && !skip.Plan.Processed(0) &&
                        JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) == before,
                        "A reserved Skip slot started an ordinary action and changed state.");
                    appointments.ResetDraft();
                }
                var active = JsonConvert.SerializeObject(baseline.progression.player_active);
                var scan = LovePlusExternalContentScanner.Scan(ResolveExternalContentRoot(root));
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                if (!outing && now.DayOfWeek == DayOfWeek.Sunday)
                {
                    var telephoneClock = now.AddDays(1).AddHours(2);
                    VerifyDateInvitation(new LovePlusSkipSession(baseline, now, resolver, () => telephoneClock), scan, catalog, telephoneClock, 0, false);
                    VerifyDateInvitation(new LovePlusSkipSession(baseline, now, resolver, () => now), scan, catalog, now, 0, true);
                }
                if (!outing && now.DayOfWeek == DayOfWeek.Monday)
                {
                    VerifyDateInvitation(new LovePlusSkipSession(baseline, now, resolver, () => now), scan, catalog, now, 0, false);
                    VerifyDateInvitation(new LovePlusSkipSession(baseline, now, resolver, () => now), scan, catalog, now, 1, false);
                    VerifyDateInvitation(new LovePlusSkipSession(baseline, now, resolver, () => now), scan, catalog, now, 2, true);
                }
                var bgPath = Path.Combine(root, "resource/animations/runtime/unity_backgrounds_v1.json");
                var backgrounds = LovePlusBackgroundDocument.FromJson(File.Exists(bgPath)
                    ? File.ReadAllText(bgPath)
                    : LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text);
                var visible = 0; var shopPurchases = 0;
                var electronicsSelections = 0;
                var electronicsDispatches = 0;
                var expectedDispatches = new[] { 4, 5, 6, 11, 12, 13, 14 };
                for (var slot = 0; slot < 4; slot++)
                {
                    var hour = new[] { 8, 12, 15, 18 }[slot];
                    Need(skip.ActionClock == new DateTime(now.Year, now.Month, now.Day, hour, now.Minute, now.Second, now.Millisecond),
                        "Skip action changed the captured minute, second or millisecond.");
                    if (outing && LovePlusSkipPlanState.Categories(skip.Plan.Weekday, slot).Contains((byte)2))
                    {
                        var calendar = new LovePlusLoverCalendar(skip.Story.Profile, skip.Progression.ProfileConfessionDate, 0);
                        var choices = LovePlusSkipOutingMap.Candidates(skip.State, now, slot, calendar);
                        var choice = selectedSpot < 0 ? choices.First() : choices.FirstOrDefault(row => row.Spot == selectedSpot);
                        if (choice != null) LovePlusSkipOutingMap.Select(skip.Plan, skip.State, now, slot, choice.Spot, calendar);
                    }
                    skip.BeginAction();
                    if (skip.HasPendingScript)
                    {
                        visible++;
                        var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skip.Token);
                        var sink = new Presentation();
                        if (LovePlusSkipOutingMap.Spot(skip.Plan.Action(slot)) == 1)
                            sink.SelectChoiceIndex = choices => choices.Count - 1; //Explicit decline at the actual arcade menu.
                        var background = new ResolvedBackground(backgrounds,
                            (byte)skip.ActionClock.Month, (byte)skip.ActionClock.Hour);
                        var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, sceneDataCatalog: route.Presentations);
                        commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Skip fallback " + fallback.FunctionId);
                        var vm = new ScenarioRuntime(skip.State, commands,
                            new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                        vm.RejectGenericPortableCommands = true;
                        ScenarioAsyncTicket electronics = null;
                        skip.BindRuntime(commands, vm, shop => Need(shop.IsPending, "Shop opened without an original ticket."),
                            ticket => electronics = ticket);
                        if (electronicsChoice > 0)
                        {
                            vm.OperationExecuted += operation =>
                            {
                                if (electronics == null || vm.CurrentScenarioObject.index != 94 ||
                                    operation.op != "dispatch_id") return;
                                Need(operation.dispatch_id == expectedDispatches[electronicsChoice - 1],
                                    "The electronics choice reached the wrong retail SceneData record.");
                                electronicsDispatches++;
                                electronics = null;
                            };
                        }
                        if (observedCommands != null)
                            vm.NativeCommandExecuted += (context, result) =>
                            {
                                var id = context.Operation.function_id;
                                observedCommands.Add(id);
                                if (selectedSpot == 303 && id == 383)
                                    Need(result.ReturnValue == (skip.ActionClock.Hour < 18 ? 107u : 105u),
                                        "The seaside outing used the wrong October background for its current action.");
                            };
                        Reject(() => skip.CompleteOriginalScript());
                        var status = vm.Start(route.ScenarioObject, checked((int)(skip.Token & 0xffff)));
                        for (var round=0;round<100;round++)
                        {
                            Run(vm,status,false,sink,stopAtTicket: ticket =>
                                skip.Shop?.Ticket == ticket || LovePlusElectronicsOutingMenu.IsChoice(ticket));
                            if (vm.Status == ScenarioRuntimeStatus.Completed) break;
                            var ticket = vm.PendingTicket;
                            if (LovePlusElectronicsOutingMenu.IsChoice(ticket))
                            {
                                Need(ReferenceEquals(ticket, electronics) && ticket.Payload == LovePlusElectronicsOutingMenu.OptionCount &&
                                    ticket.ResumeValueBinding == ScenarioResumeValueBinding.ArgumentSlot0,
                                    "The electronics menu lost its real pending ticket.");
                                electronicsSelections++;
                                status = vm.Resume(ticket, (uint)Math.Max(1, electronicsChoice));
                                continue;
                            }
                            Need(skip.Shop?.Ticket == ticket, "Unexpected Skip shop continuation.");
                            var product = Enumerable.Range(0,skip.Shop.Offers.Count).FirstOrDefault(
                                index => skip.Shop.Price(index) <= skip.Progression.LoverMode.Wallet.balance);
                            if (skip.Shop.Offers.Count > 0 && skip.Shop.Price(product) <= skip.Progression.LoverMode.Wallet.balance)
                                { Need(skip.Shop.Purchase(product), "Explicit Skip test purchase was rejected."); shopPurchases++; }
                            else skip.Shop.Cancel();
                            status = vm.Resume(ticket,0);
                        }
                        skip.CompleteOriginalScript();
                        Reject(() => skip.CompleteOriginalScript());
                    }
                    Need(skip.Plan.CurrentSlot == slot + 1, "Skip did not complete exactly one original action.");
                }
                Need(skip.ActionClock == new DateTime(now.Year, now.Month, now.Day, 21, now.Minute, now.Second, now.Millisecond),
                    "Completed Skip day did not use native clock band6.");
                if (!outing && now.DayOfWeek == DayOfWeek.Sunday)
                {
                    const uint invitationCooldown = 0x4c500024;
                    var counter = skip.State.ReadNativeValue(invitationCooldown);
                    var telephone = LovePlusLoverTelephoneManagerSession.For(skip.State);
                    skip.State.WriteNativeValue(invitationCooldown, 256);
                    var before = JsonConvert.SerializeObject(skip.State.CaptureSnapshot());
                    var rejected = false;
                    try { skip.AdvanceDay(); }
                    catch (FormatException) { rejected = true; }
                    Need(rejected && skip.Plan.IsDayComplete &&
                        ReferenceEquals(telephone, LovePlusLoverTelephoneManagerSession.For(skip.State)) &&
                        JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) == before,
                        "Failed Skip daily settlement lost its telephone owner or published a partial result.");
                    skip.State.WriteNativeValue(invitationCooldown, counter);
                }
                if (selectedSpot < 0) Need(visible > 0, "Four real Skip actions never selected an original script.");
                // Some exact outing variants have no eligible scene in this fixture;
                // native token0 still settles their four real action records.
                Need(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode).scenario_state) == baselineJson, "Skip wrote live state before publication.");
                if (selectedSpot == 9) Need(shopPurchases > 0, "Original shop scene never completed a real purchase.");
                if (electronicsChoice > 0) Need(electronicsSelections > 0 && electronicsDispatches == electronicsSelections,
                    "The original electronics menu did not reach its selected retail SceneData branch.");
                var boughtInventory = JsonConvert.SerializeObject(skip.Progression.LoverMode.Inventory);
                var boughtWallet = skip.Progression.LoverMode.Wallet.balance;
                var elapsed = persistent.StoryMode.LoverCurrentDay.ElapsedDays;
                skip.ReturnToRealTime(); Reject(() => skip.ReturnToRealTime());
                Need(skip.Story.LoverCurrentDay.ElapsedDays == elapsed + 1 && skip.Story.LoverCurrentDay.Date == now.Date,
                    "Skip day advanced the hardware calendar or failed to advance shared Clock+24.");
                Need(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skip.Progression, skip.State, 0, storyMode: skip.Story).progression.player_active) == active,
                    "Skip charged RTM Active.");
                persistent.BeginEvent("lover-skip"); persistent.PublishCompletedSkip(skip, baseline); persistent.Save();
                Need(persistent.TryLoad(), "Skip result could not be reloaded.");
                Need(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) == boughtInventory &&
                    persistent.Progression.LoverMode.Wallet.balance == boughtWallet, "Skip inventory or wallet failed disk publication.");
                Need(persistent.StoryMode.LoverCurrentDay.ElapsedDays == elapsed + 1, "Skip daily clock did not survive disk reload.");
                Need(JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appointments.CaptureSnapshot()) == acceptedJson,
                    "Skip changed the normal RTM accepted appointment bank.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }

        private static void VerifyDateInvitation(LovePlusSkipSession skip, LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, DateTime telephoneClock, int modeChoice, bool cancel)
        {
            skip.Progression.LoverMode.ApplyClockFeeling(240);
            var abilities = new LovePlusPlayerAbilityState(skip.State);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
            skip.Progression.PlayerActive.Add(1 - skip.Progression.PlayerActive.Current);
            var active = skip.Progression.PlayerActive.Current;
            var phone = new LovePlusLoverDateParentReturn(skip.State);
            phone.ObserveFlags(uint.MaxValue, uint.MaxValue);
            var mail = new LovePlusLoverMailNotificationState(skip.State);
            mail.ObserveReceived(1144, true);
            var rtmBefore = JsonConvert.SerializeObject(skip.Progression.LoverMode.Appointments.CaptureSnapshot());
            var skipBefore = JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot());
            var call = skip.BeginDateInvitation((_, __) => false, _ => false);
            Need(call.IsSkip && call.MeetingAccepted && call.BandsFor(skip.ActionClock) == 0x3c &&
                call.Now == skip.ActionClock && call.Appointments.Draft.Date == telephoneClock.Date,
                "Skip reused RTM eligibility or date bands.");
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
            var modeChoices = 0;
            var sink = new Presentation
            {
                SelectChoiceIndex = choices =>
                {
                    if (choices.Count == 3 && choices[0].Text.Contains("今天") && choices[1].Text.Contains("周末"))
                    { modeChoices++; return modeChoice; }
                    return 0;
                }
            };
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Skip invitation fallback " + fallback.FunctionId);
            var vm = new ScenarioRuntime(call.State, commands,
                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
            var selected = new List<uint>();
            var date = telephoneClock.Date;
            call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(skip.Progression.Calendar.OriginalDate,
                mode: 0, lover: skip.Progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selected.Add(id);
                    if (cancel) call.CancelSelection();
                    else if (id == 122) call.SelectDate(date);
                    else if (id == 124) call.SelectSpot(205);
                    else if (id == 126) call.SelectTime(12, 0);
                    return ScenarioCommandResult.Completed();
                });
            Reject(() => call.Commit(vm));
            Run(vm, vm.Start(route.ScenarioObject, 0), false, sink);
            Need(JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()) == skipBefore,
                "Skip published an appointment before the original phone END.");
            call.Commit(vm);
            Reject(() => call.Commit(vm));
            Need(modeChoices == (skip.Plan.Weekday == 0 ? 0 : 1),
                "Skip did not present its original today/weekend menu. " + string.Join(" | ", sink.Choices));
            Need(skip.Progression.PlayerActive.Current == active &&
                JsonConvert.SerializeObject(skip.Progression.LoverMode.Appointments.CaptureSnapshot()) == rtmBefore,
                "Skip invitation changed RTM Active or appointments.");
            Need(phone.TryReadFlag(6, out var flag6) && flag6 && phone.TryReadFlag(40, out var flag40) && flag40,
                "Skip invitation cleared RTM call flags.");
            Need(mail.TryReadReceived(1144, out var mailFlag) && mailFlag == cancel,
                "Skip did not preserve cancellation or reset the shared mail task after success.");
            if (cancel) Need(!skip.Appointments.HasDate && !call.Appointments.DraftCommitted, "Cancelled Skip call booked a date.");
            else
            {
                var draft = skip.Appointments.Draft;
                Need(skip.Appointments.HasDate && draft.Spot == 205 && draft.Date == date.AddHours(12) && selected.Contains(126),
                    "Skip did not publish the actual native119 draft. Selectors " + string.Join(",", selected) +
                    ". Choices " + string.Join(" | ", sink.Choices) + ". Draft " + JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot()));
                Need(skip.IsDateSlotLocked(1) == (skip.Plan.Weekday == 0 || modeChoice == 0),
                    "Skip today/weekend did not lock the intended day. Choices " + string.Join(" | ", sink.Choices));
                Reject(() => skip.BeginDateInvitation((_, __) => false, _ => false));
            }
        }

        private static string ResolveExternalContentRoot(string root)
        {
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (!string.IsNullOrWhiteSpace(configured)) return configured;
            var rom = Path.Combine(root, "resource/rom");
            return Directory.Exists(rom) ? rom : LovePlusExternalContentRoot.DefaultPath;
        }

        private static void VerifyWinterHolidayClassBreakAndInteraction(string root)
        {
            var contentRoot = ResolveExternalContentRoot(root);
            var scan = LovePlusExternalContentScanner.Scan(contentRoot);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var condPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
            var database = File.Exists(condPath)
                ? LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(condPath))
                : LovePlusFriendConditionDatabase.LoadFromResources();
            var sleepPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes");
            var sleepResolver = File.Exists(sleepPath)
                ? new LovePlusLoverSleepEventResolver(database, File.ReadAllBytes(sleepPath))
                : LovePlusLoverSleepEventResolver.LoadFromResources();
            var resolver = new LovePlusLoverScheduleEventResolver(sleepResolver);
            var bgPath = Path.Combine(root, "resource/animations/runtime/unity_backgrounds_v1.json");
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.Exists(bgPath)
                ? File.ReadAllText(bgPath)
                : LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text);
            var prefixes = new[] { "t", "k", "a" };
            var morningFoodFlags = new[] { 0x0100000au, 0x0200000au, 0x0300000au };
            var obentoUnlockFlags = new[] { 0x940005acu, 0x8b0005acu, 0x810005acu };
            var obentoTutorialFlags = new[] { 0x940005c1u, 0x8b0005c1u, 0x810005c1u };

            void ExecuteSkipSchoolSlot(LovePlusSkipSession skip, LovePlusLoverCalendar calendar, int slot,
                LovePlusLoadedScenario route)
            {
                var sink = new Presentation();
                var background = new ResolvedBackground(backgrounds,
                    (byte)skip.ActionClock.Month, (byte)skip.ActionClock.Hour);
                var commands = LovePlusNativeCommands.CreateDefault(sink, background: background,
                    sceneDataCatalog: route.Presentations);
                var vm = new ScenarioRuntime(skip.State, commands,
                    new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                using var interaction = new LovePlusLoverScheduledSkinshipSession(skip.State, skip.Progression,
                    scriptActive: null, skip.ActionClock, calendar, () => vm.ScriptBackground, () => 0u, legacyReady: null);
                interaction.Process.CopyHomeActionMap(LovePlusLoverActionLocation.Resolve(skip.Plan.Action(slot)));
                interaction.Bind(commands, vm);
                skip.BindRuntime(commands, vm, _ => { }, _ => { });
                using var ordinary = LovePlusLoverOrdinaryEventSession.CreateSkip(vm, commands,
                    skip.Progression, skip.Story.Profile, skip.Story.LoverCurrentDay,
                    skip.ActionClock, skip.EntryClock, skip.Plan.Weekday,
                    skip.Plan.Action(slot).Category, skip.Plan.Grade(slot),
                    LovePlusLoverActionLocation.Resolve(skip.Plan.Action(slot)));
                Need(ReferenceEquals(skip.ScriptProcess, interaction.Process) &&
                    ReferenceEquals(vm.LoverScriptProcess, interaction.Process) &&
                    ReferenceEquals(vm.LoverSkinshipHost, interaction.Host),
                    "Skip BindRuntime detached SkinshipControlOwner from the active ScriptProcess.");
                var everInterruptEnabled = interaction.Host.InterruptEnabled;
                var interruptibleDialogueLines = 0;
                interaction.Host.InterruptChanged += enabled => { if (enabled) everInterruptEnabled = true; };
                vm.OperationExecuting += operation =>
                {
                    if (operation.op == "dispatch_id" && interaction.Host.InterruptEnabled)
                        interruptibleDialogueLines++;
                };
                var status = vm.Start(route.ScenarioObject, checked((int)(skip.Token & 0xffff)));
                Run(vm, status, false, sink);
                Need((everInterruptEnabled && interruptibleDialogueLines > 0) ||
                    LovePlusOrdinaryInterruptRules.Prohibited(skip.Token),
                    "Non-prohibited Skip class-break encounter did not present an interruptible dialogue line.");
                skip.CompleteOriginalScript();
            }

            // Test all 3 heroines (Manaka, Rinko, Nene) on a 520-day save entering Skip on Winter Vacation Thursday Dec 31.
            for (var girl = 0; girl < 3; girl++)
            {
                var path = Path.Combine(Path.GetTempPath(), "loveplus-skip-classbreak-" + girl + "-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var now = new DateTime(2026, 12, 31, 8, 30, 0);
                    var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                    persistent.StartNewGame();
                    persistent.StoryMode.BeginOpening();
                    persistent.StoryMode.CompleteOpening();
                    persistent.Progression.FriendMode.Complete(girl);
                    persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                        new LovePlusOriginalCalendarDate(2025, 7, 29, LovePlusOriginalCalendarDateSeed.Id));
                    persistent.StoryMode.CompleteFriendMode();
                    var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                        LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                    host.InitializeLoverHome(observedTime: now);
                    persistent.StoryMode.LoverCurrentDay.AdvanceSkipClockDays(520);
                    persistent.Progression.LoverMode.ApplyClockFeeling(220);
                    persistent.ScenarioState.WriteBitFlag(0x0400013au, 1);
                    persistent.ScenarioState.WriteBitFlag(0x040000f7u, 1);
                    persistent.ScenarioState.WriteBitFlag(0x040003a3u, 1);
                    persistent.ScenarioState.WriteBitFlag(morningFoodFlags[girl], 1);
                    persistent.ScenarioState.WriteBitFlag(obentoUnlockFlags[girl], 1);
                    persistent.ScenarioState.WriteBitFlag(obentoTutorialFlags[girl], 1);
                    var fixture = persistent.Save();
                    fixture.progression.profile_confession_date = new DateTime(2025, 7, 29, 18, 0, 0).ToString("O");
                    new LovePlusJsonSaveStore(path).Save(persistent.SlotName, fixture);
                    Need(persistent.TryLoad(), "High-day Skip class-break fixture failed to reload.");

                    var baseline = persistent.Save();
                    var activeBefore = JsonConvert.SerializeObject(baseline.progression.player_active);
                    var prefix = prefixes[girl];

                    // Pass 1: Deterministic Good grade (grade == 3, 20% roll) -> Rows 145-147 ([t/k/a]103 morning class break)
                    // and Rows 157-159 ([t/k/a]926 / [t/k/a]103 noon class break), gated by #95:(44,0,7,0).
                    var skipGood = new LovePlusSkipSession(baseline, now, resolver, () => now);
                    var calendar = new LovePlusLoverCalendar(skipGood.Story.Profile,
                        skipGood.Progression.ProfileConfessionDate, skipGood.Progression.LoverMode.GirlId);
                    for (var slot = 0; slot < 2; slot++)
                    {
                        skipGood.State.RestoreRandomWords(new uint[] { 0u, 1u, 0u, 0x00680000u });
                        skipGood.BeginAction();
                        Need(skipGood.Plan.Grade(slot) == 3, "Expected deterministic grade 3 for Skip class-break test.");
                        Need(skipGood.HasPendingScript, "Weekday class slot " + slot + " did not select an original script.");
                        var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipGood.Token);
                        var scriptName = route.Entry.script;
                        Need(slot == 0
                            ? scriptName == prefix + "103"
                            : scriptName == prefix + "926" || scriptName == prefix + "103",
                            "Winter-holiday Skip grade-3 weekday class slot " + slot + " for girl " + girl +
                            " did not select class-break heroine encounter: " + scriptName);
                        Need(skipGood.Plan.Capture().current[slot].event_state?.token == skipGood.Token,
                            "Skip plan did not record the resolved slot EventState.");
                        ExecuteSkipSchoolSlot(skipGood, calendar, slot, route);
                    }
                    Need(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skipGood.Progression, skipGood.State, 0,
                        storyMode: skipGood.Story).progression.player_active) == activeBefore,
                        "Skip class-break interaction mutated RTM Active.");

                    // Pass 2: Deterministic Best grade (grade == 4, 5% roll) -> Rows 139-141 ([t/k/a]154 Best-grade encounter).
                    var skipBest = new LovePlusSkipSession(baseline, now, resolver, () => now);
                    skipBest.State.RestoreRandomWords(new uint[] { 0u, 1u, 0u, 0x007c0000u });
                    skipBest.BeginAction();
                    Need(skipBest.Plan.Grade(0) == 4 && skipBest.HasPendingScript,
                        "Expected deterministic grade 4 Best-grade Skip class encounter.");
                    var bestRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipBest.Token);
                    Need(bestRoute.Entry.script == prefix + "154",
                        "Skip Best-grade weekday class slot 0 for girl " + girl +
                        " did not select Rows 139-141 heroine encounter: " + bestRoute.Entry.script);
                    ExecuteSkipSchoolSlot(skipBest, calendar, 0, bestRoute);

                    // Pass 3: Deterministic Normal grade (grade == 2, 50% roll) -> Rows 151-153 (selector 254 morning greeting)
                    // and Rows 160-162 (#95:(44,0,7,0) + selector 296 lunch-break Obento foodcomu).
                    var skipNormalMorning = new LovePlusSkipSession(baseline, now, resolver, () => now);
                    skipNormalMorning.State.RestoreRandomWords(new uint[] { 0u, 1u, 0u, 0x00400000u });
                    skipNormalMorning.BeginAction();
                    Need(skipNormalMorning.Plan.Grade(0) == 2 && skipNormalMorning.HasPendingScript,
                        "Expected deterministic grade 2 Skip morning class encounter.");
                    var normalMorningScript = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipNormalMorning.Token).Entry.script;
                    Need(normalMorningScript == prefix + "970" || normalMorningScript == prefix + "031" || normalMorningScript == prefix + "103",
                        "Winter-holiday Skip grade-2 morning class slot 0 for girl " + girl +
                        " fell back to non-heroine script: " + normalMorningScript);

                    var skipNormalNoon = new LovePlusSkipSession(baseline, now, resolver, () => now);
                    skipNormalNoon.State.RestoreRandomWords(new uint[] { 0u, 1u, 0u, 0x00680000u });
                    skipNormalNoon.BeginAction();
                    ExecuteSkipSchoolSlot(skipNormalNoon, calendar, 0,
                        LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipNormalNoon.Token));
                    skipNormalNoon.State.RestoreRandomWords(new uint[] { 0u, 1u, 0u, 0x00400000u });
                    skipNormalNoon.BeginAction();
                    Need(skipNormalNoon.Plan.Grade(1) == 2 && skipNormalNoon.HasPendingScript,
                        "Expected deterministic grade 2 Skip noon class encounter.");
                    var normalNoonScript = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipNormalNoon.Token).Entry.script;
                    Need(normalNoonScript == prefix + "970" || normalNoonScript == prefix + "031",
                        "Winter-holiday Skip grade-2 noon class slot 1 for girl " + girl +
                        " fell back to non-heroine script: " + normalNoonScript);
                }
                finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
            }
        }

        private static void VerifySkipAuditP1Regressions(string root)
        {
            var condPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
            var database = File.Exists(condPath)
                ? LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(condPath))
                : LovePlusFriendConditionDatabase.LoadFromResources();
            var sleepPath = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes");
            var resolver = new LovePlusLoverScheduleEventResolver(File.Exists(sleepPath)
                ? new LovePlusLoverSleepEventResolver(database, File.ReadAllBytes(sleepPath))
                : LovePlusLoverSleepEventResolver.LoadFromResources());

            // 1. [Skip-P1-1] 0x004cab24 / 0x004ca318 SkipMode Save daily settlement on exit (returnToTitle == true)
            var savePath = Path.Combine(Path.GetTempPath(), "loveplus-skip-save-exit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 10, 26, 8, 15, 0);
                var store = new LovePlusJsonSaveStore(savePath);
                var parent = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                parent.StartNewGame();
                parent.StoryMode.BeginOpening();
                parent.StoryMode.CompleteOpening();
                parent.Progression.FriendMode.Complete(0);
                parent.Progression.LoverMode.CompleteConfession(0, parent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
                parent.StoryMode.CompleteFriendMode();
                var host = new LovePlusStoryModeSession(parent.Progression, parent.ScenarioState, parent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host.InitializeLoverHome(observedTime: now);
                var baseline = parent.Save();
                baseline.progression.profile_confession_date = now.ToString("O");
                store.Save(parent.SlotName, baseline);
                Need(parent.TryLoad(), "Skip exit-save fixture failed to reload.");
                parent.ContinueStorySession(parent.ReviewStorySession(DateTimeOffset.UtcNow, friend: false));
                Need(store.Load(parent.SlotName).story_session_recovery?.Unfinished == true,
                    "Expected active story session recovery to start unfinished.");
                baseline = store.Load(parent.SlotName);
                var elapsed0 = parent.StoryMode.LoverCurrentDay.ElapsedDays;

                // Case A: CurrentSlot == 0 (no actions completed today) + returnToTitle: true -> 0x004cab24 skips 0x004d28bc.
                var skipZero = new LovePlusSkipSession(baseline, now, resolver, () => now);
                parent.BeginEvent("lover-skip");
                LovePlusPersistentSession zeroView = null;
                zeroView = parent.CreateSkipHomeView(skipZero, exit =>
                {
                    skipZero.AdoptHomeState(zeroView.Progression, zeroView.ScenarioState, zeroView.StoryMode);
                    zeroView.BindSkipHome(skipZero);
                    try
                    {
                        var saved = parent.SaveSkipBoundary(skipZero, baseline, returnToTitle: exit);
                        baseline = saved;
                        if (!exit) parent.BeginEvent("lover-skip");
                        return saved;
                    }
                    finally { zeroView.BindSkipHome(skipZero); }
                });
                zeroView.ScenarioState.WriteGlobal(44, 77);
                var zeroSaved = zeroView.SaveAndEndStorySession(() => zeroView.Save(returnToTitle: true));
                Need(skipZero.ReturnCompleted && zeroSaved.story_session_recovery?.Unfinished == false,
                    "Zero-slot Skip save-and-return did not mark the session exited.");
                var zeroReloaded = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(zeroReloaded.TryLoad(), "Zero-slot Skip save-and-return could not reload.");
                Need(zeroReloaded.StoryMode.LoverCurrentDay.ElapsedDays == elapsed0 &&
                    zeroReloaded.ScenarioState.ReadGlobal(44) == 77 &&
                    zeroReloaded.ScenarioState.ReadNativeValue(0x534b4950) == 0,
                    "Zero-slot Skip save-and-return unexpectedly ran 0x004d28bc daily settlement.");

                // Case B: CurrentSlot >= 1 -> in-place save keeps day open; returnToTitle: true settles 0x004d28bc atomically.
                Need(parent.TryLoad(), "Parent failed to reload zero-slot baseline.");
                parent.ContinueStorySession(parent.ReviewStorySession(DateTimeOffset.UtcNow, friend: false));
                Need(store.Load(parent.SlotName).story_session_recovery?.Unfinished == true,
                    "Expected reopened story session recovery to start unfinished.");
                baseline = store.Load(parent.SlotName);
                var skipPartial = new LovePlusSkipSession(baseline, now, resolver, () => now);
                // Force Bad grade (roll 0) on an action without a Bad-grade script or run VM if selected.
                var scan = LovePlusExternalContentScanner.Scan(ResolveExternalContentRoot(root));
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var bgPath = Path.Combine(root, "resource/animations/runtime/unity_backgrounds_v1.json");
                var backgrounds = LovePlusBackgroundDocument.FromJson(File.Exists(bgPath)
                    ? File.ReadAllText(bgPath)
                    : LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text);
                skipPartial.BeginAction();
                if (skipPartial.HasPendingScript)
                {
                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, skipPartial.Token);
                    var sink = new Presentation();
                    var background = new ResolvedBackground(backgrounds,
                        (byte)skipPartial.ActionClock.Month, (byte)skipPartial.ActionClock.Hour);
                    var commands = LovePlusNativeCommands.CreateDefault(sink, background: background,
                        sceneDataCatalog: route.Presentations);
                    var vm = new ScenarioRuntime(skipPartial.State, commands,
                        new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                    skipPartial.BindRuntime(commands, vm, _ => { }, _ => { });
                    Run(vm, vm.Start(route.ScenarioObject, checked((int)(skipPartial.Token & 0xffff))), false, sink);
                    skipPartial.CompleteOriginalScript();
                }
                Need(skipPartial.Plan.CurrentSlot == 1 && !skipPartial.ReturnCompleted,
                    "Expected one completed Skip slot before boundary save test.");
                Need(new LovePlusLoverStatisticsState(skipPartial.State).TryReadClockTotal(0x10, out var clockDaysBefore),
                    "Skip fixture lacked Lover clock total 0x10.");

                parent.BeginEvent("lover-skip");
                LovePlusPersistentSession partialView = null;
                partialView = parent.CreateSkipHomeView(skipPartial, exit =>
                {
                    skipPartial.AdoptHomeState(partialView.Progression, partialView.ScenarioState, partialView.StoryMode);
                    partialView.BindSkipHome(skipPartial);
                    try
                    {
                        var saved = parent.SaveSkipBoundary(skipPartial, baseline, returnToTitle: exit);
                        baseline = saved;
                        if (!exit) parent.BeginEvent("lover-skip");
                        return saved;
                    }
                    finally { partialView.BindSkipHome(skipPartial); }
                });

                // B1: In-place save (returnToTitle: false) does NOT settle day or retire Skip.
                partialView.Save(returnToTitle: false);
                Need(!skipPartial.ReturnCompleted && skipPartial.Plan.CurrentSlot == 1 &&
                    skipPartial.Story.LoverCurrentDay.ElapsedDays == elapsed0 &&
                    skipPartial.State.ReadNativeValue(0x534b4950) == 1,
                    "In-place Skip save settled the day or retired Skip prematurely.");
                var inPlaceReloaded = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(inPlaceReloaded.TryLoad() &&
                    inPlaceReloaded.StoryMode.LoverCurrentDay.ElapsedDays == elapsed0 &&
                    inPlaceReloaded.ScenarioState.ReadNativeValue(0x534b4950) == 0,
                    "In-place Skip save wrote settled day or leaked 0x534b4950.");

                // B2: Simulated disk write failure during returnToTitle: true rolls back Skip atomically.
                var slotFile = Path.Combine(savePath, "save01.json");
                var diskBeforeFailure = File.ReadAllText(slotFile);
                var blockerTmp = Path.Combine(savePath, "save01.tmp");
                Directory.CreateDirectory(blockerTmp);
                var blocked = false;
                try
                {
                    partialView.SaveAndEndStorySession(() => partialView.Save(returnToTitle: true));
                }
                catch (IOException) { blocked = true; }
                finally { if (Directory.Exists(blockerTmp)) Directory.Delete(blockerTmp, true); }
                Need(blocked && !skipPartial.ReturnCompleted && skipPartial.Plan.CurrentSlot == 1 &&
                    skipPartial.Story.LoverCurrentDay.ElapsedDays == elapsed0 &&
                    skipPartial.State.ReadNativeValue(0x534b4950) == 1 &&
                    File.ReadAllText(slotFile) == diskBeforeFailure,
                    "Failed Skip save-and-return left partial daily settlement or retired Skip.");

                // B3: Successful returnToTitle: true executes 0x004d28bc before serializing the save slot.
                var exitSaved = partialView.SaveAndEndStorySession(() => partialView.Save(returnToTitle: true));
                Need(skipPartial.ReturnCompleted &&
                    skipPartial.Story.LoverCurrentDay.ElapsedDays == elapsed0 + 1 &&
                    exitSaved.story_session_recovery?.Unfinished == false,
                    "Skip save-and-return did not complete 0x004d28bc daily settlement or clear unfinished session recovery.");
                var exitReloaded = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(exitReloaded.TryLoad(), "Settled Skip save-and-return failed to reload.");
                Need(exitReloaded.StoryMode.LoverCurrentDay.ElapsedDays == elapsed0 + 1 &&
                    exitReloaded.ScenarioState.ReadNativeValue(0x534b4950) == 0 &&
                    new LovePlusLoverStatisticsState(exitReloaded.ScenarioState).TryReadClockTotal(0x10, out var clockDaysAfter) &&
                    clockDaysAfter == clockDaysBefore + 1,
                    "Reloaded Skip save-and-return lost 0x004d28bc ElapsedDays or attendance settlement.");

                // 2. [Skip-P1-2] 0x003f1700 / 0x004c150c Skip ordinary-interrupt kiss PlayerStatistics & daily kiss bonus
                var kissBaseline = exitReloaded.Save();
                var skipKiss = new LovePlusSkipSession(kissBaseline, now, resolver, () => now);
                var activeCurrentBefore = skipKiss.Progression.PlayerActive.Current;
                var activeBonusBefore = skipKiss.Progression.PlayerActive.DailyBonus;
                var kissBg = Enumerable.Range(0, 20000).First(id => LovePlusMapBackgroundRules.MainMap((uint)id) == 201);
                const uint spot201Index = 6u; // ContactSpots[6] == 201
                var spotCountBefore = skipKiss.State.ReadNativeValue(LovePlusLoverStatisticsState.ContactKey + spot201Index);
                Need(LovePlusCallingNameKissCounters.TryRead(skipKiss.State, out var areaBefore, out var kindBefore),
                    "Expected CallingNameKissCounters owner in Skip kiss fixture.");
                var archiveBefore = new LovePlusLoverDateArchiveHistory(skipKiss.State).CountRecent(1, skipKiss.ActionClock, 1);

                var calendar = new LovePlusLoverCalendar(skipKiss.Story.Profile,
                    skipKiss.Progression.ProfileConfessionDate, skipKiss.Progression.LoverMode.GirlId);
                using (var interaction = new LovePlusLoverScheduledSkinshipSession(skipKiss.State, skipKiss.Progression,
                    scriptActive: null, skipKiss.ActionClock, calendar, () => kissBg, () => 0u, legacyReady: null))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(new Presentation());
                    var vm = new ScenarioRuntime(skipKiss.State, commands);
                    interaction.Bind(commands, vm);
                    interaction.Host.ConfigureRenewalPresentation(_ => { });
                    interaction.Host.Prepare();
                    var touchId = interaction.Host.RequestStage(LovePlusRenewalSkinshipStage.Touch);
                    interaction.Host.EnterProgress(touchId);
                    interaction.Host.RecordAcceptedInput(touchId);
                    interaction.Host.CompleteProgress(touchId, 2);
                    interaction.Control.SetKissEventKind(4);
                    var kissId = interaction.Host.RequestStage(LovePlusRenewalSkinshipStage.Kiss);
                    interaction.Host.EnterProgress(kissId);
                    interaction.Host.RecordKissStarted(kissId);
                    interaction.Host.RecordKissAttempts(kissId, 1);
                    interaction.Host.RecordKissChainResult(kissId, 1, 1, 1);
                }

                Need(skipKiss.State.ReadNativeValue(LovePlusLoverStatisticsState.ContactOccurredKey) == 1 &&
                    LovePlusLegacyKissPlayerState.TryRead(skipKiss.State, 1, out var legacyOccurred) && legacyOccurred == 1,
                    "Skip ordinary-interrupt kiss did not record LegacyKissPlayerState / ContactOccurredKey.");
                Need(skipKiss.State.ReadNativeValue(LovePlusLoverStatisticsState.ContactKey + spot201Index) == spotCountBefore + 1,
                    "Skip ordinary-interrupt kiss did not record TryRecordContactAtSpot.");
                Need(LovePlusCallingNameKissCounters.TryRead(skipKiss.State, out var areaAfter, out var kindAfter) &&
                    (areaAfter > areaBefore || kindAfter == kindBefore + 1),
                    "Skip ordinary-interrupt kiss did not increment CallingNameKissCounters.");
                Need(skipKiss.Progression.PlayerActive.Current == activeCurrentBefore &&
                    skipKiss.Progression.PlayerActive.DailyBonus == Math.Min(20, activeBonusBefore + 5) &&
                    (skipKiss.Progression.PlayerActive.DailyFlags & 1u) != 0,
                    "Skip ordinary-interrupt kiss failed to record PlayerActive daily kiss event or charged Current AP.");
                Need(new LovePlusLoverDateArchiveHistory(skipKiss.State).CountRecent(1, skipKiss.ActionClock, 1) == archiveBefore + 1,
                    "Skip ordinary-interrupt kiss did not append DateArchiveHistory.");

                // Gallery / Archive Replay (hasPlayerOwner: false, replay: true) must NOT mutate ScenarioState / PlayerStatistics.
                var replayState = ScenarioGameState.FromSnapshot(skipKiss.State.CaptureSnapshot());
                var replayBefore = JsonConvert.SerializeObject(replayState.CaptureSnapshot());
                LovePlusRenewalKissCompletion.Record(replayState, playerActive: null,
                    capturedBackground: kissBg, kind: 4, clock: skipKiss.ActionClock, replay: true, hasPlayerOwner: false);
                Need(JsonConvert.SerializeObject(replayState.CaptureSnapshot()) == replayBefore,
                    "Gallery/Replay kiss completion mutated ScenarioState or PlayerStatistics.");
            }
            finally
            {
                if (Directory.Exists(savePath)) Directory.Delete(savePath, true);
            }
        }

        private static void VerifyOwners(string root)
        {
            var gradeProofPath = Path.Combine(root, "tools/data/skip_previous_grades_native.json");
            if (File.Exists(gradeProofPath))
            {
                var gradeProof = JObject.Parse(File.ReadAllText(gradeProofPath));
                var gradeState = new ScenarioGameState();
                var gradeInput = new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(), new DateTime(2026,10,25));
                var gradeContext = new LovePlusLoverDreamConditionContext(gradeState, gradeInput);
                foreach (var row in gradeProof["rows"])
                {
                    gradeInput.PreviousActionOwner = row["grades"].Values<byte>().Concat(new byte[] {4})
                        .Select(grade => new LovePlusLoverSchedulePlanSlotSnapshot {grade=grade}).ToArray();
                    Need(gradeContext.Evaluate(206,(uint)row["argument"],0,(short)row["operand"]) == ((uint)row["result"] != 0),
                        "Original40628c previous-grade summary differs: " + row);
                }
            }
            var directoryPath = Path.Combine(root, "tools/data/skip_directory_native.json");
            if (File.Exists(directoryPath))
            {
                var directory = JObject.Parse(File.ReadAllText(directoryPath));
                foreach (var row in directory["rows"])
                    for (var slot = 0; slot < 4; slot++) Need(LovePlusSkipPlanState.Categories((byte)row["weekday"],slot)
                        .SequenceEqual(row["expected"][slot].Values<byte>()), "Original5494e4 Skip directory differs.");
            }
            var weatherPath = Path.Combine(root, "tools/data/skip_weather_native.json");
            if (File.Exists(weatherPath))
            {
                var weather = JObject.Parse(File.ReadAllText(weatherPath));
                foreach (var row in weather["rows"])
                {
                    var state = new ScenarioGameState(); LovePlusSkipWeather.Apply(state, DateTime.Parse((string)row["date"]), (uint)row["days"]);
                    Need(state.NativeWeather.weather == (uint)row["weather"] && state.NativeWeather.wind == (uint)row["wind"], "Original Skip weather differs: " + row);
                }
            }
            var workPath = Path.Combine(root, "tools/data/skip_work_native.json");
            if (File.Exists(workPath))
            {
                var work = JObject.Parse(File.ReadAllText(workPath));
                foreach (var row in work["rows"])
                {
                    var wallet=LovePlusLoverWallet.CreateNew(); wallet.work_count_2c=(byte)row["current"];
                    wallet.RecordSkipWork((byte)row["category"]);
                    Need(wallet.work_count_2c==(byte)row["after"][0] && wallet.work_previous_2d==(byte)row["after"][1], "Original359524 work counter differs.");
                }
            }
        }
        private static void Reject(Action action)
        { try { action(); } catch(InvalidOperationException) { return; } throw new InvalidOperationException("Skip accepted an invalid lifecycle transition."); }
        private static void Need(bool value,string detail) { if(!value) throw new InvalidOperationException(detail); }
    }
}
#endif
