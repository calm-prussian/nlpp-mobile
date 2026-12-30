using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTravelGalleryBugfixSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            VerifyCapsuleStaffRollPortraitViewportAndOutline();
            VerifyVoiceLedDialogueReappearsAfterHide();
            VerifyScenarioFadeOverlaySitsBelowDialogue();
            VerifyAutoFadeInOnSceneDispatch();
            VerifyTravelCallingNameWithoutDaily();
            VerifyTravelReplayRecordedChoiceDetection();
            VerifyTravelStaffRollHasDarkOutline();
            VerifySpecialGalleryGuardBlocksTravelReplay();
            // Also verify strict partial ordinary-save contract remains intact.
            var partial = OrdinaryReadQueryPartialSmokeTest.RunChecks();
            Debug.Log("LOVEPLUS_TRAVEL_GALLERY_BUGFIX_SMOKE_OK: all 7 fixes verified; " + partial);
        }

        private static void VerifyCapsuleStaffRollPortraitViewportAndOutline()
        {
            var root = new GameObject("Capsule Staff Roll QA", typeof(Canvas));
            try
            {
                var canvasRect = (RectTransform)root.transform;
                canvasRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1216f);
                canvasRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 2688f);
                var staff = root.AddComponent<LovePlusCapsuleStaffRoll>();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                staff.Configure(root.GetComponent<Canvas>(), Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                    text, commands, new LovePlusStaffRollCaptionBank(), error => throw error,
                    runtime: runtime, fitScrollRows: true);
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(498, 1, 0));
                var update = typeof(LovePlusCapsuleStaffRoll).GetMethod("Update", Private);
                update.Invoke(staff, null);
                update.Invoke(staff, null);
                var viewport = (RectTransform)typeof(LovePlusCapsuleStaffRoll).GetField("viewport", Private).GetValue(staff);
                Need(viewport != null && viewport.anchorMax.y >= .84f && viewport.anchorMax.y < 1f,
                    $"Capsule scroll viewport should rise into upper screen area (actual anchorMax.y={viewport?.anchorMax.y}).");
                var scale = viewport.rect.width / 320f;
                Need(viewport.rect.height <= 600f * scale + 1f && viewport.rect.height > 400f * scale,
                    $"Capsule scroll viewport height ({viewport.rect.height}) should stay above 400*scale and within 600*scale ({600f * scale}).");
                var labels = (Text[,,])typeof(LovePlusCapsuleStaffRoll).GetField("portraitRows", Private).GetValue(staff);
                var sample = labels[0, 0, 0];
                Need(sample.GetComponent<Outline>() != null && sample.GetComponent<Shadow>() != null,
                    "Capsule scroll labels must carry dark outline and shadow for readability on bright backgrounds.");
                staff.Retire();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyVoiceLedDialogueReappearsAfterHide()
        {
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.Combine(Directory.GetCurrentDirectory(), "resource/runtime-content/v1");
            var scan = LovePlusExternalContentScanner.Scan(content);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var t061 = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/t061"), 13, 0);
            var binding = t061.Presentations.RequirePresentationBinding(t061.ScenarioObject);
            var p900 = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/p900"), 0, 0);
            var p900Binding = p900.Presentations.RequirePresentationBinding(p900.ScenarioObject);

            var host = new GameObject("TR-01A Dialogue Visibility QA");
            try
            {
                var dialogueRoot = new GameObject("Dialogue UI");
                dialogueRoot.transform.SetParent(host.transform, false);
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(null, dialogueRoot, null, null, null);
                var shown = 0;
                sink.DialogueRequested += _ => shown++;

                // Normal voice-led line followed immediately by explicit dispatch does not duplicate.
                Need(binding.PresentDialogueForVoice(12557, sink) && shown == 1,
                    "Voice 12557 in t061:13 should pre-present record 9.");
                binding.PresentSingleRecord(9, sink);
                Need(shown == 1, "Immediate explicit dispatch should not duplicate a still-visible voice-led line.");

                // If HideDialogue (e.g. from FadeCovered) occurs in between, explicit dispatch MUST re-present.
                Need(binding.PresentDialogueForVoice(12557, sink) && shown == 2,
                    "Repeated voice command should pre-present again after previous marker was consumed.");
                sink.HideDialogue();
                binding.PresentSingleRecord(9, sink);
                Need(shown == 3 && dialogueRoot.activeSelf,
                    "Explicit dispatch after HideDialogue must re-present the dialogue window.");

                // If another script (e.g. p900) presents a line in between, explicit dispatch MUST re-present.
                Need(binding.PresentDialogueForVoice(12557, sink) && shown == 4,
                    "Voice command should pre-present before intervening sub-script line.");
                p900Binding.PresentSingleRecord(1, sink);
                Need(shown == 5, "Intervening p900 line should present.");
                binding.PresentSingleRecord(9, sink);
                Need(shown == 6, "Explicit dispatch after intervening p900 line must re-present original t061:13 record 9.");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void VerifyAutoFadeInOnSceneDispatch()
        {
            // Issue #24 regression: Nene a107:205 dispatches dialogue/choices after fadeout() without
            // an explicit fadein(). Original ScriptProcess+0x30c (0x3ea3ac -> 0x3e95f4) auto-fades-in
            // (500ms, mode 0), whereas Travel Overnight (0x5a9990, +0x30c = 0) keeps the screen shaded.
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                Path.Combine(Directory.GetCurrentDirectory(), "resource/runtime-content/v1");
            var scan = LovePlusExternalContentScanner.Scan(content);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var a107 = LovePlusScenarioPlayerLoader.Load(scan, catalog, catalog.RequireEntry("script/a107"), 205, 0);

            var root = new GameObject("Issue24 AutoFade QA", typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                var dialogueRoot = new GameObject("Dialogue UI");
                dialogueRoot.transform.SetParent(root.transform, false);
                var presentation = root.AddComponent<UnityScenarioPresentationSink>();
                presentation.Initialize(null, dialogueRoot, null, null, null);
                var screen = root.AddComponent<UnityScenarioScreenSink>();
                screen.Initialize(canvas);

                // 1. Travel Overnight mode (autoFadeInOnDispatch: false) preserves static black shade.
                screen.Fade(true, 0u, 1u);
                Need(screen.OverlayAlpha >= 0.99f && !screen.IsFading, "Expected static faded-out black cover.");
                var overnightHandler = new SceneDataPresentationDispatchHandler(
                    a107.Presentations, presentation, screen, autoFadeInOnDispatch: false);
                var commandsNoAuto = LovePlusNativeCommands.CreateDefault(presentation, screen: screen,
                    sceneDataCatalog: a107.Presentations);
                var runtimeNoAuto = new ScenarioRuntime(new ScenarioGameState(), commandsNoAuto, overnightHandler, a107.Scripts);
                var statusNoAuto = runtimeNoAuto.Start(a107.ScenarioObject, 0);
                while (statusNoAuto == ScenarioRuntimeStatus.Suspended &&
                       runtimeNoAuto.PendingTicket?.Kind == ScenarioTicketKind.Motion)
                {
                    statusNoAuto = runtimeNoAuto.Resume(runtimeNoAuto.PendingTicket);
                }
                Need(statusNoAuto == ScenarioRuntimeStatus.Suspended &&
                     runtimeNoAuto.PendingTicket?.Kind == ScenarioTicketKind.Dialogue,
                    "a107:205 should suspend on its opening dialogue line.");
                Need(screen.OverlayAlpha >= 0.99f && !screen.IsFading,
                    "autoFadeInOnDispatch=false must preserve static black cover for Travel Overnight.");

                // 2. Standard ScriptProcess mode (autoFadeInOnDispatch: true) triggers fadein(500, mode 0).
                var fadeInCount = 0;
                uint observedMode = 99u;
                uint observedDuration = 0u;
                screen.FadeRequested += (fadeOut, mode, dur) =>
                {
                    if (!fadeOut)
                    {
                        fadeInCount++;
                        observedMode = mode;
                        observedDuration = dur;
                    }
                };
                var standardHandler = new SceneDataPresentationDispatchHandler(
                    a107.Presentations, presentation, screen, autoFadeInOnDispatch: true);
                var commandsAuto = LovePlusNativeCommands.CreateDefault(presentation, screen: screen,
                    sceneDataCatalog: a107.Presentations);
                var runtimeAuto = new ScenarioRuntime(new ScenarioGameState(), commandsAuto, standardHandler, a107.Scripts);
                var statusAuto = runtimeAuto.Start(a107.ScenarioObject, 0);
                while (statusAuto == ScenarioRuntimeStatus.Suspended &&
                       runtimeAuto.PendingTicket?.Kind == ScenarioTicketKind.Motion)
                {
                    statusAuto = runtimeAuto.Resume(runtimeAuto.PendingTicket);
                }
                Need(statusAuto == ScenarioRuntimeStatus.Suspended &&
                     runtimeAuto.PendingTicket?.Kind == ScenarioTicketKind.Dialogue,
                    "a107:205 should suspend on its opening dialogue line with auto-fade.");
                Need(fadeInCount == 1 && observedMode == 0u && observedDuration == 500u,
                    $"Expected auto fadein(mode=0, 500ms) on a107:205 dispatch, got count={fadeInCount}, mode={observedMode}, dur={observedDuration}.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyScenarioFadeOverlaySitsBelowDialogue()
        {
            var root = new GameObject("TR-01B Fade Order QA", typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                var artwork = new GameObject("Fullscreen Scenario Artwork", typeof(RectTransform));
                artwork.transform.SetParent(canvas.transform, false);
                var dialogue = new GameObject("Dialogue UI", typeof(RectTransform));
                dialogue.transform.SetParent(canvas.transform, false);
                var skip = new GameObject("Gallery Replay Controls", typeof(RectTransform));
                skip.transform.SetParent(canvas.transform, false);

                var sink = root.AddComponent<UnityScenarioScreenSink>();
                sink.Initialize(canvas, skip.transform);
                var fade = canvas.transform.Find("LovePlus Scenario Fade Overlay");
                Need(fade != null, "Fade overlay was not created.");
                Need(fade.GetSiblingIndex() > dialogue.transform.GetSiblingIndex() &&
                     fade.GetSiblingIndex() < skip.transform.GetSiblingIndex(),
                    $"Default fade overlay sibling ({fade.GetSiblingIndex()}) must sit above dialogue ({dialogue.transform.GetSiblingIndex()}) and below skip ({skip.transform.GetSiblingIndex()}).");

                sink.PlaceBefore(dialogue.transform);
                Need(fade.GetSiblingIndex() > artwork.transform.GetSiblingIndex() &&
                     fade.GetSiblingIndex() < dialogue.transform.GetSiblingIndex() &&
                     fade.GetSiblingIndex() < skip.transform.GetSiblingIndex(),
                    $"Post-fade narration sibling ({fade.GetSiblingIndex()}) must sit above artwork ({artwork.transform.GetSiblingIndex()}) and below dialogue ({dialogue.transform.GetSiblingIndex()}) and skip ({skip.transform.GetSiblingIndex()}).");

                sink.PlaceBefore(skip.transform);
                Need(fade.GetSiblingIndex() > dialogue.transform.GetSiblingIndex() &&
                     fade.GetSiblingIndex() < skip.transform.GetSiblingIndex(),
                    $"Restored fade overlay sibling ({fade.GetSiblingIndex()}) must return above dialogue ({dialogue.transform.GetSiblingIndex()}) and below skip ({skip.transform.GetSiblingIndex()}).");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyTravelCallingNameWithoutDaily()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "lp-tr03-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new LovePlusJsonSaveStore(tempDir);
                var session = new LovePlusPersistentSession(store, "save01");
                var snap = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                var calling = new LovePlusPlayerCallingNameArchive
                {
                    codes = new uint[] { 625, 4719, 0, 0, 0 },
                    kind = 4,
                    daily = null,
                    custom_24 = 0,
                    custom_28 = 0,
                    custom_2c = 1,
                    custom_2d = 1
                };
                snap.records[0].status = 2;
                snap.records[0].kind = 1;
                snap.records[0].started = "2026-11-21T08:00:00.0000000";
                snap.records[0].original_profile_only = true;
                snap.records[0].calling_names = calling;
                snap.records[0].context = new LovePlusLoverDiaryContextSnapshot
                {
                    girl = 0,
                    calling_names = calling,
                    profile = new LovePlusPlayerProfileSnapshot
                    {
                        family_name = "高岭",
                        given_name = "太郎",
                        family_name_reading = "たかね",
                        given_name_reading = "たろう",
                        handle_name = "Taro",
                        birth_month = 1,
                        birth_day = 1,
                        blood_type = 0,
                        birthplace = "東京都"
                    }
                };
                snap.records[0].outfits = new[] { ValidOutfit(), ValidOutfit() };
                snap.records[0].events = new[] { new LovePlusLoverTravelEventSnapshot { second_day = 0, hour = 8, minute = 0, location_offset = 0, script_index = 0 } };
                var archive = LovePlusLoverTravelState.Restore(snap);

                using var replay = LovePlusLoverTravelSession.CreateGalleryReplay(
                    session.ScenarioState, session.Progression, session.StoryMode, archive, 0, 0, 0);
                Need(LovePlusLoverPlayerNameSession.TryReadEffectiveKind(replay.State, out var effectiveKind) && effectiveKind == 4,
                    "3DS travel calling_names without daily array must resolve effective kind 4.");
                Need(LovePlusLoverPlayerNameSession.TryReadCurrent(replay.State, out var currentKind, out var currentCode) &&
                     currentKind == 4 && currentCode == 0,
                    "3DS travel calling_names without daily array must resolve TryReadCurrent.");
                Need(!replay.HasValidRecordedReplayChoice(3),
                    "Travel replay with empty locations must report no recorded choice so interactive UI can handle it.");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static void VerifyTravelReplayRecordedChoiceDetection()
        {
            var empty = LovePlusLoverTravelInputRecorder.FromRecordedBytes(Array.Empty<byte>());
            Need(!empty.HasByteInRange(1, 3), "Empty input recorder has no valid recorded choice.");
            var invalidOnly = LovePlusLoverTravelInputRecorder.FromRecordedBytes(new byte[] { 0, 99 });
            Need(!invalidOnly.HasByteInRange(1, 3), "Out-of-range bytes do not count as a valid recorded choice.");
            var valid = LovePlusLoverTravelInputRecorder.FromRecordedBytes(new byte[] { 0, 99, 2 });
            Need(valid.HasByteInRange(1, 3), "Recorder containing an in-range byte reports valid recorded choice.");
            Need(valid.ReadByte() == 0 && valid.ReadByte() == 99 && valid.ReadByte() == 2,
                "Peeking for valid choice must not advance ReadCursor.");
            Need(!valid.HasByteInRange(1, 3), "Exhausted recorder reports no remaining valid choice.");
        }

        private static void VerifyTravelStaffRollHasDarkOutline()
        {
            var root = new GameObject("TR-05/TR-07 Travel Staff Roll QA", typeof(Canvas));
            try
            {
                var artwork = (RectTransform)root.transform;
                artwork.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1216f);
                artwork.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 2688f);
                var textCatalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                var font = LovePlusFonts.Current(LovePlusFontRole.Interface) ??
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
                {
                    LoverScriptProcess = new LovePlusLoverScriptProcessState()
                };
                var roll = root.AddComponent<LovePlusTravelStaffRoll>();
                roll.Configure(runtime, commands, artwork, font, textCatalog.Resolve, error => throw error);

                var scale = Mathf.Min(1216f / 240f, 2688f / 400f);
                var maxBaseFont = Mathf.Max(1, Mathf.RoundToInt(12f * scale));
                var pitch = LovePlusTravelStaffRollPlayback.LineHeight * scale;
                var update = typeof(LovePlusTravelStaffRoll).GetMethod("Update", Private);
                var refresh = typeof(LovePlusTravelStaffRoll).GetMethod("RefreshView", Private);
                var playbackField = typeof(LovePlusTravelStaffRoll).GetField("playback", Private);
                var labelsField = typeof(LovePlusTravelStaffRoll).GetField("labels", Private);
                var viewportField = typeof(LovePlusTravelStaffRoll).GetField("viewport", Private);
                var sawHeading = false;
                var checkedLabels = 0;

                for (uint mode = 1; mode <= 3; mode++)
                {
                    LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1130, mode, 0));
                    update.Invoke(roll, null); // CreateView
                    var playback = (LovePlusTravelStaffRollPlayback)playbackField.GetValue(roll);
                    var labels = (Text[,])labelsField.GetValue(roll);
                    var viewport = (RectTransform)viewportField.GetValue(roll);

                    for (var step = 0; step < 4000 && !playback.IsComplete; step++)
                    {
                        playback.Tick(50_000_000ul);
                        if (playback.IsComplete) break;
                        refresh.Invoke(roll, null);
                        var halfViewport = viewport.rect.width * .5f;
                        for (var strip = 0; strip < LovePlusTravelStaffRollPlayback.StripCount; strip++)
                        {
                            if (playback.StripRow(strip) < 0) continue;
                            for (var col = 0; col < 3; col++)
                            {
                                var label = labels[strip, col];
                                Need(label.GetComponent<Outline>() != null && label.GetComponent<Shadow>() != null,
                                    "Every Travel Staff Roll text label must include a dark Outline and Shadow.");
                                if (string.IsNullOrEmpty(label.text)) continue;
                                checkedLabels++;
                                if (label.text.Contains("New Love Plus+")) sawHeading = true;
                                Need(label.fontSize <= maxBaseFont,
                                    $"Travel credit fontSize ({label.fontSize}) exceeded base cap ({maxBaseFont}) needed for clean vertical leading inside pitch {pitch:0.#}.");
                                var width = label.preferredWidth;
                                Need(width <= label.rectTransform.rect.width - 3f,
                                    $"Travel credit text overflowed column {col}: '{label.text}' width={width:0.#} > limit={label.rectTransform.rect.width - 3f:0.#}.");
                                var x = label.rectTransform.anchoredPosition.x;
                                var left = col == 0 ? x - width * .5f : col == 1 ? x - width : x;
                                var right = col == 0 ? x + width * .5f : col == 1 ? x : x + width;
                                Need(left >= -halfViewport + 4f && right <= halfViewport - 4f,
                                    $"Travel credit text clipped viewport edge: '{label.text}' [{left:0.#}, {right:0.#}] vs [-{halfViewport:0.#}, +{halfViewport:0.#}].");
                            }
                        }
                    }
                }
                Need(sawHeading && checkedLabels > 100,
                    $"Expected to validate full travel credit schedules including heading (sawHeading={sawHeading}, checked={checkedLabels}).");
                roll.Retire();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifySpecialGalleryGuardBlocksTravelReplay()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "lp-tr06-qa-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var hostObj = new GameObject("TR-06 Special Gallery Guard QA");
            hostObj.SetActive(false);
            try
            {
                var host = hostObj.AddComponent<LovePlusDemoBootstrap>();
                var store = new LovePlusJsonSaveStore(tempDir);
                var session = new LovePlusPersistentSession(store, "save01");
                var snap = LovePlusLoverTravelState.CreateNew().CaptureSnapshot();
                snap.records[0].status = 2;
                snap.records[0].kind = 1;
                snap.records[0].started = "2026-11-21T08:00:00.0000000";
                snap.records[0].original_profile_only = true;
                snap.records[0].context = new LovePlusLoverDiaryContextSnapshot
                {
                    girl = 0,
                    profile = new LovePlusPlayerProfileSnapshot
                    {
                        family_name = "高岭",
                        given_name = "太郎",
                        family_name_reading = "たかね",
                        given_name_reading = "たろう",
                        handle_name = "Taro",
                        birth_month = 1,
                        birth_day = 1,
                        blood_type = 0,
                        birthplace = "東京都"
                    }
                };
                snap.records[0].outfits = new[] { ValidOutfit(), ValidOutfit() };
                snap.records[0].events = new[] { new LovePlusLoverTravelEventSnapshot { second_day = 0, hour = 8, minute = 0, location_offset = 0, script_index = 0 } };
                var restoredArchive = LovePlusLoverTravelState.Restore(snap);
                using var travelReplay = LovePlusLoverTravelSession.CreateGalleryReplay(
                    session.ScenarioState, session.Progression, session.StoryMode, restoredArchive, 0, 0, 0);

                typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(host, session);
                typeof(LovePlusDemoBootstrap).GetField("saveStore", Private).SetValue(host, store);
                typeof(LovePlusDemoBootstrap).GetField("loverTravelSession", Private).SetValue(host, travelReplay);
                var onCg = typeof(LovePlusDemoBootstrap).GetMethod("OnSpecialGalleryCgRequested", Private);
                onCg.Invoke(host, new object[] { 600u, 0u, 0u, 0 });
                Need(!File.Exists(Path.Combine(tempDir, "special-gallery.json")),
                    "Travel gallery replay must never write special-gallery.json unlocks.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hostObj);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static LovePlusCoordinateAppearance ValidOutfit()
        {
            var outfit = new LovePlusCoordinateAppearance { Hair = 0 };
            outfit.Cloth[0] = 0;
            return outfit;
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("TR bugfix smoke test: " + message);
        }
    }
}
