using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        public static void RunNewYearRegressionsFromCommandLine()
        {
            RunNewYearSourcesFromCommandLine();
            for (var girl = 0; girl < 3; girl++)
            {
                CheckScheduledPhotography(girl, cancel: false);
                CheckScheduledPhotography(girl, cancel: true);
            }
            CheckScheduledPhotographyUnknownWork();
            SubMenuNormalizeSmokeTest.RunFromCommandLine();
            ScheduledFoodSmokeTest.RunFromCommandLine();
            CameraSmokeTest.RunFromCommandLine();
            LoverDeferredStateSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_NEW_YEAR_COMPONENTS_OK girls3 camera903-without947/readiness/capture/finish/cancel/stale-handler/private-source/unknown-work");
        }

        private static void CheckScheduledPhotographyUnknownWork()
        {
            var directory = Path.GetFullPath("build/lover-new-year-20261101/sources/girl-0");
            var source = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(source.TryLoad(), "Unknown-Work camera fixture did not load.");
            var keys = LovePlusCameraWork.PlayerOwnerKeys().ToArray();
            foreach (var missing in new[] { 0xc, 0x59, -1, -2, -3, -4 })
            {
                var snapshot = source.ScenarioState.CaptureSnapshot();
                snapshot.native_values = snapshot.native_values.Where(value => missing == -1
                    ? !keys.Contains(value.id) : missing < 0 || value.id != LovePlusCameraWork.KnownKey + 0x100u + (uint)missing).ToArray();
                var state = ScenarioGameState.FromSnapshot(snapshot);
                var clock = source.StoryMode.LoverCurrentDay.ObservedAt.Value;
                using (var scene = new LovePlusLoverScheduledSkinshipSession(state, source.Progression,
                    source.Progression.PlayerActive, clock, new LovePlusLoverCalendar(source.StoryMode.Profile,
                        source.Progression.ProfileConfessionDate, 0), () => 483, () => 0, _ => true))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var vm = new ScenarioRuntime(state, commands);
                    scene.Bind(commands, vm);
                    var prepared = 0;
                    var globals = new LovePlusScriptGlobalInputs();
                    if (missing == -2) globals.InvalidateStandbyPhotography();
                    if (missing == -3) globals.InvalidateDateOwner();
                    if (missing == -4) globals.ObserveDateCreated(new object());
                    scene.ConfigurePhotography(commands, source.Progression.LoverMode.Inventory, globals, _ => { }, _ => prepared++,
                        _ => throw new Exception("Unknown Work entered camera wait."), () => { },
                        _ => throw new Exception("Unknown Work entered readiness wait."), () => { }, _ => { });
                    var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(903));
                    Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()) && prepared == 0,
                        "Binding/zero-arity camera command fabricated old Work fields.");
                    if (missing == 0xc)
                    {
                        //Known unselected slot: the original descriptor never
                        //reads this value. Do not reject unrelated missing data.
                        LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(903, 60, 0));
                        Need(vm.Status == ScenarioRuntimeStatus.Completed && prepared == 1 &&
                            before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Camera required an unread unselected slot.");
                        continue;
                    }
                    try { LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(903, 60, 0)); }
                    catch (Exception) when (vm.Error is NotSupportedException) { }
                    Need(vm.Status == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException && prepared == 0 &&
                        before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Actual camera use did not preserve unknown Work atomically.");
                }
            }
        }

        private static void CheckScheduledPhotography(int girl, bool cancel)
        {
            var directory = Path.GetFullPath("build/lover-new-year-20261101/sources/girl-" + girl);
            var source = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(source.TryLoad(), "New-year photo source did not load.");
            var baseline = LovePlusSaveCodec.Capture(source.Progression, source.ScenarioState, source.Revision, storyMode: source.StoryMode);
            var original = Source(source);
            var clock = source.StoryMode.LoverCurrentDay.ObservedAt.Value;
            using (var activity = new LovePlusLoverDeferredEventSession(baseline,
                source.StoryMode.LoverDiary.FindArchivedDay(clock.AddDays(-1)), 0, clock, 0, 5, -1))
            using (var scene = new LovePlusLoverScheduledSkinshipSession(activity.State, activity.Progression,
                activity.Progression.PlayerActive, activity.Clock,
                new LovePlusLoverCalendar(activity.Profile, activity.Progression.ProfileConfessionDate, girl), () => 483, () => 0, _ => true))
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(activity.State, commands);
                scene.Bind(commands, vm); activity.ConfigureLiveCommands(commands, vm);
                var ready = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 949, "component-ready");
                var finish = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "component-finish");
                var prepared = 0; var closed = 0; var open = false;
                scene.ConfigurePhotography(commands, activity.Progression.LoverMode.Inventory, new LovePlusScriptGlobalInputs(), _ => { },
                    _ => { prepared++; open = true; }, _ => ScenarioCommandResult.Suspended(finish),
                    () => { if (open) closed++; open = false; }, _ => ScenarioCommandResult.Suspended(ready), () => { }, _ => { });
                activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                var script = new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] {
                        LoverDateScriptSmokeTest.Call(903, 60, (uint)girl), LoverDateScriptSmokeTest.Call(949),
                        LoverDateScriptSmokeTest.Call(950), LoverDateScriptSmokeTest.Call(907) },
                        state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
                Need(vm.Start(script) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, ready) && prepared == 1,
                    "Original903 without947 did not prepare its actual scene camera: " + vm.Error);
                var photo = scene.Photography;
                Need(photo.Capacity == 5 && photo.Remaining == 5 && !photo.IsReady, "Scene film/readiness was fabricated.");
                photo.MarkPresentationReady();
                Need(vm.Resume(ready) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, finish), "Real readiness did not enter950.");
                var album = Path.Combine("build/lover-new-year-20261101/component-photos", Guid.NewGuid().ToString("N"));
                var png = new byte[24]; Array.Copy(new byte[] { 137,80,78,71,13,10,26,10 }, png, 8);
                var before = new LovePlusCameraWork(activity.State).ReadOriginalField(0x34);
                photo.Capture(new LovePlusPhotoAlbum(album), png, clock, 1, 1);
                Need(new LovePlusCameraWork(activity.State).ReadOriginalField(0x34) == before + 1 && Source(source) == original,
                    "Private shutter wrote source state or lost its actual camera count.");
                if (cancel)
                {
                    scene.Dispose();
                    Need(vm.Status == ScenarioRuntimeStatus.Faulted && vm.Error is OperationCanceledException && closed == 1,
                        "Retired camera kept its waiting VM or presentation.");
                    var late = new ScenarioRuntime(activity.State, commands);
                    Need(late.Start(script) == ScenarioRuntimeStatus.Faulted && late.Error is ObjectDisposedException,
                        "A retired camera registry accepted a late request.");
                }
                else
                {
                    photo.Finish();
                    Need(vm.Resume(finish) == ScenarioRuntimeStatus.Completed && closed == 1, "Camera cleanup did not END.");
                    activity.Complete(vm);
                    Need(new LovePlusCameraWork(activity.State).ReadOriginalField(0x34) == before + 1,
                        "Historical merge discarded the completed camera write.");
                }
                Need(Source(source) == original, "Unpublished/cancelled camera changed source roots.");
            }
        }

        public static void RunNewYearSourcesFromCommandLine()
        {
            var root = Path.GetFullPath("build/lover-new-year-20261101/sources");
            for (var girl = 0; girl < 3; girl++)
            {
                var directory = Path.Combine(root, "girl-" + girl);
                Generate(directory, girl, sourceClock: new DateTime(2027, 1, 1, 9, 0, 0));
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
                Need(session.TryLoad(), "New-year pending source did not reload.");
                var snapshot = session.StoryMode.LoverDiary.FindArchivedDay(new DateTime(2027, 1, 1));
                var day = LovePlusLoverDiaryDay.Restore(snapshot);
                Need(day != null && day.TryGetArchiveOwners(out _, out _, out _), "New-year original daily archive is unavailable.");
                day.TryGetArchiveOwners(out var summaries, out var archive, out var indices);
                var selected = summaries.Get(0);
                var expected = new[] { 0x14007605dd000002UL, 0x0b007605dd000002UL, 0x01007605dd000002UL }[girl];
                Need(day.Slot(0).category == 29 && selected.subtype == 9 &&
                    archive.CaptureSnapshot().events[selected.root.Value].token == expected,
                    "Actual New-year calendar/refine did not produce its original fixed morning event.");
                var rows = indices.Select(index => {
                    var entry = summaries.Get(index);
                    return new { index, entry.subtype, entry.flags, entry.clock,
                        token = archive.CaptureSnapshot().events[entry.root.Value].token.ToString("x16") };
                }).ToArray();
                File.WriteAllText(Path.Combine(directory, "actual-entries.json"), JsonConvert.SerializeObject(rows, Formatting.Indented));
                var receipt = Path.Combine(directory, "receipt.json");
                var document = JObject.Parse(File.ReadAllText(receipt));
                document["newYear"] = true;
                document["scope"] = "Explicit post-guide relationship fixture on2027-01-01; actual original fixed calendar/refine morning, confirmed plan, offline settlement and formal reload. No selected token, qualification or completion injection; not from-zero confession/tutorial or device proof.";
                File.WriteAllText(receipt, document.ToString(Formatting.Indented));
                Debug.Log("LOVEPLUS_NEW_YEAR_SOURCE girl=" + girl + " actual=" + JsonConvert.SerializeObject(rows));
            }
        }
    }
}
