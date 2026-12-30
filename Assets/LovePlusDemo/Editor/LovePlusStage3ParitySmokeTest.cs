using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStage3ParitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyFaceWindowCatalogAndAvoidance();
            VerifyTableFoodSortingAndViewportLinkage();
            VerifyRegularCharacterOutlineSetting();
            VerifySf2AdsrEnvelope();
            VerifyPhotoMailBonusGallerySuntanKonamiAndBookMonth();
            Debug.Log("LOVEPLUS_STAGE3_PARITY_SMOKE_OK");
        }

        private static void VerifyFaceWindowCatalogAndAvoidance()
        {
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(0) == null,
                "Selector 0 must dismiss FaceWindow rather than resolve a texture.");
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(1, LovePlusFaceWindowCatalog.ComputeSeason(4)) ==
                 "Package_04131/sc_00_a.png",
                "Selector 1 did not resolve Package_04131/sc_00_a.png.");

            // Dynamic selector 57 (seasonal summer=0 -> index 2, non-summer -> index 1)
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(57, LovePlusFaceWindowCatalog.ComputeSeason(4)) ==
                 "Package_04131/sc_00_a.png",
                "Selector 57 spring default mismatch.");
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(57, LovePlusFaceWindowCatalog.ComputeSeason(7)) ==
                 "Package_04131/sc_00_b.png",
                "Selector 57 summer variant mismatch.");

            // Dynamic selector 67 (Rinko flag 0x02000019 = 1 -> index 35 = sc_13_d.png)
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(67, 1, flag02000019: 1u) ==
                 "Package_04131/sc_13_d.png",
                "Selector 67 Rinko flag-1 mismatch.");

            // Dynamic selector 70 (Nene flag 0x03000016 = 1 -> index 50 = sc_19_b.png)
            Need(LovePlusFaceWindowCatalog.ResolveArtworkPath(70, 2, flag03000016: 1u) ==
                 "Package_04131/sc_19_b.png",
                "Selector 70 Nene flag-1 mismatch.");

            // Presenter face-avoidance & +0xdce auto-dismiss contract
            var canvasRoot = new GameObject("FaceWindow Test Canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvasRect = (RectTransform)canvasRoot.transform;
                canvasRect.sizeDelta = new Vector2(240f, 426f);
                var hostObj = new GameObject("Dialogue Host", typeof(RectTransform));
                hostObj.transform.SetParent(canvasRoot.transform, false);
                var hostRect = (RectTransform)hostObj.transform;
                hostRect.anchorMin = Vector2.zero;
                hostRect.anchorMax = Vector2.one;
                hostRect.sizeDelta = Vector2.zero;

                var presenter = hostObj.AddComponent<LovePlusFaceWindowPresenter>();
                presenter.Initialize(hostRect, null, null, null, null, () => null, () => null);

                // Default unobstructed slot prefers LowerLeftAboveDialogue (matches original 3DS left side).
                var defaultSlot = LovePlusFaceWindowPresenter.ChooseBestSlot(
                    new Rect(-120f, -213f, 240f, 426f),
                    dialogueTopY: -78f,
                    topBarBottomY: 175f,
                    topLeftClearY: 175f,
                    topRightClearY: 175f,
                    uiObstacles: Array.Empty<Rect>(),
                    hasFace: true,
                    faceRect: new Rect(-30f, 40f, 60f, 60f),
                    currentSlot: LovePlusFaceWindowPresenter.PlacementSlot.LowerLeftAboveDialogue,
                    forceImmediate: true,
                    out _);
                Need(defaultSlot == LovePlusFaceWindowPresenter.PlacementSlot.LowerLeftAboveDialogue,
                    "Unobstructed FaceWindow should prefer LowerLeftAboveDialogue.");

                // When the heroine's projected face overlaps lower-left (-110..-30, -80..0),
                // smart placement must shift away from LowerLeftAboveDialogue so her face is never occluded.
                var avoidedSlot = LovePlusFaceWindowPresenter.ChooseBestSlot(
                    new Rect(-120f, -213f, 240f, 426f),
                    dialogueTopY: -78f,
                    topBarBottomY: 175f,
                    topLeftClearY: 175f,
                    topRightClearY: 175f,
                    uiObstacles: Array.Empty<Rect>(),
                    hasFace: true,
                    faceRect: new Rect(-110f, -75f, 75f, 75f),
                    currentSlot: LovePlusFaceWindowPresenter.PlacementSlot.LowerLeftAboveDialogue,
                    forceImmediate: true,
                    out _);
                Need(avoidedSlot != LovePlusFaceWindowPresenter.PlacementSlot.LowerLeftAboveDialogue,
                    "FaceWindow failed to avoid overlapping the heroine's projected face.");

                presenter.RequestSelector(1u, 1, 0u, 0u);
                Need(presenter.IsArmedForNextDialogueLine && presenter.TargetDirectIndex == 1u,
                    "RequestSelector(1) must arm +0xdce for the immediate dialogue line.");
                presenter.OnDialogueLineStarting();
                Need(!presenter.IsArmedForNextDialogueLine && presenter.TargetDirectIndex == 1u,
                    "First dialogue line after 583 must consume +0xdce while keeping FaceWindow visible.");
                presenter.OnDialogueLineStarting();
                Need(presenter.TargetDirectIndex == 0u,
                    "Subsequent dialogue line without 583 must auto-dismiss FaceWindow.");

                presenter.ClearImmediate();
                Need(!presenter.IsVisible && presenter.DisplayedDirectIndex == 0u,
                    "ClearImmediate should clear active FaceWindow state.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasRoot);
            }
        }

        private static void VerifyTableFoodSortingAndViewportLinkage()
        {
            var camObj = new GameObject("Stage3 Camera Test", typeof(Camera));
            var bgObj = new GameObject("Stage3 Background Test");
            try
            {
                var camController = camObj.AddComponent<LovePlusCameraPresentationController>();
                var bgController = bgObj.AddComponent<LovePlusBackgroundPresentationController>();
                bgController.BindSeatedTableViewportShift(() => camController.AppliedSeatedTableViewportShift);
                Need(camController.AppliedSeatedTableViewportShift == Vector2.zero,
                    "Initial seated-table viewport shift should be Vector2.zero.");

                // Verify back-to-front food ordering helper uses native descending camera distance.
                var order = LovePlusNativeSceneSort.Order(new[] { -1.2f, -4.8f, -2.5f });
                Need(order.SequenceEqual(new[] { 1, 2, 0 }),
                    "Native scene back-to-front distance sort order mismatch.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bgObj);
                UnityEngine.Object.DestroyImmediate(camObj);
            }
        }

        private static void VerifyRegularCharacterOutlineSetting()
        {
            var settings = LovePlusGameSettingsStore.Load();
            var original = settings.EnableCharacterOutline;
            try
            {
                settings.EnableCharacterOutline = false;
                LovePlusGameSettingsStore.Save(settings);
                var reloaded = LovePlusGameSettingsStore.Load();
                Need(!reloaded.EnableCharacterOutline, "EnableCharacterOutline=false did not persist.");
                reloaded.ResetGraphics();
                Need(reloaded.EnableCharacterOutline, "ResetGraphics must restore EnableCharacterOutline=true.");
            }
            finally
            {
                settings.EnableCharacterOutline = original;
                LovePlusGameSettingsStore.Save(settings);
            }
        }

        private static void VerifySf2AdsrEnvelope()
        {
            var env = new LovePlusSf2Articulation(
                delaySeconds: 0f,
                attackSeconds: 0.04f,
                holdSeconds: 0.02f,
                decaySeconds: 0.10f,
                sustainLevel: 0.5f,
                releaseSeconds: 0.08f,
                vibratoDelaySeconds: 0.05f,
                vibratoFrequencyHz: 6f,
                vibratoDepthSemitones: 0.25f);
            Need(env.ReleaseSeconds >= LovePlusSf2Articulation.MinimumAntiClickReleaseSeconds,
                "SF2 articulation must enforce anti-click minimum release floor.");
            Need(Mathf.Approximately(env.EvaluateAmplitude(0.02, null), 0.5f),
                "SF2 attack midpoint amplitude mismatch.");
            Need(Mathf.Approximately(env.EvaluateAmplitude(0.25, null), 0.5f),
                "SF2 sustain plateau amplitude mismatch.");
            var midRelease = env.EvaluateAmplitude(0.25, 0.04);
            Need(midRelease > 0.05f && midRelease < 0.5f,
                "SF2 quadratic release tail midpoint out of range: " + midRelease);
            Need(Mathf.Approximately(env.EvaluateAmplitude(0.25, 0.09), 0f),
                "SF2 release tail must reach zero after ReleaseSeconds.");
        }

        private static void VerifyPhotoMailBonusGallerySuntanKonamiAndBookMonth()
        {
            // 1. Native Photo Mail independent 120-slot storage
            var tempDir = Path.Combine(Path.GetTempPath(), "lp-stage3-photomail-" + Guid.NewGuid().ToString("N"));
            var tex = new Texture2D(8, 8, TextureFormat.RGB24, false);
            try
            {
                var png = ImageConversion.EncodeToPNG(tex);
                var album = new LovePlusPhotoAlbum(tempDir);
                var taken = new DateTime(2014, 8, 12, 15, 30, 0, DateTimeKind.Local);
                var record = album.SaveGeneratedPhotoMail(png, taken, 0, 240, 320, mailSlotIndex: 5);
                Need(record != null && record.source == "photo-mail" && record.mail_slot_index == 5,
                    "SaveGeneratedPhotoMail did not persist photo-mail metadata.");
                Need(album.CountPhotoMailEntries() == 1 && album.CountCameraPhotographs() == 0,
                    "Photo mail must count toward the 120-entry photo-mail bank, not the 200-entry camera bank.");
                var filtered = LovePlusPhotoAlbum.Filter(album.Read(), LovePlusPhotoAlbumFilter.PhotoMail, taken);
                Need(filtered.Count == 1 && filtered[0].Record.id == record.id,
                    "PhotoMail filter did not include generated photo-mail attachment.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }

            // 2. 255 Bonus Collection Catalog & Gallery UI
            var bonusCatalog = LovePlusBonusCollectionCatalog.CreateDefault();
            Need(bonusCatalog.AllEntries.Count == 255 && LovePlusBonusCollectionCatalog.PageCount == 29,
                "Bonus Collection catalog must contain 255 entries across 29 pages.");
            var bonusState = new ScenarioGameState();
            var inv = LovePlusLoverItemInventory.CreateNew();
            LovePlusLoverSharedStock.InitializeNewPlayer(bonusState);
            new LovePlusLoverSharedStock(bonusState, inv).Acquire(0, 0, new DateTime(2014, 5, 1));
            inv.specialAccessoryOwned[3] = true;
            var bonusProgress = new LovePlusBonusCollectionProgress(bonusCatalog);
            Need(bonusProgress.MergeFrom(bonusState, inv) &&
                 bonusProgress.IsUnlocked(0) &&
                 bonusProgress.IsUnlocked(64 + 36 + 30 + 3) &&
                 bonusProgress.UnlockedCount == 2,
                "Bonus Collection progress failed to merge SharedStock and Received accessory unlocks.");

            // 3. Dynamic Suntan exposure & multi-day decay
            var appearance = LovePlusLoverAppearanceState.CreateNew();
            appearance.EnsureInitializedForFashion(0, 0);
            var exposureKind = LovePlusLoverDateOutfitCompletion.ExposureKind(80);
            appearance.CommitExposure(exposureKind, loverMode: true);
            appearance.CommitExposure(exposureKind, loverMode: true);
            var suntanned = appearance.suntan_26b;
            Need(suntanned > 0, "Swimsuit sun exposure did not increase suntan_26b.");
            appearance.AdvanceDays(45, loverMode: true, seasonBoundary: true);
            Need(appearance.suntan_26b < suntanned, "Multi-day advancement did not decay suntan_26b.");

            // 4. Konami Command (957 / 956 / 955) & bare CreateDefault invariant
            var bareRegistry = LovePlusNativeCommands.CreateDefault(null);
            var bareVm = new ScenarioRuntime(new ScenarioGameState(), bareRegistry);
            var bare957 = new ScenarioObjectIr
            {
                index = 0,
                route = new ScenarioDispatchRoute(),
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L0",
                        offset = 0,
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function = "alternateKonamiCommand",
                                function_id = 957,
                                argument_count = 0,
                                source_offsets = new[] { 0, 2 },
                                arguments = Array.Empty<ScenarioArgument>()
                            }
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = new ScenarioExpression { kind = "constant", value = 0 }
                        }
                    }
                }
            };
            Need(bareVm.Start(bare957, 0) == ScenarioRuntimeStatus.Completed &&
                 bareVm.RegisteredAsyncCommands.Count == 0,
                "Bare CreateDefault 957 must stay synchronous without mutating RegisteredAsyncCommands.");

            var konami = new LovePlusKonamiCommandSession();
            var konamiCompletedCount = 0;
            konami.Completed += () => konamiCompletedCount++;
            konami.StartAlternateKonamiCommand();
            // Include an extra leading Up to test KMP prefix recovery [Up, Up, Up, Down, Down, Left, Right, Left, Right, B, A].
            konami.PushInput(KonamiCommandToken.Up);
            foreach (var token in LovePlusKonamiCommandSession.CanonicalSequence)
                konami.PushInput(token);
            Need(konami.Status == 1u && !konami.IsActive && konamiCompletedCount == 1,
                "Konami 10-step detector failed KMP prefix match.");
            konami.Terminate();
            Need(konami.Status == 0u && !konami.IsActive, "Konami Terminate did not reset status.");

            // 5. Reading Month (BookMonth: 887, 888, 889, 922, 936, 1086)
            var bmState = new ScenarioGameState();
            bmState.WriteU8Flag(0x040000f6u, 3u);
            var bmRegistry = new NativeCommandRegistry();
            var bmVm = new ScenarioRuntime(bmState, bmRegistry);
            var bookMonth = new LovePlusBookMonthSession();
            LovePlusLplusReadingMonthContext observedContext = null;
            var startClock = new DateTime(2014, 10, 5, 9, 0, 0);
            bookMonth.Configure(bmRegistry, bmVm, () => startClock, ctx => observedContext = ctx);

            var bmIr = new ScenarioObjectIr
            {
                index = 0,
                route = new ScenarioDispatchRoute(),
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L0",
                        offset = 0,
                        operations = new[]
                        {
                            new ScenarioOperation { op = "call_native", function = "bookMonthSetStart", function_id = 922, argument_count = 0, source_offsets = new[] { 0, 2 }, arguments = Array.Empty<ScenarioArgument>() },
                            new ScenarioOperation
                            {
                                op = "call_native", function = "setBookMonthSelectMenu", function_id = 936, argument_count = 1, source_offsets = new[] { 2, 4 },
                                arguments = new[] { new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 2 } } }
                            },
                            new ScenarioOperation { op = "call_native", function = "bookMonthStart", function_id = 887, argument_count = 0, source_offsets = new[] { 4, 6 }, arguments = Array.Empty<ScenarioArgument>() },
                            new ScenarioOperation { op = "call_native", function = "bookMonthCheckEnd", function_id = 888, argument_count = 0, source_offsets = new[] { 6, 8 }, arguments = Array.Empty<ScenarioArgument>() },
                            new ScenarioOperation { op = "call_native", function = "bookMonthGetSpotIdReading", function_id = 1086, argument_count = 0, source_offsets = new[] { 8, 10 }, arguments = Array.Empty<ScenarioArgument>() },
                            new ScenarioOperation { op = "call_native", function = "bookMonthEnd", function_id = 889, argument_count = 0, source_offsets = new[] { 10, 12 }, arguments = Array.Empty<ScenarioArgument>() }
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = new ScenarioExpression { kind = "constant", value = 0 }
                        }
                    }
                }
            };
            Need(bmVm.Start(bmIr, 0) == ScenarioRuntimeStatus.Completed, "BookMonth VM test failed: " + bmVm.Error);
            Need(observedContext != null && observedContext.State == 1 && observedContext.OriginMilliseconds != 0,
                "922 bookMonthSetStart did not publish ReadingMonth runtime context.");
            Need(bmState.ReadU8Flag(0x0400021au) == 3u, "887 bookMonthStart did not sync 0x040000f6 -> 0x0400021a.");
            Need(bmVm.RegisteredAsyncCommands.Contains(888u), "888 bookMonthCheckEnd did not register async wait.");
            Need(!bookMonth.IsChildActive, "889 bookMonthEnd did not retire active BookMonth child.");
        }

        private static void Need(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
