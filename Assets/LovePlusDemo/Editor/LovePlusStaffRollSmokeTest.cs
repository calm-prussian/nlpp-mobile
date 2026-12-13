using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStaffRollSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var golden = JObject.Parse(File.ReadAllText("tools/data/staff_roll_native.json"))["probes"];
            var source = File.ReadAllBytes("extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb");
            Need(Hash(source) == (string)golden["probe-staff-pages-hashes"]["trb_sha256"], "TRB source identity");
            var text = LovePlusFriendMailTextCatalog.Parse(source);
            var checks = 0;
            foreach (var row in golden["probe-staff-text"]["rows"])
            {
                var page = (int)row["page"];
                if (page == LovePlusStaffRollContent.CaptionCount) continue;
                var values = row["text_lookups"].Select(index => text.Resolve(0x2301, (int)index));
                Need(LovePlusStaffRollContent.Caption((int)row["girl"], page, text.Resolve) ==
                    string.Join("\n", values), "original caption group");
                checks++;
            }
            var sharedCaptions = new LovePlusStaffRollCaptionBank();
            foreach (var row in golden["probe-staff-caption-bank"]["rows"])
            {
                sharedCaptions.ObserveInitialization((int)row["girl"]);
                for (var page = 0; page < LovePlusStaffRollContent.CaptionCount; page++)
                {
                    var first = (int)row["pairs"][page * 2];
                    var last = Math.Max(first, (int)row["pairs"][page * 2 + 1]);
                    var expected = Enumerable.Range(first, last - first + 1)
                        .Select(index => text.Resolve(0x2301, index));
                    Need(sharedCaptions.Caption(page, text.Resolve) == string.Join("\n", expected),
                        "original persistent header writer/read sequence");
                    checks++;
                }
            }
            var scrollPages = (JArray)golden["probe-staff-pages-hashes"]["rows"];
            Need(scrollPages.Count == LovePlusStaffRollContent.ScrollPageCount, "original page count");
            for (var page = 0; page < scrollPages.Count; page++)
            {
                var actual = LovePlusStaffRollContent.ScrollPage(page, text.Resolve);
                var hashes = scrollPages[page]["layer_sha256"];
                CheckLayer(hashes, "0xb10000", actual.center);
                CheckLayer(hashes, "0xb14000", actual.left);
                CheckLayer(hashes, "0xb15000", actual.right);
                checks += 3;
            }
            foreach (var row in golden["probe-staff-scroll-ticks"]["rows"])
            {
                var variant = (int)row["girl_fixture"];
                var playback = new LovePlusStaffRollPlayback(variant % 3, 1, variant == 3, 0);
                var updates = 0;
                for (var sample = 0; sample < 15000 && !playback.IsComplete; sample++)
                    if (playback.Tick(3.00000001 + sample * .025000001)) updates++;
                Need(playback.IsComplete && updates == (int)row["end_tick"], "original full scroll timing");
                Need(!playback.Tick(1e9), "completion is stable");
                checks += 2;
            }
            var captions = new LovePlusStaffRollPlayback(0, 0, false, 0);
            Need(!captions.Tick(10) && captions.Tick(10.000001) && captions.CaptionPage == 0,
                "strict caption deadline");
            Need(!captions.Tick(13.000001) && captions.Tick(1000) && captions.CaptionPage == 1,
                "one callback and sampled deadline");
            captions.TogglePause();
            Need(!captions.Tick(2000), "paused child preserves page");
            captions.TogglePause();
            Need(captions.Tick(2000) && captions.CaptionPage == 2, "resume retains native absolute clock");
            checks += 4;
            for (var girl = 0; girl < 3; girl++)
            {
                var travel = new LovePlusStaffRollPlayback(girl, 2, false, 100);
                for (var page = 0; page < LovePlusStaffRollContent.TravelCaptionCount; page++)
                {
                    var deadline = 100 + page * 3.125;
                    Need(!travel.Tick(deadline) && travel.Tick(deadline + .125) && travel.CaptionPage == page,
                        "travel preface advances strictly after the actual sampled deadline");
                    Need(travel.IsComplete == (page == 29), "travel preface completes after its thirtieth page");
                    checks += 2;
                }
                var first = new[] { 1, 4, 7 }[girl];
                Need(LovePlusStaffRollContent.TravelCaption(girl, 1, text.Resolve) ==
                    text.Resolve(0x2400, first) + "\n" + text.Resolve(0x2400, first + 1), "travel preface cast priority");
            }
            Debug.Log("LOVEPLUS_STAFF_ROLL_OK: " + checks + " native text/timing checks");
            CheckComponent(text, golden);
        }

        private static void CheckComponent(LovePlusFriendMailTextCatalog text, JToken golden)
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = new GameObject("Staff roll owner/readiness isolated QA", typeof(Canvas));
            try
            {
                var component = root.AddComponent<LovePlusCapsuleStaffRoll>();
                var hostRoot = new GameObject("Staff roll wait host");
                hostRoot.SetActive(false);
                hostRoot.transform.SetParent(root.transform);
                var host = hostRoot.AddComponent<LovePlusDemoBootstrap>();
                var sink = hostRoot.AddComponent<UnityScenarioPresentationSink>();
                var driver = hostRoot.AddComponent<ScenarioRuntimeDriver>();
                var barrier = new ScenarioAllPresentationBarrier(() =>
                    throw new InvalidOperationException("Staff roll polled unregistered presentation."));
                void SetHost(string name, object value) =>
                    typeof(LovePlusDemoBootstrap).GetField(name, fields).SetValue(host, value);
                SetHost("scenarioPresentation", sink);
                SetHost("scenarioDriver", driver);
                SetHost("capsuleStaffRoll", component);
                SetHost("allPresentationBarrier", barrier);
                var commands = LovePlusNativeCommands.CreateDefault(sink, createAllWaitTicket: () =>
                    (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicket", fields)
                        .Invoke(host, null));
                driver.Initialize(new ScenarioGameState(), commands);
                var runtime = driver.Runtime;
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(501),
                    LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended &&
                    !barrier.IsComplete(runtime.PendingTicket), "501 stays pending with no matching staff roll host.");
                runtime.ReportExternalFailure(new OperationCanceledException("Absent staff roll fixture retired"));
                var bank = new LovePlusStaffRollCaptionBank();
                var failures = 0;
                component.Configure(root.GetComponent<Canvas>(), Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                    text, commands, bank, _ => failures++, runtime: runtime);
                object Get(string name) => typeof(LovePlusCapsuleStaffRoll).GetField(name, fields).GetValue(component);
                void Set(string name, object value) => typeof(LovePlusCapsuleStaffRoll).GetField(name, fields).SetValue(component, value);
                void Update() => typeof(LovePlusCapsuleStaffRoll).GetMethod("Update", fields).Invoke(component, null);
                void Call(int id, params uint[] arguments) => Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(id, arguments))) != ScenarioRuntimeStatus.Faulted, "actual component native " + id);
                foreach (var row in golden["probe-staff-pause-phases"]["rows"])
                {
                    Call(498, (uint)row["mode"], 1);
                    Need(Get("child") == null, "498 does not initialize a child");
                    Call(500);
                    Need(Get("child") == null, "500 before child creation is harmless");
                    Update();
                    Need((int)Get("childPhase") == 0, "first owner update constructs a phase0 child");
                    var child = (LovePlusStaffRollPlayback)Get("child");
                    var phase = (int)row["before"];
                    Set("childPhase", phase);
                    if (phase == 2) child.TogglePause();
                    Call(500);
                    Need((int)Get("childPhase") == (int)row["after"], "native500 phase matches original ARM");
                    Need(((GameObject)Get("root")).activeSelf == ((int)row["after"] == 1), "pause/readiness hides actual view");
                    Call(502);
                    Call(502);
                    Need(Get("child") == null && !(bool)Get("hasOwner") && Get("root") == null, "502 releases pending/active owner");
                }
                var before = bank.Caption(0, text.Resolve);
                Call(498, 0, 2);
                Need(bank.Caption(0, text.Resolve) == before, "shared header changes at initialization, not498");
                component.Retire();
                Update();
                Need(Get("child") == null && bank.Caption(0, text.Resolve) == before, "retired owner cannot initialize or write header");

                component.Configure(root.GetComponent<Canvas>(), Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                    text, commands, bank, _ => failures++, runtime: runtime);
                foreach (var waits in new[] { new[] { 501 }, new[] { 6, 501 }, new[] { 501, 6 }, new[] { 501, 501 } })
                {
                    Call(498, 0, 1);
                    var operations = waits.Select(id => LoverDateScriptSmokeTest.Call(id))
                        .Append(LoverDateScriptSmokeTest.Call(1)).ToArray();
                    Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(operations)) ==
                        ScenarioRuntimeStatus.Suspended, "Staff roll waits for its actual child");
                    var wait = runtime.PendingTicket;
                    Need(!barrier.IsComplete(wait), "Absent child is still waiting");
                    Update();
                    var ready = new LovePlusStaffRollPlayback(1, 0, false, 0);
                    for (var step = 1; !ready.IsComplete && step <= 40; step++) ready.Tick(step * 20);
                    Need(ready.IsComplete, "Completed staff roll clock fixture");
                    Set("child", ready);
                    var duplicate = waits.Count(id => id == 501) == 2;
                    Need(barrier.IsComplete(wait) != duplicate && Get("child") == null && Get("root") == null,
                        "Staff roll must release during its own poll, including duplicate registration");
                    if (duplicate)
                    {
                        Need(!barrier.IsComplete(wait), "Released owner remains absent on a later poll");
                        runtime.ReportExternalFailure(new OperationCanceledException("Duplicate wait fixture retired"));
                    }
                    else Need(runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed, "Staff roll wait resumes");
                }

                component.Configure(root.GetComponent<Canvas>(), Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                    text, commands, bank, _ => failures++, runtime: runtime, fitScrollRows: true);
                Call(498, 1, 0);
                Update();
                var creditViewport = (RectTransform)Get("viewport");
                creditViewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 320);
                creditViewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 320);
                var creditPages = Enumerable.Range(0, LovePlusStaffRollContent.ScrollPageCount)
                    .Select(page => LovePlusStaffRollContent.ScrollRows(page, text.Resolve)).ToArray();
                var twoColumnPage = Array.FindIndex(creditPages,
                    rows => rows.Any(row => !string.IsNullOrWhiteSpace(row.left) && !string.IsNullOrWhiteSpace(row.right)));
                var roll = (LovePlusStaffRollPlayback)Get("child");
                ((int[])typeof(LovePlusStaffRollPlayback).GetField("pages", fields).GetValue(roll))[0] = twoColumnPage;
                Update();
                var rowIndex = Array.FindIndex(creditPages[twoColumnPage],
                    row => !string.IsNullOrWhiteSpace(row.left) && !string.IsNullOrWhiteSpace(row.right));
                var labels = (Text[,,])Get("portraitRows");
                var left = labels[0, rowIndex, 0];
                var right = labels[0, rowIndex, 1];
                Need(left.gameObject.activeSelf && right.gameObject.activeSelf &&
                    left.preferredWidth <= left.rectTransform.rect.width && right.preferredWidth <= right.rectTransform.rect.width &&
                    left.rectTransform.anchoredPosition.x + left.rectTransform.rect.xMax <
                    right.rectTransform.anchoredPosition.x + right.rectTransform.rect.xMin,
                    "Capsule credits fit each translated label in its own column without overlap");
                Call(502);

                // An asynchronous initialization error must reach the actual
                // owner failure path once, instead of leaving501 pending.
                component.Configure(root.GetComponent<Canvas>(), null, null, commands, bank, _ => failures++, runtime: runtime);
                Call(498, 0, 1);
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(501),
                    LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended, "501 and1 share the actual VM launch");
                var ticket = runtime.PendingTicket;
                Need(ticket != null, "501 waits for its still-pending child");
                Update(); Update();
                Need(failures == 1 && Get("child") == null && !(bool)Get("hasOwner"), "initialization error retires and reports once");
                component.Retire();
                runtime.ReportExternalFailure(new OperationCanceledException("Staff owner retired"));
                Need(!barrier.IsComplete(ticket), "retired completion ticket cannot succeed");

                SetHost("capsuleStaffRoll", null);
                SetHost("scenarioStaffRoll", component);
                component.Configure(root.GetComponent<Canvas>(), null, text, commands, bank, _ => failures++,
                    runtime: runtime, showOnPortableScreen: false);
                foreach (var mode in new[] { 0, 1 })
                {
                    var ordinaryProgram = NativeAsyncRegistrationSmokeTest.Program(
                        LoverDateScriptSmokeTest.Call(498, (uint)mode, 1),
                        LoverDateScriptSmokeTest.Call(501), LoverDateScriptSmokeTest.Call(1));
                    Need(runtime.Start(ordinaryProgram) == ScenarioRuntimeStatus.Suspended,
                        "ordinary 501 waits for the left-screen roll");
                    var ordinaryTicket = runtime.PendingTicket;
                    Update(); Update();
                    var ordinaryRoll = (LovePlusStaffRollPlayback)Get("child");
                    Need(ordinaryRoll.Mode == mode && Get("root") == null && !barrier.IsComplete(ordinaryTicket),
                        "left-screen roll advances without drawing on the portable view");
                    for (var step = 1; !ordinaryRoll.IsComplete && step <= 9000; step++)
                        ordinaryRoll.Tick(Time.realtimeSinceStartupAsDouble + step * 10);
                    Need(barrier.IsComplete(ordinaryTicket) && Get("child") == null &&
                        runtime.Resume(ordinaryTicket, 0) == ScenarioRuntimeStatus.Completed,
                        "ordinary 501 resumes after the actual left-screen roll completes");
                }
                Need(failures == 1, "ordinary rolls prepare without faults");
                component.Retire();
                SetHost("scenarioStaffRoll", null);

                component = root.AddComponent<LovePlusCapsuleStaffRoll>();
                SetHost("loverTravelPreface", component);
                var artwork = new GameObject("Travel preface portrait aperture", typeof(RectTransform));
                artwork.transform.SetParent(root.transform, false);
                component.Configure(root.GetComponent<Canvas>(), Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                    text, commands, null, _ => failures++, (RectTransform)artwork.transform, runtime);
                var travelProgram = NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(498, 2, 1), LoverDateScriptSmokeTest.Call(1056, 1),
                    LoverDateScriptSmokeTest.Call(501), LoverDateScriptSmokeTest.Call(1),
                    LoverDateScriptSmokeTest.Call(1056, 0));
                Need(runtime.Start(travelProgram) == ScenarioRuntimeStatus.Suspended && sink.ForceAutoMessage &&
                    runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 501u }), "travel preface enters its registered wait with forced auto");
                var travelTicket = runtime.PendingTicket;
                Need(!barrier.IsComplete(travelTicket), "travel preface cannot complete before construction");
                Update(); Update();
                Need(((GameObject)Get("root")).transform.parent == artwork.transform, "travel preface renders beneath the actual artwork/fade");
                var preface = (LovePlusStaffRollPlayback)Get("child");
                for (var page = 0; page < LovePlusStaffRollContent.TravelCaptionCount; page++)
                    preface.Tick(Time.realtimeSinceStartupAsDouble + (page + 1) * 10);
                Need(barrier.IsComplete(travelTicket) && Get("child") == null, "501 releases the completed travel preface");
                Need(runtime.Resume(travelTicket, 0) == ScenarioRuntimeStatus.Completed && !sink.ForceAutoMessage,
                    "the original post-wait instruction clears forced auto");
                component.Retire();
                Need(runtime.Start(travelProgram) == ScenarioRuntimeStatus.Faulted && Get("root") == null,
                    "a retired travel owner rejects its old VM");

                // Regression: live Friend Mode confession (eventGalleryReplay == false) must also render
                // walking captions and scrolling staff roll credits on the single-screen portrait overlay.
                var dialogueHost = new GameObject("Dialogue Root", typeof(RectTransform));
                dialogueHost.transform.SetParent(root.transform, false);
                var dialogueWin = new GameObject("Original Dialogue Window", typeof(RectTransform));
                dialogueWin.transform.SetParent(dialogueHost.transform, false);
                var liveDriver = root.AddComponent<ScenarioRuntimeDriver>();
                typeof(ScenarioRuntimeDriver).GetProperty("Runtime").SetValue(liveDriver, runtime);
                SetHost("canvas", root.GetComponent<Canvas>());
                SetHost("uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                SetHost("dialogueRoot", dialogueHost);
                SetHost("scenarioDriver", liveDriver);
                SetHost("eventGalleryReplay", false);
                const BindingFlags privateFlags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureScenarioStaffRoll", privateFlags).Invoke(host, new object[] { commands });
                component = (LovePlusCapsuleStaffRoll)typeof(LovePlusDemoBootstrap).GetField("scenarioStaffRoll", privateFlags).GetValue(host);
                Need(component != null && (bool)Get("showOnPortableScreen") && Get("portraitDialogueWindow") == dialogueWin.transform,
                    "live story ConfigureScenarioStaffRoll must enable portable screen and portrait dialogue overlay");
                var liveConfessionProgram = NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(498, 1, 2), LoverDateScriptSmokeTest.Call(501), LoverDateScriptSmokeTest.Call(1));
                Need(runtime.Start(liveConfessionProgram) == ScenarioRuntimeStatus.Suspended, "live confession 501 waits for credits");
                Update(); Update();
                Need(Get("root") != null, "live story confession must create visible Staff Roll UI even when eventGalleryReplay is false");
                component.Retire();
                Debug.Log("LOVEPLUS_STAFF_ROLL_PHASE_OK: eight native phase cases, left-screen completion, live story credits overlay, deferred header, retirement and initialization failure");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckLayer(JToken hashes, string key, string actual)
        {
            if (hashes[key] == null) Need(actual == "", "unused layer stays empty");
            else Need((string)hashes[key] == Hash(Encoding.UTF8.GetBytes(actual)), "original rendered layer " + key);
        }

        private static string Hash(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static void Need(bool passed, string reason)
        {
            if (!passed) throw new InvalidOperationException("Staff roll: " + reason);
        }
    }
}
