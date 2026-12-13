using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class CameraPresentationCommandSmokeTest
    {
        private static int cases, checks;
        public sealed class CameraSink : IScenarioCameraSink, IScenarioCameraNativePresentation
        {
            public uint CurrentSelector { get; private set; } = unchecked((uint)-99);
            public int DirectChanges, OrdinaryChanges, Jumps;
            public LovePlusCameraJumpParameters LastJump;
            public void SetCamera(uint selector) { CurrentSelector = selector; OrdinaryChanges++; }
            public void SetCameraDirect(uint selector) { CurrentSelector = selector; DirectChanges++; }
            public void JumpCamera(LovePlusCameraJumpParameters parameters) { LastJump = parameters; Jumps++; }
            public void MoveCamera(uint selector, uint duration) => SetCamera(selector);
            public void PanCamera(uint delay) { }
            public void ShakeCamera() { }
        }
        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var bytes = File.ReadAllBytes("tools/data/camera_presentation_native.json");
            using (var sha = SHA256.Create()) Need(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() ==
                "44b7f7afcca5bb3ce65b99005057266f1777df5ed178e7d6e4a67c8077f32521", "Camera original fixture identity changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["schema"] == "loveplus-camera-presentation-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original camera evidence.");
            foreach (var row in proof["groups"]) VerifyGroup(row);
            foreach (var row in proof["jump"]) VerifyJump(row);
            foreach (var row in proof["jump_frames"]) VerifyJumpFrame(row);
            foreach (var row in proof["jump_delays"]) VerifyJumpDelay(row);
            foreach (var row in proof["festival"]) VerifyFestival(row);
            foreach (var row in proof["endless"]) VerifyEndless(row);
            foreach (var row in proof["axis_producers"]["rows"])
            {
                var studio = new LovePlusOrdinaryScenePresentationState();
                Need(studio.CurrentCharacterAxis == (int)row["constructor_axis"], "Original23178c C2 axis constructor differs.");
                if ((int)row["restore"] != 0) studio.ObserveCharacterAxis((uint)row["girl"]);
                Need(studio.CurrentCharacterAxis == (int)row["axis"], "Original1f48c8/230e24 raw axis observation differs.");
                cases++;
            }
            Need(cases == 1327, "Camera original differential matrix changed.");
            VerifyProcessAndLifetime(); VerifyFestivalTaskChain(); VerifyDelayClock(); VerifyNestedAndStage(); VerifySharedPhotography();
            Debug.Log("LOVEPLUS_CAMERA_PRESENTATION_COMMANDS_OK original_cases=" + cases + " checks=" + checks +
                " group/29/shared-RNG/direct-switch/593-native-sine/delay/defaults/9541037-same-owner/work/film/1110-no-infinite-film/nested-process/foreign-retired/legacy; controlled-components=1 natural-eligibility=0 UI-pixels=0 device=0");
        }
        public static void RunScheduledFirstUseFromCommandLine()
        {
            var initialChecks = checks;
            var clock = new DateTime(2026, 11, 14, 12, 0, 0);
            for (var girl = 0; girl < 3; girl++)
            foreach (var first in new[] { 1110, 1037 })
            {
                var state = CameraState(out _); var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14),
                    new DateTime(2012, 4, 9), girl);
                using (var owner = new LovePlusLoverScheduledSkinshipSession(state, progression, progression.PlayerActive,
                    clock, calendar, () => 483, () => 0, _ => true))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
                    owner.Bind(commands, vm);
                    LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
                    { ProcessOwner = owner.Process, CameraAxis = () => girl });
                    var prepared = 0;
                    owner.ConfigurePhotography(commands, progression.LoverMode.Inventory, new LovePlusScriptGlobalInputs(),
                        _ => { }, p => { prepared++; p.MarkPresentationReady(); }, _ => ScenarioCommandResult.Completed(),
                        () => { }, _ => ScenarioCommandResult.Completed(), () => { }, _ => { });
                    var photo = owner.Photography;
                    Need(!photo.HasSceneFilm && photo.Capacity == 0 && photo.Remaining == 0,
                        "Scheduled first-use fixture preinitialized film instead of exercising the actual guard.");
                    Need(Execute(vm, first == 1110 ? Call(1110, 1) : Call(1037)) == (first == 1110 ? 1u : 0u),
                        "Scheduled first photography command lost its original arity.");
                    var expectedFilm = first == 1110 ? 5 : 0;
                    Need(photo.HasSceneFilm && photo.Capacity == expectedFilm && photo.Remaining == expectedFilm &&
                        photo.ExitControlRestricted == (first == 1110), "Scheduled first command skipped its actual Home film owner.");
                    Execute(vm, Call(903, 180, (uint)girl));
                    Need(prepared == 1 && photo.IsReady && photo.Capacity == expectedFilm && photo.Remaining == expectedFilm &&
                        photo.ExitControlRestricted == (first == 1110), "Scheduled903 reset an established film/Return contract.");
                    photo.Finish(); Execute(vm, Call(907));
                }
            }
            Debug.Log("LOVEPLUS_CAMERA_SCHEDULED_FIRST_USE_OK cases=6 checks=" + (checks - initialChecks) +
                " actualScheduled.ConfigurePhotography/first1110-and1037/Home173d28/903-preserves-film-and-Return; normal9479031110-formal-order-already-valid=1 readiness-terminal-seam=1 natural-eligibility=0 device=0");
        }
        private static ScenarioRuntime Runtime(ScenarioGameState state, CameraSink sink, bool present = true, int? axis = null,
            object owner = null, Action validate = null)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null, camera: sink);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
            { ProcessPresent = present, ProcessOwner = owner ?? new object(), CameraAxis = () => axis, Validate = validate });
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs { ProcessPresent = present });
            return vm;
        }
        private static void VerifyGroup(JToken row)
        {
            var state = new ScenarioGameState(); state.ReseedRandom((uint)row["seed"]);
            var sink = new CameraSink(); var manager = (bool)row["manager"];
            var axis = row["axis"].Type == JTokenType.Null ? (int?)null : (int)row["axis"];
            var vm = Runtime(state, manager ? sink : null, (bool)row["process"], axis);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot().native_values);
            Need(state.CaptureRandomState().SequenceEqual(row["rng_before"].Values<uint>()), "Group shared RNG initial words differ.");
            Need(Execute(vm, Call(28, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "28 original arity differs.");
            Need(unchecked((short)sink.CurrentSelector) == (short)row["selector"], "28 actual selected camera differs: " + row);
            Need(state.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()), "28 changed shared RNG draw count/order.");
            Need(sink.OrdinaryChanges == 0, "28 invoked native26's ordinary background side effect.");
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot().native_values), "28 wrote a Generic group tuple.");
            if (row["query29"] != null) Need(Execute(vm, Call(29)) == (uint)row["query29"], "29 no longer observes actual global selector.");
            cases++;
        }
        private static void VerifyJump(JToken row)
        {
            var state = new ScenarioGameState(); var sink = new CameraSink();
            var vm = Runtime(state, (bool)row["manager"] ? sink : null, (bool)row["process"]);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(Execute(vm, Call(593, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "593 arity differs.");
            var expected = row["fields"]; var exists = expected.Type != JTokenType.Null;
            Need(sink.Jumps == (exists ? 1 : 0), "593 Process/global manager gate differs.");
            if (exists)
            {
                var effect = new LovePlusCameraJumpState(sink.LastJump, 0);
                Need(effect.DurationNanoseconds == (long)expected["duration_ns"] && effect.DelayNanoseconds == (long)expected["delay_ns"] &&
                    effect.PeriodNanoseconds == (long)expected["period_ns"] && effect.Amplitude == (byte)expected["amplitude"], "593 signed/default constructor fields differ: " + row);
            }
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "593 altered save fields/shared RNG."); cases++;
        }
        private static void VerifyJumpFrame(JToken row)
        {
            var effect = new LovePlusCameraJumpState(LovePlusCameraJumpParameters.Decode(row["args"].Values<uint>().ToArray()), 0);
            // Controlled component elapsed: original fixture explicitly clears delay before232994.
            Set(effect, "<DelayNanoseconds>k__BackingField", 0L);
            Need(effect.Update((long)row["elapsed_ns"]) == ((int)row["ended"] != 0), "593 original completion boundary differs.");
            Need(Math.Abs(5f + effect.LookAtOffsetCentimeters - (float)row["vector_104"][1]) < .00001f,
                "593 original float/table/truncated-ms displacement differs: " + row + " actual=" + effect.LookAtOffsetCentimeters);
            cases++;
        }
        private static void VerifyJumpDelay(JToken row)
        {
            var effect = new LovePlusCameraJumpState(LovePlusCameraJumpParameters.Decode(row["args"].Values<uint>().ToArray()), 0);
            var now = (long)row["elapsed_ns"];
            Need(effect.Update(now) == ((int)row["ended"] != 0) && effect.DelayNanoseconds == (long)row["delay_after"] &&
                (effect.StartedNanoseconds == now) == (bool)row["restarted"] && effect.LookAtOffsetCentimeters == 0,
                "593 original delayed first-update boundary differs.");
            cases++;
        }
        private static ScenarioGameState CameraState(out LovePlusLoverSharedStock stock)
        {
            var state = new ScenarioGameState(); LovePlusCameraWork.InitializeNewPlayer(state);
            LovePlusLoverSharedStock.InitializeNewPlayer(state); stock = new LovePlusLoverSharedStock(state, null);
            for (var item = 0; item < 18; item++) stock.Acquire(0, item, new DateTime(2026, 11, 14));
            return state;
        }
        private static void VerifyFestival(JToken row)
        {
            var state = CameraState(out var stock); var work = new LovePlusCameraWork(state);
            var selected = row["selected"].Values<int>().ToArray();
            for (var index = 0; index < 5; index++) work.ApplyOriginalSelection(index, selected[index]);
            var photo = new LovePlusPhotographySession(state, stock); var sink = new CameraSink(); var vm = Runtime(state, sink);
            if ((bool)row["existing"]) { photo.Create(); SetPhotoFilm(photo, 8, (int)row["remaining"]); }
            LovePlusCameraPresentationCommands.BindPhotography(vm, () => photo, () => { photo.Create(); return photo; });
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(Execute(vm, Call(954, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "954 arity differs.");
            CompareCamera(photo, row["during"]);
            Need(photo.FestivalThreeDimensional == ((int)row["during"]["three_dimensional"] != 0), "954 camera+5 bool differs.");
            Need(Execute(vm, Call(1037)) == (uint)row["restore_result"], "1037 arity differs.");
            CompareCamera(photo, row["after"]); Need(photo.IsCreated, "1037 destroyed the actual global camera.");
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Festival changed CameraWork, inventory or shared RNG."); cases++;
        }
        private static void CompareCamera(LovePlusPhotographySession photo, JToken row)
        {
            Need(photo.Capacity == (int)row["capacity"] && photo.Remaining == (int)row["remaining"], "Festival capacity/remaining differs.");
            Need(photo.CaptureNativeSettings().SequenceEqual(row["settings"].Values<int>()), "Festival Work-backed settings differ.");
            Need(photo.CaptureAvailableFilters().Select(x => x ? 1 : 0).SequenceEqual(row["filters"].Values<int>()), "Festival filter availability differs.");
            Need(photo.CaptureFilterItem + 1 == (int)row["selected_filter"], "Festival selected filter differs.");
        }
        private static void VerifyEndless(JToken row)
        {
            var state = CameraState(out var stock); var photo = new LovePlusPhotographySession(state, stock);
            if ((bool)row["camera"]) photo.Create(); SetPhotoFilm(photo, (int)row["capacity"], (int)row["remaining"]);
            var vm = Runtime(state, null, (bool)row["process"]);
            LovePlusCameraPresentationCommands.BindPhotography(vm, () => photo, null);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(Execute(vm, Call(1110, row["args"].Values<uint>().ToArray())) == (uint)row["result"], "1110 arity differs.");
            Need(new[] { photo.Capacity, photo.Remaining, photo.ExitControlRestricted ? 1 : 0 }.SequenceEqual(row["after"].Values<int>()), "1110 signed refill/Return byte differs.");
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "1110 wrote a save tuple/RNG."); cases++;
        }
        private static void VerifyProcessAndLifetime()
        {
            var state = CameraState(out var stock); var camera = new CameraSink(); var process = new LovePlusLoverScriptProcessState(1);
            var vm = Runtime(state, camera); vm.LoverScriptProcess = process;
            var alive = true;
            LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
            { ProcessOwner = process, CameraAxis = () => 2, Validate = () => { if (!alive) throw new ObjectDisposedException("fixture Process"); } });
            var photo = new LovePlusPhotographySession(state, stock); photo.InitializeSceneFilm(); SetPhotoFilm(photo, 8, 6);
            LovePlusCameraPresentationCommands.BindPhotography(vm, () => photo, () => { photo.Create(); return photo; },
                () => { if (!alive) throw new ObjectDisposedException("fixture camera"); });
            Execute(vm, Call(954, 0, 2)); Execute(vm, Call(1037, 77, 88));
            Need(photo.Remaining == 6 && photo.Capacity == 6, "Replay1 wrongly suppressed actual festival owner.");
            // A second VM on the same actual Process keeps Process+2a8; it
            // does not create another per-VM film backup or consume shared RNG.
            var second = Runtime(state, camera, owner: process); second.LoverScriptProcess = process;
            LovePlusCameraPresentationCommands.Bind(second, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = process, CameraAxis = () => 2 });
            LovePlusCameraPresentationCommands.BindPhotography(second, () => photo, null);
            SetPhotoFilm(photo, 1, 0); Execute(second, Call(1037)); Need(photo.Remaining == 6, "Film backup was VM-local rather than Process-local.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            ExpectFailure(vm, Call(1110, 1), "Replaced Process accessed old global photo binding.");
            vm.LoverScriptProcess = process; alive = false;
            ExpectFailure(vm, Call(28, 7), "Retired Process selected a new camera.");
            var missing = Runtime(new ScenarioGameState(), null);
            ExpectFailure(missing, Call(954, 0), "Unknown actual photograph factory was silently invented.");
            // 28 zero args avoids all owner reads, even after owner retirement.
            Need(Execute(vm, Call(28)) == 0, "28 zero arguments read an owner.");
            var foreignCommands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
            var bound = new ScenarioRuntime(state, foreignCommands); var foreign = new ScenarioRuntime(state, foreignCommands);
            photo.Configure(foreignCommands, _ => { }, _ => { }, _ => ScenarioCommandResult.Completed(), () => { },
                validate: context => { if (!ReferenceEquals(context.Runtime, bound)) throw new InvalidOperationException("foreign VM"); });
            LovePlusCameraPresentationCommands.Bind(bound, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = new object() });
            Execute(bound, Call(1110, 0)); ExpectFailure(foreign, Call(1110, 1), "Session registry admitted a foreign VM.");
        }
        private static void VerifyFestivalTaskChain()
        {
            var state = CameraState(out var stock); var photo = new LovePlusPhotographySession(state, stock);
            photo.BindPoseOwners(_ => 2, () => 0, null, false); photo.BindFeedbackPersonality(_ => 0);
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
            var closed = 0; photo.InitializeSceneFilm(); SetPhotoFilm(photo, 8, 6);
            LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = vm });
            photo.Configure(commands, _ => { }, p => p.MarkPresentationReady(), _ => ScenarioCommandResult.Completed(), () => closed++,
                resetBackgroundPositions: () => { }, validate: c => { if (!ReferenceEquals(c.Runtime, vm)) throw new InvalidOperationException(); });
            Execute(vm, Call(954, 0, 0)); Execute(vm, Call(903, 180, 0));
            Need(photo.IsReady && photo.Capacity == 1 && photo.Remaining == 1 && photo.FeedbackSettings[5] == 4, "Actual903 replaced festival film/feedback settings.");
            photo.ConfigureEventPhotographCommands(commands, _ => { }, _ => { });
            Execute(vm, Call(1108)); Execute(vm, Call(1110, 1));
            Need(photo.CaptureEventPhotograph(new byte[] { 1, 2, 3 }) && photo.Remaining == 0,
                "1110 failed to spend the one actual event frame.");
            var secondRejected = false;
            try { photo.CaptureEventPhotograph(new byte[] { 4, 5, 6 }); }
            catch (InvalidOperationException) { secondRejected = true; }
            Need(secondRejected && photo.Remaining == 0, "1110 turned one actual event photograph into infinite film.");
            photo.Finish(); Execute(vm, Call(907)); Execute(vm, Call(1037));
            Need(closed == 1 && photo.IsCreated && photo.Capacity == 6 && photo.Remaining == 6, "Actual907/1037 dropped shared camera or old film.");
        }
        private static void VerifyDelayClock()
        {
            var state = new LovePlusCameraJumpState(new LovePlusCameraJumpParameters(0, 2, 4000, 800), 10);
            var calls = 0; var times = new[] { 800000009L, 800000010L, 800000111L, 1050000111L };
            Need(!state.Update(() => times[calls++]) && calls == 1 && state.DelayNanoseconds != 0, "Jump fired before inclusive delay boundary.");
            Need(!state.Update(() => times[calls++]) && calls == 3 && state.StartedNanoseconds == times[2] && state.LookAtOffsetCentimeters == 0,
                "Original delay completion must read a second fresh timestamp and keep this frame unchanged.");
            Need(!state.Update(() => times[calls++]) && Math.Abs(state.LookAtOffsetCentimeters + 1.4142135f) < .00001f,
                "Jump delay start was not reset to the second clock read.");
        }
        private static void VerifyNestedAndStage()
        {
            const ulong childToken = 0x1403840000010000;
            var state = CameraState(out var stock); var photo = new LovePlusPhotographySession(state, stock);
            photo.InitializeSceneFilm(); SetPhotoFilm(photo, 8, 6);
            var camera = new CameraSink(); var commands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
            var constant = new ScenarioExpression { kind = "constant", value = 0 };
            ScenarioObjectIr Program(ScenarioOperation[] operations, bool child) => new ScenarioObjectIr
            {
                index = child ? 1 : 0,
                route = new ScenarioDispatchRoute { dispatch_route_high = 0x14038400, dispatch_route_low = child ? 0x10000u : 0 },
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = constant, condition_flag = constant },
                    terminator = new ScenarioTerminator { op = "return", value = constant } } }
            };
            var childProgram = Program(new[] { Call(954, 0, 1), Call(28, 7) }, true);
            commands.Register(65002, _ => ScenarioCommandResult.CallingScript(childToken));
            var vm = new ScenarioRuntime(state, commands, scriptResolver: new ScenarioScriptCatalog().Add(childProgram));
            LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = vm, CameraAxis = () => 1 });
            LovePlusCameraPresentationCommands.BindPhotography(vm, () => photo, () => photo);
            var starts = 0; vm.ExecutionStarted += (_, __, ___) => starts++;
            Need(vm.Start(Program(new[] { Call(65002), Call(1037) }, false)) == ScenarioRuntimeStatus.Completed && starts == 1 &&
                photo.Remaining == 6 && camera.DirectChanges == 2, "Actual nested CALL lost Process film backup/camera axis.");
            var date = new LovePlusLoverDateScriptState();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 14, 12, 0, 0), 12, 0);
            using (var stage = new LovePlusLoverDateStageContext(date, entry))
            {
                var process = new LovePlusLoverScriptProcessState(); stage.BindProcess(commands, process); stage.Bind(vm);
                LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = process, CameraAxis = () => 0 });
                Execute(vm, Call(28, 7)); stage.Dispose();
                ExpectFailure(vm, Call(28, 7), "A disposed Date stage still accessed the camera manager.");
            }
            var legacy = new ScenarioGameState(); var unknown = new LovePlusPhotographySession(legacy);
            var oldVm = Runtime(legacy, null);
            LovePlusCameraPresentationCommands.BindPhotography(oldVm, () => unknown, () => { unknown.Create(); return unknown; });
            var before = JsonConvert.SerializeObject(legacy.CaptureSnapshot());
            ExpectFailure(oldVm, Call(954, 0), "Festival guessed missing old-save CameraWork.");
            Need(!unknown.IsCreated && before == JsonConvert.SerializeObject(legacy.CaptureSnapshot()), "Unknown CameraWork acquired fabricated state.");
        }
        public static void SetPhotoFilm(LovePlusPhotographySession photo, int capacity, int remaining)
        {
            photo.GetType().GetProperty("Capacity").GetSetMethod(true).Invoke(photo, new object[] { capacity });
            photo.GetType().GetProperty("Remaining").GetSetMethod(true).Invoke(photo, new object[] { remaining });
        }
        private static void VerifySharedPhotography()
        {
            var state = CameraState(out var stock); var first = new LovePlusPhotographySession(state, stock);
            first.InitializeSceneFilm(); SetPhotoFilm(first, 8, 6); first.BeginFestival(false, 0); first.SetSpotPhotographEndless(true);
            var global = first.NativeGyroOwner;
            var otherState = CameraState(out var otherStock); var second = new LovePlusPhotographySession(otherState, otherStock);
            second.BindNativeGyroOwner(global);
            Need(second.IsCreated && second.Remaining == 1 && second.ExitControlRestricted && second.FeedbackSettings[5] == 4 &&
                second.CaptureAvailableFilters().All(x => x), "A new film Session lost actual global camera fields/existence.");
            new LovePlusCameraWork(state).ApplyOriginalSelection(2, 17); first.RestoreFestival(1);
            Need(second.CaptureFilterItem == 17, "A new Session lost the actual global current filter+14.");
            Need(second.BeginFestival(false, 1) == 1, "954 recreated rather than borrowed the existing global film.");
            second.RestoreFestival(6);
            Need(first.Remaining == 6 && first.Capacity == 6 && first.ExitControlRestricted && first.FeedbackSettings[5] == 0,
                "Borrower Work/film restoration did not publish to the same actual global camera.");
            var nextScene = new LovePlusPhotographySession(otherState, otherStock);
            nextScene.BindNativeGyroOwner(global); nextScene.InitializeSceneFilm();
            Need(nextScene.Remaining == 5 && first.Remaining == 5 && nextScene.ExitControlRestricted && nextScene.CaptureAvailableFilters().All(x => x),
                "173d68 film initialization reset unrelated global Return/filter fields.");
            var thirdState = CameraState(out var thirdStock); var placeholder = new LovePlusPhotographySession(thirdState, thirdStock);
            placeholder.InitializeSceneFilm(); placeholder.BindNativeGyroOwner(global);
            Need(placeholder.ExitControlRestricted && placeholder.Remaining == 5 && placeholder.CaptureAvailableFilters().All(x => x),
                "An initial local placeholder overwrote unwritten global Return/filter state.");
            placeholder.SetSpotPhotographEndless(false);
            Need(!first.ExitControlRestricted && !second.ExitControlRestricted, "1110 flag remained tied to one VM/Session.");
            placeholder.RetireNativeGyroOwner();
            Need(!first.IsCreated && !second.IsCreated, "A destroyed global camera stayed present for previous borrowers.");
            var fresh = new LovePlusPhotographySession(state, stock); fresh.Create();
            Need(fresh.IsCreated && !fresh.ExitControlRestricted && fresh.Capacity == 0 && fresh.Remaining == 0,
                "A new global camera inherited retired film/Return bytes.");
            var studio = new LovePlusOrdinaryScenePresentationState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
            LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
            { ProcessOwner = vm, CameraAxis = () => studio.CurrentCharacterAxis, PublishCameraAxis = studio.ObserveCharacterAxis });
            Need(studio.CurrentCharacterAxis == -1, "C2 constructor axis was invented from a renderer.");
            Execute(vm, Call(33, 2)); Execute(vm, Call(34)); Execute(vm, Call(33)); Execute(vm, Call(33, uint.MaxValue));
            Need(studio.CurrentCharacterAxis == 2, "Off/empty/invalid on cleared actual C2+74.");
        }
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
        private static void ExpectFailure(ScenarioRuntime vm, ScenarioOperation operation, string message)
        { try { Execute(vm, operation); } catch (InvalidOperationException) { checks++; return; } throw new InvalidOperationException(message); }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
