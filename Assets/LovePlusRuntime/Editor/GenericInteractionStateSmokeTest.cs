using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class GenericInteractionStateSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_GENERIC_INTERACTION_STATE_PASS checks=" + Verify());

        public static int Verify()
        {
            var checks = 0;
            var state = new ScenarioGameState(); state.WriteNativeValue(1094, 99); state.WriteNativeValue(231, 99);
            var snapshot = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var gyro = new Gyro(); var sink = new Sink();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusReviewedInteractionCommands.ConfigureDefault(commands, sink, gyro);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            foreach (var arity in new[] { 0, 1, 3 })
            {
                var args = arity == 0 ? Array.Empty<uint>() : arity == 1 ? new uint[] { 17 } : new uint[] { 17, 19, 23 };
                foreach (var id in new[] { 234, 262, 864, 865, 1141, 1142 })
                { Need(Execute(vm, Call(id, args)) == arity, "Absent owner did not retain arity: " + id); checks++; }
                foreach (var id in new[] { 223, 231, 237 })
                { Need(Execute(vm, Call(id, args)) == 0, "Absent owner did not return zero: " + id); checks++; }
            }
            foreach (var situation in new uint[] { 0, 1, 2, 3, uint.MaxValue })
            {
                var process = new LovePlusLoverScriptProcessState(); process.SetSituation(situation); vm.LoverScriptProcess = process;
                process.Configure(commands);
                Need(Execute(vm, Call(231, 17)) == (situation == 1 ? 1u : 0u), "231 did not read Process+288."); checks++;
            }
            Need(Execute(vm, Call(1094)) == 0 && Execute(vm, Call(1095, 17, 19)) == 1 &&
                Execute(vm, Call(1094)) == 1 && Execute(vm, Call(1096, 17)) == 0 && Execute(vm, Call(1094)) == 0 &&
                gyro.Starts == 1 && gyro.Stops == 1, "Input commands did not reach the explicit sensor fixture."); checks++;
            Execute(vm, Call(1075, 256)); Need(sink.Visible == 1, "1075 truncated before the nonzero test."); checks++;
            Execute(vm, Call(1075, 0)); Need(sink.Visible == 0, "1075 failed to hide."); checks++;
            Need(snapshot == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Interaction commands wrote generic native state."); checks++;

            var progress = new LovePlusProgressionState();
            progress.LoverMode.CompleteConfession(0, progress.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 11, 11, LovePlusOriginalCalendarDateSeed.Id));
            using (var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 0, _ => { }))
            {
                vm.LoverSkinshipHost = host;
                var changes = new List<bool>(); host.NativeFeedbackVisibilityChanged += changes.Add;
                Need(Execute(vm, Call(1141)) == 1 && host.NativeFeedbackVisible == true &&
                    Execute(vm, Call(1142, 17, 19)) == 1 && host.NativeFeedbackVisible == false &&
                    changes.Count == 2 && changes[0] && !changes[1], "Feedback commands did not own the actual feedback lifecycle."); checks++;
            }

            using (var control = new LovePlusLoverSkinshipControlOwner(progress.LoverMode, null, _ => { }))
            using (var resources = new LovePlusLegacySkinshipResources(new ResourceHost()))
            using (var legacy = new LovePlusLegacySkinshipSession(progress.LoverMode, resources,
                control.LegacyPoints, new LegacyHost(), n => 0, () => false, () => 0, (_, __) => { },
                reaction: control.OrdinaryReaction))
            {
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(0, control);
                legacy.Configure(commands, vm);
                legacy.State.LastTouchPosition = -128; legacy.State.SkinshipSituation = -1;
                legacy.State.SkinshipPhase=6;
                var retired=new List<int>();
                legacy.State.NaughtyTasks.BindFirst(new RetireAction(()=>retired.Add(1)));
                legacy.State.NaughtyTasks.BindSecond(new RetireAction(()=>retired.Add(2)));
                var process = vm.LoverScriptProcess;
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                Need(Execute(vm, Call(864, 7, 11)) == 2 && retired.Count == 0,
                    "864 must ignore legacy presentation tasks when the executing Process has no manager."); checks++;
                vm.LoverScriptProcess = process;
                Need(Execute(vm, Call(234)) == 0xffffff80 && Execute(vm, Call(237)) == uint.MaxValue &&
                    Execute(vm, Call(262)) == uint.MaxValue && Execute(vm, Call(864, 7, 11)) == 1,
                    "Legacy query signedness/finish/cleanup differs from the real child fields."); checks++;
                Need(retired.Count==2 && retired[0]==1 && retired[1]==2 && legacy.State.SkinshipPhase==6 &&
                    legacy.State.LastTouchPosition==-128 && Execute(vm,Call(864))==1 && retired.Count==2,
                    "864 retired D5/D6 or changed child query fields instead of only D3/D4.");checks++;
            }
            checks += VerifyMessageVisibilityLifetime();
            checks += VerifyNativeGyroSequences();
            checks += VerifyInteractionControllerProducers();
            checks += VerifyLegacyControlQueries();
            checks += VerifyFormalGyroCalls();
            checks += VerifyGyroAcrossStageVms();
            return checks;
        }

        private static int VerifyInteractionControllerProducers()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/interaction_state_native.json"))["controller"];
            var checks=0;
            foreach(var row in proof["input_modes"])
            {
                var bounds=new List<ushort>();
                var result=LovePlusLegacyOrdinaryInput.SelectInputMode((byte)row["region"],(uint)row["person_eyes"],
                    (bool)row["map_eye_override"],bound=>{bounds.Add(bound);return(uint)row["draw"];});
                Need(result==(byte)row["input_mode"] && bounds.Count==1 && bounds[0]==100,
                    "5602b4 mode/strict threshold/RNG differs.");checks++;
            }
            foreach(var row in proof["flows"])
            {
                var state=new ScenarioGameState();
                var commands=LovePlusNativeCommands.CreateDefault(null);
                var vm=new ScenarioRuntime(state,commands);
                var progress=new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(0,progress.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026,11,11,LovePlusOriginalCalendarDateSeed.Id));
                var control=new LovePlusLoverSkinshipControlOwner(progress.LoverMode,null,_=>{});
                using(var resources=new LovePlusLegacySkinshipResources(new ResourceHost()))
                using(var legacy=new LovePlusLegacySkinshipSession(progress.LoverMode,resources,control.LegacyPoints,
                    new LegacyHost{ModelPresent=(bool)row["model_present"]},_=>0,()=>false,()=>0,(_,__)=>{},reaction:control.OrdinaryReaction))
                {
                    legacy.Configure(commands,vm);
                    control.EnableInterrupt((bool)row["blocked"]);
                    var input=new LovePlusLegacyOrdinaryInput();
                    for(var index=0;index<3;index++)
                    {
                        var original=row["steps"][index];
                        if(index!=0)
                        {
                            Need(input.Tap((int)row["region"],0,0,out var request),"Controller fixture tap rejected.");
                            control.TryEnterOrdinaryInput(input,request.Region,(uint)row["person_eyes"],_ => (uint)row["draw"]);
                        }
                        Need(Execute(vm,Call(223))==(uint)original["start_mode"] &&
                            control.OrdinaryReaction.Mode==(byte)original["mode"] && control.InputMode==(byte)original["input_mode"] &&
                            control.OrdinaryReaction.InputEntryResult==(byte)original["input_state"][0] &&
                            control.OrdinaryReaction.InputPreviousMode==(byte)original["input_state"][1] &&
                            control.OrdinaryReaction.InputEntryCountdown==(byte)original["input_state"][2],
                            "223 did not read its original idle/accepted-entry producer.");checks++;
                    }
                }
            }
            foreach(var row in proof["motions"])
            {
                var progress=new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(0,progress.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026,11,11,LovePlusOriginalCalendarDateSeed.Id));
                using(var resources=new LovePlusLegacySkinshipResources(new ResourceHost()))
                using(var legacy=new LovePlusLegacySkinshipSession(progress.LoverMode,resources,new LovePlusLegacySkinshipPoints(),
                    new LegacyHost{ModelPresent=(bool)row["model_present"]},_=>0,()=>false,()=>0,(_,__)=>{}))
                {
                    legacy.State.Mode=(byte)row["mode"];
                    legacy.State.ApplyNativeReactionMotion((byte)row["kind"]);
                    Need(legacy.State.StartMode==(byte)row["start_mode"],"57d4ac motion reaction did not publish the original223 mode.");checks++;
                }
            }
            return checks;
        }

        private static int VerifyLegacyControlQueries()
        {
            var game = new ScenarioGameState();
            game.WriteNativeValue(unchecked(0xA5000000u + 223u * 65537u), 87);
            var originalSave = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(Execute(vm, Call(223, 17, 19, 23)) == 0 && Execute(vm, Call(865, 17, 19, 23)) == 3,
                "Missing interaction manager did not preserve the native query defaults.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: new ManagerWithoutLegacyChild());
            Need(Execute(vm, Call(223, 17, 19, 23)) == 0 && Execute(vm, Call(865, 17, 19, 23)) == 0,
                "An interaction manager with no legacy child must return zero.");

            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 11, 11, LovePlusOriginalCalendarDateSeed.Id));
            using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
            var process = new LovePlusLoverScriptProcessState(interaction: control);
            vm.LoverScriptProcess = process;
            process.SetSituation(2);
            process.Configure(commands);
            var date = new LovePlusLoverDateScriptState();
            date.SetPart(12);
            date.SetSelectedSkills(new[] { 19, -1, -1 });
            vm.BindScriptClock(new DateTime(2026, 11, 19));
            LovePlusSpotMoodCommands.BindApp(vm, null, () => -1, () => true, () => date);
            var child = control.OrdinaryReaction;
            var host = new LegacyHost { ModelPresent = true };
            using var resources = new LovePlusLegacySkinshipResources(new ResourceHost());
            using var legacy = new LovePlusLegacySkinshipSession(progression.LoverMode, resources, control.LegacyPoints,
                host, _ => 0, () => false, () => 0, (_, __) => { }, reaction: child);
            child.ApplyNativeReactionMotion(22);
            child.FirstControllerState = 255;
            child.SecondControllerState = 128;
            var checks = 2;
            foreach (var (mode, expected) in new (byte, uint)[] { (0, 0), (1, 255), (2, 128), (3, 0), (4, 0), (255, 0) })
            {
                child.Mode = mode;
                Need(Execute(vm, Call(223, 17)) == 11 && Execute(vm, Call(865, 17)) == expected,
                    "The default legacy getters read the wrong unsigned fields for input mode " + mode);
                checks++;
            }

            legacy.Configure(commands, vm);
            foreach (var (model, special) in new[] { (false, false), (true, true), (true, false) })
            {
                host.ModelPresent = model;
                Need(Execute(vm, Call(523, 1)) == 1, "The VM did not start the actual ordinary input control.");
                Need(control.TryEnterOrdinaryInput(new LovePlusLegacyOrdinaryInput(), 1, 0, _ => 0),
                    "The ordinary control did not select mode 2.");
                Need(!control.TryEnterOrdinaryInput(new LovePlusLegacyOrdinaryInput(mode: 2, previousMode: 4, countdown: 5),
                    1, 0, _ => 0), "An already active input incorrectly entered again.");
                child.Level14 = 8;
                child.ApplyCommands(new byte[] { 0x20, 0, 0, 0, 0, 0 }, () => 0, _ => { });
                Need(Execute(vm, Call(865)) == 0x24, "The bound 865 did not observe a real reaction state update.");
                if (special)
                    process.InitializeInterrupt(scriptProhibited: true, scriptCallDepth: 0, specialExit: true);
                else
                    Need(Execute(vm, Call(523, 0)) == 1, "The VM did not run the actual ordinary exit.");
                var reset = model && !special;
                Need(Execute(vm, Call(223)) == (reset ? 1u : 8u) && Execute(vm, Call(865)) == (reset ? 0u : 0x24u) &&
                    child.InputPreviousMode == (reset ? 2 : 4) && child.InputEntryCountdown == (reset ? 0 : 5) &&
                    child.Level14 == (reset ? 0 : 8) && child.InputEntryResult == 0,
                    "The ordinary exit did not preserve the native model/special-exit boundary.");
                checks += 5;
            }
            Need(originalSave == JsonConvert.SerializeObject(game.CaptureSnapshot()),
                "The legacy getters or ordinary exit wrote persistent player state.");
            return checks + 1;
        }

        private static int VerifyFormalGyroCalls()
        {
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(Path.Combine("build", "LovePlusContent", "v1"),
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var root = new GameObject("Formal gyro command shell");
            var input = UnityScenarioGyroInputSource.NativeState;
            var state = new ScenarioGameState();
            var camera = new LovePlusPhotographySession(state);
            try
            {
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                sink.NativeGyroPresentationOwner = _ => camera;
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                camera.ConfigureStoryCameraCommands(commands, _ => { });
                camera.BindGlobalCameraOwner(UnityScenarioGyroInputSource.AcquireCameraUiOwner);
                camera.AdvanceNativeGyroIdle();
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var totals = new int[3];
                foreach (var heroine in new[] { "a", "k", "t" })
                foreach (var number in new[] { 912, 913 })
                {
                    var entry = catalog.RequireEntry("script/" + heroine + number);
                    var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry, 0, 0);
                    foreach (var obj in loaded.Document.objects)
                    {
                        var sites = obj.blocks.SelectMany(block => block.operations).Where(operation =>
                            operation.op == "call_native" && operation.function_id is >= 1094 and <= 1096);
                        var actual = new int[3];
                        foreach (var site in sites)
                        {
                            Need(site.argument_count == 0, "Formal gyro call must have no arguments.");
                            var index = site.function_id - 1094;
                            actual[index]++;
                            if (index == 0)
                            {
                                foreach (var enabled in new[] { false, true })
                                {
                                    input.SetEnabled(enabled);
                                    Need(Execute(runtime, site) == (enabled ? 1u : 0u) && input.Enabled == enabled,
                                        "Formal gyro query changed or misread the standby request.");
                                }
                            }
                            else
                            {
                                input.SetEnabled(index == 2);
                                Need(Execute(runtime, site) == (index == 1 ? 1u : 0u) &&
                                    input.Enabled == (index == 1) && input.Depth == (index == 1 ? 1 : 0),
                                    "Formal gyro toggle changed the wrong channel or returned the wrong value.");
                            }
                            totals[index]++;
                        }
                        var expected = number == 912 && obj.index is >= 16 and <= 18 ? new[] { 6, 5, 5 } :
                            number == 913 && obj.index is >= 20 and <= 22 ? new[] { 1, 1, 1 } : new[] { 0, 0, 0 };
                        Need(actual.SequenceEqual(expected), entry.sceneId + " has an unexpected gyro caller object.");
                    }
                }
                Need(totals.SequenceEqual(new[] { 63, 54, 54 }), "Formal gyro usage totals differ.");
                input.SetEnabled(false);
                return totals.Sum();
            }
            finally
            {
                camera.RetireNativeGyroOwner();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static int VerifyGyroAcrossStageVms()
        {
            var root=new GameObject("gyro shared CameraUI fixture");
            var input=UnityScenarioGyroInputSource.NativeState;
            try
            {
                input.ObservePresentation(null,null);
                var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);
                var commands=LovePlusNativeCommands.CreateDefault(null);
                var sink=root.AddComponent<UnityScenarioPresentationSink>();
                var camera=new LovePlusPhotographySession(state);
                camera.ConfigureStoryCameraCommands(commands,_=>{});
                Need(camera.NativeGyroMode==0,"Formal CameraUI producer did not use174824 mode0.");
                camera.AdvanceNativeGyroIdle();Need(camera.NativeGyroMode==1,"Actual standby tick did not produce mode1.");
                sink.NativeGyroPresentationOwner=_=>camera;
                LovePlusReviewedInteractionCommands.ConfigureDefault(commands,sink);
                var previous=new ScenarioRuntime(state,commands);
                Need(Execute(previous,Call(1095))==1&&input.FirstRequest==1&&input.Depth==1,
                    "First stage did not produce the CameraUI request.");
                camera.OpenStoryView(0);camera.MarkPresentationReady();
                Need(camera.NativeGyroMode == 3 && input.PresentationMode == 3 && input.Depth == 0 &&
                    Execute(new ScenarioRuntime(state,commands),Call(1094)) == 0,
                    "Real viewfinder entry must switch request banks before the next script command.");
                camera.CloseStoryView();
                var current=new ScenarioRuntime(state,commands);
                Need(camera.NativeGyroMode == 1 && input.PresentationMode == 1 && input.Depth == 1 &&
                    Execute(current,Call(1094)) == 1 && input.FirstRequest == 1,
                    "Real viewfinder close must reapply the existing request before the next script command.");
                var next=new ScenarioRuntime(state,commands);
                IScenarioGyroInputSource stale=null;
                next.NativeCommandExecuted+=(_,__)=>stale=sink.GetGyroInputSource(next);
                Need(Execute(next,Call(1096))==0&&input.FirstRequest==0&&input.Depth==0,
                    "A new stage could not stop the same CameraUI request.");
                var newer=new ScenarioRuntime(state,commands);
                Execute(newer,Call(1095));
                var refused=false;try{stale.SetEnabled(false);}catch(InvalidOperationException){refused=true;}
                Need(refused&&input.FirstRequest==1,"An expired VM callback stopped the new request.");
                var previousCamera=camera;
                var sharedOwner=camera.NativeGyroOwner;
                var borrowed=new LovePlusPhotographySession(state);
                borrowed.ConfigureStoryCameraCommands(commands,_=>{});borrowed.BindNativeGyroOwner(camera.NativeGyroOwner);camera=borrowed;
                Need(Execute(new ScenarioRuntime(state,commands),Call(1094))==1&&input.Depth==1,
                    "A new film/Process session reset the borrowed global CameraUI request.");
                previousCamera.RetireNativeGyroOwner();
                Need(!sharedOwner.IsDestroyed&&input.FirstRequest==1,
                    "A retired old borrower destroyed the global CameraUI now borrowed by a new scene.");
                Need(Execute(new ScenarioRuntime(state,commands),Call(1096))==0&&input.Depth==0,
                    "A different Process session could not stop the shared CameraUI request.");
                Execute(new ScenarioRuntime(state,commands),Call(1095));
                camera.RetireNativeGyroOwner();
                Need(sharedOwner.IsDestroyed && input.PresentationMode == null && input.FirstRequest == 0 &&
                    input.Depth == 1 && input.ChannelEnabled(0) &&
                    Execute(new ScenarioRuntime(state, commands), Call(1094)) == 1,
                    "1741cc must drop the destroyed CameraUI's requests and preserve the global input channel.");
                Need(Execute(new ScenarioRuntime(state, commands), Call(1096)) == 0 &&
                    !input.ChannelEnabled(0) && input.Depth == 1,
                    "Without CameraUI, gyroOff must clear channels while preserving the InputManager's depth.");
                var replacement=new LovePlusPhotographySession(state);
                replacement.ConfigureStoryCameraCommands(commands,_=>{});replacement.AdvanceNativeGyroIdle();camera=replacement;
                Need(Execute(new ScenarioRuntime(state,commands),Call(1094))==0&&input.Depth==1,
                    "Creating CameraUI must reset its requests while preserving the InputManager's depth.");
                var sharedAgain=new LovePlusNativeCameraUiInputOwner();
                var firstBorrower=new LovePlusPhotographySession(state);var secondBorrower=new LovePlusPhotographySession(state);
                firstBorrower.BindNativeGyroOwner(sharedAgain);secondBorrower.BindNativeGyroOwner(sharedAgain);
                firstBorrower.BindNativeGyroOwner(sharedAgain);secondBorrower.RetireNativeGyroOwner();
                Need(!sharedAgain.IsDestroyed,"A/B/A borrowing let old B destroy current A's CameraUI.");
                firstBorrower.RetireNativeGyroOwner();Need(sharedAgain.IsDestroyed,"Current A did not retire its reborrowed CameraUI.");
                return 15;
            }
            finally
            {
                input.ObservePresentation(null, null);
                // End this isolated editor fixture's own hardware lease. Native
                // CameraUI destruction deliberately leaves application input alive.
                var fixture = new object();
                input.ForScope(fixture).SetEnabled(true);
                input.ReleaseScope(fixture);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static int VerifyNativeGyroSequences()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/interaction_state_native.json"));
            var checks=0;
            foreach(var sequence in document["gyro_sequences"])
            {
                var state = new LovePlusNativeGyroInputState((bool)sequence["input_present"] ? new Gyro() : null,
                    () => Quaternion.identity);
                foreach(var step in sequence["steps"])
                {
                    state.SetPresentationMode((byte)step["mode"]);
                    var native=(int)step["native"];
                    uint result;
                    if(native==1094)result=state.Enabled?1u:0u;
                    else {state.SetEnabled(native==1095);result=native==1095?1u:0u;}
                    Need(result==(uint)step["result"] && state.FirstRequest==(byte)step["requests"][0] &&
                        state.SecondRequest==(byte)step["requests"][1] && state.Depth==(byte)step["depth"] &&
                        state.ChannelEnabled(0)==((byte)step["channels"][0]!=0) && state.ChannelEnabled(1)==((byte)step["channels"][1]!=0),
                        "Original gyro request banks/channels/depth differ.");checks++;
                }
            }
            foreach(var row in document["gyro_transitions"])
            {
                var present=(bool)row["input_present"];
                var first=(byte)row["requests"][0];var second=(byte)row["requests"][1];
                if(present&&(int)row["initial_depth"]!=first+second)continue;
                var original=new LovePlusNativeGyroInputState(present?new Gyro():null,()=>Quaternion.identity);
                if(first!=0){original.SetPresentationMode(1);original.SetEnabled(true);}
                if(second!=0){original.SetPresentationMode(3);original.SetEnabled(true);}
                original.SetPresentationMode((byte)row["before"]);
                original.TransitionPresentationMode((byte)row["after"]);
                Need(original.Depth==(byte)row["depth"] && original.ChannelEnabled(0)==((byte)row["channels"][0]!=0) &&
                    original.ChannelEnabled(1)==((byte)row["channels"][1]!=0) &&
                    original.CameraControlEnabled==((byte)row["control"]!=0) && original.ViewInputActive==((byte)row["view_input"]!=0) &&
                    original.PresentationRefreshRequested==((byte)row["ui_changed"]!=0),
                    "170e94 camera-mode transition changed request depth/control incorrectly: "+row.ToString(Formatting.None)+
                    " actual depth="+original.Depth+" channels="+original.ChannelEnabled(0)+","+original.ChannelEnabled(1)+
                    " control="+original.CameraControlEnabled+" view="+original.ViewInputActive+" refresh="+original.PresentationRefreshRequested);checks++;
            }
            var pose=Quaternion.Euler(0,10,0);var input=new LovePlusNativeGyroInputState(new Gyro(),()=>pose);
            var oldOwner=new object();var newOwner=new object();
            input.ForScope(oldOwner).SetEnabled(true);Need(input.TryReadDelta(out var initial)&&Quaternion.Angle(initial,Quaternion.identity)<.001f,"Gyro did not calibrate its actual first sample.");
            pose=Quaternion.Euler(0,30,0);Need(input.TryReadDelta(out var delta)&&Quaternion.Angle(delta,Quaternion.Euler(0,20,0))<.001f,"Gyro did not consume the sampled orientation delta.");
            input.ForScope(newOwner).SetEnabled(true);input.ReleaseScope(oldOwner);Need(input.Enabled,"Old gyro owner stopped the new input.");
            input.ReleaseScope(newOwner);Need(!input.Enabled,"Current gyro owner did not retire.");
            var enabled=false;var leases=new LovePlusGyroHardwareLeases(()=>enabled,value=>enabled=value);
            var old=leases.Acquire();var current=leases.Acquire();old.Dispose();old.Dispose();
            Need(enabled,"A retired physical gyro owner disabled the current owner.");
            current.Dispose();Need(!enabled,"Last gyro owner did not restore the original hardware flag.");
            enabled=true;leases.Acquire().Dispose();Need(enabled,"Gyro lease lost an already-enabled hardware state.");

            var cameraUi = new object();
            input.ObservePresentation(cameraUi, 1);
            pose = Quaternion.Euler(0, 10, 0);
            input.SetEnabled(true);
            pose = Quaternion.Euler(0, 30, 0);
            input.RetirePresentation(cameraUi);
            var hasPreserved = input.TryReadDelta(out var preserved);
            Need(input.FirstRequest == 0 && input.Depth == 1 && input.Enabled &&
                hasPreserved && Quaternion.Angle(preserved, Quaternion.Euler(0, 20, 0)) < .001f,
                "CameraUI destruction must preserve the InputManager's calibrated attitude.");
            input.ObservePresentation(new object(), 0);
            Need(input.Enabled && input.Depth == 1 && input.TryReadDelta(out var afterCreation) &&
                Quaternion.Angle(afterCreation, preserved) < .001f,
                "The new CameraUI must keep the previous direct channel and its calibration.");
            input.SetEnabled(false);
            Need(!input.Enabled && input.Depth == 1 && !input.TryReadDelta(out _),
                "A fallback Off must clear the physical contribution without rewriting the original depth.");
            return checks+10;
        }

        private static int VerifyMessageVisibilityLifetime()
        {
            var go = new GameObject("native message owner fixture"); var panel = new GameObject("message", typeof(RectTransform));
            panel.transform.SetParent(go.transform);
            try
            {
                var sink = go.AddComponent<UnityScenarioPresentationSink>(); sink.Initialize(null, panel, null, null, null);
                var commands = LovePlusNativeCommands.CreateDefault(null); var state = new ScenarioGameState();
                var old = new ScenarioRuntime(state, commands); var current = new ScenarioRuntime(state, commands);
                sink.SetNativeMessageVisibility(old, 0); Need(panel.GetComponent<CanvasGroup>().alpha == 0, "Message layer remained visible.");
                sink.ShowDialogue(new SceneDialogueLine()); Need(panel.GetComponent<CanvasGroup>().alpha == 0, "New content defeated native visibility.");
                sink.SetNativeMessageVisibility(current, 0); sink.ReleaseNativeMessageVisibility(old);
                Need(panel.GetComponent<CanvasGroup>().alpha == 0, "An old VM restored the new message owner.");
                sink.ReleaseNativeMessageVisibility(current); Need(panel.GetComponent<CanvasGroup>().alpha == 1, "Message owner did not retire.");
                return 4;
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private sealed class Gyro : IScenarioGyroInputSource
        {
            public bool Enabled { get; private set; }
            public int Starts, Stops;
            public void SetEnabled(bool value) { Enabled = value; if (value) Starts++; else Stops++; }
        }
        private sealed class RetireAction : IDisposable
        {
            private readonly Action action;
            public RetireAction(Action action)=>this.action=action;
            public void Dispose()=>action();
        }
        private sealed class Sink : IScenarioPresentationSink, IScenarioMessageVisibilitySink
        {
            public byte Visible;
            public void SetNativeMessageVisibility(ScenarioRuntime owner, byte visible) => Visible = visible;
            public void PlayVoice(uint id) { } public void PlayMotion(uint id, bool queued) { }
            public void SetFace(uint id, bool queued) { } public void SetBackground(uint id) { }
            public void ShowDialogue(SceneDialogueLine line) { } public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
        private sealed class ResourceHost : LovePlusLegacySkinshipResources.IHost
        { public void Request(uint id, Action<byte[]> ready) { } public void Release(uint id) { } }
        private sealed class ManagerWithoutLegacyChild : LovePlusLoverScriptProcessState.IInteractionOwner
        {
            public void SetSituation(uint situation) { }
            public void InitializeInterrupt() { }
            public void EnableInterrupt(bool? secondArgument) { }
            public void DisableInterrupt(bool specialExit) { }
            public uint ChangeSkinshipSituation(sbyte situation) => 0;
            public uint ReadKissBootMode() => 0;
            public int ReadModePoint(byte mode) => 0;
        }
        private sealed class LegacyHost : LovePlusLegacySkinshipSession.IHost, LovePlusLegacySkinshipSession.IModelPresence
        {
            public bool ModelPresent; public bool HasNativeFirstModel=>ModelPresent;
            public bool Ready => false; public long Milliseconds => 0;
            public bool PollMotionCompletion() => false; public bool IsFirstMotionPlaying => false;
            public bool IsSecondMotionPlaying => false; public bool IsVoicePlaying => false;
            public int EnvironmentClass => 0; public bool HasFirstItem => false; public bool HasSecondItem => false;
            public void BeginInput(Func<int, bool> enabled, Action<bool, bool, int, float, float> sample) { }
            public void EndInput() { } public void PlayMotion(int selector, int delay, bool queued) { }
        }
    }
}
