using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFriendScheduleMarkerUiSmokeTest
    {
        private const string FaceRoot = "LovePlusDemo/UI/Schedule/Scd_TimeLine_FaceIcon_";
        private const ulong RinkoIntroduction = 0x10000000d3000000ul;

        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusFriendSleepEntrySmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.FriendFirstAppearanceDaySmokeTest.RunRegressionFromCommandLine();
            LovePlusMyroomUiSmokeTest.RunScheduleFromCommandLine();
            // The existing telephone suite checks shared button animation and exits.
            LovePlusMyroomUiSmokeTest.RunTelephoneFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var root = new GameObject("Friend Schedule Marker UI Fixture", typeof(RectTransform), typeof(Canvas));
            root.layer = 30;
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta = new Vector2(840f, 660f);
                var widget = CreateWidget(root.transform, new Vector2(-275f, 195f));
                var captured = ReadCapturedDayThree(out var capturePath, out var inputHash, out var state);
                var question = captured ?? new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                    new LovePlusScheduleAction(0x0d), new LovePlusEventState(3, 0,
                        RinkoIntroduction, 1, stableEventId: "fixture:first-appearance", schedulePreviewMarker: 3));
                var rng = state?.CaptureSnapshot().random_state_words;
                var token = question.EventState.Token;
                var heroine = question.EventState.HeroineIndex;
                ShowAndRequire(widget, question, "Q");
                Require(question.EventState.Token == token && question.EventState.HeroineIndex == heroine,
                    "showing a question marker must preserve the actual token and heroine");
                if (state != null)
                {
                    Require(rng.SequenceEqual(state.CaptureSnapshot().random_state_words),
                        "captured-save UI must not consume random state");
                    Debug.Log("LOVEPLUS_FRIEND_MARKER_CAPTURED_DAY03_OK: token=" + token.ToString("x16") +
                        ", heroine=" + heroine + ", marker=" + question.EventState.SchedulePreviewMarker);
                }

                var known = new[] { Known(0), Known(1), Known(2) };
                for (var girl = 0; girl < known.Length; girl++)
                    ShowAndRequire(widget, known[girl], new[] { "M", "R", "N" }[girl]);
                var ordinary = new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                    new LovePlusScheduleAction(0x0e));
                ShowAndRequire(widget, ordinary, null);
                ShowAndRequire(widget, question, "Q");
                widget.Player.HideEventMarker();
                Require(!widget.Marker.gameObject.activeSelf, "explicitly hidden marker must be hidden");
                ShowAndRequire(widget, known[1], "R");
                ShowAndRequire(widget, ordinary, null);
                ShowAndRequire(widget, question, "Q");

                for (var category = 0x22; category <= 0x25; category++)
                {
                    foreach (var computed in new[] { -1, 0, 1, 2, 3 })
                        ShowAndRequire(widget, Quest(category, computed),
                            new string[] { null, "M", "R", "N" }[category - 0x22]);
                }

                // Nine component cards use real IconPlayer.Show and the actual
                // current Sprite/HD resource path. They are not full navigation.
                var candidates = new[] { question, known[0], known[1], known[2], ordinary,
                    Quest(0x22, 3), Quest(0x23, 3), Quest(0x24, 3), Quest(0x25, 3) };
                var labels = new[] { "DAY 3 / FIRST MEETING / Q", "KNOWN MANAKA / M", "KNOWN RINKO / R",
                    "KNOWN NENE / N", "NO EVENT / HIDDEN", "QUEST 22 / HIDDEN", "QUEST 23 / M",
                    "QUEST 24 / R", "QUEST 25 / N" };
                for (var index = 0; index < candidates.Length; index++)
                {
                    var card = index == 0 ? widget : CreateWidget(root.transform,
                        new Vector2((index % 3 - 1) * 275f, 195f - index / 3 * 205f));
                    card.Player.Show(candidates[index], false);
                    AddLabel(card.Root, labels[index]);
                }
                var output = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_MARKER_CAPTURE");
                if (!string.IsNullOrWhiteSpace(output))
                {
                    Capture(canvas, output);
                    File.WriteAllText(Path.ChangeExtension(output, ".json"), JsonConvert.SerializeObject(new
                    {
                        scope = "Real IconPlayer/HD Image component cards; not full Bootstrap navigation or device parity",
                        captured_save = capturePath,
                        captured_save_sha256 = inputHash,
                        actual_token = token.ToString("x16"),
                        actual_heroine = heroine,
                        actual_marker = question.EventState.SchedulePreviewMarker
                    }, Formatting.Indented) + "\n");
                }
                Debug.Log("LOVEPLUS_FRIEND_SCHEDULE_MARKER_UI_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static LovePlusScheduleCandidate ReadCapturedDayThree(
            out string path, out string hash, out ScenarioGameState state)
        {
            path = Environment.GetEnvironmentVariable("LOVEPLUS_FRIEND_MARKER_SAVE");
            if (string.IsNullOrWhiteSpace(path))
                path = Path.Combine(Directory.GetCurrentDirectory(),
                    "build/qa-nene-parity-20261111/unity-day03-saved-files/save01.json");
            hash = null;
            state = null;
            if (!File.Exists(path))
            {
                Debug.LogWarning("LOVEPLUS_FRIEND_MARKER_CAPTURED_SAVE_SKIPPED: " + path);
                return null;
            }
            var bytes = File.ReadAllBytes(path);
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
            state = loaded.ScenarioState;
            var candidate = loaded.StoryMode.CurrentDaySchedule.Slots[2].Candidates
                .Single(item => item.Action.Category == 0x0d);
            Require(loaded.Progression.Calendar.Day == 2 && candidate.EventState.HeroineIndex == 1 &&
                candidate.EventState.Token == RinkoIntroduction && candidate.EventState.SchedulePreviewMarker == 3,
                "captured day-three library candidate must keep Rinko identity and expose only Q");
            return candidate;
        }

        private static LovePlusScheduleCandidate Known(int girl)
        {
            var tokens = new[] { 0x1400010000040000ul, 0x0b00000000040000ul, 0x0100010000040000ul };
            return new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                new LovePlusScheduleAction((byte)(0x0c + girl)), new LovePlusEventState(3, 0, tokens[girl], girl,
                    stableEventId: "fixture:known-marker"));
        }

        private static LovePlusScheduleCandidate Quest(int category, int marker) =>
            new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.PartQuest,
                new LovePlusScheduleAction((byte)category),
                new LovePlusEventState(2, 0x20, 0x1403cb04b0000002ul, 0,
                    stableEventId: "fixture:quest-marker", schedulePreviewMarker: marker));

        private static void ShowAndRequire(Widget widget, LovePlusScheduleCandidate candidate, string face)
        {
            widget.Player.Show(candidate, false);
            Require(widget.Icon.sprite != null, "the real action icon resource must be loaded");
            if (face == null)
            {
                Require(!widget.Marker.gameObject.activeSelf && widget.Marker.sprite == null,
                    "a hidden marker must clear any previous Q or portrait sprite");
                return;
            }
            var expected = LovePlusResources.Load<Sprite>(FaceRoot + face);
            Require(expected != null && widget.Marker.gameObject.activeSelf && widget.Marker.sprite == expected,
                "the Image must show the exact original marker resource: " + face);
            Require(expected.rect.width == 22f && expected.rect.height == 24f,
                "marker logical dimensions must remain 22x24 independently of HD rendering");
        }

        private static Widget CreateWidget(Transform parent, Vector2 position)
        {
            var card = Rect("Schedule Marker Card", parent, new Vector2(260f, 185f), position);
            var backdrop = card.gameObject.AddComponent<Image>();
            backdrop.color = new Color(0.94f, 0.97f, 0.97f, 1f);
            var icon = Rect("Action Icon", card, new Vector2(104f, 104f), new Vector2(0f, 14f))
                .gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            var marker = Rect("Event Face", icon.transform, new Vector2(22f, 24f), new Vector2(42f, -37f))
                .gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            var player = icon.gameObject.AddComponent<LovePlusStoryScheduleIconPlayer>();
            player.Initialize(icon, marker);
            return new Widget { Root = card, Player = player, Icon = icon, Marker = marker };
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            rect.gameObject.layer = 30;
            return rect;
        }

        private static void AddLabel(Transform parent, string value)
        {
            var text = Rect("Marker Caption", parent, new Vector2(250f, 42f), new Vector2(0f, -66f))
                .gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text);
            text.fontSize = 14;
            text.color = new Color(0.12f, 0.2f, 0.23f, 1f);
            text.alignment = TextAnchor.MiddleCenter;
            text.text = value;
        }

        private static void Capture(Canvas canvas, string output)
        {
            Require(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null,
                "PNG capture requires a graphics-enabled Unity batch");
            var previous = RenderTexture.active;
            var camera = new GameObject("Marker Capture Camera", typeof(Camera)).GetComponent<Camera>();
            var target = new RenderTexture(840, 660, 24);
            Texture2D pixels = null;
            try
            {
                camera.orthographic = true;
                camera.orthographicSize = 330f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 20f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.18f, 0.25f, 0.28f, 1f);
                camera.cullingMask = 1 << 30;
                camera.targetTexture = target;
                canvas.worldCamera = camera;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(840, 660, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new UnityEngine.Rect(0, 0, 840, 660), 0, 0);
                pixels.Apply();
                Require(pixels.GetPixels32().Any(pixel => pixel.r > 180 && pixel.g > 180 && pixel.b > 180),
                    "rendered marker component cards must contain actual UI pixels");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
                File.WriteAllBytes(output, pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Widget
        {
            public RectTransform Root;
            public LovePlusStoryScheduleIconPlayer Player;
            public Image Icon;
            public Image Marker;
        }
    }
}
