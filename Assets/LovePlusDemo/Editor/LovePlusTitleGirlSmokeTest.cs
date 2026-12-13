using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleGirlSmokeTest
    {
        private static int[] Characters = { 0, 1, 2, 0, 1 };
        private static bool closing;
        private static string output;
        private static string oldSaveRoot;
        private static bool previousStartup, previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static string failure;
        private static int step;
        private static double deadline;
        private static bool stopping;
        private static bool earlyTouch;
        private static bool greetingTouch;
        private static double touchTime;
        private static bool lipSyncCheck;
        private static int expectedOpenSamples, actualOpenSamples;
        private static int lastVoiceSampleFrame = -1;
        private static int lastPixelMouthType;
        private static bool mouthPixelsVerified, greetingLipVerified;
        private static bool lipSyncResetOnly;
        private static bool naturalLipSync;
        private static int naturalMouthFrames;
        private static readonly HashSet<int> naturalCapturedTypes = new HashSet<int>();
        private static bool startupSlotCheck;
        private static byte[] startupSlotBytes;
        private static double greetingCompletedAt;
        private static bool phoneLipSyncFixture;
        private static bool strippedFacialStates;
        private static readonly List<AnimationClip> strippedFacialClips = new List<AnimationClip>();

        public static void RunPhoneLipSync()
        {
            phoneLipSyncFixture = true;
            RunNaturalLipSync();
        }

        public static void RunStartupSlot()
        {
            startupSlotCheck = true;
            LovePlus.Scenario.Editor.TitleSaveSelectionSmokeTest.RunFromCommandLine();
            Run();
        }

        public static void RunNaturalLipSync()
        {
            LovePlusEmbeddedFacePoseSmokeTest.RunFromCommandLine();
            naturalLipSync = true;
            Camera.onPostRender += ObserveNaturalMouth;
            RunLipSync();
            Characters = phoneLipSyncFixture ? new[] { 0 } : new[] { 0, 1, 2, 0, 1, 2, 0 };
        }

        public static void RunLipSyncReset()
        {
            lipSyncResetOnly = true;
            RunLipSync();
            Characters = new[] { 0 };
        }

        public static void RunLipSync()
        {
            if (!naturalLipSync)
            {
                naturalLipSync = true;
                Camera.onPostRender += ObserveNaturalMouth;
            }
            lipSyncCheck = true;
            Characters = new[] { 0, 1, 2, 0, 1, 2, 0 };
            Run();
        }

        public static void RunEarlyTouch()
        {
            earlyTouch = true;
            Run();
        }

        public static void RunGreetingTouch()
        {
            greetingTouch = true;
            Run();
        }

        // Run with graphics enabled; this also checks pixels in the transparent RT.
        public static void Run()
        {
            LovePlus.Scenario.Editor.TitleGirlSelectionSmokeTest.RunAll();
            output = Path.GetFullPath("build/title-girl-smoke/" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            if (startupSlotCheck)
            {
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                var first = new LovePlusPersistentSession(store, "save01");
                first.Progression.OpeningProfile.SetCharacter(0); first.Save();
                var third = new LovePlusPersistentSession(store, "save03");
                third.Progression.OpeningProfile.SetCharacter(2); third.Save();
                startupSlotBytes = File.ReadAllBytes(Path.Combine(output, "saves", "save03.json"));
            }
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            //The real asynchronous gate advances frame-budgeted imports.
            //A synchronous smoke startup can no longer complete that work.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                step = -1;
                stopping = false;
                failure = null;
                deadline = EditorApplication.timeSinceStartup + 90;
                Screen.SetResolution(360, 640, false);
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                if (failure != null) Debug.LogError("LOVEPLUS_TITLE_GIRL_FAILED: " + failure);
                else Debug.Log("LOVEPLUS_TITLE_GIRL_OK: " + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "TitleGirl timed out.");
                var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                var title = UnityEngine.Object.FindObjectOfType<LovePlusTitlePresentationController>();
                if (bootstrap == null || title == null) return;
                if (Field<LovePlusStartupSequenceController>(bootstrap, "startupSequence")?.IsLoading == true) return;
                var girl = Field<GameObject>(bootstrap, "characterRoot");
                var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>(true);
                if (composite == null) return;
                var image = composite.GetComponent<RawImage>();
                if (step == -1)
                {
                    if (title.Phase != LovePlusTitlePhase.TouchStart) return;
                    if (startupSlotCheck)
                    {
                        var session = Field<LovePlusPersistentSession>(bootstrap, "persistentSession");
                        Require(session.HasLoadedSave && session.SlotName == "save03" &&
                            session.Progression.OpeningProfile.Character == 2 && title.GirlPhase != LovePlusTitleGirlPhase.Absent,
                            "Natural startup ignored the last saved Nene slot.");
                        var greeting = Field<LovePlusTitleGirlPlayback>(bootstrap, "titleGirlPlayback");
                        Require(greeting.Failure == null, "The actual Title greeting failed.");
                        if (!greeting.GreetingComplete) return;
                        Require(File.ReadAllBytes(Path.Combine(output, "saves", "save03.json")).SequenceEqual(startupSlotBytes),
                            "The startup greeting rewrote the selected story slot.");
                        Debug.Log("LOVEPLUS_TITLE_STARTUP_SLOT_OK: save03, girl=2");
                        Finish();
                        return;
                    }
                    Require(title.GirlPhase == LovePlusTitleGirlPhase.Absent && !image.enabled,
                        "A fresh install must not fabricate a selected heroine.");
                    step = 0;
                    ShowCharacter(bootstrap, title);
                    return;
                }
                if (title.Phase == LovePlusTitlePhase.Intro)
                {
                    Require(!girl.activeSelf && !image.enabled, "Girl is visible during the logo intro.");
                    return;
                }
                var playback = Field<LovePlusTitleGirlPlayback>(bootstrap, "titleGirlPlayback");
                Require(playback.Failure == null, "Original title script failed: " + playback.Failure);
                if (naturalLipSync && !strippedFacialStates && playback.Active && playback.Started)
                {
                    // Simulate the actual Android bundle: named states exist,
                    // but its compiled Mecanim clips contain no Legacy curves.
                    var actor = Field<LovePlusCharacterPresentationController>(bootstrap, "characterPresentation");
                    var animation = Field<Animation>(actor, "legacyAnimation");
                    foreach (var name in new[] { "brow", "eye", "mouth" })
                    {
                        var layer = Field<object>(actor, name);
                        var states = (List<AnimationState>)layer.GetType().GetField("States").GetValue(layer);
                        for (var index = 0; index < states.Count; index++)
                        {
                            var clip = new AnimationClip { name = states[index].clip.name, legacy = true };
                            animation.RemoveClip(clip.name); animation.AddClip(clip, clip.name);
                            states[index] = animation[clip.name];
                            strippedFacialClips.Add(clip);
                        }
                    }
                    strippedFacialStates = true;
                }
                if (lipSyncCheck && !closing && playback.Active && playback.Started &&
                    title.Phase == LovePlusTitlePhase.TouchStart && lastVoiceSampleFrame != Time.frameCount)
                {
                    lastVoiceSampleFrame = Time.frameCount;
                    var sink = Field<UnityScenarioPresentationSink>(playback, "sink");
                    var source = sink.ActiveVoiceSource;
                    if (source != null && source.isPlaying && source.clip != null &&
                        source.clip.name.StartsWith("voice_", StringComparison.Ordinal) &&
                        uint.TryParse(source.clip.name.Substring(6), out var voiceId))
                    {
                        var track = LovePlusNativeLipSyncData.Find(voiceId);
                        var milliseconds = (int)((long)source.timeSamples * 1000 / source.clip.frequency);
                        if (track?.MouthAt(milliseconds) > 0) expectedOpenSamples++;
                        var lip = bootstrap.GetComponent<LovePlusVoiceLipSync>();
                        if (lip.CurrentMouthOpenType > 0) actualOpenSamples++;
                        var external = Field<LovePlusExternalModelCommandSession>(bootstrap, "scenarioFashionSession");
                        var actor = external.IsActive ? external.ActivePresentation :
                            Field<LovePlusCharacterPresentationController>(bootstrap, "characterPresentation");
                        if (lip.CurrentMouthOpenType == 0) lastPixelMouthType = 0;
                        if (!naturalLipSync && !mouthPixelsVerified && lip.CurrentMouthOpenType > 0 &&
                            lip.CurrentMouthOpenType != lastPixelMouthType &&
                            actor.MouthOpenType == lip.CurrentMouthOpenType && actor.GazeState.Mouth.Weight >= .99f &&
                            actor.GazeState.Mouth.Selected != actor.GazeState.Mouth.ReturnResource)
                        {
                            lastPixelMouthType = lip.CurrentMouthOpenType;
                            VerifyMouthPixels(composite, actor);
                        }
                    }
                    if (playback.GreetingComplete && !playback.IsRepeatVisit && !greetingLipVerified)
                    {
                        Require(expectedOpenSamples > 0, "Title greeting did not exercise original open-mouth events.");
                        Require(actualOpenSamples > 0, $"Title greeting stayed closed: girl={Characters[step]}, " +
                            $"expectedOpenSamples={expectedOpenSamples}, actualOpenSamples={actualOpenSamples}.");
                        Require(mouthPixelsVerified, "Title mouth numbers changed without visible mouth movement.");
                        greetingLipVerified = true;
                        greetingCompletedAt = EditorApplication.timeSinceStartup;
                        Debug.Log($"LOVEPLUS_TITLE_LIP_SYNC_SAMPLE_OK girl={Characters[step]} expected={expectedOpenSamples} actual={actualOpenSamples}");
                    }
                }
                if (closing)
                {
                    if (earlyTouch || greetingTouch)
                    {
                        Require(playback.Exiting || title.Phase == LovePlusTitlePhase.Menu ||
                                EditorApplication.timeSinceStartup - touchTime < 0.25,
                            "Touch Start waited for the entry/greeting instead of starting the exit.");
                        if (playback.Exiting)
                        {
                            var voice = Field<UnityScenarioPresentationSink>(playback, "sink");
                            //Native StopAll silences now, then Tick retires
                            //the stopped handle. IsBusy includes that pending
                            //slot; it does not mean sound remains audible.
                            Require(Field<ScenarioRuntimeDriver>(playback, "driver") == null &&
                                    !HasAudibleVoiceOutput(voice),
                                "The greeting VM or audible voice survived the exit request.");
                        }
                    }
                    if (title.Phase != LovePlusTitlePhase.Menu) return;
                    if (title.UsesOriginalUiTransitions && !title.OriginalMenuReady) return;
                    Require(!girl.activeSelf && !image.enabled, "Girl leaked into menu.");
                    Require(!playback.Active, "Title VM survived menu transition.");
                    Require(!Field<UnityScenarioPresentationSink>(playback, "sink").IsVoiceSequencePlaying,
                        "Stopped Title voice handles did not retire before the menu.");
                    if (step == 0 && !earlyTouch && !greetingTouch && !lipSyncCheck)
                    {
                        Require(title.UsesOriginalUiTransitions, "The active Title omitted original UI acts.");
                        foreach (var size in new[] { new Vector2Int(720, 1280), new Vector2Int(720, 1600), new Vector2Int(768, 1024) })
                            LovePlusScenarioCapture.Capture(bootstrap, output,
                                $"native-menu-{size.x}x{size.y}", size.x, size.y);
                    }
                    closing = false;
                    title.Hide();
                    step++;
                    if (step == Characters.Length)
                    {
                        if (lipSyncCheck) LovePlusNativeLipSyncSmokeTest.RunFromCommandLine();
                        Finish();
                        return;
                    }
                    ShowCharacter(bootstrap, title);
                    return;
                }
                if (earlyTouch || greetingTouch)
                {
                    if (!girl.activeInHierarchy || !image.enabled) return;
                    if (greetingTouch && !Field<bool>(playback, "scriptStarted") && !playback.IsRepeatVisit) return;
                    Require(!playback.GreetingComplete || playback.IsRepeatVisit,
                        "The early-touch fixture missed the greeting.");
                    VerifyAppearance(bootstrap, girl);
                    ClickTouchSurface();
                    // A second event in the same frame must not restart the exit.
                    title.OnTouchStart();
                    touchTime = EditorApplication.timeSinceStartup;
                    closing = true;
                    deadline = touchTime + 5;
                    return;
                }
                if (title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                Require(girl.activeSelf && image.enabled && !image.raycastTarget,
                    "Live portrait is absent or blocks Touch Start.");
                var presentation = Field<LovePlusCharacterPresentationController>(bootstrap, "characterPresentation");
                Require(!presentation.CurrentBodyClipName.StartsWith("sd_", StringComparison.Ordinal),
                    "An SD clip was used for the normal title model.");
                Require(presentation.RequestedMotionSelectors.Contains(268u), "Original entry motion was omitted.");
                Require(playback.GreetingComplete, "Title greeting did not complete.");
                if (lipSyncCheck)
                {
                    if (naturalLipSync && EditorApplication.timeSinceStartup - greetingCompletedAt < .5) return;
                    ClickTouchSurface();
                    closing = true;
                    deadline = EditorApplication.timeSinceStartup + 12;
                    return;
                }
                if (step == 4) Require(presentation.RequestedMotionSelectors.Count > 1, "Lover SBIN2 motion commands were not executed.");
                if (step == 3) Require(presentation.RequestedMotionSelectors.Contains(530u), "Repeat visit did not queue 530.");
                var intro = image.transform.parent;
                var viewport = intro.parent.Find("3DS Right Screen 240x320");
                Require(intro.Find("Title Logo Layer").GetSiblingIndex() < image.transform.GetSiblingIndex() &&
                        image.transform.GetSiblingIndex() < intro.Find("Native Title copyright").GetSiblingIndex() &&
                        intro.Find("Title Game Version") == null &&
                        intro.GetSiblingIndex() < viewport.GetSiblingIndex(),
                    "Expected logo < girl < footer/Touch Start draw order.");
                foreach (var material in girl.GetComponentsInChildren<Renderer>(true)
                             .SelectMany(value => value.sharedMaterials).Distinct())
                {
                    if (material == null) continue;
                    if (material.GetFloat("_PortraitCoverage") == 1)
                        Require(material.GetFloat("_NativeSrcBlend") == 1 &&
                                material.GetFloat("_NativeDstBlend") == 0,
                            "Portrait coverage would alter source-alpha RGB blending.");
                }
                VerifyPixels(image, step);
                VerifyCompositeColor(composite);
                CaptureComposition(bootstrap, $"title-{step}-{Characters[step]}.png", 1280);
                CaptureComposition(bootstrap, $"title-tall-{step}-{Characters[step]}.png", 1592);
                VerifyAppearance(bootstrap, girl);
                ClickTouchSurface();
                closing = true;
                deadline = EditorApplication.timeSinceStartup + 12;

            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void ClickTouchSurface()
        {
            var pointer = new PointerEventData(EventSystem.current)
                { position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0, "The visible title has no touch target.");
            var button = hits[0].gameObject.GetComponentInParent<Button>();
            Require(button != null && button.name == "Touch Anywhere Fullscreen" && button.IsInteractable(),
                "The fullscreen title touch target is blocked or disabled.");
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static bool HasAudibleVoiceOutput(UnityScenarioPresentationSink sink)
        {
            bool Audible(AudioSource source) => source != null && source.isPlaying && source.volume > 0.0001f;
            if (Audible(sink.ActiveVoiceSource)) return true;
            if (sink.VoicePlayback == null) return false;
            //The voice owner shares Bootstrap's GameObject with BGM/SE.
            //Inspect its own output handles, not unrelated AudioSources.
            var outputs = Field<System.Collections.IDictionary>(sink.VoicePlayback, "outputs");
            return outputs.Values.Cast<object>().Any(output => Audible((AudioSource)output.GetType()
                .GetField("Source", BindingFlags.Instance | BindingFlags.Public).GetValue(output)));
        }

        private static void VerifyAppearance(LovePlusDemoBootstrap bootstrap, GameObject girl)
        {
            var state = Field<LovePlusFashionPresentationController>(bootstrap, "fashionPresentation")
                .CaptureState((uint)Characters[step]);
            var expectedSkin = LovePlusNativeMaterialState.Constant0(Characters[step], state.SuntanMode, state.SuntanStrength);
            var expectedHair = (Color)new Color32((byte)state.HairColor[0], (byte)state.HairColor[1],
                (byte)state.HairColor[2], 255);
            var checkedSkin = 0;
            foreach (var material in girl.GetComponentsInChildren<Renderer>(true)
                         .SelectMany(value => value.sharedMaterials).Where(value => value != null).Distinct())
            {
                var usage = material.GetTag("LovePlusConstant0Usage", false, "");
                if (usage.Length > 0 && usage != "0")
                {
                    checkedSkin++;
                    Require(material.GetColor("_NativeConstant0") == expectedSkin,
                        $"Title skin differs from the native appearance: girl={Characters[step]}, material={material.name}, " +
                        $"actual={material.GetColor("_NativeConstant0")}, expected={expectedSkin}.");
                }
                if (material.GetTag("LovePlusComplexModel", false, "").Length > 0)
                    Require(material.GetVectorArray("_NativeTevConstants")[1] == (Vector4)expectedHair,
                        $"Title hair color was not published: girl={Characters[step]}, material={material.name}.");
            }
            Require(checkedSkin > 0, "The title appearance test checked no skin materials.");
        }

        private static void VerifyCompositeColor(LovePlusTitleGirlComposite composite)
        {
            var camera = Field<Camera>(composite, "portraitCamera");
            var target = camera.targetTexture;
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var originals = Field<Dictionary<Material, float[]>>(composite, "originalCoverage")
                .Where(pair => pair.Key != null).ToDictionary(pair => pair.Key, pair => pair.Value);
            var properties = (string[])typeof(LovePlusTitleGirlComposite).GetField("CoverageProperties",
                BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var portraitValues = originals.Keys.ToDictionary(material => material,
                material => properties.Select(material.GetFloat).ToArray());
            try
            {
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var portrait = pixels.GetPixels32();
                foreach (var pair in originals)
                    for (var index = 0; index < properties.Length; index++)
                        pair.Key.SetFloat(properties[index], pair.Value[index]);
                camera.Render();
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var native = pixels.GetPixels32();
                var different = 0;
                for (var index = 0; index < native.Length; index++)
                {
                    if (portrait[index].a != 255) continue;
                    if (Math.Abs(portrait[index].r - native[index].r) > 1 ||
                        Math.Abs(portrait[index].g - native[index].g) > 1 ||
                        Math.Abs(portrait[index].b - native[index].b) > 1) different++;
                }
                Require(different == 0, $"Title coverage changed RGB in {different} opaque pixels.");
                Debug.Log($"LOVEPLUS_TITLE_COMPOSITE_RGB_OK: girl={Characters[step]}");
            }
            finally
            {
                foreach (var pair in portraitValues)
                    for (var index = 0; index < properties.Length; index++)
                        pair.Key.SetFloat(properties[index], pair.Value[index]);
                camera.Render();
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void ShowCharacter(LovePlusDemoBootstrap bootstrap, LovePlusTitlePresentationController title)
        {
            naturalMouthFrames = 0;
            strippedFacialStates = false;
            naturalCapturedTypes.Clear();
            expectedOpenSamples = actualOpenSamples = 0;
            mouthPixelsVerified = greetingLipVerified = false;
            lastPixelMouthType = 0;
            title.Hide();
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "fixtures"));
            var clock = phoneLipSyncFixture ? new DateTime(2026, 11, 24, 14, 37, 0) : new DateTime(2026, 5, 18, 12, 0, 0);
            var session = lipSyncCheck
                ? new LovePlusPersistentSession(store, "girl-" + Characters[step], () => clock)
                : new LovePlusPersistentSession(store, "girl-" + Characters[step]);
            if (phoneLipSyncFixture)
            {
                store.Save("girl-0", LovePlusSaveCodec.Deserialize(File.ReadAllText(
                    "build/title-lip-sync-20261124/phone-followup/save01.json")));
                Require(session.TryLoad(), "Read-only phone snapshot did not load.");
                SetField(bootstrap, "loverEditorClock", (Func<DateTime>)(() => clock));
                var found = false;
                for (uint seed = 0; seed < 1000; seed++)
                {
                    session.ScenarioState.ReseedRandom(seed);
                    if (new LovePlusTitleGirlSelection(session, 0, clock).Token != 0x140071001a000000UL) continue;
                    session.ScenarioState.ReseedRandom(seed); found = true; break;
                }
                Require(found, "Actual phone Title greeting is no longer eligible.");
            }
            else if (lipSyncCheck)
            {
                SetField(bootstrap, "loverEditorClock", (Func<DateTime>)(() => clock));
                session.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 3, 2), clock);
                session.ScenarioState.ReseedRandom(0x215ab);
            }
            if (!phoneLipSyncFixture)
            {
                session.Progression.OpeningProfile.SetCharacter(Characters[step]);
                session.Progression.Relationship((uint)Characters[step]).SetNativeCandidateScores(Characters[step] * 100, 0);
            }
            if (lipSyncCheck && step >= 3 && step <= 5)
            {
                var girl = Characters[step];
                session.Progression.OpeningProfile.SetRoomStyle(1);
                session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                session.Progression.Relationship((uint)girl).SetCharacterType(0);
                session.Progression.FriendMode.Complete(girl);
                session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl),
                    session.Progression.Calendar.OriginalDate);
                session.StoryMode.CompleteFriendMode();
                var scheduler = new LovePlusStoryModeSession(session.Progression, session.ScenarioState,
                    session.StoryMode, LovePlusStoryModeDemoContent.Create());
                scheduler.InitializeLoverHome(observedTime: clock);
            }
            else if (!lipSyncCheck && step == 4) session.Progression.FriendMode.Complete((Characters[step] + 1) % 3);
            // Deliberately mismatched relationship owner exercises 405cc8's
            // original empty-query fallback (k113), including body/face/queue.
            session.Save();
            var restored = lipSyncCheck
                ? new LovePlusPersistentSession(store, "girl-" + Characters[step], () => clock)
                : new LovePlusPersistentSession(store, "girl-" + Characters[step]);
            Require(restored.TryLoad(), "Fixture save did not load.");
            SetField(bootstrap, "persistentSession", restored);
            if (lipSyncCheck && (step == 6 || lipSyncResetOnly))
            {
                var audio = Field<UnityScenarioAudioSink>(bootstrap, "audioPresentation");
                audio.SetLipSync(false); // A prior script's25/648 disabled its actor.
            }
            if (lipSyncCheck || step != 3)
                typeof(LovePlusTitlePresentationController).GetField("<VisitCount>k__BackingField",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(title, 0);
            Invoke(bootstrap, "ShowTitle");
            deadline = EditorApplication.timeSinceStartup + 90;
        }

        private static void VerifyMouthPixels(LovePlusTitleGirlComposite composite,
            LovePlusCharacterPresentationController actor)
        {
            var camera = Field<Camera>(composite, "portraitCamera");
            var target = camera.targetTexture;
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            var openType = actor.MouthOpenType;
            try
            {
                // Publish the same pose path for both samples, so procedural
                // head/physics caches cannot contribute a false pixel delta.
                actor.SamplePresentationPose();
                foreach (var matrices in actor.transform.root.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true))
                {
                    matrices.ResetPose();
                    matrices.Publish();
                }
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                var open = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(output, $"mouth-{step}-open.png"), pixels.EncodeToPNG());
                actor.SetMouthOpenType(0);
                actor.GazeState.Mouth.Tick(100);
                actor.SamplePresentationPose();
                foreach (var matrices in actor.transform.root.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true))
                {
                    matrices.ResetPose();
                    matrices.Publish();
                }
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                var closed = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(output, $"mouth-{step}-closed.png"), pixels.EncodeToPNG());
                var changed = open.Zip(closed, (first, second) =>
                    Math.Abs(first.r - second.r) + Math.Abs(first.g - second.g) + Math.Abs(first.b - second.b))
                    .Count(delta => delta > 0);
                // Some original vowel poses round to the same pixels at this
                // framing. Keep observing the greeting's other phonemes; the
                // end-of-greeting assertion still requires a visible change.
                if (changed > 0)
                {
                    mouthPixelsVerified = true;
                    Debug.Log($"LOVEPLUS_TITLE_MOUTH_PIXELS_OK case={step} girl={Characters[step]} openType={openType} changed={changed}");
                }
            }
            finally
            {
                actor.SetMouthOpenType(openType);
                actor.GazeState.Mouth.Tick(100);
                actor.SamplePresentationPose();
                foreach (var matrices in actor.transform.root.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true))
                {
                    matrices.ResetPose();
                    matrices.Publish();
                }
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        // Observe the published normal frame. Never sample animation, reset a
        // matrix owner, change a phoneme, or publish a palette in this check.
        private static void ObserveNaturalMouth(Camera camera)
        {
            if (stopping || closing || step < 0 || camera.name != "TitleGirl Camera") return;
            try
            {
                var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                var lip = bootstrap.GetComponent<LovePlusVoiceLipSync>();
                var external = Field<LovePlusExternalModelCommandSession>(bootstrap, "scenarioFashionSession");
                var actor = external.IsActive ? external.ActivePresentation :
                    Field<LovePlusCharacterPresentationController>(bootstrap, "characterPresentation");
                if (actor == null || actor.GazeState.Mouth.Weight < .99f) return;
                var checkedBones = 0;
                foreach (var matrices in actor.transform.root.GetComponentsInChildren<LovePlusNativeBoneMatrices>())
                foreach (var bone in matrices.GetComponentsInChildren<Transform>())
                {
                    if (!bone.name.StartsWith("bone_", StringComparison.Ordinal) ||
                        !int.TryParse(bone.name.Substring(5), out var index) || index < 94 || index > 101) continue;
                    var expected = matrices.World(bone.parent) * matrices.Local(bone);
                    var actual = matrices.World(bone);
                    var error = 0f;
                    for (var n = 0; n < 16; n++) error = Mathf.Max(error, Mathf.Abs(expected[n] - actual[n]));
                    Require(error < .0001f, $"Natural mouth palette is stale: frame={Time.frameCount}, " +
                        $"type={lip.CurrentMouthOpenType}, bone={bone.name}, error={error}.");
                    checkedBones++;
                }
                Require(checkedBones > 0, "No natural mouth bones were checked.");
                var layer = Field<object>(actor, "mouth");
                var clips = (List<AnimationClip>)layer.GetType().GetField("Clips").GetValue(layer);
                var clip = clips.Single(value => value.name == actor.GazeState.Mouth.Selected);
                var binding = AnimationUtility.GetCurveBindings(clip).Single(value =>
                    value.path.EndsWith("/bone_94", StringComparison.Ordinal) && value.propertyName == "m_LocalPosition.y");
                var animated = Field<Animation>(actor, "legacyAnimation").transform.Find(binding.path);
                var expectedY = AnimationUtility.GetEditorCurve(clip, binding).Evaluate(0);
                if (actor.GazeState.Mouth.Destination != null)
                {
                    var sourceClip = clips.Single(value => value.name == actor.GazeState.Mouth.Source);
                    var sourceBinding = AnimationUtility.GetCurveBindings(sourceClip).Single(value =>
                        value.path == binding.path && value.propertyName == binding.propertyName);
                    expectedY = Mathf.Lerp(AnimationUtility.GetEditorCurve(sourceClip, sourceBinding).Evaluate(0),
                        expectedY, actor.GazeState.Mouth.Weight);
                }
                Require(Mathf.Abs(animated.localPosition.y - expectedY) < .000001f,
                    $"Natural mouth pose was overwritten: type={lip.CurrentMouthOpenType}, clip={clip.name}, " +
                    $"expectedY={expectedY}, actualY={animated.localPosition.y}.");
                if (naturalCapturedTypes.Add(lip.CurrentMouthOpenType))
                {
                    var target = camera.targetTexture;
                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, $"natural-{step}-type-{lip.CurrentMouthOpenType}.png"), pixels.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(pixels);
                    RenderTexture.active = previous;
                    Debug.Log($"LOVEPLUS_TITLE_NATURAL_MOUTH_FRAME case={step} type={lip.CurrentMouthOpenType} " +
                        $"clip={clip.name} bones={checkedBones} y={animated.localPosition.y}");
                }
                if (lip.CurrentMouthOpenType <= 0) return;
                naturalMouthFrames++;
                mouthPixelsVerified = naturalMouthFrames >= 3;
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void VerifyPixels(RawImage image, int index)
        {
            var previous = RenderTexture.active;
            var target = (RenderTexture)image.texture;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                var colors = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(output, $"portrait-{index}.png"), pixels.EncodeToPNG());
                Require(colors.Count(value => value.a > 200) > colors.Length / 20,
                    "The live girl rendered no substantial opaque pixels.");
                Require(colors.Count(value => value.a < 5) > colors.Length / 5,
                    "The portrait background is not transparent.");
                var skin = colors.Where(value => value.r > 200 && value.g > 140 &&
                    value.b > 120 && value.r > value.g + 8 && value.g >= value.b).ToArray();
                Require(skin.Length > 1000 && skin.Count(value => value.a > 200) > skin.Length * 0.95f,
                    $"Native face masks punched transparent holes in the portrait skin: " +
                    $"opaque={skin.Count(value => value.a > 200)}/{skin.Length}.");
                Require(colors.Skip(colors.Length / 2).Count(value => value.a > 200) > colors.Length / 20,
                    "The camera cropped the heroine into the bottom of the portrait.");

            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void CaptureComposition(LovePlusDemoBootstrap bootstrap, string filename, int height)
        {
            // Batch mode has no Game view backbuffer for ScreenCapture. Render
            // the same live Canvas into a portrait target for visual inspection.
            var canvas = Field<Canvas>(bootstrap, "canvas");
            var oldMode = canvas.renderMode;
            var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance;
            var previous = RenderTexture.active;
            var target = new RenderTexture(720, height, 24);
            var pixels = new Texture2D(720, height, TextureFormat.RGBA32, false);
            var cameraObject = new GameObject("Title composition capture", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = target;
            camera.cullingMask = ~((1 << 29) | (1 << 30) | (1 << 31));
            camera.transform.position = new Vector3(0, 0, -10);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update");
                Canvas.ForceUpdateCanvases();
                Invoke(bootstrap, "UpdateTitleFullscreenLayout");
                Canvas.ForceUpdateCanvases();
                var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                composite.RefreshViewport();
                Field<Camera>(composite, "portraitCamera").Render();
                VerifyExpandedViewport(composite.GetComponent<RawImage>(), height);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, filename), pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode;
                canvas.worldCamera = oldCamera;
                canvas.planeDistance = oldPlane;
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void VerifyExpandedViewport(RawImage image, int height)
        {
            var target = (RenderTexture)image.texture;
            var parent = (RectTransform)image.transform.parent;
            Require(Vector2.Distance(image.rectTransform.rect.size, parent.rect.size) < 0.01f,
                "TitleGirl is still confined to a centered sub-frame.");
            Require(target.width == 720 && Math.Abs(target.height - height) <= 1,
                "The portrait camera does not match the full phone viewport.");
            // The old centered 720x960 RT ended at this waist-level row. Verify
            // actual body pixels continue across and below it on both phone ratios.
            var formerBottom = (target.height - 960) / 2;
            var previous = RenderTexture.active;
            var strip = new Texture2D(target.width, 9, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                strip.ReadPixels(new Rect(0, formerBottom - 4, target.width, 9), 0, 0);
                strip.Apply();
                var pixels = strip.GetPixels32();
                for (var row = 0; row < 9; row++)
                    Require(pixels.Skip(row * target.width).Take(target.width).Count(p => p.a > 200) > target.width / 20,
                        "The character is cut off at the former 240x320 viewport boundary.");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(strip);
            }
        }

        private static T Field<T>(object target, string name) =>
            (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static void Invoke(object target, string name) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private static void Finish()
        {
            foreach (var clip in strippedFacialClips) UnityEngine.Object.DestroyImmediate(clip);
            strippedFacialClips.Clear();
            Camera.onPostRender -= ObserveNaturalMouth;
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }
    }
}
