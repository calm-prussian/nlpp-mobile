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
        public static void RunAll(string root)
        {
            VerifyOwners(root);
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
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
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
                var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                    File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes"))));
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
                var scan = LovePlusExternalContentScanner.Scan(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ?? Path.Combine(root, "build/LovePlusContent/v1"));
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
                var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,
                    "resource/animations/runtime/unity_backgrounds_v1.json")));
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

        private static void VerifyOwners(string root)
        {
            var gradeProof = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_previous_grades_native.json")));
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
            var directory = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_directory_native.json")));
            foreach (var row in directory["rows"])
                for (var slot = 0; slot < 4; slot++) Need(LovePlusSkipPlanState.Categories((byte)row["weekday"],slot)
                    .SequenceEqual(row["expected"][slot].Values<byte>()), "Original5494e4 Skip directory differs.");
            var weather = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_weather_native.json")));
            foreach (var row in weather["rows"])
            {
                var state = new ScenarioGameState(); LovePlusSkipWeather.Apply(state, DateTime.Parse((string)row["date"]), (uint)row["days"]);
                Need(state.NativeWeather.weather == (uint)row["weather"] && state.NativeWeather.wind == (uint)row["wind"], "Original Skip weather differs: " + row);
            }
            var work = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/skip_work_native.json")));
            foreach (var row in work["rows"])
            {
                var wallet=LovePlusLoverWallet.CreateNew(); wallet.work_count_2c=(byte)row["current"];
                wallet.RecordSkipWork((byte)row["category"]);
                Need(wallet.work_count_2c==(byte)row["after"][0] && wallet.work_previous_2d==(byte)row["after"][1], "Original359524 work counter differs.");
            }
        }
        private static void Reject(Action action)
        { try { action(); } catch(InvalidOperationException) { return; } throw new InvalidOperationException("Skip accepted an invalid lifecycle transition."); }
        private static void Need(bool value,string detail) { if(!value) throw new InvalidOperationException(detail); }
    }
}
#endif
