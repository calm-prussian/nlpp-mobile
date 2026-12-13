using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Exercises real host boundary methods and the script-owned invitation
    /// selector without opening a save or launching a game scenario.
    /// </summary>
    public static class LovePlusRoomPageBoundarySmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type HostType = typeof(LovePlusDemoBootstrap);

        public static void RunFromCommandLine()
        {
            try
            {
                // Its public command-line entry exits the Editor; use the same
                // test body here so menu/save regressions share this one run.
                typeof(LovePlusMyroomUiSmokeTest).GetMethod("RunAll", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, null);
                Debug.Log("LOVEPLUS_MYROOM_SAVE_UI_OK");
                typeof(LovePlus.Scenario.Editor.LoverHomeBgmResolverSmokeTest)
                    .GetMethod("RunAll", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                Debug.Log("LOVEPLUS_LOVER_HOME_BGM_OK");
                RunAll();
                Debug.Log("LOVEPLUS_ROOM_PAGE_BOUNDARY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunAll()
        {
            var holder = new GameObject("Room boundary fixture");
            holder.SetActive(false);
            var canvasObject = new GameObject("Room boundary canvas", typeof(Canvas));
            var audioObject = new GameObject("Room boundary audio");
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 530);
                var safeArea = Rect("Room boundary safe area", canvas.transform);
                var home = Rect("Room boundary home", canvas.transform);
                var content = Rect("Room boundary content", home.transform);
                var header = Rect("Room boundary header", home.transform);
                var footer = Rect("Room boundary footer", home.transform);
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                Set(host, "canvas", canvas);
                Set(host, "safeAreaRoot", (RectTransform)safeArea.transform);
                Set(host, "loverHomeRoot", home);
                Set(host, "uiFont", font);

                var audio = audioObject.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(LovePlusAudioDocument.FromJson(LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_audio_v1").text), null);
                Set(host, "audioPresentation", audio);
                var roomMusic = SeedMusicHandle(audio, 0x01000298u);
                var closed = 0;
                var saveInvocations = 0;
                var saveDialog = holder.AddComponent<LovePlusMyroomSaveDialog>();
                saveDialog.Initialize(home.transform, font, () => { saveInvocations++; return true; },
                    null, null, content, header, footer);
                saveDialog.Closed += () => closed++;
                Set(host, "loverSaveDialog", saveDialog);

                var page = (GameObject)Call(host, "CreateLoverRoomPage", "Boundary WEB", "WEB", null);
                var shell = (GameObject)Get(host, "loverRoomShellRoot");
                Require(shell.activeInHierarchy && page.activeInHierarchy,
                    "A room menu must show the persistent room environment.");
                Require(!home.activeSelf, "A child room page must hide the main room controls.");
                Require(ReferenceEquals(LastMusicHandle(audio), roomMusic),
                    "Opening a room page changed the room music owner.");
                UnityEngine.Object.DestroyImmediate(page);

                // Title and other primary-page routes use this production
                // cleanup. Repeated cleanup must not emit duplicate close events.
                home.SetActive(true);
                saveDialog.Show();
                Require(saveDialog.IsVisible && !content.activeSelf, "Save dialog did not capture its hosts.");
                Call(host, "SetPrimaryPanelsInactive", false);
                Require(!shell.activeSelf && !home.activeSelf && !saveDialog.IsVisible,
                    "Leaving room pages failed to hide the room environment and save dialog.");
                Require(closed == 1 && content.activeSelf && header.activeSelf && footer.activeSelf,
                    "Primary-page cleanup must restore captured hosts and close the save dialog once.");
                Require(ReferenceEquals(LastMusicHandle(audio), roomMusic),
                    "UI-only primary-page cleanup stopped room music.");
                Call(host, "SetPrimaryPanelsInactive", false);
                Require(closed == 1, "Repeated primary-page cleanup emitted a second save close event.");

                Call(host, "EnsureLoverRoomShell", "电话");
                home.SetActive(true);
                saveDialog.Show();
                Set(host, "scenarioSessionActive", true);
                Call(host, "StopOriginalScenarioCore", false, false);
                Require(!shell.activeSelf && !(bool)Get(host, "scenarioSessionActive"),
                    "A real scenario boundary left the persistent room environment visible.");
                Require(closed == 2 && !saveDialog.IsVisible && saveInvocations == 0,
                    "Scenario cleanup must close an open save dialog once without saving.");
                Require((bool)roomMusic.GetType().GetField("Stopped").GetValue(roomMusic),
                    "A real scenario boundary must still stop its owned audio.");
                Call(host, "StopOriginalScenarioCore", false, false);
                Require(closed == 2, "Repeated scenario cleanup emitted a second save close event.");

                VerifyInvitationSelector(host, audio, shell);
            }
            finally
            {
                // All disposable production UI is owned by this isolated canvas.
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(audioObject);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyInvitationSelector(LovePlusDemoBootstrap host,
            UnityScenarioAudioSink audio, GameObject shell)
        {
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship(0).SetCharacterType(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(240);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var transaction = new LovePlusLoverInvitationTransaction(state, progression,
                new DateTime(2012, 4, 9, 18, 0, 0), (date, query) => false, date => false);
            Set(host, "loverInvitationTransaction", transaction);
            Set(host, "scenarioSessionActive", true);
            var scriptMusic = SeedMusicHandle(audio, 0x01000205u);
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 126, "Boundary invitation fixture");
            Call(host, "ShowLoverInvitationPage", 126u, ticket, 0);
            var selector = (GameObject)Get(host, "loverTelephoneRoot");
            Require(selector != null && selector.activeInHierarchy &&
                selector.GetComponentsInChildren<Text>().Any(text => text.text == "08:00"),
                "The actual in-script invitation time selector did not expose its choices.");
            Require(!shell.activeSelf,
                "An in-script invitation selector activated room artwork over its scenario.");
            Require(ReferenceEquals(LastMusicHandle(audio), scriptMusic),
                "An in-script invitation selector replaced or stopped its scenario music.");
            // Retain the actual event as a queued old UI callback. The first
            // invocation pages normally; subsequent invocations belong to a
            // retired view and must not replace the current selection page.
            var next = selector.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == "下一页").onClick;
            next.Invoke();
            var secondPage = (GameObject)Get(host, "loverTelephoneRoot");
            Require(!ReferenceEquals(selector, secondPage) && secondPage.activeInHierarchy &&
                secondPage.GetComponentsInChildren<Text>().Any(text => text.text == "08:50"),
                "The active selector did not page to its next original ten-minute choices.");
            next.Invoke();
            Require(ReferenceEquals(secondPage, Get(host, "loverTelephoneRoot")),
                "A retired invitation page callback replaced its successor.");
            var previous = secondPage.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == "上一页").onClick;
            previous.Invoke();
            var firstPageAgain = (GameObject)Get(host, "loverTelephoneRoot");
            Require(!ReferenceEquals(secondPage, firstPageAgain) && firstPageAgain.GetComponentsInChildren<Text>()
                .Any(text => text.text == "08:00"), "The active selector did not page back.");
            previous.Invoke(); next.Invoke();
            Require(ReferenceEquals(firstPageAgain, Get(host, "loverTelephoneRoot")),
                "Retired invitation next/previous callbacks replaced the current page.");
            var currentNext = firstPageAgain.GetComponentsInChildren<Button>()
                .Single(button => button.transform.parent.name == "下一页").onClick;
            Set(host, "loverInvitationTransaction", null);
            currentNext.Invoke();
            Require(ReferenceEquals(firstPageAgain, Get(host, "loverTelephoneRoot")),
                "A selector callback survived the retirement of its invitation owner.");
            // The fixture does not run/resume a VM or select a result.
            UnityEngine.Object.DestroyImmediate(firstPageAgain);
            Set(host, "loverTelephoneRoot", null);
            Set(host, "loverInvitationTransaction", null);
        }

        private static object SeedMusicHandle(UnityScenarioAudioSink audio, uint selector)
        {
            var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(audio);
            var music = (IList)groups[ScenarioAudioBus.BackgroundMusic];
            var type = typeof(UnityScenarioAudioSink).GetNestedType("PlaybackGroup", BindingFlags.NonPublic);
            var handle = Activator.CreateInstance(type, true);
            type.GetField("Selector").SetValue(handle, selector);
            type.GetField("PendingLoads").SetValue(handle, 1);
            music.Add(handle);
            return handle;
        }

        private static object LastMusicHandle(UnityScenarioAudioSink audio)
        {
            var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(audio);
            return ((IList)groups[ScenarioAudioBus.BackgroundMusic]).Cast<object>()
                .LastOrDefault(group => !(bool)group.GetType().GetField("Stopped").GetValue(group));
        }

        private static GameObject Rect(string name, Transform parent)
        {
            var result = new GameObject(name, typeof(RectTransform));
            result.transform.SetParent(parent, false);
            return result;
        }

        private static void Set(LovePlusDemoBootstrap host, string name, object value) =>
            HostType.GetField(name, Private).SetValue(host, value);

        private static object Get(LovePlusDemoBootstrap host, string name) =>
            HostType.GetField(name, Private).GetValue(host);

        private static object Call(LovePlusDemoBootstrap host, string name, params object[] arguments) =>
            HostType.GetMethod(name, Private).Invoke(host, arguments);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
