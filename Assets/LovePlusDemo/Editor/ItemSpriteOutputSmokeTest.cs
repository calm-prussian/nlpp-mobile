using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real ItemSprite output on an isolated Canvas. Original PNG/name
    /// consumers and live MonoBehaviour updates; no player state, prefs or saves.</summary>
    public static class ItemSpriteOutputSmokeTest
    {
        private sealed class Owner
        {
            public GameObject Root;
            public LovePlusItemSpritePresenter Presenter;
            public NativeCommandRegistry Commands;
            public ScenarioRuntime Runtime;
            public string StateBefore;
            public int BusinessCalls;
        }
        private static GameObject root;
        private static Canvas canvas;
        private static Camera camera;
        private static RenderTexture target;
        private static Font font;
        private static bool oldOptionsEnabled, stopping, oldHd;
        private static EnterPlayModeOptions oldOptions;
        private static string output, failure, settingsBefore;
        private static IEnumerator running;
        private static int previousFrame, oldFrameRate, oldVsync;
        private static long sampledNanoseconds;
        private static double deadline;
        private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly List<string> passed = new List<string>();
        private static readonly List<object> samples = new List<object>();
        private static readonly List<object> frames = new List<object>();
        private static readonly List<object> sources = new List<object>();
        private static readonly Dictionary<string, string> expectedPixels = new Dictionary<string, string>();

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Item output requires graphics; omit -nographics.");
            output = Environment.GetEnvironmentVariable("LOVEPLUS_ITEM_SPRITE_OUTPUT");
            if (string.IsNullOrEmpty(output)) output = "build/home-event-archive-20261031/item-output/run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            output = Path.GetFullPath(output); Directory.CreateDirectory(output);
            settingsBefore = Sha(File.ReadAllBytes("ProjectSettings/ProjectSettings.asset"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            oldHd = LovePlusHighDefinitionUi.Enabled;
            stopping = false; failure = null; previousFrame = -1; passed.Clear(); samples.Clear(); frames.Clear(); sources.Clear(); expectedPixels.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += StateChanged; EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived += OnLog;
                oldFrameRate = Application.targetFrameRate; oldVsync = QualitySettings.vSyncCount;
                Application.targetFrameRate = 60; QualitySettings.vSyncCount = 1; sampledNanoseconds = -16000000;
                deadline = EditorApplication.timeSinceStartup + 90;
                running = Verify(); EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged; Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                LovePlusHighDefinitionUi.SetEnabled(oldHd);
                Application.targetFrameRate = oldFrameRate; QualitySettings.vSyncCount = oldVsync;
                var settingsAfter = Sha(File.ReadAllBytes("ProjectSettings/ProjectSettings.asset"));
                if (settingsAfter != settingsBefore) failure = failure ?? "Item output QA changed shared ProjectSettings.";
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, cases = passed, samples, frames, sources,
                    settingsBefore, settingsAfter,
                    runtime_sha256 = Sha(File.ReadAllBytes(typeof(ScenarioRuntime).Assembly.Location)),
                    editor_sha256 = Sha(File.ReadAllBytes(typeof(ItemSpriteOutputSmokeTest).Assembly.Location)),
                    scope = "Isolated empty scene/Canvas and existing original CJK font; actual995/351/352 replay1 handlers, taskC0 presenter, installed PNG pack/name table and GPU readback. Real MonoBehaviour clock/slide/fade/4s/349,995 preserved receive/give direction and default camera category, same-icon metadata reuse and resource retirement/new-owner window. Business throws if called; no saves, prefs, phone, forced readiness or manufactured native result. Single-screen adapter output, not original pixel-layout identity."
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_ITEM_SPRITE_OUTPUT_OK: " : "LOVEPLUS_ITEM_SPRITE_OUTPUT_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Need(failure == null, failure);
                Need(EditorApplication.timeSinceStartup < deadline, "Actual ItemSprite output exceeded 90 seconds.");
                if (previousFrame == Time.frameCount) return; previousFrame = Time.frameCount;
                if (running.MoveNext()) return;
            }
            catch (Exception error) { failure = error.ToString(); }
            (running as IDisposable)?.Dispose(); running = null; EditorApplication.update -= Tick;
            if (root != null) UnityEngine.Object.Destroy(root);
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); target = null; }
            stopping = true; EditorApplication.isPlaying = false;
        }

        private static IEnumerator Verify()
        {
            LovePlusHighDefinitionUi.SetEnabled(false); //In-memory only; restore at suite exit, no PlayerPrefs.
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
            Need(font != null, "The actual existing CJK font is unavailable.");
            root = new GameObject("ItemSprite actual-output isolated QA");
            var cameraObject = new GameObject("ItemSprite QA camera", typeof(Camera)); cameraObject.transform.SetParent(root.transform);
            camera = cameraObject.GetComponent<Camera>(); camera.enabled = true; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .18f, .2f, 1); camera.cullingMask = 1 << 5;
            camera.aspect = 720f / 1280f;
            camera.transform.position = new Vector3(0, 0, -10);
            target = new RenderTexture(720, 1280, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
            var surface = new GameObject("ItemSprite QA Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            surface.transform.SetParent(root.transform); surface.layer = 5; canvas = surface.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = surface.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(240, 320); scaler.matchWidthOrHeight = 0;
            yield return null;

            var generic = NewOwner("995 existing item feedback", new ScenarioGameState());
            Call(generic, 995, 26, 6);
            Need(!generic.Presenter.Process.Giving && !generic.Presenter.Process.CurrentRequest.Giving.HasValue,
                "Actual995 incorrectly forced the category6 item into giving mode.");
            while (generic.Presenter.Process.State != 8) yield return null;
            samples.Add(InspectVisibleOutput(generic.Presenter, output)); CaptureFrame("995-receive-category6", generic.Presenter);
            Call(generic, 349);
            while (generic.Presenter.Process.State != 1) yield return null;
            Call(generic, 351, 8, 0);
            while (generic.Presenter.Process.State != 8) yield return null;
            Need(generic.Presenter.Process.Giving, "The existing351 did not establish its actual giving direction.");
            Call(generic, 995, 0, 255); //Original unknown byte category uses camera table0.
            while (generic.Presenter.Process.State != 8) yield return null;
            Need(generic.Presenter.Process.Giving && generic.Presenter.Process.CurrentRequest.Category == 0 &&
                !generic.Presenter.Process.CurrentRequest.Giving.HasValue, "Actual995 changed the existing giving byte or default metadata table.");
            samples.Add(InspectVisibleOutput(generic.Presenter, output)); CaptureFrame("995-preserved-giving-camera-default", generic.Presenter);
            Call(generic, 349);
            while (generic.Presenter.Process.State != 1) yield return null;
            CheckState(generic); generic.Presenter.Retire();
            passed.Add("actual995-reused-GPU-art-name-receive-and-preserved-give-default-camera-table349");

            var receive = NewOwner("Receive", new ScenarioGameState());
            Call(receive, 352, 8, 0);
            Need(receive.Presenter.Process.Giving == false && receive.Presenter.Process.State == 3,
                "Actual352 did not enter its resource-loading receive process.");
            var lastPosition = float.PositiveInfinity; var moved = false;
            while (receive.Presenter.Process.State != 8)
            {
                var p = receive.Presenter.Process;
                if (p.State == 6)
                {
                    Need(p.Position <= lastPosition + .001f, "Receive slide moved in the giving direction.");
                    moved |= p.Position < lastPosition && !float.IsPositiveInfinity(lastPosition); lastPosition = p.Position;
                    ObserveFrame(receive.Presenter, "receive-slide");
                }
                yield return null;
            }
            Need(moved, "Receive never produced an actual slide frame.");
            samples.Add(InspectVisibleOutput(receive.Presenter, output)); CaptureFrame("receive-hold", receive.Presenter);
            var autoExit = false;
            while (receive.Presenter.Process.State != 1)
            {
                var p = receive.Presenter.Process;
                if (p.State == 8) Need(p.Visible && p.HoldNanoseconds < 4000000000L, "Receive timed hold retained an expired hold state.");
                if (p.State == 10)
                {
                    Need(!p.CloseRequested && p.HoldNanoseconds >= 4000000000L,
                        "Automatic item exit was not driven by the original four-second clock.");
                    autoExit = true; ObserveFrame(receive.Presenter, "receive-timeout-slide");
                }
                yield return null;
            }
            Need(autoExit && !receive.Presenter.HasVisibleArtwork && Read<Texture2D>(receive.Presenter, "picture") == null,
                "Actual four-second exit retained visible art or its released texture.");
            CheckState(receive); passed.Add("actual352-replay-no-business-slide-four-second-timeout-and-release");

            Call(receive, 348, 0);
            Need(receive.Presenter.Process.CurrentRequest.Category == 4 && !receive.Presenter.Process.Giving,
                "Actual348 lost its consumable category or changed the existing receive mode.");
            while (receive.Presenter.Process.State != 8) yield return null;
            samples.Add(InspectVisibleOutput(receive.Presenter, output)); CaptureFrame("consumable-hold", receive.Presenter);
            Call(receive, 349);
            while (receive.Presenter.Process.State != 1) yield return null;
            CheckState(receive); passed.Add("actual348-original-consumable-art-name-and-no-business");

            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var pair = FindSameIconPair(text); var first = pair[0]; var second = pair[1];
            Call(receive, 351, (uint)first, 0);
            lastPosition = float.NegativeInfinity; moved = false;
            while (receive.Presenter.Process.State != 8)
            {
                var p = receive.Presenter.Process;
                if (p.State == 6)
                {
                    Need(p.Position >= lastPosition - .001f, "Giving slide moved in the receiving direction.");
                    moved |= p.Position > lastPosition && !float.IsNegativeInfinity(lastPosition); lastPosition = p.Position;
                    ObserveFrame(receive.Presenter, "giving-slide");
                }
                yield return null;
            }
            Need(moved, "Giving never produced an actual slide frame.");
            Need(receive.Presenter.Process.Giving, "Native351 did not set giving before presentation.");
            samples.Add(InspectVisibleOutput(receive.Presenter, output)); CaptureFrame("giving-hold", receive.Presenter);
            var backing = SampleBacking(receive.Presenter); var background = SamplePixel(0, 0);
            //ReadPixels stalls the GPU; observe a normal player frame before
            //starting the transition whose intermediate pixels are inspected.
            yield return null;
            receive.Presenter.Process.ChangeScreen(0); //Actual original message0x10, not a synthetic native ID.
            var fadeOut = false; var fadeIn = false;
            while (receive.Presenter.Process.State != 8 || receive.Presenter.Process.Screen != 0)
            {
                var p = receive.Presenter.Process; ObserveFrame(receive.Presenter, "actual-screen-message");
                if (p.Alpha > .15f && p.Alpha < .8f && p.State == 9 && !fadeOut)
                {
                    CheckPartialAlpha(receive.Presenter, backing, background); CaptureFrame("screen-fade-out", receive.Presenter); fadeOut = true;
                }
                if (p.Alpha > .15f && p.Alpha < .8f && p.State == 7 && !fadeIn)
                {
                    CheckPartialAlpha(receive.Presenter, backing, background); CaptureFrame("screen-fade-in", receive.Presenter); fadeIn = true;
                }
                yield return null;
            }
            Need(fadeOut && fadeIn && receive.Presenter.Process.Alpha == 1,
                "Actual screen transition did not render both alpha directions and restore the hold.");
            var oldRequest = receive.Presenter.Process.CurrentRequest;
            var oldPicture = Read<Texture2D>(receive.Presenter, "picture");
            var oldName = receive.Presenter.PresentedName; var loads = receive.Presenter.LoadedPictures;
            var generation = receive.Presenter.Process.ResourceGeneration; var oldHold = receive.Presenter.Process.HoldNanoseconds;
            Call(receive, 352, (uint)second, 0);
            Need(receive.Presenter.Process.State == 4 && ReferenceEquals(oldRequest, receive.Presenter.Process.CurrentRequest) &&
                receive.Presenter.Process.CurrentRequest.Item == first && receive.Presenter.Process.ResourceGeneration == generation &&
                receive.Presenter.Process.HoldNanoseconds == oldHold && !receive.Presenter.Process.Giving,
                "Same-icon request copied a new name/item, reloaded media or prematurely reset hold.");
            while (receive.Presenter.Process.State != 8) yield return null;
            Need(receive.Presenter.PresentedName == oldName && receive.Presenter.LoadedPictures == loads &&
                ReferenceEquals(Read<Texture2D>(receive.Presenter, "picture"), oldPicture),
                "Same-icon output lost original request/name/texture reuse.");
            samples.Add(InspectVisibleOutput(receive.Presenter, output)); CaptureFrame("same-icon-retained-name", receive.Presenter);
            Need(receive.Presenter.Process.HoldNanoseconds < 4000000000L, "349 test reached auto-timeout before its explicit command.");
            Call(receive, 349);
            Need(receive.Presenter.Process.CloseRequested, "Actual349 omitted the process close request.");
            while (receive.Presenter.Process.State != 1) { ObserveFrame(receive.Presenter, "explicit349-exit"); yield return null; }
            Need(Read<Texture2D>(receive.Presenter, "picture") == null && !receive.Presenter.HasVisibleArtwork,
                "349 completed without releasing actual texture/output.");
            CheckState(receive); passed.Add("actual351-352-replay-screen-alpha-cross-category-same-icon-original-name-and349");

            var presentations = receive.Presenter.PresentedItems;
            Call(receive, 352, 33, 0); Call(receive, 349);
            Need(receive.Presenter.Process.State == 3 && receive.Presenter.Process.CloseRequested,
                "Same-frame349 did not close the actual in-flight item resource.");
            while (receive.Presenter.Process.State != 1) yield return null;
            Need(!receive.Presenter.HasVisibleArtwork && receive.Presenter.PresentedItems == presentations,
                "An item closed before loading was forced visible or prepared.");
            //Original close during state3 may cache its resource in idle. Only
            //retirement, not an invented close policy, must release that cache.
            receive.Presenter.Retire(); yield return null;
            Need(Read<Texture2D>(receive.Presenter, "picture") == null && receive.Presenter.IsRetired,
                "Retirement did not release the closed loading resource.");
            ExpectRetired(receive); CheckState(receive);
            passed.Add("actual349-in-resource-state-no-forced-visibility-retirement-and-expired-native");

            var abandoned = NewOwner("RetireDuringRead", new ScenarioGameState());
            Call(abandoned, 351, 464, 0);
            var abandonedGeneration = abandoned.Presenter.Process.ResourceGeneration;
            var actualPendingRead = Read<Texture2D>(abandoned.Presenter, "picture") == null;
            samples.Add(new { phase = "retire-after-real-request", actualPendingRead,
                frame = Time.frameCount, abandonedGeneration, abandoned.Presenter.LoadedPictures });
            Need(actualPendingRead, "Real file read completed synchronously; this run did not observe an async retirement window.");
            abandoned.Presenter.Retire(); var abandonedLoads = abandoned.Presenter.LoadedPictures;
            Need(!abandoned.Presenter.Process.CompleteItemResource(abandonedGeneration, true),
                "A disposed process accepted an old resource generation.");
            ExpectRetired(abandoned);
            var freshState = ScenarioGameState.FromSnapshot(abandoned.Runtime.GameState.CaptureSnapshot());
            var fresh = NewOwner("FreshIndependentOwner", freshState);
            Need(!ReferenceEquals(fresh.Runtime.GameState, abandoned.Runtime.GameState), "Fresh item owner shares mutable game state.");
            Call(fresh, 352, 33, 0);
            while (fresh.Presenter.Process.State != 8) yield return null;
            samples.Add(InspectVisibleOutput(fresh.Presenter, output)); CaptureFrame("fresh-owner-received", fresh.Presenter);
            while (fresh.Presenter.Process.State != 1)
            {
                Need(abandoned.Presenter.IsRetired && abandoned.Presenter.LoadedPictures == abandonedLoads &&
                    !abandoned.Presenter.HasVisibleArtwork && Read<Texture2D>(abandoned.Presenter, "picture") == null &&
                    abandoned.Presenter.ArtworkKey == null, "Retired async read published late art into the new owner window.");
                yield return null;
            }
            CheckState(abandoned); CheckState(fresh); CheckState(receive);
            fresh.Presenter.Retire(); yield return null;
            Need(canvas.GetComponentsInChildren<RawImage>(true).All(value => value.texture == null),
                "Retirement left an old item texture on the Canvas.");
            passed.Add("actual-async-retire-new-owner-four-second-observation-and-source-state-isolation");
            foreach (var record in sources.Cast<JObject>())
                Need(Sha(ReadSource((string)record["artwork"])) == (string)record["png_sha256"],
                    "An installed source PNG changed during the output suite.");
        }

        private static Owner NewOwner(string name, ScenarioGameState state)
        {
            var result = new Owner { Root = new GameObject(name), Commands = new NativeCommandRegistry() };
            result.Root.transform.SetParent(root.transform); result.Presenter = result.Root.AddComponent<LovePlusItemSpritePresenter>();
            result.Presenter.Initialize(canvas.transform, font);
            result.Runtime = new ScenarioRuntime(state, result.Commands); result.StateBefore = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var id in new uint[] { 351, 352 }) result.Commands.Register(id, c =>
            { result.BusinessCalls++; c.GameState.WriteNativeValue(0xdeadc001, 1); throw new InvalidOperationException("Replay called gift business."); });
            result.Presenter.BindRuntime(result.Runtime, (_, error) => { failure = error.ToString(); });
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            LovePlusItemSpriteCommands.Configure(result.Commands, result.Runtime, result.Presenter.Process, (category, item) =>
            {
                var entry = LovePlusInventoryPresentationCatalog.Resolve(category, item);
                return new LovePlusItemSpriteProcess.Request(category, item, entry.IconSelector,
                    text.Resolve((ushort)entry.NameTable, entry.NameEntry), category == 4 ? (bool?)null : category == 6);
            }, 1, _ => { if (result.Presenter.IsRetired) throw new ObjectDisposedException("Retired item QA owner"); });
            foreach (var child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 5;
            return result;
        }
        private static void Call(Owner owner, int native, params uint[] args)
        {
            Need(owner.Runtime.Start(Program(native, args)) ==
                ScenarioRuntimeStatus.Completed && owner.Runtime.ReturnValue == args.Length && owner.Runtime.PendingTicket == null &&
                owner.Runtime.RegisteredAsyncCommands.Count == 0, "Actual ItemSprite native blocked, lost arity or failed: " + owner.Runtime.Error);
            CheckState(owner);
        }
        private static ScenarioObjectIr Program(int native, uint[] arguments)
        {
            var command = LoverDateScriptSmokeTest.Call(native, arguments); command.source_offsets = new[] { 1 };
            var result = new ScenarioExpression { kind = "operation_result", source_offset = 1 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { command },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }
        private static void CheckState(Owner owner) => Need(owner.BusinessCalls == 0 &&
            JsonConvert.SerializeObject(owner.Runtime.GameState.CaptureSnapshot()) == owner.StateBefore,
            "Replay item presentation changed its game state/business owner.");
        private static void ExpectRetired(Owner owner)
        {
            Need(owner.Runtime.Start(Program(349, Array.Empty<uint>())) ==
                ScenarioRuntimeStatus.Faulted && owner.Runtime.Error is ObjectDisposedException,
                "A retired presenter accepted an old native callback.");
        }
        private static int[] FindSameIconPair(LovePlusFriendMailTextCatalog text)
        {
            var gifts = Enumerable.Range(0, 513).Select(item => new { item, entry = LovePlusInventoryPresentationCatalog.Resolve(6, item) });
            var received = Enumerable.Range(0, 60).Select(item => new { item, entry = LovePlusInventoryPresentationCatalog.Resolve(3, item) });
            foreach (var gift in gifts.Where(row => row.entry.IconSelector != 0))
            {
                var sameIcon = received.FirstOrDefault(row => row.entry.IconSelector == gift.entry.IconSelector);
                if (sameIcon != null) return new[] { gift.item, sameIcon.item };
            }
            throw new InvalidOperationException("Actual gift/received catalogs contain no cross-category same-icon pair.");
        }

        /// <summary>Passive inspection only: callers must first observe real
        /// visible art. Never starts a request or changes process visibility.</summary>
        public static object InspectVisibleOutput(LovePlusItemSpritePresenter presenter, string folder = null)
        {
            Need(presenter != null && presenter.HasVisibleArtwork && presenter.Process.CurrentRequest != null,
                "No actual visible item output is available for inspection.");
            var request = presenter.Process.CurrentRequest;
            var entry = LovePlusInventoryPresentationCatalog.Resolve(request.Category, request.Item);
            var name = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve((ushort)entry.NameTable, entry.NameEntry);
            var panel = Read<RectTransform>(presenter, "panel"); var group = Read<CanvasGroup>(presenter, "group");
            var image = Read<LovePlusHighDefinitionUiRawImage>(presenter, "icon"); var label = Read<Text>(presenter, "label");
            Canvas.ForceUpdateCanvases();
            Need(entry.IconSelector == request.Icon && entry.Artwork == presenter.ArtworkKey &&
                request.Name == name && presenter.PresentedName == name && !string.IsNullOrWhiteSpace(name),
                "Visible item art/name is not the actual current original metadata request.");
            Need(image.texture != null && image.texture.name == "LovePlusDemo/UI/InventoryArtwork/" + entry.Artwork &&
                ReferenceEquals(image.texture, Read<Texture2D>(presenter, "picture")) && image.enabled &&
                label.font != null && label.cachedTextGenerator.vertexCount > 4,
                "Actual RawImage/font/Text consumer is missing or bound to another texture.");
            Need(panel.gameObject.activeInHierarchy && Math.Abs(group.alpha - presenter.Process.Alpha) < .0001f &&
                Math.Abs(panel.anchoredPosition.y - (120f - presenter.Process.Position)) < .001f &&
                !group.interactable && !group.blocksRaycasts && !image.raycastTarget && !label.raycastTarget,
                "Actual item output lost native alpha/motion wiring or consumed player input.");
            var bytes = ReadSource(entry.Artwork); var sourceHash = Sha(bytes);
            if (!expectedPixels.TryGetValue(sourceHash, out var expected))
            {
                var reference = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    Need(reference.LoadImage(bytes, true), "Installed original PNG did not decode.");
                    reference.filterMode = FilterMode.Bilinear; reference.wrapMode = TextureWrapMode.Clamp;
                    Need(image.texture.width == reference.width && image.texture.height == reference.height,
                        "Actual item texture dimensions differ from the installed PNG.");
                    expected = GpuHash(reference); expectedPixels[sourceHash] = expected;
                    if (!sources.Cast<JObject>().Any(record => (string)record["png_sha256"] == sourceHash))
                        sources.Add(JObject.FromObject(new
                        {
                            artwork = entry.Artwork, png_sha256 = sourceHash, length = bytes.Length,
                            width = reference.width, height = reference.height, gpu_sha256 = expected,
                            category = request.Category, item = request.Item, nativeIcon = request.Icon,
                            nameTable = entry.NameTable, nameEntry = entry.NameEntry, name
                        }));
                    if (!string.IsNullOrEmpty(folder))
                        File.WriteAllBytes(Path.Combine(folder, "source-icon-" + request.Icon.ToString("x8") + ".png"), bytes);
                }
                finally { UnityEngine.Object.DestroyImmediate(reference); }
            }
            var actual = GpuHash(image.texture);
            Need(actual == expected, "GPU source texture differs from the independently decoded installed PNG.");
            return new
            {
                frame = Time.frameCount, nanoseconds = presenter.Process.LastNanoseconds,
                request.Category, request.Item, request.Icon, request.Name, request.Giving,
                presenter.ArtworkKey, presenter.LoadedPictures, presenter.PresentedItems,
                state = presenter.Process.State, position = presenter.Process.Position,
                nativeAlpha = presenter.Process.Alpha, actualCanvasAlpha = group.alpha,
                actualCanvasPosition = new[] { panel.anchoredPosition.x, panel.anchoredPosition.y },
                texture = image.texture.name, width = image.texture.width, height = image.texture.height,
                displayedWidth = image.mainTexture.width, displayedHeight = image.mainTexture.height,
                sourcePngSha256 = sourceHash, actualGpuSha256 = actual,
                labelVertices = label.cachedTextGenerator.vertexCount
            };
        }

        private static byte[] ReadSource(string key)
        {
            var content = LovePlusResources.MountedRoot ?? LovePlusExternalContentRoot.DefaultPath;
            var index = JObject.Parse(File.ReadAllText(Path.Combine(content, "images/all/index.json")));
            var entry = index["entries"].Single(value => (string)value["id"] == key);
            var pack = (string)entry["pack"]; var offset = (long)entry["offset"]; var length = (int)entry["length"];
            Need(Path.GetFileName(pack) == pack && offset >= 0 && length > 0 && length <= 16 * 1024 * 1024,
                "Invalid actual PNG pack index record.");
            using var stream = File.OpenRead(Path.Combine(content, "images/all", pack));
            stream.Position = offset;
            using var reader = new BinaryReader(stream);
            var bytes = reader.ReadBytes(length); Need(bytes.Length == length, "Actual PNG pack is truncated.");
            return bytes;
        }

        private static string GpuHash(Texture source)
        {
            var previous = RenderTexture.active;
            var texture = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            try
            {
                Graphics.Blit(source, texture); RenderTexture.active = texture;
                pixels.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); pixels.Apply();
                return Sha(pixels.GetRawTextureData<byte>().ToArray());
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(texture); UnityEngine.Object.DestroyImmediate(pixels); }
        }
        private static void ObserveFrame(LovePlusItemSpritePresenter presenter, string phase)
        {
            var panel = Read<RectTransform>(presenter, "panel"); var group = Read<CanvasGroup>(presenter, "group");
            if (presenter.HasVisibleArtwork)
                Need(Math.Abs(group.alpha - presenter.Process.Alpha) < .0001f &&
                    Math.Abs(panel.anchoredPosition.y - (120f - presenter.Process.Position)) < .001f,
                    "Actual frame did not apply the process's alpha/position.");
            // Validate every frame, retain a bounded sample at the player's 60Hz cadence.
            if (presenter.Process.LastNanoseconds - sampledNanoseconds < 16000000 || frames.Count >= 4096) return;
            sampledNanoseconds = presenter.Process.LastNanoseconds;
            frames.Add(new { phase, frame = Time.frameCount, state = presenter.Process.State,
                ns = presenter.Process.LastNanoseconds, hold = presenter.Process.HoldNanoseconds,
                nativePosition = presenter.Process.Position, canvasPosition = panel.anchoredPosition.y,
                nativeAlpha = presenter.Process.Alpha, canvasAlpha = group.alpha,
                presenter.HasVisibleArtwork, presenter.LoadedPictures, presenter.PresentedItems });
        }
        private static void CaptureFrame(string name, LovePlusItemSpritePresenter presenter)
        {
            Canvas.ForceUpdateCanvases(); camera.Render();
            var old = RenderTexture.active; var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                var art = Read<LovePlusHighDefinitionUiRawImage>(presenter, "icon");
                var corners = new Vector3[4]; art.rectTransform.GetWorldCorners(corners);
                var lower = camera.WorldToScreenPoint(corners[0]); var upper = camera.WorldToScreenPoint(corners[2]);
                var x = Mathf.Clamp(Mathf.FloorToInt(lower.x), 0, pixels.width - 1);
                var y = Mathf.Clamp(Mathf.FloorToInt(lower.y), 0, pixels.height - 1);
                var width = Mathf.Clamp(Mathf.CeilToInt(upper.x) - x, 1, pixels.width - x);
                var height = Mathf.Clamp(Mathf.CeilToInt(upper.y) - y, 1, pixels.height - y);
                Need(pixels.GetPixels(x, y, width, height).Select(value => (Color32)value).Select(value =>
                    (value.r << 16) | (value.g << 8) | value.b).Distinct().Take(12).Count() == 12,
                    "The actual Canvas art region rendered a blank/flat output.");
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
                ObserveFrame(presenter, "capture:" + name);
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(pixels); }
        }
        private static Color SampleBacking(LovePlusItemSpritePresenter presenter)
        {
            Canvas.ForceUpdateCanvases(); camera.Render(); var panel = Read<RectTransform>(presenter, "panel");
            var point = camera.WorldToScreenPoint(panel.TransformPoint(new Vector3(panel.rect.xMax - 8, 0, 0)));
            var old = RenderTexture.active; var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(Mathf.Clamp((int)point.x, 0, target.width - 1), Mathf.Clamp((int)point.y, 0, target.height - 1), 1, 1), 0, 0);
                pixel.Apply(); return pixel.GetPixel(0, 0);
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(pixel); }
        }
        private static Color SamplePixel(int x, int y)
        {
            Canvas.ForceUpdateCanvases(); camera.Render();
            var old = RenderTexture.active; var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target; pixel.ReadPixels(new Rect(x, y, 1, 1), 0, 0); pixel.Apply(); return pixel.GetPixel(0, 0);
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(pixel); }
        }
        private static void CheckPartialAlpha(LovePlusItemSpritePresenter presenter, Color full, Color background)
        {
            var partial = SampleBacking(presenter);
            float Distance(Color value) => Math.Abs(value.r - background.r) + Math.Abs(value.g - background.g) + Math.Abs(value.b - background.b);
            Need(Distance(partial) > Distance(full) * .02f && Distance(partial) < Distance(full) * .98f,
                "Actual Canvas pixel did not respond to the native alpha transition.");
        }
        private static T Read<T>(LovePlusItemSpritePresenter presenter, string field) =>
            (T)typeof(LovePlusItemSpritePresenter).GetField(field, Private).GetValue(presenter);
        private static string Sha(byte[] bytes)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
    }
}
