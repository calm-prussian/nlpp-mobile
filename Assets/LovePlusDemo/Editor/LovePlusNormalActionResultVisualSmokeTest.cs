using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNormalActionResultVisualSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int FixtureHeroine => int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SD_TEST_HEROINE"), out var value) ? value : 1;
        private static int FixtureGrade => int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SD_TEST_GRADE"), out var value) ? value : 2;
        private static int FixtureMonth => int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SD_TEST_MONTH"), out var value) ? value : 4;
        private static int FixtureHeight => int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SD_TEST_HEIGHT"), out var value) ? value : 640;
        private static bool FixtureDebugValues => Environment.GetEnvironmentVariable("LOVEPLUS_SD_TEST_DEBUG_VALUES") == "1";
        private static readonly string OutputPath = Path.Combine(
            Directory.GetCurrentDirectory(), "Logs", "Screenshots",
            $"story-result-h{FixtureHeroine}-g{FixtureGrade}-m{FixtureMonth}-debug{FixtureDebugValues}.png");
        private static double deadline;
        private static double captureStarted;
        private static bool requestedCapture;
        private static bool stopping;
        private static string failure;
        private static bool waitingForAutoContinue;
        private static int autoContinueCount;
        private static double completedAt;
        private static double continuedAt;
        private static float holdScaleMin;
        private static float holdScaleMax;
        private static float holdRedMin;
        private static float holdRedMax;
        private static int settlementCount;

        public static void RunFromCommandLine()
        {
            LovePlusDemoBuilder.EnsureOptionAssetsFromCommandLine();
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            if (File.Exists(OutputPath))
            {
                File.Delete(OutputPath);
            }
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Screen.SetResolution(360, FixtureHeight, false);
                deadline = EditorApplication.timeSinceStartup + 180.0;
                requestedCapture = false;
                stopping = false;
                failure = null;
                waitingForAutoContinue = false;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError("LOVEPLUS_STORY_RESULT_VISUAL_FAILED: " + failure);
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_STORY_RESULT_VISUAL_OK: " + OutputPath);
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            try
            {
                if (waitingForAutoContinue)
                {
                    var active = UnityEngine.Object.FindObjectOfType<LovePlusNormalActionResultPresenter>();
                    if (active.CurrentNativeFrame > active.NativeFinishSeconds * 30f + 3f && !active.PresentationComplete)
                        throw new InvalidOperationException("Completion must follow Estimate's recovered timer, not the MOT duration.");
                    if (active.PresentationComplete && completedAt < 0)
                        completedAt = EditorApplication.timeSinceStartup;
                    if (active.PresentationComplete)
                    {
                        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
                        var badges = (RectTransform[])typeof(LovePlusNormalActionResultPresenter).GetField("badgeRoots", fields).GetValue(active);
                        var fills = (Image[])typeof(LovePlusNormalActionResultPresenter).GetField("abilityFills", fields).GetValue(active);
                        holdScaleMin = Mathf.Min(holdScaleMin, badges[0].localScale.x);
                        holdScaleMax = Mathf.Max(holdScaleMax, badges[0].localScale.x);
                        holdRedMin = Mathf.Min(holdRedMin, fills[0].color.r);
                        holdRedMax = Mathf.Max(holdRedMax, fills[0].color.r);
                    }
                    if (autoContinueCount > 0)
                    {
                        if (settlementCount != 1)
                            throw new InvalidOperationException("Real presenter must settle exactly once after resources load.");
                        if (autoContinueCount != 1 || completedAt < 0 || continuedAt - completedAt < .90 ||
                            continuedAt - completedAt > 1.25)
                            throw new InvalidOperationException($"Actual coroutine auto-advance delay is wrong: count={autoContinueCount}, delay={continuedAt-completedAt}.");
                        Debug.Log($"LOVEPLUS_RESULT_AUTO_CONTINUE_OK: durationFrames={active.NativeDurationFrames}, delay={continuedAt-completedAt:0.000}s");
                        if (holdScaleMax - holdScaleMin < .2f || holdRedMax - holdRedMin < .3f)
                            throw new InvalidOperationException("Badge pulse and meter flash must keep running throughout the real completion hold.");
                        Finish();
                    }
                    else if (EditorApplication.timeSinceStartup >= deadline)
                        throw new TimeoutException("The result never auto-continued without a tap.");
                    return;
                }
                if (requestedCapture)
                {
                    if (File.Exists(OutputPath) && new FileInfo(OutputPath).Length > 0 &&
                        EditorApplication.timeSinceStartup - captureStarted > 0.5)
                    {
                        RequireOriginalActionPresentation();
                        BeginAutoContinueCheck();
                    }
                    else if (EditorApplication.timeSinceStartup >= deadline)
                    {
                        throw new TimeoutException("Focused result screenshot was not written.");
                    }
                    return;
                }

                var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (bootstrap == null ||
                    Array.Find(
                        UnityEngine.Object.FindObjectsOfType<Button>(),
                        value => value.name == "Touch Anywhere" &&
                            value.gameObject.activeInHierarchy) == null)
                {
                    WaitForInitialization();
                    return;
                }
                var presenterField = typeof(LovePlusDemoBootstrap).GetField(
                    "normalResultPresenter", BindingFlags.Instance | BindingFlags.NonPublic);
                if (presenterField?.GetValue(bootstrap) == null)
                {
                    WaitForInitialization();
                    return;
                }

                var constructor = typeof(LovePlusNormalActionResult).GetConstructor(
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new[]
                    {
                        typeof(string), typeof(string), typeof(int), typeof(int[]),
                        typeof(int[]), typeof(int), typeof(int)
                    },
                    null);
                var result = (LovePlusNormalActionResult)constructor.Invoke(new object[]
                {
                    "original-0b", "体育课程", FixtureGrade,
                    // Native abilities are bytes (0..255), not the superseded
                    // host scale of 0..25500. Keep both intervals unclamped.
                    new[] { 31, 0, 0, -10 },
                    new[] { 215, 114, 95, 54 },
                    2, 2
                });
                var session = typeof(LovePlusDemoBootstrap).GetField(
                        "persistentSession", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(bootstrap) as LovePlusPersistentSession;
                if (session == null)
                {
                    throw new InvalidOperationException(
                        "The Story Mode persistent session is unavailable.");
                }
                session.Progression.OpeningProfile.SetCharacter(FixtureHeroine);
                typeof(LovePlusDemoBootstrap).GetField("scenarioDebugPanelVisible", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(bootstrap, FixtureDebugValues);
                ((LovePlusNormalActionResultPresenter)presenterField.GetValue(bootstrap))
                    .SetDebugValuesVisible(FixtureDebugValues);
                typeof(LovePlusCalendarState).GetProperty("OriginalDate").SetValue(
                    session.Progression.Calendar,
                    new LovePlusOriginalCalendarDate(2024, FixtureMonth, 10, "sd-result-visual-fixture"));
                typeof(LovePlusDemoBootstrap).GetMethod(
                    "ShowNormalActionResult", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(bootstrap, new object[] { result });
                captureStarted = EditorApplication.timeSinceStartup;
                requestedCapture = true;
                bootstrap.gameObject
                    .AddComponent<LovePlusNormalActionResultCaptureDriver>()
                    .Begin(OutputPath, FixtureHeight);
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void WaitForInitialization()
        {
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                throw new TimeoutException("Demo result presenter did not initialize.");
            }
        }

        private static void BeginAutoContinueCheck()
        {
            var presenter = UnityEngine.Object.FindObjectOfType<LovePlusNormalActionResultPresenter>();
            var fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var result = (LovePlusNormalActionResult)typeof(LovePlusNormalActionResultPresenter).GetField("currentResult", fields).GetValue(presenter);
            autoContinueCount = 0;
            completedAt = -1;
            continuedAt = -1;
            holdScaleMin = holdRedMin = float.PositiveInfinity;
            holdScaleMax = holdRedMax = float.NegativeInfinity;
            waitingForAutoContinue = true;
            deadline = EditorApplication.timeSinceStartup + 20;
            typeof(LovePlusNormalActionResultPresenter).GetField("continueAction", fields).SetValue(presenter,
                (Action)(() => { autoContinueCount++; continuedAt = EditorApplication.timeSinceStartup; }));
            settlementCount = 0;
            var constructor = typeof(LovePlusNormalActionResult).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new[] { typeof(string), typeof(string), typeof(int), typeof(int[]), typeof(int[]),
                    typeof(int), typeof(int), typeof(int) }, null);
            var prepared = (LovePlusNormalActionResult)constructor.Invoke(new object[] {
                result.ActionId, result.DisplayName, result.Grade, new int[4],
                result.ResultingAbilities.Zip(result.AbilityDeltas, (after, delta) => after - delta).ToArray(),
                result.ActionPoint, result.FatiguePoint, 1 });
            presenter.Present(prepared, null, FixtureHeroine, FixtureMonth, () =>
            {
                if (presenter.CurrentNativeFrame != 0f ||
                    typeof(LovePlusNormalActionResultPresenter).GetField("sdAnimation", fields).GetValue(presenter) == null)
                    throw new InvalidOperationException("Settlement must follow asset loading and precede playback, not MOT completion.");
                settlementCount++;
                return result;
            });
        }

        private static void RequireOriginalActionPresentation()
        {
            var background = UnityEngine.Object
                .FindObjectOfType<LovePlusBackgroundPresentationController>();
            if (background?.Current == null ||
                background.Current.RequestedSelector != 158u ||
                background.Current.Resource == null ||
                background.Current.Resource.status != "static_jpeg")
            {
                throw new InvalidOperationException(
                    "original-0b did not resolve the original sports-ground background.");
            }
            var presenter = UnityEngine.Object
                .FindObjectOfType<LovePlusNormalActionResultPresenter>();
            RequireResultUiPolicy(presenter);
            var heroine = presenter == null
                ? -1
                : (int)typeof(LovePlusNormalActionResultPresenter).GetField(
                        "loadedHeroine", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(presenter);
            if (heroine != FixtureHeroine)
            {
                throw new InvalidOperationException(
                    $"original-0b expected SD heroine {FixtureHeroine}, got {heroine}.");
            }

            var modelRoot = (GameObject)typeof(LovePlusNormalActionResultPresenter)
                .GetField("sdModelRoot", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(presenter);
            var materials = modelRoot == null
                ? Array.Empty<Material>()
                : Array.ConvertAll(
                    modelRoot.GetComponentsInChildren<Renderer>(true),
                    value => value.sharedMaterials)
                .SelectMany(value => value)
                .Where(value => value != null)
                .ToArray();
            if (materials.Length == 0 ||
                materials.Any(value => value.shader.name == "LovePlus/Model Debug Lit") ||
                materials.Count(value =>
                    value.shader.name == "LovePlus/SD Face Composite") != 1)
            {
                throw new InvalidOperationException(
                    "The SD model did not use the original-style unlit/body and face materials.");
            }

            var contract = LovePlusSdResultDocument.FromJson(File.ReadAllText(Path.Combine(
                Application.dataPath, "..", "resource/models/story-results/native/sd_result_contract.json")));
            var row = contract.Select(FixtureHeroine, FixtureGrade);
            var animation = modelRoot.GetComponentInChildren<Animation>(true);
            var actionState = animation?[row.motion];
            if (actionState == null ||
                actionState.wrapMode != WrapMode.ClampForever ||
                animation.Cast<AnimationState>().Count() != 5 ||
                !animation.IsPlaying(actionState.name))
            {
                throw new InvalidOperationException(
                    $"Must play native result {row.motion}, not the first clip or an idle loop. " +
                    string.Join(", ", animation.Cast<AnimationState>().Select(value =>
                        $"{value.name}:{value.wrapMode}:playing={animation.IsPlaying(value.name)}:time={value.time}")));
            }
            var face = materials.Single(value => value.shader.name == "LovePlus/SD Face Composite");
            var activeFace = row.faces.Last(value => value.frame <= presenter.CurrentNativeFrame);
            if (face.GetTexture("_DetailTex").name != activeFace.openTexture &&
                face.GetTexture("_DetailTex").name != activeFace.closedTexture)
            {
                throw new InvalidOperationException("The result does not use its native facial texture.");
            }
            typeof(LovePlusNormalActionResultPresenter).GetField(
                    "nativeElapsedSeconds", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, (row.durationFrames + 1) / contract.framesPerSecond);
            typeof(LovePlusNormalActionResultPresenter).GetMethod(
                    "UpdateSdAnimation", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(presenter, null);
            if (!animation.IsPlaying(actionState.name) ||
                Math.Abs(actionState.time - row.durationFrames / contract.framesPerSecond) > 0.01f)
            {
                throw new InvalidOperationException(
                    "A finished native result must hold its final pose without switching to an invented loop.");
            }
            // Manual boundary probes must not leave the real coroutine alive
            // when the next independent timing fixture restarts presentation.
            presenter.StopPresentation();
            typeof(LovePlusNormalActionResultPresenter).GetMethod(
                "CompletePresentation", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(presenter, null);
            var count = 0;
            typeof(LovePlusNormalActionResultPresenter).GetField("continueAction", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(presenter, (Action)(() => count++));
            var advance = typeof(LovePlusNormalActionResultPresenter).GetMethod("AdvanceCompletionHold", BindingFlags.Instance | BindingFlags.NonPublic);
            advance.Invoke(presenter, new object[] { .999f });
            if (count != 0) throw new InvalidOperationException("Must hold the completed pose for a full second.");
            advance.Invoke(presenter, new object[] { .001f });
            advance.Invoke(presenter, new object[] { 2f });
            if (count != 1) throw new InvalidOperationException("Must auto-continue exactly once at one second, without input.");
        }

        private static void RequireResultUiPolicy(LovePlusNormalActionResultPresenter presenter)
        {
            if (presenter.GetComponentsInChildren<Button>(true).Length != 0)
                throw new InvalidOperationException("The result must not contain a Continue or Skip button, even when hidden.");
            var fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var rows = (RectTransform[])typeof(LovePlusNormalActionResultPresenter).GetField("abilityRows", fields).GetValue(presenter);
            var firstBadge = (RectTransform)rows[1].Find("Animated Attribute Badge");
            var gap = (rows[0].anchoredPosition.y - rows[0].rect.height * .5f) -
                (rows[1].anchoredPosition.y + firstBadge.anchoredPosition.y + firstBadge.rect.height * .5f);
            if (gap < 7.99f)
                throw new InvalidOperationException($"Attribute components need 8px of clear padding, measured {gap:0.##}.");
            if (presenter.PresentationComplete)
                throw new InvalidOperationException("Fixture must exercise an unfinished SD action.");
            var callbackField = typeof(LovePlusNormalActionResultPresenter).GetField("continueAction", fields);
            var savedCallback = callbackField.GetValue(presenter);
            var earlyTapCount = 0;
            callbackField.SetValue(presenter, (Action)(() => earlyTapCount++));
            if (typeof(IPointerClickHandler).IsAssignableFrom(presenter.GetType()) ||
                typeof(IPointerDownHandler).IsAssignableFrom(presenter.GetType()))
                throw new InvalidOperationException("The result must not require or accept a manual continue tap.");
            typeof(LovePlusNormalActionResultPresenter).GetMethod("AdvanceCompletionHold", fields)
                .Invoke(presenter, new object[] { 10f });
            callbackField.SetValue(presenter, savedCallback);
            if (presenter.PresentationComplete || earlyTapCount != 0)
                throw new InvalidOperationException("The completion hold must not start before the Estimate timer finishes.");
            foreach (var name in new[] { "abilityValues", "abilityChanges" })
            {
                var labels = (Text[])typeof(LovePlusNormalActionResultPresenter).GetField(name, fields).GetValue(presenter);
                if (labels.Any(label => label.gameObject.activeSelf != FixtureDebugValues ||
                    (!FixtureDebugValues && !string.IsNullOrEmpty(label.text))))
                    throw new InvalidOperationException("Numerical result values must be debug-only, including deltas.");
                if (FixtureDebugValues && !labels.Any(label => label.text.Any(char.IsDigit)))
                    throw new InvalidOperationException("Development diagnostics must still show numeric values.");
            }
            var points = (Text)typeof(LovePlusNormalActionResultPresenter).GetField("pointText", fields).GetValue(presenter);
            if (!FixtureDebugValues && (points.gameObject.activeSelf || points.text.Length != 0))
                throw new InvalidOperationException("Normal presentation must not leak action/fatigue debug numbers.");
            if (presenter.GetComponentsInChildren<Text>(true).Any(text => text.text.Contains("跳过")))
                throw new InvalidOperationException("The removed skip label must not remain in the result UI.");
            var hearts = (Image[,])typeof(LovePlusNormalActionResultPresenter).GetField("meterHearts", fields).GetValue(presenter);
            foreach (var heart in hearts)
            {
                if (heart.sprite == null || !heart.gameObject.activeInHierarchy)
                    throw new InvalidOperationException("All 24 native dot-matrix heart sprites must be present.");
                if (!((Color32)heart.color).Equals(new Color32(231, 107, 99, 255)) &&
                    !((Color32)heart.color).Equals(new Color32(137, 140, 141, 255)))
                    throw new InvalidOperationException("Hearts must be red or gray, never the ability color.");
            }
            var icons = (Image[])typeof(LovePlusNormalActionResultPresenter).GetField("abilityIcons", fields).GetValue(presenter);
            if (icons.Any(icon => icon.sprite == null || icon.sprite.texture.width < 256))
                throw new InvalidOperationException("Must use the provided high-resolution rewrite glyphs.");
            var badges = (RectTransform[])typeof(LovePlusNormalActionResultPresenter).GetField("badgeRoots", fields).GetValue(presenter);
            for (var i = 0; i < icons.Length; i++)
                if (icons[i].transform.parent != badges[i])
                    throw new InvalidOperationException("Glyph and circular border must animate as one badge.");
            var fills = (Image[])typeof(LovePlusNormalActionResultPresenter).GetField("abilityFills", fields).GetValue(presenter);
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i].Find("Animated Attribute Badge/Badge Border") != null)
                    throw new InvalidOperationException("The extra white outer badge ring must be removed.");
                var title = rows[i].Find("Label").GetComponent<Text>();
                var titleLeft = title.rectTransform.anchoredPosition.x - title.rectTransform.rect.width * .5f;
                if (Math.Abs(titleLeft - (badges[i].anchoredPosition.x + 14f) - 3f) > .01f ||
                    title.alignment != TextAnchor.MiddleLeft)
                    throw new InvalidOperationException("Title must be left-aligned with 3px padding after its badge.");
                var chamber = (RectTransform)rows[i].Find("Heart Chamber");
                var titleBottom = chamber.anchoredPosition.y + chamber.rect.height * .5f;
                var titleTop = rows[i].rect.height * .5f;
                var titleWeight = title.GetComponent<Outline>();
                if (title.fontStyle != FontStyle.Normal || titleWeight == null ||
                    titleWeight.effectDistance != new Vector2(.12f, .12f) || titleWeight.effectColor != title.color ||
                    Math.Abs(title.rectTransform.anchoredPosition.y - (titleTop + titleBottom) * .5f) > .01f ||
                    Math.Abs(title.rectTransform.rect.height - (titleTop - titleBottom)) > .01f)
                    throw new InvalidOperationException("Attribute titles must be slightly bold and centred in the whole white title area.");
                var inset = (RectTransform)fills[i].transform.parent;
                var track = (RectTransform)inset.parent;
                if (inset.offsetMin != Vector2.one * 2f || inset.offsetMax != -Vector2.one * 2f ||
                    track.GetComponent<Image>().color != chamber.GetComponent<Graphic>().color || track.rect.height != 8f ||
                    track.anchoredPosition != new Vector2(31f, 13f) || track.rect.width != 140f)
                    throw new InvalidOperationException("Track must extend 2px left, keep its right edge, lower its top 2px and have 2px inset.");
                if (Math.Abs(track.anchoredPosition.x + track.rect.width * .5f -
                    chamber.anchoredPosition.x - chamber.rect.width * .5f) > .01f)
                    throw new InvalidOperationException("Track and heart chamber right edges must align.");
                for (var h = 0; h < 6; h++)
                    if (Math.Abs(hearts[i,h].rectTransform.anchoredPosition.y - chamber.anchoredPosition.y) > .01f)
                        throw new InvalidOperationException("Hearts must be vertically centred in the dark chamber.");
            }
            var arrows = (Image[,])typeof(LovePlusNormalActionResultPresenter).GetField("directionArrows", fields).GetValue(presenter);
            var players = (LovePlusBclanPanePlayer[])typeof(LovePlusNormalActionResultPresenter).GetField("directionPlayers", fields).GetValue(presenter);
            foreach (var i in new[] { 0, 3 })
            {
                var direction = i == 0 ? "Up" : "Down";
                if (arrows[i,0].sprite.name != "Scd_Status_Arrow_" + (i == 0 ? "U" : "D"))
                    throw new InvalidOperationException("Arrows must use the original ScdStatus layout texture.");
                players[i].Play(LovePlusBclanPanePlayer.LoadAct("Package_05245/ScdStatus/anim", "ui/schedule/animations",
                    "Pts_Status_" + direction + "_Tag_Act01.bclan.json"), true);
                for (var peak = 0; peak < 3; peak++)
                {
                    players[i].Advance(10f / 60f);
                    for (var a = 0; a < 3; a++)
                        if (Math.Abs(arrows[i,a].rectTransform.anchoredPosition.y - (a == peak ? 6f : 4f)) > .01f)
                            throw new InvalidOperationException("Native arrow peaks must occur sequentially at frames 10, 20, 30.");
                }
            }
            var changes = (Image[])typeof(LovePlusNormalActionResultPresenter).GetField("abilityDeltaFills", fields).GetValue(presenter);
            foreach (var index in new[] { 0, 3 })
                if (changes[index].rectTransform.anchorMax.x <= changes[index].rectTransform.anchorMin.x)
                    throw new InvalidOperationException("Both UP and DOWN require a separate non-empty delta segment.");
            var reveal = typeof(LovePlusNormalActionResultPresenter).GetMethod("RevealMeters", fields);
            reveal.Invoke(presenter, new object[] { 2f, false });
            var baseColor = fills[0].color;
            var deltaColor = changes[0].color;
            reveal.Invoke(presenter, new object[] { 2.25f, false });
            if (fills[0].color == baseColor || changes[0].color == deltaColor)
                throw new InvalidOperationException("Current and delta layers must both flash.");
            var feedback = typeof(LovePlusNormalActionResultPresenter).GetMethod("AnimateAbilityFeedback", fields);
            if (feedback == null) throw new InvalidOperationException("Result feedback needs an independently continuing animation clock.");
            for (var cycle = 0; cycle < 3; cycle++)
            {
                feedback.Invoke(presenter, new object[] { cycle * .6f });
                if (Math.Abs(badges[0].localScale.x - 1f) > .001f)
                    throw new InvalidOperationException("Positive badge must return to 1.0 every cycle.");
                feedback.Invoke(presenter, new object[] { cycle * .6f + .3f });
                if (Math.Abs(badges[0].localScale.x - 1.3f) > .001f || badges[1].localScale != Vector3.one)
                    throw new InvalidOperationException("Only changed positive badges must repeatedly reach 1.3.");
            }
            feedback.Invoke(presenter, new object[] { 0f });
            baseColor = fills[0].color;
            deltaColor = changes[0].color;
            feedback.Invoke(presenter, new object[] { 1f / 6f });
            if (fills[0].color.r - baseColor.r < .3f || changes[0].color.r - deltaColor.r < .15f)
                throw new InvalidOperationException("The three-Hz flash must visibly brighten both current and delta segments.");
            feedback.Invoke(presenter, new object[] { 1f / 3f });
            if (Math.Abs(fills[0].color.r - baseColor.r) > .001f)
                throw new InvalidOperationException("The meter flash must repeat at three Hz.");
            if (presenter.GetComponentsInChildren<LovePlusResultPlateGraphic>().Length != 4)
                throw new InvalidOperationException("Result plates must be independent scalable geometry.");
            var directions = (Image[])typeof(LovePlusNormalActionResultPresenter).GetField("directionLabels", fields).GetValue(presenter);
            if (directions[0].rectTransform.anchoredPosition.y != 23f ||
                ((RectTransform)arrows[0,0].transform.parent).anchoredPosition.y != 19f)
                throw new InvalidOperationException("Direction text and original arrow root must both move 5px toward the track.");
            if (!directions[0].gameObject.activeSelf || !directions[3].gameObject.activeSelf ||
                directions[0].sprite == null || directions[3].sprite == null)
                throw new InvalidOperationException("Positive and negative original direction indicators are required.");
            var bubble = (RectTransform)typeof(LovePlusNormalActionResultPresenter).GetField("evaluationRect", fields).GetValue(presenter);
            var sd = (RectTransform)typeof(LovePlusNormalActionResultPresenter).GetField("sdImageRect", fields).GetValue(presenter);
            var offset = bubble.anchoredPosition - sd.anchoredPosition;
            if (Math.Abs(offset.x) > sd.rect.width * .65f || Math.Abs(offset.y) > sd.rect.height * .65f ||
                (FixtureGrade == 1 && offset.x >= 0f) || (FixtureGrade >= 2 && offset.x <= 0f))
                throw new InvalidOperationException($"Original bubble must project beside the SD: offset={offset}, SD size={sd.rect.size}.");
            if (bubble.localScale.x < .01f)
                throw new InvalidOperationException("Native evaluation scale must be visible at the captured frame.");
            foreach (var graphic in presenter.GetComponentsInChildren<LovePlusRoundedRectGraphic>())
                if (graphic.GetComponent<CanvasRenderer>() == null)
                    throw new InvalidOperationException("Custom status chambers and badges require a CanvasRenderer.");
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }

        internal static void FailCapture(Exception error)
        {
            failure = error.ToString();
            Finish();
        }
    }

    public sealed class LovePlusNormalActionResultCaptureDriver : MonoBehaviour
    {
        public void Begin(string path, int height) => StartCoroutine(Capture(path, height));

        private static IEnumerator Capture(string path, int height)
        {
            var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            var presenter = (LovePlusNormalActionResultPresenter)typeof(LovePlusDemoBootstrap).GetField(
                "normalResultPresenter", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bootstrap);
            while (!presenter.IsReadyToReveal ||
                presenter.CurrentNativeFrame < Mathf.Min(100f, presenter.NativeDurationFrames - 10f))
            {
                yield return null;
            }
            // A debug overlay has its own nested Canvas. Finding an arbitrary
            // Canvas can capture only the world and omit the result entirely.
            var canvas = presenter.GetComponentInParent<Canvas>().rootCanvas;
            var camera = typeof(LovePlusDemoBootstrap).GetField(
                    "worldCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(bootstrap) as Camera;
            if (camera == null || canvas == null)
            {
                throw new InvalidOperationException("The story result camera or canvas is unavailable.");
            }
            var target = new RenderTexture(360, height, 24, RenderTextureFormat.ARGB32);
            var previousRenderMode = canvas.renderMode;
            var previousUiCamera = canvas.worldCamera;
            var previousPlaneDistance = canvas.planeDistance;
            target.Create();
            var worldEnabled = camera.enabled;
            camera.enabled = false;
            camera.targetTexture = target;

            SetLayerRecursively(canvas.gameObject, LayerMask.NameToLayer("UI"));
            var uiCameraObject = new GameObject("Story Result UI Capture Camera");
            var uiCamera = uiCameraObject.AddComponent<Camera>();
            uiCamera.enabled = false;
            uiCamera.clearFlags = CameraClearFlags.Depth;
            uiCamera.cullingMask = LayerMask.GetMask("UI");
            uiCamera.nearClipPlane = 0.01f;
            uiCamera.farClipPlane = 10f;
            uiCamera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = uiCamera;
            canvas.planeDistance = 1f;
            yield return null;
            Canvas.ForceUpdateCanvases();
            // Changing the capture camera can resize the reference canvas.
            // Re-layout before the two explicit renders; otherwise automatic
            // camera renders leave an old-position bubble in the target.
            typeof(LovePlusNormalActionResultPresenter).GetMethod("LayoutSdStage", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(presenter, null);
            Exception framingFailure = null;
            try { RequireSdMotionFraming(presenter); }
            catch (Exception error) { framingFailure = error; }
            typeof(LovePlusNormalActionResultPresenter).GetMethod("RevealEvaluation", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(presenter, new object[] { 1f });
            ((Camera)typeof(LovePlusNormalActionResultPresenter).GetField("sdCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(presenter)).Render();
            camera.Render();
            uiCamera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(360, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0f, 0f, 360f, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
            camera.targetTexture = null;
            camera.enabled = worldEnabled;
            canvas.renderMode = previousRenderMode;
            canvas.worldCamera = previousUiCamera;
            canvas.planeDistance = previousPlaneDistance;
            target.Release();
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(uiCameraObject);
            if (framingFailure != null) LovePlusNormalActionResultVisualSmokeTest.FailCapture(framingFailure);
        }

        private static void RequireSdMotionFraming(LovePlusNormalActionResultPresenter presenter)
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(LovePlusNormalActionResultPresenter);
            var animation = (Animation)type.GetField("sdAnimation", privateInstance).GetValue(presenter);
            var camera = (Camera)type.GetField("sdCamera", privateInstance).GetValue(presenter);
            var frameModel = type.GetMethod("FrameSdModel", privateInstance);
            var states = animation.Cast<AnimationState>().ToArray();
            var displayed = states.Single(state => animation.IsPlaying(state.name));
            var displayedTime = displayed.time;
            var model = (GameObject)type.GetField("sdModelRoot", privateInstance).GetValue(presenter);
            var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("No real SD skin to check.");
            var mesh = new Mesh();
            var vertices = new System.Collections.Generic.List<Vector3>();
            try
            {
                foreach (var motion in states)
                {
                    animation.Play(motion.name);
                    motion.time = 0f;
                    animation.Sample();
                    frameModel.Invoke(presenter, null);
                    var worstMargin = 1f;
                    var worstFrame = 0;
                    var worstPoint = Vector3.zero;
                    for (var frame = 0; frame <= Mathf.CeilToInt(motion.length * 30f); frame++)
                    {
                        motion.time = Mathf.Min(frame / 30f, motion.length);
                        animation.Sample();
                        foreach (var renderer in renderers)
                        {
                            renderer.BakeMesh(mesh);
                            mesh.GetVertices(vertices);
                            var localToWorld = renderer.localToWorldMatrix;
                            foreach (var vertex in vertices)
                            {
                                var point = camera.WorldToViewportPoint(localToWorld.MultiplyPoint3x4(vertex));
                                var margin = Mathf.Min(Mathf.Min(point.x, 1f - point.x), Mathf.Min(point.y, 1f - point.y));
                                if (margin >= worstMargin) continue;
                                worstMargin = margin;
                                worstFrame = frame;
                                worstPoint = point;
                            }
                        }
                    }
                    Debug.Log($"LOVEPLUS_SD_VIEWPORT: model={model.name}, motion={motion.name}, margin={worstMargin:F4}, frame={worstFrame}, x={worstPoint.x:F4}, y={worstPoint.y:F4}");
                    if (worstMargin < .01f)
                        throw new InvalidOperationException($"SD motion {motion.name} has less than 1% viewport margin at frame {worstFrame}: {worstMargin:F4}.");
                }
            }
            finally
            {
                animation.Play(displayed.name);
                displayed.time = 0f;
                animation.Sample();
                frameModel.Invoke(presenter, null);
                displayed.time = displayedTime;
                animation.Sample();
                UnityEngine.Object.Destroy(mesh);
            }
        }

        private static void SetLayerRecursively(GameObject value, int layer)
        {
            value.layer = layer;
            foreach (Transform child in value.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }
    }
}
