using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusVrCameraSmokeTest
    {
        public static void RunFromCommandLine()
        {
            EnsureContentRootMounted();
            VerifyExperimentalSettingsPersistenceAndGating();
            VerifyColdBootLplusAppearanceParityAndUmbrellaSuppression();
            VerifyBackdropUvMapping();
            VerifyPoseCatalogExtraction();
            VerifyMobileCameraUiAndPoseSheet();
            VerifyCompositeCaptureRenderAndAlbumSave();
            VerifyBlitBridgeOrientationAndRearCameraSelection();
            var reviewOut = Environment.GetEnvironmentVariable("LOVEPLUS_VR_CAMERA_REVIEW_OUT");
            if (!string.IsNullOrWhiteSpace(reviewOut))
                RenderUiReviewScreenshots(reviewOut);
            Debug.Log("LOVEPLUS_VR_CAMERA_SMOKE_OK");
        }

        private static void EnsureContentRootMounted()
        {
            if (LovePlusResources.MountedRoot != null)
                return;
            var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrWhiteSpace(contentRoot))
            {
                var candidate = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "resource"));
                if (Directory.Exists(candidate))
                    contentRoot = candidate;
            }
            if (!string.IsNullOrWhiteSpace(contentRoot) && Directory.Exists(contentRoot))
            {
                var mount = LovePlusResources.Mount(contentRoot);
                while (mount.MoveNext()) { }
            }
        }

        private static void VerifyExperimentalSettingsPersistenceAndGating()
        {
            // 1. Settings persistence round-trip & defaults
            const string prefKey = "LovePlus.Settings.EnableExperimentalVrCamera";
            var hadPref = PlayerPrefs.HasKey(prefKey);
            var prevPref = hadPref ? PlayerPrefs.GetInt(prefKey, 0) : 0;
            try
            {
                var initial = new LovePlusGameSettingsState();
                Need(!initial.EnableExperimentalVrCamera, "EnableExperimentalVrCamera must default to false.");

                PlayerPrefs.DeleteKey(prefKey);
                var fresh = LovePlusGameSettingsStore.Load();
                Need(!fresh.EnableExperimentalVrCamera, "Fresh LovePlusGameSettingsStore.Load() must default EnableExperimentalVrCamera to false.");

                fresh.EnableExperimentalVrCamera = true;
                LovePlusGameSettingsStore.Save(fresh);

                var loaded = LovePlusGameSettingsStore.Load();
                Need(loaded.EnableExperimentalVrCamera, "EnableExperimentalVrCamera did not round-trip through SettingsStore.");

                loaded.ResetToDefaults();
                Need(!loaded.EnableExperimentalVrCamera, "ResetToDefaults must reset EnableExperimentalVrCamera to false.");
                LovePlusGameSettingsStore.Save(loaded);
                Need(!LovePlusGameSettingsStore.Load().EnableExperimentalVrCamera,
                    "Reset EnableExperimentalVrCamera did not persist as false.");
            }
            finally
            {
                if (hadPref) PlayerPrefs.SetInt(prefKey, prevPref);
                else PlayerPrefs.DeleteKey(prefKey);
                PlayerPrefs.Save();
            }

            // 2. Lover-mode-only + Experimental toggle menu gating on LovePlusDemoBootstrap
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var host = new GameObject("VR Camera Menu Gating Host");
            host.SetActive(false);
            Canvas canvas = null;
            var tempSaveRoot = Path.Combine(Path.GetTempPath(), "lp-vr-cam-gate-" + Guid.NewGuid().ToString("N"));
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var type = typeof(LovePlusDemoBootstrap);
                var settingsState = new LovePlusGameSettingsState { EnableExperimentalVrCamera = false };
                type.GetField("gameSettings", flags).SetValue(bootstrap, settingsState);
                type.GetField("uiFont", flags).SetValue(bootstrap,
                    LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                type.GetField("debugEnvironmentOverride", flags).SetValue(bootstrap, (Func<bool>)(() => false));

                type.GetMethod("CreateCanvas", flags).Invoke(bootstrap, null);
                canvas = (Canvas)type.GetField("canvas", flags).GetValue(bootstrap);
                var titleRoot = new GameObject("Title Screen", typeof(RectTransform));
                titleRoot.transform.SetParent(canvas.transform, false);
                type.GetField("titleRoot", flags).SetValue(bootstrap, titleRoot);

                var overlay = host.AddComponent<LovePlusGameSettingsOverlay>();
                overlay.Initialize(canvas.transform,
                    (Font)type.GetField("uiFont", flags).GetValue(bootstrap),
                    settingsState,
                    _ => { });
                type.GetField("settingsOverlay", flags).SetValue(bootstrap, overlay);
                type.GetField("gameSettingsOverlayBuilt", flags).SetValue(bootstrap, true);
                type.GetMethod("CreateTitleOptions", flags).Invoke(bootstrap, null);

                // Title Options must NEVER include Lover VR Camera even when experimental toggle is ON
                settingsState.EnableExperimentalVrCamera = true;
                type.GetMethod("RefreshTitleOptionsLayout", flags).Invoke(bootstrap, null);
                Need(titleRoot.GetComponentsInChildren<Button>(true).All(b => b.name != "Lover VR Camera"),
                    "Title Options must never expose VR Camera.");

                // Friend Mode session (LoverMode.IsActive == false): must NOT show VR Camera
                var store = new LovePlusJsonSaveStore(tempSaveRoot);
                var friendSession = new LovePlusPersistentSession(store);
                type.GetField("persistentSession", flags).SetValue(bootstrap, friendSession);
                Need(!bootstrap.IsLoverVrCameraMenuAvailable,
                    "VR Camera menu must remain unavailable in Friend Mode even when experimental switch is ON.");

                // Lover Mode session with experimental switch OFF: must NOT show VR Camera
                var loverSession = new LovePlusPersistentSession(store);
                loverSession.Progression.LoverMode.CompleteConfession(
                    0, loverSession.Progression.Relationship(0u), loverSession.Progression.Calendar.OriginalDate);
                type.GetField("persistentSession", flags).SetValue(bootstrap, loverSession);

                settingsState.EnableExperimentalVrCamera = false;
                Need(!bootstrap.IsLoverVrCameraMenuAvailable,
                    "VR Camera menu must remain hidden in Lover Mode while experimental switch is OFF.");
                type.GetMethod("ShowLoverSettingsMenu", flags).Invoke(bootstrap, new object[] { false });
                var loverMenuRoot = (GameObject)type.GetField("loverInventoryRoot", flags).GetValue(bootstrap);
                Need(loverMenuRoot.GetComponentsInChildren<Button>(true).All(b => b.name != "Lover VR Camera"),
                    "Lover Settings Menu must omit VR Camera when experimental toggle is OFF.");

                // Lover Mode session with experimental switch ON: MUST show VR Camera (in both Realtime and Skip settings)
                settingsState.EnableExperimentalVrCamera = true;
                Need(bootstrap.IsLoverVrCameraMenuAvailable,
                    "VR Camera menu must be available in Lover Mode when experimental switch is ON.");
                type.GetMethod("ShowLoverSettingsMenu", flags).Invoke(bootstrap, new object[] { false });
                loverMenuRoot = (GameObject)type.GetField("loverInventoryRoot", flags).GetValue(bootstrap);
                var vrBtn = loverMenuRoot.GetComponentsInChildren<LovePlusOptionMenuItem>(true)
                    .FirstOrDefault(b => b.name == "Lover VR Camera");
                Need(vrBtn != null && vrBtn.Label.text == "VR 摄影",
                    "Lover Settings Menu must display 'VR 摄影' when experimental switch is ON in Lover Mode.");
            }
            finally
            {
                if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
                if (Directory.Exists(tempSaveRoot)) Directory.Delete(tempSaveRoot, recursive: true);
            }
        }

        private static void VerifyColdBootLplusAppearanceParityAndUmbrellaSuppression()
        {
            // Mount local content root or bootstrap JSON catalogs so Fashion & L+ tables are available.
            var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrWhiteSpace(contentRoot))
            {
                var candidate = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "resource"));
                if (Directory.Exists(candidate))
                    contentRoot = candidate;
            }
            if (!string.IsNullOrWhiteSpace(contentRoot) && Directory.Exists(contentRoot) && LovePlusResources.MountedRoot == null)
            {
                var mount = LovePlusResources.Mount(contentRoot);
                while (mount.MoveNext()) { }
            }

            string fashionJson = null;
            var fashionTextAsset = LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_fashion_v1");
            if (fashionTextAsset != null)
            {
                fashionJson = fashionTextAsset.text;
            }
            else
            {
                var externalPath = Path.Combine(LovePlusExternalContentRoot.DefaultPath, "performance", "unity_fashion_v1.json");
                var bootstrapPath = Path.GetFullPath("unity-assets/bootstrap/LovePlusDemo/Runtime/unity_fashion_v1.json");
                if (File.Exists(externalPath)) fashionJson = File.ReadAllText(externalPath);
                else if (File.Exists(bootstrapPath)) fashionJson = File.ReadAllText(bootstrapPath);
            }
            if (string.IsNullOrEmpty(fashionJson))
            {
                Debug.Log("LOVEPLUS_VR_CAMERA_LPLUS_OUTFIT_SKIPPED: fashion catalog not present on this runner.");
                return;
            }

            var visibleFashionAsset = LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeVisibleFashion");
            if (visibleFashionAsset == null)
            {
                var bootstrapVisible = Path.GetFullPath("unity-assets/bootstrap/LovePlusDemo/NativeVisibleFashion.json");
                if (File.Exists(bootstrapVisible))
                    LovePlusVisibleFashion.PrepareResourceData(File.ReadAllText(bootstrapVisible));
                else
                {
                    Debug.Log("LOVEPLUS_VR_CAMERA_LPLUS_OUTFIT_SKIPPED: NativeVisibleFashion.json not present.");
                    return;
                }
            }

            var fashionDoc = LovePlusFashionDocument.FromJson(fashionJson);
            var umbrellaSelectors = new HashSet<uint> { 369u, 370u, 371u, 372u, 373u, 374u, 375u, 376u, 377u };
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

            var host = new GameObject("VR Camera Cold-Boot L+ Outfit Parity Host");
            host.SetActive(false);
            var tempSaveRoot = Path.Combine(Path.GetTempPath(), "lp-vr-cam-lplus-" + Guid.NewGuid().ToString("N"));
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(fashionDoc);

                var type = typeof(LovePlusDemoBootstrap);
                var fashionType = typeof(LovePlusFashionPresentationController);
                type.GetField("fashionPresentation", flags).SetValue(bootstrap, fashion);
                var resolveMethod = type.GetMethod("ResolveCurrentLplusAppearanceForVrCamera", flags);
                var clearCacheMethod = type.GetMethod("ClearVrCameraCachedLplusAppearance", flags);
                var buildIsolatedMethod = fashionType.GetMethod("BuildIsolatedLoverOutfit", flags);
                var evalIsolatedMethod = fashionType.GetMethod("EvaluateIsolatedLplusVisibleAppearance", flags);
                var captureForVrMethod = fashionType.GetMethod("CaptureLplusOutfitForVrCamera", flags);
                var clockField = type.GetField("lplusEditorClock", flags);
                var activeScenarioField = type.GetField("activeScenarioState", flags);

                var store = new LovePlusJsonSaveStore(tempSaveRoot);

                for (var girl = 0; girl < 3; girl++)
                {
                    var session = new LovePlusPersistentSession(store);
                    session.Progression.LoverMode.CompleteConfession(
                        girl, session.Progression.Relationship((uint)girl), session.Progression.Calendar.OriginalDate);
                    var lover = session.Progression.LoverMode;
                    var confessionDate = session.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate;

                    // Seed casual_descriptor_0c using real CasualCoordinate.Prepare (which populates
                    // seasonal candidate umbrella in Items[3] just like RebuildDaily / 0x419ee8!).
                    var seedRng = session.ScenarioState.CloneInMemory();
                    var winterClock = new DateTime(2026, 12, 31, 18, 30, 0);
                    LovePlusLoverCasualCoordinate.Prepare(
                        (uint)girl, 2, winterClock,
                        lover.CharacterType.Value, lover.Feeling.Value,
                        lover.Appearance, lover.FashionRelationship,
                        item => lover.Inventory.TryReadSecondaryOwned(item, out var owned) && owned,
                        lover.Inventory.ReadDateAccessoryOwnership,
                        seedRng.NextRandom,
                        equipment: 1, charm: 50);
                    // Also ensure Items[3] explicitly holds a candidate umbrella and Cloth[3] holds winter coat
                    // to verify 0x41d7ac(bg=487, mode=1) always strips both on cold boot and fallback!
                    lover.Appearance.casual_descriptor_0c.Items[3] = 369 + girl;
                    lover.Appearance.casual_descriptor_0c.Cloth[3] = new[] { 81, 166, 246 }[girl];

                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                    {
                        CurrentState = () => session.ScenarioState,
                        CurrentLoverAppearance = g => g == girl ? lover.Appearance : null,
                        CurrentLoverGirl = () => girl,
                        CurrentCharacterType = g => g == girl ? lover.CharacterType.Value : 0,
                        CurrentBackground = () => -1,
                        CurrentResolvedBackground = () => -1,
                        CurrentDate = () => LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(winterClock),
                        CurrentHour = () => winterClock.Hour,
                    });

                    // 1) Fallback path (lplusVisibleAppearance == null) must still strip candidate umbrella & winter coat!
                    var fallbackOutfit = (LovePlusCommittedFashionState)buildIsolatedMethod.Invoke(
                        fashion, new object[] { (uint)girl, lover.Appearance, null, lover.CharacterType.Value });
                    Need(fallbackOutfit != null, $"Fallback BuildIsolatedLoverOutfit returned null for girl={girl}.");
                    Need(!fallbackOutfit.ActiveItems.Any(umbrellaSelectors.Contains),
                        $"Fallback BuildIsolatedLoverOutfit leaked candidate umbrella for girl={girl}: items=[{string.Join(",", fallbackOutfit.ActiveItems)}]");
                    Need(fallbackOutfit.ClothResolutions.All(c => !(c.Record.family == "cloth" && c.Record.type == 3)),
                        $"Fallback BuildIsolatedLoverOutfit leaked winter overcoat Cloth[3] for girl={girl}.");

                    // 2) Cold-boot Lover Settings state: activeScenarioState == null & vrLastLplusAppearance == null!
                    type.GetField("persistentSession", flags).SetValue(bootstrap, session);
                    activeScenarioField.SetValue(bootstrap, null);
                    clearCacheMethod.Invoke(bootstrap, null);

                    DateTime simulatedNow = winterClock;
                    clockField.SetValue(bootstrap, (Func<DateTime>)(() => simulatedNow));

                    var stateFingerprintBefore = session.ScenarioState.ComputeInMemoryFingerprint(includeRandomState: true);
                    var resolvedEvening = (LovePlusCoordinateAppearance)resolveMethod.Invoke(bootstrap, new object[] { lover, girl });
                    var stateFingerprintAfter = session.ScenarioState.ComputeInMemoryFingerprint(includeRandomState: true);

                    Need(stateFingerprintBefore == stateFingerprintAfter,
                        $"Cold-boot VR Camera mutated ScenarioGameState/RNG for girl={girl}!");
                    Need(resolvedEvening != null && resolvedEvening.Cloth[0] >= 0,
                        $"Cold-boot ResolveCurrentLplusAppearanceForVrCamera returned null/empty when activeScenarioState==null for girl={girl}!");
                    Need(resolvedEvening.Items[3] == -1 && resolvedEvening.Cloth[3] == -1,
                        $"Cold-boot VR Camera L+ appearance retained umbrella/coat for girl={girl}: Items[3]={resolvedEvening.Items[3]}, Cloth[3]={resolvedEvening.Cloth[3]}");

                    var eveningCommitted = (LovePlusCommittedFashionState)buildIsolatedMethod.Invoke(
                        fashion, new object[] { (uint)girl, lover.Appearance, resolvedEvening, lover.CharacterType.Value });
                    Need(eveningCommitted != null && !eveningCommitted.ActiveItems.Any(umbrellaSelectors.Contains),
                        $"Cold-boot VR Camera committed outfit contained umbrella for girl={girl}!");

                    // Verify exact clothing parity with real L+ Mode at the same clock (2026-12-31 18:30):
                    var calendar = new LovePlusLoverCalendar(session.StoryMode.Profile, confessionDate, girl);
                    var holiday = false;
                    foreach (var q in new[] { 115, 121, 127, 111 })
                        if (calendar.TryIsDay(winterClock, q, out var h)) holiday |= h;
                    var dayKind = LovePlusLplusTimetable.ResolveDayKind(
                        winterClock, q => calendar.TryIsDay(winterClock, q, out var v) && v, false);
                    var timetable = new LovePlusLplusTimetable(girl, winterClock, dayKind, time =>
                    {
                        var snow = calendar.TryIsDay(time, 59, out var s) && s;
                        return LovePlusLoverWeatherResolver.TryResolve(time, snow, out var w, out _) ? w.Weather : (byte)0;
                    });
                    var eveningActivity = timetable.ActivityAt(winterClock);
                    var directEvaluated = (LovePlusCoordinateAppearance)evalIsolatedMethod.Invoke(
                        fashion,
                        new object[]
                        {
                            (uint)girl,
                            winterClock,
                            eveningActivity,
                            holiday,
                            LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(winterClock),
                            lover,
                            session.ScenarioState,
                            false,
                            (byte)0
                        });
                    Need(directEvaluated != null &&
                         resolvedEvening.Cloth.SequenceEqual(directEvaluated.Cloth) &&
                         resolvedEvening.Variants.SequenceEqual(directEvaluated.Variants) &&
                         resolvedEvening.Hair == directEvaluated.Hair,
                        $"Cold-boot VR Camera appearance mismatched direct L+ evaluation for girl={girl}.");

                    // 3) Advance clock across distinct L+ timetable slots without visiting L+ Mode:
                    //    - Weekday 10:30 school class (category 1 uniform)
                    //    - Late night 02:15 sleeping (category 6 homewear/nightwear)
                    //    Cache must auto-invalidate on date/activity transition and match each L+ outfit without umbrella!
                    simulatedNow = new DateTime(2026, 10, 14, 10, 30, 0); // Wednesday morning class
                    var resolvedSchool = (LovePlusCoordinateAppearance)resolveMethod.Invoke(bootstrap, new object[] { lover, girl });
                    Need(resolvedSchool != null && resolvedSchool.Cloth[0] >= 0 && resolvedSchool.Items[3] == -1,
                        $"Weekday morning L+ school outfit failed or kept umbrella for girl={girl}.");

                    simulatedNow = new DateTime(2026, 12, 27, 2, 15, 0); // Late-night sleep (Activity 1 -> category 6)
                    var resolvedSleep = (LovePlusCoordinateAppearance)resolveMethod.Invoke(bootstrap, new object[] { lover, girl });
                    var expectedSleepBodies = new[] { new[] { 83, 396 }, new[] { 168, 412 }, new[] { 248, 427 } }[girl];
                    Need(resolvedSleep != null &&
                         expectedSleepBodies.Contains(resolvedSleep.Cloth[0]) &&
                         resolvedSleep.Items[3] == -1,
                        $"Late-night L+ sleepwear failed or kept stale daytime outfit for girl={girl}: body={resolvedSleep?.Cloth[0]}");

                    // 4) Rainy outdoor L+ activity (activity 5 -> mode=0 VisibleItem=369) & mealtime (activity 6 -> ManualItem=46):
                    //    CaptureLplusOutfitForVrCamera must keep exact L+ clothes/hair while omitting hand-held scene props!
                    fashion.ResetCharacter((uint)girl);
                    fashion.SetCloth((uint)resolvedSchool.Cloth[0], resolvedSchool.Variants[0], (uint)girl);
                    var rainyProps = LovePlusLplusActivityProps.Resolve(girl, 5, mode: 0, nativeWeekday: 3, dayOfMonth: 14);
                    fashion.SetLplusActivityProps((uint)girl, rainyProps);
                    var vrFromRainyLplus = (LovePlusCoordinateAppearance)captureForVrMethod.Invoke(
                        fashion, new object[] { (uint)girl, (sbyte)5, 3, 14, false });
                    Need(vrFromRainyLplus != null &&
                         vrFromRainyLplus.Cloth[0] == resolvedSchool.Cloth[0] &&
                         vrFromRainyLplus.Items[3] == -1,
                        $"CaptureLplusOutfitForVrCamera leaked rainy-walk umbrella into VR photography for girl={girl}.");

                    fashion.ResetCharacter((uint)girl);
                    fashion.SetCloth((uint)resolvedSchool.Cloth[0], resolvedSchool.Variants[0], (uint)girl);
                    var mealProps = LovePlusLplusActivityProps.Resolve(girl, 6, mode: 0, nativeWeekday: 3, dayOfMonth: 14);
                    fashion.SetLplusActivityProps((uint)girl, mealProps);
                    var vrFromMealLplus = (LovePlusCoordinateAppearance)captureForVrMethod.Invoke(
                        fashion, new object[] { (uint)girl, (sbyte)6, 3, 14, false });
                    Need(vrFromMealLplus != null && !vrFromMealLplus.Items.Contains(46),
                        $"CaptureLplusOutfitForVrCamera leaked mealtime hand prop 46 into VR photography for girl={girl}.");
                }
                Debug.Log("LOVEPLUS_VR_CAMERA_COLD_BOOT_LPLUS_PARITY_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                if (Directory.Exists(tempSaveRoot)) Directory.Delete(tempSaveRoot, recursive: true);
            }
        }

        private static void VerifyBackdropUvMapping()
        {
            // 1. Landscape 1920x1080 sensor rotated 90 deg CW -> upright 1080x1920 (aspect 9/16) on 9/16 portrait screen
            var uv90 = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(
                9f / 16f, 1920, 1080, rotationAngleCw: 90, verticallyMirrored: false, horizontallyMirrored: false);
            // Bottom-Left (0,0) -> (1, 0); Bottom-Right (1,0) -> (1, 1); Top-Right (1,1) -> (0, 1); Top-Left (0,1) -> (0, 0)
            NeedNear(uv90[0], new Vector2(1f, 0f), "rot90 BL mismatch");
            NeedNear(uv90[1], new Vector2(1f, 1f), "rot90 BR mismatch");
            NeedNear(uv90[2], new Vector2(0f, 1f), "rot90 TR mismatch");
            NeedNear(uv90[3], new Vector2(0f, 0f), "rot90 TL mismatch");

            // 2. Same sensor with vertical mirror (iOS WebCamTexture) flips V only
            var uv90iOS = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(
                9f / 16f, 1920, 1080, rotationAngleCw: 90, verticallyMirrored: true, horizontallyMirrored: false);
            NeedNear(uv90iOS[0], new Vector2(1f, 1f), "rot90 iOS BL mismatch");
            NeedNear(uv90iOS[1], new Vector2(1f, 0f), "rot90 iOS BR mismatch");
            NeedNear(uv90iOS[2], new Vector2(0f, 0f), "rot90 iOS TR mismatch");
            NeedNear(uv90iOS[3], new Vector2(0f, 1f), "rot90 iOS TL mismatch");

            // 3. Front-facing selfie mirror swaps left <-> right in upright space regardless of rotation angle
            foreach (var angle in new[] { 0, 90, 180, 270 })
            {
                var normal = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(9f / 16f, 1280, 720, angle, false, false);
                var selfie = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(9f / 16f, 1280, 720, angle, false, true);
                NeedNear(selfie[0], normal[1], $"front mirror BL==normal BR failed at angle={angle}");
                NeedNear(selfie[1], normal[0], $"front mirror BR==normal BL failed at angle={angle}");
                NeedNear(selfie[2], normal[3], $"front mirror TR==normal TL failed at angle={angle}");
                NeedNear(selfie[3], normal[2], $"front mirror TL==normal TR failed at angle={angle}");
            }

            // 4. Aspect-fill crop: wide 16:9 upright feed on tall 9:16 portrait screen crops X symmetrically inside [0, 1]
            var uvCrop = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(
                9f / 16f, 1920, 1080, rotationAngleCw: 0, verticallyMirrored: false, horizontallyMirrored: false);
            Need(uvCrop[0].x > 0.3f && uvCrop[1].x < 0.7f &&
                 Mathf.Abs((uvCrop[0].x + uvCrop[1].x) - 1f) < 1e-4f &&
                 Mathf.Abs(uvCrop[0].y) < 1e-4f && Mathf.Abs(uvCrop[2].y - 1f) < 1e-4f,
                "Aspect-fill horizontal crop on portrait viewport mismatch.");

            // 5. Camera focal zoom 2.0x magnifies center UV span by exactly 0.5x in both axes
            var uvZoom1 = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(
                9f / 16f, 1920, 1080, rotationAngleCw: 90, verticallyMirrored: false, horizontallyMirrored: false, focalZoom: 1f);
            var uvZoom2 = LovePlusVrCameraBackdrop.ComputeBackdropCornerUvs(
                9f / 16f, 1920, 1080, rotationAngleCw: 90, verticallyMirrored: false, horizontallyMirrored: false, focalZoom: 2f);
            NeedNear(uvZoom2[0], new Vector2(0.75f, 0.25f), "focalZoom=2x rot90 BL mismatch");
            NeedNear(uvZoom2[2], new Vector2(0.25f, 0.75f), "focalZoom=2x rot90 TR mismatch");
            Need(Mathf.Abs(Vector2.Distance(uvZoom2[0], uvZoom2[2]) - Vector2.Distance(uvZoom1[0], uvZoom1[2]) * 0.5f) < 1e-4f,
                "focalZoom=2x must halve the sampled camera UV diagonal.");
        }

        private static void VerifyPoseCatalogExtraction()
        {
            // 1. Synthetic [tka]963 document verifying both JSON JToken and binary LPIR has_int_value decoding
            var wrapperTok = LovePlusDokodemoDatePlaySession.ResolvePoseMotionToken(0, guideId: 1, poseIndex: 0, conditionDatabase: null);
            const ulong motionTok = 0x1403C303_E8000000UL;

            var camArg = new ScenarioExpression { kind = "constant", value = new JValue(251) };
            var primaryArg = MakeBinaryIntConst(920);
            var queuedArg = MakeBinaryIntConst(956);
            var face0Arg = new ScenarioExpression { kind = "constant", value = new JValue(1) };
            var waitArg = MakeBinaryIntConst(800);
            var face1Arg = MakeBinaryIntConst(5);

            var syntheticDoc = new ScenarioIrDocument
            {
                objects = new[]
                {
                    new ScenarioObjectIr
                    {
                        index = 61,
                        route = new ScenarioDispatchRoute
                        {
                            dispatch_route_high = (uint)(wrapperTok >> 32),
                            dispatch_route_low = (uint)(wrapperTok & 0xFFFFFFFFUL),
                        },
                        blocks = new[]
                        {
                            new ScenarioBasicBlock
                            {
                                operations = new[]
                                {
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 26,
                                        arguments = new[] { new ScenarioArgument { value = camArg } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "dispatch_token64",
                                        target_route_high = (uint)(motionTok >> 32),
                                        target_route_low = (uint)(motionTok & 0xFFFFFFFFUL),
                                    },
                                },
                            },
                        },
                    },
                    new ScenarioObjectIr
                    {
                        index = 5,
                        route = new ScenarioDispatchRoute
                        {
                            dispatch_route_high = (uint)(motionTok >> 32),
                            dispatch_route_low = (uint)(motionTok & 0xFFFFFFFFUL),
                        },
                        blocks = new[]
                        {
                            new ScenarioBasicBlock
                            {
                                operations = new[]
                                {
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 50,
                                        arguments = new[] { new ScenarioArgument { value = MakeBinaryIntConst(0) } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 50,
                                        arguments = new[] { new ScenarioArgument { value = primaryArg } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 52,
                                        arguments = new[] { new ScenarioArgument { value = queuedArg } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 53,
                                        arguments = new[] { new ScenarioArgument { value = face0Arg } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 5,
                                        arguments = new[] { new ScenarioArgument { value = waitArg } },
                                    },
                                    new ScenarioOperation
                                    {
                                        op = "call_native",
                                        function_id = 53,
                                        arguments = new[] { new ScenarioArgument { value = face1Arg } },
                                    },
                                },
                            },
                        },
                    },
                },
            };

            var syntheticCatalog = new LovePlusVrCameraPoseCatalog(0, syntheticDoc, conditionDatabase: null);
            Need(syntheticCatalog.TryResolve(1, 0, out var recipe) &&
                 recipe.CameraSelector == 251u &&
                 recipe.PrimaryMotionSelector == 920u &&
                 recipe.QueuedMotionSelector == 956u &&
                 recipe.FaceSteps.Count == 2 &&
                 recipe.FaceSteps[0].FaceSelector == 1u && recipe.FaceSteps[0].DelayMilliseconds == 0u &&
                 recipe.FaceSteps[1].FaceSelector == 5u && recipe.FaceSteps[1].DelayMilliseconds == 800u,
                "Synthetic LovePlusVrCameraPoseCatalog recipe extraction mismatch.");

            // 2. Real ROM verification when local resource/ or LOVEPLUS_EXTERNAL_CONTENT_ROOT is present
            var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrWhiteSpace(contentRoot))
            {
                var candidate = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "resource"));
                if (Directory.Exists(candidate))
                    contentRoot = candidate;
            }
            if (!string.IsNullOrWhiteSpace(contentRoot) && Directory.Exists(contentRoot))
            {
                if (LovePlusResources.MountedRoot == null)
                {
                    var mount = LovePlusResources.Mount(contentRoot);
                    while (mount.MoveNext()) { }
                }
                var scan = LovePlusExternalContentScanner.Scan(contentRoot);
                if (scan.Status == LovePlusContentScanStatus.Available)
                {
                    var bankCatalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                    LovePlusFriendConditionDatabase condDb = null;
                    try { condDb = LovePlusFriendConditionDatabase.LoadFromResources(); }
                    catch { condDb = null; }

                    var totalVerified = 0;
                    for (var girl = 0; girl < 3; girl++)
                    {
                        var openingToken = LovePlusDokodemoDatePlaySession.ResolveOpeningToken(girl);
                        var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, bankCatalog, openingToken);
                        var poseCatalog = new LovePlusVrCameraPoseCatalog(girl, loaded.Document, condDb);
                        var guides = LovePlusDokodemoDatePlaySession.Guides;
                        for (var g = 0; g < guides.Count; g++)
                        {
                            var def = guides[g];
                            for (byte p = 0; p < def.PoseCount; p++)
                            {
                                Need(poseCatalog.TryResolve(def.GuideId, p, out var realRecipe) &&
                                     LovePlusCameraPresentationController.IsDokodemoDateCameraSelector(realRecipe.CameraSelector) &&
                                     realRecipe.PrimaryMotionSelector > 0u,
                                    $"Real [tka]963 pose failed for girl={girl}, guide={def.GuideId}, pose={p}.");
                                totalVerified++;
                            }
                        }
                        Need(poseCatalog.TryResolve(44, 0, out var g44) &&
                             poseCatalog.TryResolve(45, 0, out var g45) &&
                             poseCatalog.TryResolve(46, 0, out var g46) &&
                             g44.WrapperToken != g45.WrapperToken &&
                             g45.WrapperToken != g46.WrapperToken &&
                             g44.CameraSelector != g45.CameraSelector &&
                             g45.CameraSelector != g46.CameraSelector,
                            $"Guides 44/45/46 must map to distinct wrappers & cameras for girl={girl}.");
                    }
                    Need(totalVerified == 276, $"Expected 276 real pose recipes (92 x 3 girls), got {totalVerified}.");
                    Debug.Log($"LOVEPLUS_VR_CAMERA_REAL_POSES_OK: verified={totalVerified}");
                }
            }
        }

        private static void VerifyMobileCameraUiAndPoseSheet()
        {
            var canvasObj = new GameObject("VR Camera UI Test Canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                var closeCount = 0;
                var captureCount = 0;
                var switchCount = 0;
                var flashCount = 0;
                var openGalleryCount = 0;
                var resetCount = 0;
                var lastModelScale = 1f;
                byte lastGuide = 0;
                byte lastPose = 255;

                var ui = LovePlusVrCameraUi.Create(
                    canvasObj.transform,
                    font,
                    onClose: () => closeCount++,
                    onCapture: () => captureCount++,
                    onSwitchLens: () => switchCount++,
                    onToggleFlash: () => flashCount++,
                    onOpenLastPhoto: () => openGalleryCount++,
                    onRetryCamera: () => { },
                    onSelectPose: (g, p) => { lastGuide = g; lastPose = p; },
                    onPanDelta: _ => { },
                    onFocalZoomFactor: _ => { },
                    onModelScaleChanged: s => lastModelScale = s,
                    onResetFraming: () => resetCount++);

                // Verify core smartphone camera chrome & absence of legacy gray bottom backdrop / text labels
                var backBtn = RequireButton(ui.transform, "VR Camera Back Button");
                var flashBtn = RequireButton(ui.transform, "VR Camera Flash Button");
                var switchBtn = RequireButton(ui.transform, "VR Camera Switch Lens Button");
                var shutterBtn = RequireButton(ui.transform, "VR Camera Shutter Button");
                var poseBtn = RequireButton(ui.transform, "VR Camera Pose Button");
                var lastPhotoBtn = RequireButton(ui.transform, "VR Camera Last Photo Button");
                var resetBtn = RequireButton(ui.transform, "VR Camera Reset Framing Button");
                var scaleBar = RequireTransform(ui.transform, "VR Camera Model Scale Bar");

                Need(ui.GetComponentsInChildren<Transform>(true).All(t => t.name != "VR Camera Bottom Backdrop"),
                    "Bottom gray backdrop overlay must be removed.");
                Need(ui.GetComponentsInChildren<Transform>(true).All(t => t.name != "VR Camera Pose Pill"),
                    "Top pose title pill must be removed.");
                Need(ui.GetComponentsInChildren<Transform>(true).All(t => t.name != "VR Camera Pose Caption"),
                    "Pose button must be pure circular icon without text caption underneath.");
                Need(switchBtn.GetComponentsInChildren<Text>(true).Length == 0,
                    "Switch lens button must use pure icon without text.");

                Need(!ui.IsPoseSheetOpen && !ui.IsPreviewModalOpen, "Pose sheet and photo preview must start closed.");
                Need(!switchBtn.gameObject.activeSelf, "Switch lens button must start hidden until multiple cameras detected.");
                ui.SetMultipleCamerasAvailable(true);
                Need(switchBtn.gameObject.activeSelf, "SetMultipleCamerasAvailable(true) must reveal switch lens button.");
                switchBtn.onClick.Invoke();
                Need(switchCount == 1, "Switch lens button did not invoke callback.");

                // Flash toggle icon button
                Need(!ui.IsFlashEnabled, "Flash must start disabled.");
                flashBtn.onClick.Invoke();
                Need(flashCount == 1, "Flash button did not invoke callback.");
                ui.SetFlashEnabled(true);
                Need(ui.IsFlashEnabled, "SetFlashEnabled(true) must update flash state.");
                ui.SetFlashEnabled(false);

                // Horizontal girlfriend model scale bar presets (0.5 / 0.8 / 1 / 1.3 / 1.6)
                Need(scaleBar.gameObject.activeSelf, "Horizontal girlfriend scale bar must be visible in viewfinder.");
                RequireButton(ui.transform, "VR Camera Model Scale 4").onClick.Invoke();
                Need(Mathf.Abs(lastModelScale - 1.6f) < 1e-4f && Mathf.Abs(ui.CurrentModelScale - 1.6f) < 1e-4f,
                    "Tapping scale preset 4 must set girlfriend scale to 1.6x.");
                RequireButton(ui.transform, "VR Camera Model Scale 0").onClick.Invoke();
                Need(Mathf.Abs(lastModelScale - 0.5f) < 1e-4f,
                    "Tapping scale preset 0 must set girlfriend scale to 0.5x.");

                ui.SetResetFramingVisible(true);
                resetBtn.onClick.Invoke();
                Need(resetCount == 1, "Reset framing button did not invoke callback.");

                shutterBtn.onClick.Invoke();
                Need(captureCount == 1, "Shutter button did not invoke capture callback.");

                // Open Pose Picker Sheet -> hides scale bar & bottom bar, exposes all 46 Dokodemo poses
                poseBtn.onClick.Invoke();
                Need(ui.IsPoseSheetOpen && !scaleBar.gameObject.activeSelf,
                    "Tapping Pose button must open translucent Pose Sheet and hide scale bar.");
                var tileButtons = ui.GetComponentsInChildren<Button>(true)
                    .Where(b => b.name.StartsWith("VR Camera Pose Tile ", StringComparison.Ordinal))
                    .ToArray();
                Need(tileButtons.Length == 46, $"Pose Sheet must expose all 46 Custom Date poses, got {tileButtons.Length}.");

                // Select Guide 14 (4 pose variations) and tap Variant 3 (poseIndex == 2)
                RequireButton(ui.transform, "VR Camera Pose Tile 14").onClick.Invoke();
                Need(lastGuide == 14 && lastPose == 0, "Selecting Pose Tile 14 must select (14, 0).");
                var var3 = RequireButton(ui.transform, "VR Camera Variant 3");
                var var4 = RequireButton(ui.transform, "VR Camera Variant 4");
                Need(var3.gameObject.activeSelf && var4.gameObject.activeSelf,
                    "Guide 14 has 4 poses and must display Variant 1..4 chips.");
                var3.onClick.Invoke();
                Need(lastGuide == 14 && lastPose == 2, "Selecting Variant 3 must fire poseIndex=2.");

                // Select Guide 3 (single pose) -> variation row hides
                RequireButton(ui.transform, "VR Camera Pose Tile 03").onClick.Invoke();
                Need(lastGuide == 3 && lastPose == 0 && !RequireTransform(ui.transform, "VR Camera Pose Variant Row").gameObject.activeSelf,
                    "Single-pose Guide 3 must hide the variation row.");

                // Back closes Pose Sheet first and restores scale bar
                Need(ui.HandleBackAction() && !ui.IsPoseSheetOpen && scaleBar.gameObject.activeSelf,
                    "First HandleBackAction must dismiss Pose Sheet and restore scale bar.");

                // Tapping circular Last Photo thumbnail delegates to gallery open handler; fallback modal works cleanly
                var previewTex = new Texture2D(16, 28, TextureFormat.RGBA32, false);
                ui.SetLastCapturedPhoto(previewTex, "已保存到手机相册与游戏相册");
                lastPhotoBtn.onClick.Invoke();
                Need(openGalleryCount == 1, "Tapping circular Last Photo thumbnail must invoke gallery open handler.");
                ui.OpenPreviewModal();
                Need(ui.IsPreviewModalOpen, "Fallback Photo Preview Modal must open cleanly.");
                Need(ui.HandleBackAction() && !ui.IsPreviewModalOpen, "HandleBackAction must dismiss Photo Preview Modal.");

                backBtn.onClick.Invoke();
                Need(closeCount == 1, "Top Back button did not invoke close callback.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObj);
            }
        }

        private static void VerifyCompositeCaptureRenderAndAlbumSave()
        {
            var camObj = new GameObject("VR Composite Test Camera", typeof(Camera));
            var foregroundObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Texture2D fakeFeed = null;
            Material fgMat = null;
            RenderTexture rt = null;
            Texture2D readback = null;
            LovePlusVrCameraBackdrop backdrop = null;
            var tempAlbumDir = Path.Combine(Path.GetTempPath(), "lp-vr-cam-album-" + Guid.NewGuid().ToString("N"));
            try
            {
                var cam = camObj.GetComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = 45f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 30f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.black;
                cam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                // Simulated live webcam feed: pure green (0, 220, 60)
                fakeFeed = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                var feedPixels = new Color32[64 * 64];
                for (var i = 0; i < feedPixels.Length; i++)
                    feedPixels[i] = new Color32(0, 220, 60, 255);
                fakeFeed.SetPixels32(feedPixels);
                fakeFeed.Apply(false, false);

                backdrop = new LovePlusVrCameraBackdrop(cam);
                backdrop.SetCameraFeed(fakeFeed, rotationAngleCw: 0, verticallyMirrored: false, horizontallyMirrored: false);

                // Simulated 3D heroine in center of frame: pure magenta (230, 20, 200)
                foregroundObj.transform.SetPositionAndRotation(new Vector3(0f, 0f, 3f), Quaternion.identity);
                foregroundObj.transform.localScale = new Vector3(0.8f, 1.2f, 1f);
                var fgShader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
                fgMat = new Material(fgShader);
                fgMat.color = new Color32(230, 20, 200, 255);
                foregroundObj.GetComponent<MeshRenderer>().sharedMaterial = fgMat;

                const int w = 144;
                const int h = 256;
                rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                var prevActive = RenderTexture.active;
                try
                {
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    readback = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    readback.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    readback.Apply(false, false);
                }
                finally
                {
                    cam.targetTexture = null;
                    RenderTexture.active = prevActive;
                }

                // Corner pixel must show green camera backdrop; center pixel must show magenta 3D foreground
                var corner = readback.GetPixel(6, 6);
                var center = readback.GetPixel(w / 2, h / 2);
                Need(corner.g > 0.65f && corner.r < 0.2f,
                    $"Expected live green backdrop at corner, got ({corner.r:F2},{corner.g:F2},{corner.b:F2}).");
                Need(center.r > 0.65f && center.b > 0.55f && center.g < 0.3f,
                    $"Expected 3D foreground subject at center, got ({center.r:F2},{center.g:F2},{center.b:F2}).");

                // Save composite PNG into LovePlusPhotoAlbum and verify round-trip
                var png = readback.EncodeToPNG();
                var album = new LovePlusPhotoAlbum(tempAlbumDir);
                var rec = album.Save(png, DateTime.Now, girl: 0, width: w, height: h, source: "vr-camera");
                Need(rec != null && rec.source == "vr-camera", "VR Camera photo did not persist to LovePlusPhotoAlbum.");
                var entries = album.Read();
                Need(entries.Count == 1 && entries[0].IsAvailable && File.Exists(entries[0].ImagePath),
                    "Saved VR Camera photo entry was not readable from LovePlusPhotoAlbum.");
            }
            finally
            {
                backdrop?.Dispose();
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
                if (fakeFeed != null) UnityEngine.Object.DestroyImmediate(fakeFeed);
                if (fgMat != null) UnityEngine.Object.DestroyImmediate(fgMat);
                UnityEngine.Object.DestroyImmediate(foregroundObj);
                UnityEngine.Object.DestroyImmediate(camObj);
                if (Directory.Exists(tempAlbumDir)) Directory.Delete(tempAlbumDir, recursive: true);
            }
        }

        private static void VerifyBlitBridgeOrientationAndRearCameraSelection()
        {
            // 1. Verify SelectDefaultRearWebCamIndex prefers non-front WideAngle over Telephoto/UltraWide/Front
            object MakeDevice(string name, bool front, WebCamKind kind)
            {
                object boxed = default(WebCamDevice);
                var t = typeof(WebCamDevice);
                t.GetField("m_Name", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(boxed, name);
                t.GetField("m_Flags", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(boxed, front ? 1 : 0);
                t.GetField("m_Kind", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(boxed, kind);
                return boxed;
            }
            var selector = typeof(LovePlusDemoBootstrap).GetMethod(
                "SelectDefaultRearWebCamIndex",
                BindingFlags.Static | BindingFlags.NonPublic);
            Need(selector != null, "SelectDefaultRearWebCamIndex method not found.");
            var devices = new[]
            {
                (WebCamDevice)MakeDevice("Front", true, WebCamKind.WideAngle),
                (WebCamDevice)MakeDevice("RearTele", false, WebCamKind.Telephoto),
                (WebCamDevice)MakeDevice("RearWide", false, WebCamKind.WideAngle),
            };
            var selected = (int)selector.Invoke(null, new object[] { devices });
            Need(selected == 2, $"Expected WideAngle rear camera index 2, got {selected}.");

            // 2. Verify Graphics.Blit -> RenderTexture bridge preserves upright red-top / green-bottom orientation
            var camObj = new GameObject("VR Blit Test Camera", typeof(Camera));
            Texture2D srcFeed = null;
            RenderTexture blitRt = null;
            RenderTexture outRt = null;
            Texture2D readback = null;
            LovePlusVrCameraBackdrop backdrop = null;
            try
            {
                const int feedSize = 64;
                srcFeed = new Texture2D(feedSize, feedSize, TextureFormat.RGBA32, false);
                var pixels = new Color32[feedSize * feedSize];
                for (var y = 0; y < feedSize; y++)
                {
                    var col = y >= feedSize / 2 ? new Color32(220, 30, 30, 255) : new Color32(30, 220, 60, 255);
                    for (var x = 0; x < feedSize; x++)
                        pixels[y * feedSize + x] = col;
                }
                srcFeed.SetPixels32(pixels);
                srcFeed.Apply(false, false);

                blitRt = new RenderTexture(feedSize, feedSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                {
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                blitRt.Create();

                var prevActive = RenderTexture.active;
                try
                {
                    Graphics.Blit(srcFeed, blitRt);

                    var cam = camObj.GetComponent<Camera>();
                    cam.orthographic = false;
                    cam.fieldOfView = 45f;
                    cam.nearClipPlane = 0.1f;
                    cam.farClipPlane = 30f;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                    cam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                    backdrop = new LovePlusVrCameraBackdrop(cam);
                    backdrop.SetCameraFeed(blitRt, rotationAngleCw: 0, verticallyMirrored: false, horizontallyMirrored: false);

                    // Regression guard: portrait dimensions with targetTexture == null must NOT integer-truncate aspect to 0.
                    var portraitAspect = LovePlusVrCameraBackdrop.ComputeViewportAspect(1172, 2748, 0.5625f);
                    Need(Mathf.Abs(portraitAspect - (1172f / 2748f)) < 1e-4f,
                        $"ComputeViewportAspect truncated portrait aspect: {portraitAspect}");
                    backdrop.SetCameraFeed(blitRt, rotationAngleCw: 0, verticallyMirrored: false, horizontallyMirrored: false);
                    var meshField = typeof(LovePlusVrCameraBackdrop).GetField("quadMesh", BindingFlags.Instance | BindingFlags.NonPublic);
                    var quadVerts = ((Mesh)meshField.GetValue(backdrop)).vertices;
                    Need(Mathf.Abs(quadVerts[1].x - quadVerts[0].x) > 0.1f,
                        $"Backdrop quad width collapsed to zero: {quadVerts[0].x}..{quadVerts[1].x}");

                    const int w = 64;
                    const int h = 64;
                    outRt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                    cam.targetTexture = outRt;
                    cam.Render();
                    RenderTexture.active = outRt;
                    readback = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    readback.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    readback.Apply(false, false);

                    var top = readback.GetPixel(w / 2, h - 8);
                    var bottom = readback.GetPixel(w / 2, 8);
                    Need(top.r > 0.65f && top.g < 0.3f,
                        $"Blit bridge top pixel expected red, got ({top.r:F2},{top.g:F2},{top.b:F2}).");
                    Need(bottom.g > 0.65f && bottom.r < 0.3f,
                        $"Blit bridge bottom pixel expected green, got ({bottom.r:F2},{bottom.g:F2},{bottom.b:F2}).");
                }
                finally
                {
                    camObj.GetComponent<Camera>().targetTexture = null;
                    RenderTexture.active = prevActive;
                }
            }
            finally
            {
                backdrop?.Dispose();
                if (outRt != null) RenderTexture.ReleaseTemporary(outRt);
                if (blitRt != null)
                {
                    blitRt.Release();
                    UnityEngine.Object.DestroyImmediate(blitRt);
                }
                if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
                if (srcFeed != null) UnityEngine.Object.DestroyImmediate(srcFeed);
                UnityEngine.Object.DestroyImmediate(camObj);
            }
        }

        private static void RenderUiReviewScreenshots(string outputDir)
        {
            Directory.CreateDirectory(outputDir);

            // Mount local resource/ if available so real CJK font & 46 ROM pose icons render authentically.
            var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrWhiteSpace(contentRoot))
            {
                var candidate = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "resource"));
                if (Directory.Exists(candidate))
                    contentRoot = candidate;
            }
            if (!string.IsNullOrWhiteSpace(contentRoot) && Directory.Exists(contentRoot) && LovePlusResources.MountedRoot == null)
            {
                var mount = LovePlusResources.Mount(contentRoot);
                while (mount.MoveNext()) { }
            }

            const int width = 720;
            const int height = 1600;
            const float refWidth = 240f;
            const float refHeight = refWidth * height / width; // 533.33u

            GameObject camObj = null;
            GameObject canvasObj = null;
            RenderTexture rt = null;
            Texture2D bgTex = null;
            Texture2D sampleThumbTex = null;
            var prevActive = RenderTexture.active;
            try
            {
                camObj = new GameObject("VR Review Camera", typeof(Camera));
                var cam = camObj.GetComponent<Camera>();
                cam.transform.position = new Vector3(0f, 0f, -10f);
                cam.orthographic = true;
                cam.orthographicSize = refHeight * 0.5f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 100f;
                cam.cullingMask = 1 << 30;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 1f);

                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;

                canvasObj = new GameObject("VR Review Canvas", typeof(RectTransform), typeof(Canvas));
                var canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = cam;
                canvas.scaleFactor = width / refWidth;
                var canvasRect = (RectTransform)canvasObj.transform;
                canvasRect.sizeDelta = new Vector2(refWidth, refHeight);
                canvasRect.position = Vector3.zero;

                // Simulated bright real-world studio backdrop with soft depth-of-field bokeh so translucent UI reads clearly.
                bgTex = BuildSimulatedViewfinderTexture(360, 800);
                var bgObj = new GameObject("Simulated Viewfinder", typeof(RectTransform), typeof(RawImage));
                bgObj.transform.SetParent(canvasObj.transform, false);
                var bgRect = (RectTransform)bgObj.transform;
                bgRect.anchorMin = Vector2.zero;
                bgRect.anchorMax = Vector2.one;
                bgRect.offsetMin = Vector2.zero;
                bgRect.offsetMax = Vector2.zero;
                bgObj.GetComponent<RawImage>().texture = bgTex;

                var font = LovePlusFonts.Current(LovePlusFontRole.Interface) ??
                           LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                           Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                var ui = LovePlusVrCameraUi.Create(
                    canvasObj.transform,
                    font,
                    onClose: () => { },
                    onCapture: () => { },
                    onSwitchLens: () => { },
                    onToggleFlash: () => { },
                    onOpenLastPhoto: () => { },
                    onRetryCamera: () => { },
                    onSelectPose: (_, _) => { },
                    onPanDelta: _ => { },
                    onFocalZoomFactor: _ => { },
                    onModelScaleChanged: _ => { },
                    onResetFraming: () => { });

                // Disable runtime LovePlusSafeArea override so simulated phone top/bottom safe padding shows cleanly.
                foreach (var sa in canvasObj.GetComponentsInChildren<LovePlusSafeArea>(true))
                {
                    sa.enabled = false;
                    var r = (RectTransform)sa.transform;
                    r.anchorMin = new Vector2(0f, 0.03f);
                    r.anchorMax = new Vector2(1f, 0.955f);
                    r.offsetMin = Vector2.zero;
                    r.offsetMax = Vector2.zero;
                }

                ui.SetMultipleCamerasAvailable(true);
                ui.SetFlashAvailable(true);
                ui.SetFlashEnabled(false);
                ui.SetSelectedPose(14, 1); // 4-variation pose
                ui.SetModelScale(1.0f);

                // Populated sample circular last-photo thumbnail
                sampleThumbTex = BuildSimulatedViewfinderTexture(180, 320);
                ui.SetLastCapturedPhoto(sampleThumbTex, "已保存到手机相册与游戏相册");

                void Capture(string filename)
                {
                    foreach (var t in canvasObj.GetComponentsInChildren<Transform>(true))
                        t.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    cam.Render();
                    RenderTexture.active = rt;
                    var shot = new Texture2D(width, height, TextureFormat.RGB24, false);
                    shot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    shot.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(outputDir, filename), shot.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(shot);
                }

                // 1. Default main smartphone camera viewfinder UI
                Capture("vr-camera-ui-main.png");

                // 2. Flash ON + Camera Focal Zoom 2.0x badge + Reset chip + Girlfriend Scale 1.3x
                ui.SetFlashEnabled(true);
                ui.SetModelScale(1.3f);
                ui.SetResetFramingVisible(true);
                ui.ShowFocalZoomReadout(2.0f, 10f);
                Capture("vr-camera-ui-active-controls.png");

                // 3. Translucent Pose Picker Sheet open (showing real ROM pose icons & glass transparency)
                ui.SetFlashEnabled(false);
                ui.SetResetFramingVisible(false);
                ui.SetSelectedPose(27, 1);
                ui.SetPoseSheetOpen(true);
                Capture("vr-camera-ui-pose-sheet.png");

                Debug.Log("LOVEPLUS_VR_CAMERA_UI_SCREENSHOTS_OK: " + outputDir);
            }
            finally
            {
                RenderTexture.active = prevActive;
                if (rt != null) UnityEngine.Object.DestroyImmediate(rt);
                if (canvasObj != null) UnityEngine.Object.DestroyImmediate(canvasObj);
                if (camObj != null) UnityEngine.Object.DestroyImmediate(camObj);
                if (bgTex != null) UnityEngine.Object.DestroyImmediate(bgTex);
                if (sampleThumbTex != null) UnityEngine.Object.DestroyImmediate(sampleThumbTex);
            }
        }

        private static Texture2D BuildSimulatedViewfinderTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            // Soft realistic sunlit cafe/room bokeh backdrop so UI translucency & contrast are easy to evaluate.
            (float cx, float cy, float rad, float r, float g, float b, float strength)[] bokeh =
            {
                (0.22f, 0.78f, 0.16f, 1.00f, 0.94f, 0.80f, 0.34f),
                (0.76f, 0.84f, 0.20f, 0.95f, 0.90f, 0.82f, 0.28f),
                (0.54f, 0.56f, 0.26f, 0.98f, 0.86f, 0.78f, 0.22f),
                (0.18f, 0.32f, 0.18f, 0.70f, 0.76f, 0.84f, 0.24f),
                (0.82f, 0.26f, 0.22f, 0.88f, 0.74f, 0.62f, 0.26f),
                (0.48f, 0.14f, 0.30f, 0.48f, 0.44f, 0.42f, 0.30f),
            };
            for (var y = 0; y < h; y++)
            {
                var v = (float)y / h;
                var row = y * w;
                for (var x = 0; x < w; x++)
                {
                    var u = (float)x / w;
                    // Smooth indoor window-to-desk gradient
                    var r = Mathf.Lerp(0.26f, 0.76f, Mathf.SmoothStep(0f, 1f, v));
                    var g = Mathf.Lerp(0.27f, 0.75f, Mathf.SmoothStep(0f, 1f, v));
                    var b = Mathf.Lerp(0.30f, 0.72f, Mathf.SmoothStep(0f, 1f, v));

                    // Subtle diagonal sunlight shaft
                    var shaft = Mathf.Exp(-Mathf.Pow((u * 0.85f + (1f - v) * 0.45f - 0.55f) * 3.8f, 2f));
                    r += shaft * 0.12f;
                    g += shaft * 0.11f;
                    b += shaft * 0.08f;

                    for (var i = 0; i < bokeh.Length; i++)
                    {
                        var bk = bokeh[i];
                        var dx = (u - bk.cx);
                        var dy = (v - bk.cy) * ((float)h / w);
                        var dist = Mathf.Sqrt(dx * dx + dy * dy);
                        var falloff = 1f - Mathf.SmoothStep(bk.rad * 0.65f, bk.rad, dist);
                        if (falloff > 0f)
                        {
                            var a = falloff * bk.strength;
                            r = Mathf.Lerp(r, bk.r, a);
                            g = Mathf.Lerp(g, bk.g, a);
                            b = Mathf.Lerp(b, bk.b, a);
                        }
                    }

                    px[row + x] = new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        private static ScenarioExpression MakeBinaryIntConst(long intValue)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var expr = new ScenarioExpression { kind = "constant" };
            typeof(ScenarioExpression).GetField("has_int_value", flags).SetValue(expr, true);
            typeof(ScenarioExpression).GetField("int_value", flags).SetValue(expr, intValue);
            return expr;
        }

        private static Transform RequireTransform(Transform root, string name)
        {
            var match = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            Need(match != null, $"Missing UI transform '{name}'.");
            return match;
        }

        private static Button RequireButton(Transform root, string name)
        {
            var btn = RequireTransform(root, name).GetComponent<Button>();
            Need(btn != null, $"Transform '{name}' lacks Button component.");
            return btn;
        }

        private static void NeedNear(Vector2 actual, Vector2 expected, string message)
        {
            Need(Vector2.Distance(actual, expected) < 1e-4f,
                $"{message}: expected=({expected.x:F4},{expected.y:F4}), actual=({actual.x:F4},{actual.y:F4})");
        }

        private static void Need(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException("LOVEPLUS_VR_CAMERA_SMOKE_FAILED: " + message);
        }
    }
}
