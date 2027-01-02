using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPhotographyLifetimeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            LovePlusCameraEquipmentLifetimeSmokeTest.RunFromCommandLine();
            VerifyPresentationLifetime();
            VerifyNativeBinding();
            VerifyPhotoAuditP1Regressions();
            var repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (File.Exists(Path.Combine(repositoryRoot, "tools/data/camera_native.json")) &&
                File.Exists(Path.Combine(repositoryRoot, "tools/data/photography_studio_native.json")))
                LovePlus.Scenario.Editor.CameraSmokeTest.RunFromCommandLine();
            else
                LovePlus.Scenario.Editor.CameraSmokeTest.RunEventPhotographyFromCommandLine();
            LovePlus.Scenario.Editor.PhotographyFeedbackSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_LIFETIME_OK same-owner/same-VM/rebind/fault/native-foreign/retired/no-state-write");
        }

        private static void VerifyPresentationLifetime()
        {
            var root = new GameObject("Photography callback lifetime regression");
            root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                driver.Initialize(state, commands);
                var owner = new LovePlusPhotographySession(state);
                Set(host, "scenarioDriver", driver);
                Set(host, "loverPhotography", owner);
                var calls = 0;
                Action Wrap() => (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => calls++));
                var typedCalls = 0;
                var oldTyped = (Action<int>)typeof(LovePlusDemoBootstrap).GetMethod("GuardLoverPhotographyCallback", Private)
                    .MakeGenericMethod(typeof(int)).Invoke(host, new object[] { (Action<int>)(value => typedCalls += value) });
                oldTyped(2);
                Need(typedCalls == 2, "Current typed photography input lost its value.");
                var old = Wrap(); old();
                Need(calls == 1, "Current photography action did not execute.");
                Invoke(host, "StopLoverPhotography");
                Set(host, "loverPhotography", owner); //Same object AND VM: only generation can distinguish it.
                oldTyped(7); Need(typedCalls == 2, "Retired typed photography input executed.");
                old(); Need(calls == 1, "Retired page action reached the same reused session and VM.");
                var current = Wrap(); current(); Need(calls == 2, "New page action did not execute.");
                driver.Initialize(state, commands); //Same page/session, a different VM.
                current(); Need(calls == 2, "Old VM action reached the next script.");
                var active = Wrap(); active(); Need(calls == 3, "New VM action did not execute.");
                var expected = new FormatException("Expected external photography failure");
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "expected-photography-callback");
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
                var waiting = new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(65000) },
                        state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(driver.Runtime.PendingTicket, ticket),
                    "Photography callback failure fixture did not own a real wait.");
                var fail = (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => throw expected));
                fail();
                active();
                Need(calls == 3 && driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    ReferenceEquals(driver.Runtime.Error, expected), "Faulted action executed or replaced its original error.");
                driver.Initialize(state, commands);
                ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 950, "expected-render-failure");
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended, "Render failure fixture did not wait.");
                LovePlusCameraWork.InitializeNewPlayer(state);
                owner.Create();
                owner.BindPoseOwners(_ => 0, () => 0, null, false);
                owner.Prepare2D(0, 60);
                owner.MarkPresentationReady();
                Set(host, "loverPhotographyDone", (Action)(() => { }));
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                Invoke(host, "CaptureLoverPhotograph"); //No camera: actual rendering must fail before file creation.
                Need(driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    driver.Runtime.Error is InvalidOperationException && driver.Runtime.Error.Message == "Photography camera is unavailable." &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Shutter rendering failure did not retire the VM without writes.");

                // Issue #49 regression: during an active scenario session, an external photography fault
                // must also tear down loverPhotographyRoot / loverPhotography instead of stranding the HUD frozen.
                driver.Initialize(state, commands);
                Need(driver.Runtime.Start(waiting) == ScenarioRuntimeStatus.Suspended, "Active-session fault fixture did not wait.");
                var overlay = new GameObject("Photography Overlay Active Fault Fixture");
                overlay.transform.SetParent(root.transform, false);
                Set(host, "loverPhotography", owner);
                Set(host, "loverPhotographyRoot", overlay);
                Set(host, "scenarioSessionActive", true);
                Set(host, "scenarioRuntimeCompleted", true);
                Set(host, "scenarioRunSucceeded", false);
                var activeFail = (Action)Invoke(host, "GuardLoverPhotographyAction", (Action)(() => throw expected));
                activeFail();
                Need(driver.Runtime.Status == ScenarioRuntimeStatus.Faulted && driver.Runtime.PendingTicket == null &&
                    ReferenceEquals(driver.Runtime.Error, expected) &&
                    Get(host, "loverPhotography") == null && Get(host, "loverPhotographyRoot") == null,
                    "Active-session photography fault left loverPhotographyRoot stranded.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyNativeBinding()
        {
            var state = new ScenarioGameState();
            LovePlusCameraWork.InitializeNewPlayer(state);
            var photo = new LovePlusPhotographySession(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var first = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            ScenarioRuntime active = first;
            var cameraCalls = 0;
            photo.Configure(commands, _ => cameraCalls++, _ => { }, _ => ScenarioCommandResult.Completed(), () => { },
                validate: c =>
                {
                    if (!ReferenceEquals(c.Runtime, active) || !ReferenceEquals(c.GameState, state))
                        throw new InvalidOperationException("Retired actual photography VM.");
                });
            Need(Execute(first, Call(947, 0u)) == 1 && cameraCalls == 1, "Current947 lost its actual consumer.");
            var second = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Reject(second, 947, 0);
            Need(cameraCalls == 1 && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Foreign947 changed the camera/state.");
            active = second;
            Need(Execute(second, Call(947, 0u)) == 1 && cameraCalls == 2, "New bound VM did not execute.");
            active = null;
            foreach (var id in new[] { 695, 902, 903, 904, 905, 906, 907, 947, 949, 950, 951, 1059, 1112 })
            {
                Reject(first, id, 0);
                Need(cameraCalls == 2 && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Retired photography handler changed state: " + id);
            }
        }

        private static void Reject(ScenarioRuntime runtime, int id, params uint[] arguments)
        {
            try { Execute(runtime, Call(id, arguments)); }
            catch (Exception)
            {
                Need(runtime.Status == ScenarioRuntimeStatus.Faulted && runtime.Error is InvalidOperationException,
                    "Expected the original inactive-binding error before command evaluation.");
                Need(runtime.Error.Message == "Retired actual photography VM.", "A different command failure concealed an unguarded handler.");
                return;
            }
            throw new InvalidOperationException("Inactive photography native executed: " + id);
        }

        public static void VerifyPhotoAuditP1Regressions()
        {
            VerifyAlbum3dsReadOnlyIsolationAndPhotoMail();
            VerifyDokodemoFiveByThreeCropAndBackdropMaskAlignment();
            VerifyStartleWord14TextAndDelayedWhisperAmplitude();
            VerifyInGameCaptureClockResolution();
            Debug.Log("LOVEPLUS_PHOTO_AUDIT_P1_REGRESSIONS_OK");
        }

        private static void VerifyAlbum3dsReadOnlyIsolationAndPhotoMail()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "lp-photo-p1-1-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Match production path layout where "save01.3ds" sorts ASCII-before "save01/" ('.' = 0x2E < '/' = 0x2F).
                var slotPhotos = Path.Combine(tempRoot, "photographs", "save01");
                var imported3dsPhotos = Path.Combine(tempRoot, "save01.3ds", "photographs");
                Directory.CreateDirectory(imported3dsPhotos);

                var idUnknownDate = "11111111111111111111111111111111";
                var idKnown3ds = "22222222222222222222222222222222";
                var fakeJpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9 };

                void WriteImported3dsEntry(string id, int girl, bool dateUnknown, string takenAt)
                {
                    var dir = Path.Combine(imported3dsPhotos, id);
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(Path.Combine(dir, "photo.jpg"), fakeJpeg);
                    var rec = new LovePlusPhotoRecord
                    {
                        id = id,
                        girl = girl,
                        date_unknown = dateUnknown,
                        taken_at = takenAt,
                        width = 400,
                        height = 240,
                        source = "3ds-album",
                        image_extension = ".jpg",
                        favorite = false,
                        is_new = true,
                        original_3ds_metadata = new byte[] { 1, 2, 3, 4 },
                    };
                    File.WriteAllBytes(Path.Combine(dir, "photo.json"), Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(rec)));
                }

                WriteImported3dsEntry(idUnknownDate, -1, true, null);
                WriteImported3dsEntry(idKnown3ds, 0, false, "2026-11-01T12:00:00.0000000");

                string SnapshotDirectory(string dir) => string.Join("\n",
                    Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                        .OrderBy(p => p, StringComparer.Ordinal)
                        .Select(p => p.Substring(dir.Length) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));

                var importedSnapshotBefore = SnapshotDirectory(imported3dsPhotos);
                var album = LovePlusPhotoAlbum.ForSlot(slotPhotos, imported3dsPhotos);
                Need(album.Read().Count == 2 && album.Read().All(e => e.IsAvailable),
                    "P1-1: Imported 3ds-album entries failed initial Read().");

                // 1. Copy-on-write on MarkViewed + Update: roots[0] must shadow roots[1] without mutating <slot>.3ds.
                album.MarkViewed(idKnown3ds);
                album.Update(idKnown3ds, "3DS只读隔离验证", true);
                Need(SnapshotDirectory(imported3dsPhotos) == importedSnapshotBefore,
                    "P1-1: MarkViewed/Update mutated read-only <slot>.3ds directory.");
                Need(File.Exists(Path.Combine(slotPhotos, idKnown3ds, "photo.jpg")),
                    "P1-1: Copy-on-write did not copy photo.jpg into primary writable root.");
                var updatedEntry = album.Read().Single(e => e.Record.id == idKnown3ds);
                Need(updatedEntry.IsAvailable && updatedEntry.Record.title == "3DS只读隔离验证" &&
                     updatedEntry.Record.favorite && updatedEntry.Record.is_new == false,
                    "P1-1: Primary root CoW copy did not shadow <slot>.3ds entry.");

                // 2. SetPhotoMail on date_unknown / girl == -1 imported 3ds-album photo must not brick ReadDirectory.
                album.SetPhotoMail(idUnknownDate, true);
                Need(SnapshotDirectory(imported3dsPhotos) == importedSnapshotBefore,
                    "P1-1: SetPhotoMail mutated read-only <slot>.3ds directory.");
                var asMail = album.Read().Single(e => e.Record.id == idUnknownDate);
                Need(asMail.IsAvailable && asMail.Record.source == "photo-mail" &&
                     asMail.Record.original_source == "3ds-album" &&
                     album.CountPhotoMailEntries() == 1 && album.CountCameraPhotographs() == 1,
                    "P1-1: SetPhotoMail(true) bricked date_unknown / girl==-1 3ds-album photo: " + asMail.Error);

                album.SetPhotoMail(idUnknownDate, false);
                var restored3ds = album.Read().Single(e => e.Record.id == idUnknownDate);
                Need(restored3ds.IsAvailable && restored3ds.Record.source == "3ds-album" &&
                     album.CountPhotoMailEntries() == 0 && album.CountCameraPhotographs() == 2,
                    "P1-1: SetPhotoMail(false) failed to restore 3ds-album source.");

                // 3. Enforce 200-photo camera album cap on SetPhotoMail(id, false).
                album.SetPhotoMail(idUnknownDate, true);
                var png1x1 = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jF6kAAAAASUVORK5CYII=");
                var extraIds = new List<string>();
                for (var i = 0; i < LovePlusPhotoAlbum.MaxCameraPhotographs - 1; i++)
                    extraIds.Add(album.Save(png1x1, new DateTime(2026, 11, 2, 10, 0, 0).AddSeconds(i), 0, 1, 1, "camera").id);
                Need(album.CountCameraPhotographs() == LovePlusPhotoAlbum.MaxCameraPhotographs,
                    "P1-1: Expected 200 camera photos.");
                var capRejected = false;
                try { album.SetPhotoMail(idUnknownDate, false); }
                catch (InvalidOperationException) { capRejected = true; }
                Need(capRejected && album.CountCameraPhotographs() == LovePlusPhotoAlbum.MaxCameraPhotographs,
                    "P1-1: SetPhotoMail(false) overflowed past 200-photo camera album cap.");

                // Free 1 camera slot -> SetPhotoMail(false) succeeds cleanly.
                Need(album.Delete(extraIds[0]), "P1-1: Failed to delete 1 extra camera photo.");
                album.SetPhotoMail(idUnknownDate, false);
                Need(album.CountCameraPhotographs() == LovePlusPhotoAlbum.MaxCameraPhotographs,
                    "P1-1: SetPhotoMail(false) did not succeed after freeing 1 camera slot.");

                // 4. Delete imported 3ds-album photo (even after CoW) records tombstone without deleting from <slot>.3ds.
                Need(album.Delete(idUnknownDate), "P1-1: Delete(idUnknownDate) returned false.");
                Need(!album.Delete(idUnknownDate), "P1-1: Second Delete(idUnknownDate) must return false.");
                Need(SnapshotDirectory(imported3dsPhotos) == importedSnapshotBefore,
                    "P1-1: Delete mutated read-only <slot>.3ds directory.");
                Need(File.Exists(Path.Combine(slotPhotos, ".deleted-3ds-photos.json")),
                    "P1-1: Delete did not write tombstone list in writable root.");
                Need(album.Read().All(e => e.Record.id != idUnknownDate),
                    "P1-1: Deleted 3ds-album photo reappeared from <slot>.3ds.");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static void VerifyDokodemoFiveByThreeCropAndBackdropMaskAlignment()
        {
            // 1. Portrait 120x90 sensor rotated 90 CW -> 90x120 (3:4), cropped to exact 5:3 -> 90x54 (no 2.22x squash).
            var rawSensor = new Color32[120 * 90];
            for (var i = 0; i < rawSensor.Length; i++) rawSensor[i] = new Color32(40, 80, 120, 255);
            var upright = LovePlusDokodemoDateUi.TransformPixels32(
                rawSensor, 120, 90, 90, verticallyMirrored: false, horizontallyMirrored: false,
                out var upW, out var upH);
            Need(upW == 90 && upH == 120, "P1-2: Expected 90x120 upright dimensions.");
            var cropped = LovePlusDokodemoDateUi.CropPixels32ToAspect(
                upright, upW, upH, LovePlusDokodemoDateUi.DokodemoPhotoAspect,
                out var cropW, out var cropH);
            Need(cropW == 90 && cropH == 54 && cropped.Length == 90 * 54 &&
                 LovePlusDokodemoDateUi.IsFiveByThreeAspect(cropW, cropH),
                $"P1-2: Expected 90x54 5:3 center crop, got {cropW}x{cropH}.");

            // 2. Front-camera 270 CW rotation + horizontallyMirrored must mirror left-right in upright space (not upside-down!).
            var frontSrc = new Color32[4 * 2]; // srcW=4, srcH=2 -> rotated 270 CW gives dstW=2, dstH=4
            // Without H-mirror at angle=270: (dx=0, dy=0) reads sx=0, sy=srcH-1-0=1 -> index 1*4+0 = 4; (dx=1, dy=0) reads sx=0, sy=0 -> index 0.
            frontSrc[4] = new Color32(250, 10, 10, 255); // unmirrored left-bottom
            frontSrc[0] = new Color32(10, 250, 10, 255); // unmirrored right-bottom
            var unmirrored = LovePlusDokodemoDateUi.TransformPixels32(frontSrc, 4, 2, 270, false, false, out var fw, out var fh);
            var mirrored = LovePlusDokodemoDateUi.TransformPixels32(frontSrc, 4, 2, 270, false, true, out var mfw, out var mfh);
            Need(fw == 2 && fh == 4 && mfw == 2 && mfh == 4, "P1-2: Unexpected 270 rotation size.");
            Need(unmirrored[0].r == 250 && unmirrored[1].g == 250 &&
                 mirrored[0].g == 250 && mirrored[1].r == 250,
                "P1-2: Front-camera 270 CW horizontal mirror did not mirror left-right in upright display space.");

            // 3. NormalizeImportedPhotoBytes crops upright 3:4 PNG (<= MaxImportedPhotoEdge, orientation=1) to 5:3.
            var portraitTex = new Texture2D(90, 120, TextureFormat.RGB24, false);
            var sampleCheckTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            var maskTex = new Texture2D(160, 96, TextureFormat.R8, false);
            var bgHost = new GameObject("P1-2 Dokodemo Backdrop Alignment Host");
            bgHost.SetActive(false);
            try
            {
                var portraitPng = portraitTex.EncodeToPNG();
                var normalizedJpg = LovePlusDokodemoDateUi.NormalizeImportedPhotoBytes(portraitPng, 1024);
                Need(normalizedJpg != null && sampleCheckTex.LoadImage(normalizedJpg) &&
                     sampleCheckTex.width == 90 && sampleCheckTex.height == 54,
                    $"P1-2: NormalizeImportedPhotoBytes did not crop 90x120 portrait to 90x54 5:3 (got {sampleCheckTex.width}x{sampleCheckTex.height}).");

                var samplePng = LovePlusDokodemoDateUi.GenerateSampleLandscapePng(0, 1);
                Need(sampleCheckTex.LoadImage(samplePng) && sampleCheckTex.width == 320 && sampleCheckTex.height == 192,
                    "P1-2: GenerateSampleLandscapePng must be 320x192 (5:3).");

                // 4. Course playback backdrop controller normalizes legacy non-5:3 textures so sprite & mask UVs match 1:1.
                var camGo = new GameObject("WorldCam", typeof(Camera));
                camGo.transform.SetParent(bgHost.transform, false);
                var srGo = new GameObject("BackdropSprite", typeof(SpriteRenderer));
                srGo.transform.SetParent(camGo.transform, false);
                var sr = srGo.GetComponent<SpriteRenderer>();
                var bgCtrl = bgHost.AddComponent<LovePlusBackgroundPresentationController>();
                typeof(LovePlusBackgroundPresentationController).GetField("worldCamera", Private).SetValue(bgCtrl, camGo.GetComponent<Camera>());
                typeof(LovePlusBackgroundPresentationController).GetField("spriteRenderer", Private).SetValue(bgCtrl, sr);
                bgCtrl.SetDokodemoPhotoBackdrop(portraitTex, true);
                bgCtrl.SetDokodemoForegroundMask(portraitTex, maskTex, true);
                Need(sr.sprite != null &&
                     Mathf.RoundToInt(sr.sprite.rect.width) == 90 &&
                     Mathf.RoundToInt(sr.sprite.rect.height) == 54 &&
                     bgCtrl.HasDokodemoForegroundMask,
                    "P1-2: SetDokodemoPhotoBackdrop did not normalize legacy 3:4 texture to 5:3 matching 160x96 mask.");
                bgCtrl.ClearDokodemoCompositing();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(portraitTex);
                UnityEngine.Object.DestroyImmediate(sampleCheckTex);
                UnityEngine.Object.DestroyImmediate(maskTex);
                UnityEngine.Object.DestroyImmediate(bgHost);
            }
        }

        private static void VerifyStartleWord14TextAndDelayedWhisperAmplitude()
        {
            foreach (var text in new[] { "哇", "吓", "ワ", "わ" })
            {
                Need(LovePlusPhotographyTextInput.TryRecognize(text, out var id) && id == 14,
                    "P1-3: Text recognition failed for startle word 14: " + text);
            }

            // 1. Text panel synthetic speech amplitude window -> EventFifteenWithAmplitude == true -> 330 -> 331.
            var micInput = new LovePlusPhotographyInput();
            micInput.ObserveRecognitionActive(true);
            var textAmp10 = LovePlusPhotographyInput.ResolveRecognitionAmplitudeWindow(
                new int[10], hasRecognitionResult: true, LovePlusPhotographyInput.SyntheticSpeechAmplitude);
            micInput.Update(true, true, 14, textAmp10, 1f / 60f);
            Need(micInput.EventFifteenWithAmplitude && !micInput.SustainedAmplitude,
                "P1-3: Text panel word 14 did not set EventFifteenWithAmplitude.");

            // 2. Delayed Whisper ASR transcript (live CopyAmplitudeHistory10 is all 0s & EnableBlowSetting is false).
            using (var micSvc = new LovePlusMicrophoneService { EnableBlowSetting = false, DisableHardwareMicrophoneForTests = true })
            {
                var delayedTranscript = new LovePlusBilingualTranscript(
                    "ワ", 0.92f, 0.02f, "哇", 0.95f, 0.01f, 420.0, 1,
                    peakAmplitude: 0.24f, nativePeakVolume: 28);
                Need(LovePlusPhotographyTextInput.TryMatchTranscript(delayedTranscript, out var matchedId) && matchedId == 14,
                    "P1-3: TryMatchTranscript did not match word 14.");
                var segAmp = micSvc.ResolveTranscriptSpeechAmplitude(in delayedTranscript);
                Need(segAmp > 0, "P1-3: ResolveTranscriptSpeechAmplitude returned 0 for voiced transcript.");
                var asrAmp10 = LovePlusPhotographyInput.ResolveRecognitionAmplitudeWindow(
                    new int[10], hasRecognitionResult: true, segAmp);
                micInput.Update(true, true, matchedId, asrAmp10, 1f / 60f);
                Need(micInput.EventFifteenWithAmplitude,
                    "P1-3: Delayed Whisper ASR word 14 did not produce EventFifteenWithAmplitude.");

                var feedback = new LovePlusPhotographyFeedback(0, 0, 2, 8, 180);
                feedback.Decision.Flags[0] = 2;
                feedback.Recognize(matchedId);
                var saw330 = false;
                var saw331 = false;
                for (var frame = 0; frame < 180; frame++)
                {
                    feedback.Step(new LovePlusPhotographyFeedback.Input
                    {
                        Seconds = 1f / 60f,
                        HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                        HipPosition = new float[] { 0, 150, 0 },
                        CameraPosition = new float[] { 0, 150, 200 },
                        CameraTarget = new float[] { 0, 150, 0 },
                        EventFifteenWithAmplitude = frame == 0 && micInput.EventFifteenWithAmplitude,
                        Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true),
                    });
                    if (feedback.Action.CurrentAction == 330) saw330 = true;
                    if (feedback.ActionNumber == 331) { saw331 = true; break; }
                }
                Need(saw330 && saw331, "P1-3: Task88 330->331 startle action did not fire from delayed ASR amplitude.");
            }
        }

        private static void VerifyInGameCaptureClockResolution()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "lp-photo-p1-4-" + Guid.NewGuid().ToString("N"));
            var hostGo = new GameObject("P1-4 Photography Clock Host");
            hostGo.SetActive(false);
            try
            {
                var host = hostGo.AddComponent<LovePlusDemoBootstrap>();
                var hardwareNow = new DateTime(2026, 11, 5, 14, 20, 0);
                Set(host, "loverEditorClock", (Func<DateTime>)(() => hardwareNow));

                var store = new LovePlusJsonSaveStore(Path.Combine(tempRoot, "saves"));
                var persistent = new LovePlusPersistentSession(store, "save01", () => hardwareNow);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening();
                persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(
                    0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                persistent.StoryMode.SetPhase(LovePlusStoryModePhase.LoverHome);

                var syncOffset = TimeSpan.FromHours(3);
                typeof(LovePlusLoverClockSynchronizationState)
                    .GetMethod("SetOffset", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(new LovePlusLoverClockSynchronizationState(persistent.ScenarioState), new object[] { syncOffset });
                Set(host, "persistentSession", persistent);

                // 1. RTM + VrCamera LoverLocalNow must include LovePlusLoverClockSynchronizationState offset (+3h).
                var expectedSynced = hardwareNow + syncOffset;
                var loverLocalNow = (DateTime)typeof(LovePlusDemoBootstrap)
                    .GetProperty("LoverLocalNow", Private).GetValue(host);
                Need(loverLocalNow == expectedSynced && host.ResolvePhotographyCaptureClock() == expectedSynced,
                    $"P1-4: Expected synced LoverLocalNow {expectedSynced:O}, got {host.ResolvePhotographyCaptureClock():O}.");

                // 2. Skip Mode must stamp photographs with skipSession.ActionClock instead of wall clock.
                var skipEntryClock = new DateTime(2026, 12, 24, 9, 15, 0);
                var storyHost = new LovePlusStoryModeSession(
                    persistent.Progression,
                    persistent.ScenarioState,
                    persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(),
                    new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources()));
                storyHost.InitializeLoverHome(observedTime: skipEntryClock);
                var fixture = persistent.Save();
                fixture.progression.profile_confession_date = skipEntryClock.ToString("O");
                store.Save(persistent.SlotName, fixture);
                Need(persistent.TryLoad(), "P1-4: Failed to reload Skip baseline fixture.");
                var baseline = persistent.Save();
                var skipResolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
                var skip = new LovePlusSkipSession(baseline, skipEntryClock, skipResolver, () => skipEntryClock);
                var playModeEnum = typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic);
                Set(host, "skipSession", skip);
                Set(host, "activePlayMode", Enum.Parse(playModeEnum, "Skip"));
                Need(host.ResolvePhotographyCaptureClock() == skip.ActionClock,
                    $"P1-4: Skip Mode capture clock {host.ResolvePhotographyCaptureClock():O} != skip.ActionClock {skip.ActionClock:O}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hostGo);
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static object Get(object host, string name) => typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(host);
        private static void Set(object host, string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
        private static object Invoke(object host, string name, params object[] values) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, values);
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
