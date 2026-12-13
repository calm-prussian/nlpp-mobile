using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusUiSoundSmokeTest
    {
        private const uint Cursor = 0x01000319u;
        private const uint Confirm = 0x0100031au;
        private const uint Click = 0x01000328u;
        private const uint ClickOn = 0x0100032du;
        private const uint Flip = 0x01000320u;
        private static IEnumerator steps;
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static double deadline;
        private static Exception failure;

        public static void RunFromCommandLine()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.isPlaying = true;
        }

        private static void OnState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 25;
                steps = Verify();
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnState;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                if (failure == null) Debug.Log("LOVEPLUS_UI_SOUND_SMOKE_PASS");
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "UI sound test timed out waiting for an actual clip.");
                if (steps.MoveNext()) return;
            }
            catch (Exception error)
            {
                failure = error;
                Debug.LogException(error);
            }
            EditorApplication.update -= Tick;
            (steps as IDisposable)?.Dispose();
            EditorApplication.isPlaying = false;
        }

        private static IEnumerator Verify()
        {
            var root = new GameObject("UI sound smoke test", typeof(Canvas), typeof(AudioListener));
            var eventSystem = root.AddComponent<EventSystem>();
            var sink = root.AddComponent<UnityScenarioAudioSink>();
            var source = LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_audio_v1");
            sink.Initialize(LovePlusAudioDocument.FromJson(source.text), null);
            const float userVolume = .6f;
            sink.SetUserVolume(ScenarioAudioBus.SoundEffect, userVolume);
            var played = new List<uint>();
            sink.PlaybackStarted += (bus, entry) => played.Add(entry.selector);

            var host = new GameObject("Inactive Bootstrap");
            host.SetActive(false);
            var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
            typeof(LovePlusDemoBootstrap).GetField("audioPresentation", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bootstrap, sink);
            var presenter = root.AddComponent<LovePlusDialoguePresenter>();
            var dialogue = Rect("Dialogue", root.transform);
            var window = Rect("Line window", dialogue);
            var speaker = Rect("Speaker", window).gameObject.AddComponent<Text>();
            var line = Rect("Line", window).gameObject.AddComponent<Text>();
            var options = Rect("Options", dialogue);
            var advance = Rect("Advance", dialogue).gameObject.AddComponent<Button>();
            presenter.Initialize(bootstrap, dialogue.gameObject, speaker, line, options, advance,
                null, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var selection = -1;
            presenter.ShowTextChoices(new[] { "A", "B" }, index => selection = index);
            var buttons = options.GetComponentsInChildren<Button>();
            var pointer = new PointerEventData(eventSystem) { pointerId = 1, button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(buttons[0].gameObject, pointer, ExecuteEvents.pointerDownHandler);
            while (played.Count == 0) yield return null;
            Require(played.SequenceEqual(new[] { Cursor }), "Choice press did not play only CURSOL.");
            var uiGain = root.GetComponents<AudioSource>().Single(audio => audio.clip != null).volume;
            ExecuteEvents.Execute(buttons[0].gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            Require(played.Count == 1, "Holding the same choice repeated CURSOL.");
            ExecuteEvents.Execute(buttons[1].gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            while (played.Count < 2) yield return null;
            pointer.pointerCurrentRaycast = new RaycastResult { gameObject = buttons[1].gameObject };
            ExecuteEvents.Execute(buttons[0].gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Require(selection == 1, "Sliding to another choice did not confirm the release target.");
            sink.ResetAtPortableBoundary();
            Require(!sink.SoundEffectPool.IsBusy, "UI feedback registered a native script wait.");
            while (played.Count < 3) yield return null;
            Require(played.SequenceEqual(new[] { Cursor, Cursor, Confirm }),
                "Choice feedback order or survival across page change is wrong.");
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;

            var carousel = Rect("Carousel", root.transform).gameObject.AddComponent<LovePlusScheduleCarousel>();
            carousel.Register(2, Rect("Current", carousel.transform), carousel.gameObject.AddComponent<CanvasGroup>());
            carousel.SetVisibleSlots(new[] { -1, -1, 0, -1, -1 });
            var arrow = Rect("Arrow", root.transform).gameObject.AddComponent<LovePlusScheduleArrowButton>();
            var graphic = Rect("Graphic", arrow.transform).gameObject.AddComponent<Image>();
            arrow.Initialize(true, graphic, "LovePlusDemo/UI/Schedule/", () =>
            {
                sink.PlayUiEffect(Click);
                carousel.Play(1, () => sink.PlayUiEffect(Flip));
            }, () => sink.PlayUiEffect(Cursor));
            arrow.OnPointerDown(pointer);
            while (played.Count < 4) yield return null;
            arrow.OnPointerClick(pointer);
            while (played.Count < 5) yield return null;
            while (played.Count < 6) yield return null;
            Require(played.Skip(3).SequenceEqual(new[] { Cursor, Click, Flip }),
                "Schedule feedback did not play CURSOL, M_CLICk and FLIP1 in order.");
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;

            sink.PlayFrameSynchronizedEffect(Cursor);
            while (played.Count < 7) yield return null;
            var scenarioGain = root.GetComponents<AudioSource>().Single(audio => audio.clip != null).volume;
            Require(Mathf.Approximately(uiGain, scenarioGain) &&
                    Mathf.Approximately(uiGain, userVolume * 93f / 255f),
                $"Same Ogg gain differs across routes. UI={uiGain}, gameplay={scenarioGain}.");
            Debug.Log($"LOVEPLUS_UI_SOUND_COMPARE selectors={string.Join(",", played.Select(value => value.ToString("x8")))} gain={uiGain:F6}");

            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            played.Clear();
            var today = new DateTime(2026, 11, 23);
            var otherDay = today.AddDays(1);
            var calendar = Rect("Room calendar", root.transform).gameObject.AddComponent<LovePlusOriginalCalendarUi>();
            var month = new LovePlusLoverCalendarMonth(today);
            var presentation = new LovePlusLoverCalendarPresentation(new LovePlusLoverCalendar(null, null, 0), null, 0);
            var selectedDay = today;
            var photographsOpened = 0;
            calendar.Initialize(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), month, today,
                presentation.Resolve, day => selectedDay = day, _ => true, () => photographsOpened++,
                playSound: sink.PlayUiEffect);

            var dayButton = CalendarButton(calendar, "Date " + otherDay.ToString("yyyy-MM-dd"));
            pointer.pointerCurrentRaycast = new RaycastResult { gameObject = dayButton.gameObject };
            ExecuteEvents.Execute(dayButton.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            Require(selectedDay == otherDay, "Calendar did not select the day on touch-down.");
            while (played.Count < 1) yield return null;
            Require(played.SequenceEqual(new[] { Cursor }), "Calendar confirmed before release.");
            ExecuteEvents.Execute(dayButton.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            while (played.Count < 2) yield return null;
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            Tap(dayButton, pointer);
            var slidDay = otherDay.AddDays(1);
            var slidButton = CalendarButton(calendar, "Date " + slidDay.ToString("yyyy-MM-dd"));
            ExecuteEvents.Execute(slidButton.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            Require(selectedDay == otherDay, "Calendar changed selection on hover.");
            pointer.pointerPress = dayButton.gameObject;
            ExecuteEvents.Execute(dayButton.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(slidButton.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            Require(selectedDay == slidDay, "Calendar did not select the new day during a held touch.");
            while (played.Count < 3) yield return null;
            pointer.pointerCurrentRaycast = new RaycastResult { gameObject = slidButton.gameObject };
            ExecuteEvents.Execute(dayButton.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            pointer.pointerPress = null;
            while (played.Count < 4) yield return null;
            var todayButton = CalendarButton(calendar, "Today button");
            Tap(todayButton, pointer);
            while (played.Count < 5) yield return null;
            Require(selectedDay == today && played.SequenceEqual(new[] { Cursor, Confirm, Cursor, Confirm, ClickOn }),
                "Calendar touch, release, reselection or Today used the wrong feedback.");
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;

            var next = CalendarButton(calendar, "Next month");
            ExecuteEvents.Execute(next.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            while (played.Count < 6) yield return null;
            ExecuteEvents.Execute(next.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            while (played.Count < 7) yield return null;
            Require(month.Month == new DateTime(2026, 12, 1), "Calendar month arrow did not advance.");
            Tap(CalendarButton(calendar, "Photographs"), pointer);
            while (played.Count < 8) yield return null;
            Require(photographsOpened == 1 && played.SequenceEqual(
                    new[] { Cursor, Confirm, Cursor, Confirm, ClickOn, Cursor, Confirm, ClickOn }),
                "Calendar native press, arrow or photograph cue diverged.");
            Debug.Log($"LOVEPLUS_ROOM_CALENDAR_AUDIO_PASS selectors={string.Join(",", played.Select(value => value.ToString("x8")))}");

            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            played.Clear();
            var session = new LovePlusPersistentSession(
                new LovePlusJsonSaveStore(Path.Combine(Path.GetTempPath(), "loveplus-ui-audio-" + Guid.NewGuid().ToString("N"))));
            session.Progression.Relationship(0).SetCharacterType(0);
            session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
            var mail = Rect("Room mail", root.transform).gameObject.AddComponent<LovePlusFriendMailUi>();
            var defaultTone = LovePlusMailRingtoneState.DefaultSound;
            mail.Initialize(session, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), _ => { }, () => { }, sink.PlayUiEffect);
            mail.ConfigureLover(tone =>
            {
                Require(tone == 0, "Default ringtone was replaced.");
                sink.Play(ScenarioAudioBus.SoundEffect, defaultTone, new[] { 0u, defaultTone });
            }, null, null);
            mail.ShowRingtoneCategories();
            mail.ShowRingtones(0);
            var play = mail.GetComponentsInChildren<LovePlusMailPlayButton>().Single().GetComponentInChildren<Button>();
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            while (played.Count < 1) yield return null;
            Require(played.SequenceEqual(new[] { Cursor }), "Ringtone preview accepted before release.");
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(play.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            while (played.Count < 3) yield return null;
            Require(played.SequenceEqual(new[] { Cursor, Confirm, defaultTone }), "Ringtone preview missed its UI or ringtone cue.");
            Debug.Log($"LOVEPLUS_ROOM_RINGTONE_AUDIO_PASS selectors={string.Join(",", played.Select(value => value.ToString("x8")))}");

            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            played.Clear();
            var album = Rect("Album search", root.transform).gameObject.AddComponent<LovePlusMyroomSaveDialog>();
            album.Initialize((RectTransform)album.transform, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"),
                () => false, null, sink.PlayUiEffect);
            var appliedFilter = -1;
            album.ShowSelection(new[] { "All", "Today" }, 0, selected => appliedFilter = selected,
                choicePressed: _ => sink.PlayUiEffect(Cursor));
            var filter = root.GetComponentsInChildren<Button>().Single(button => button.name == "Popup Choice 1");
            Tap(filter, pointer);
            while (played.Count < 1) yield return null;
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            Tap(filter, pointer);
            while (played.Count < 2) yield return null;
            var cancelFilter = root.GetComponentsInChildren<Button>().Single(button => button.name == "Myroom Save No Button");
            Tap(cancelFilter, pointer);
            while (played.Count < 3) yield return null;
            Require(appliedFilter < 0 && !album.IsVisible, "Cancel applied the filter.");
            while (root.GetComponents<AudioSource>().Any(audio => audio.clip != null)) yield return null;
            album.ShowSelection(new[] { "All", "Today" }, 0, selected => appliedFilter = selected);
            var confirmFilter = root.GetComponentsInChildren<Button>().Single(button => button.name == "Myroom Save Yes Button");
            Tap(confirmFilter, pointer);
            while (played.Count < 4) yield return null;
            Require(appliedFilter == 0 && !album.IsVisible && played.SequenceEqual(new[] { Cursor, Cursor, Confirm, Confirm }),
                "Album search missed the confirm sound on release or played an extra button press.");
            Debug.Log($"LOVEPLUS_ALBUM_FILTER_AUDIO_PASS selectors={string.Join(",", played.Select(value => value.ToString("x8")))}");
        }

        private static Button CalendarButton(LovePlusOriginalCalendarUi calendar, string name) =>
            calendar.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == name);

        private static void Tap(Button button, PointerEventData pointer)
        {
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var result = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            result.SetParent(parent, false);
            result.sizeDelta = new Vector2(220, 60);
            return result;
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
    }
}
