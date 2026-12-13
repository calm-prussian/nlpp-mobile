using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Explicit presentation fixtures, not natural travel or device acceptance.
    public static class LovePlusSharedMenuReuseSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static int result;
        public static void RunFromCommandLine()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            result = 1;
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }
        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= Changed;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(result);
            }
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            try { Verify(); result = 0; }
            catch (Exception error) { Debug.LogException(error); }
            finally { EditorApplication.isPlaying = false; }
        }
        private static void Verify()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_SHARED_MENU_UI_OUTPUT") ?? "build/shared-ui-reuse-20261123/screens");
            Directory.CreateDirectory(output);
            var root = new GameObject("Isolated UI host"); root.SetActive(false);
            var host = root.AddComponent<LovePlusDemoBootstrap>();
            var canvasRoot = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scale = canvasRoot.GetComponent<CanvasScaler>(); scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(256, 430);
            var cameraRoot = new GameObject("World", typeof(Camera), typeof(LovePlusCameraPresentationController));
            var world = cameraRoot.GetComponent<Camera>(); world.enabled = false;
            world.clearFlags = CameraClearFlags.SolidColor; world.backgroundColor = new Color32(181, 203, 206, 255);
            var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
            void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
            object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
            Set("canvas", canvas); Set("safeAreaRoot", (RectTransform)canvasRoot.transform); Set("uiFont", font);
            Set("worldCamera", world); Set("cameraPresentation", cameraRoot.GetComponent<LovePlusCameraPresentationController>());
            GameObject Page(string name) => (GameObject)Call("CreateSolidPanel", name, canvasRoot.transform, Color.clear);
            void Capture(string name, Action verify = null, Action reflow = null)
            {
                foreach (var height in new[] { 1280, 1600 })
                    LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height, verify: verify, reflow: reflow);
            }
            var checks = 0;
            void Need(bool result, string message) { if (!result) throw new InvalidOperationException(message); checks++; }
            try
            {
                var contacts = Page("Contacts");
                for (var girl = 0; girl < 3; girl++) Call("CreateContactHeroineItem", contacts.transform, girl, (Action)(() => { }));
                var items = contacts.GetComponentsInChildren<LovePlusIconMenuItem>();
                Need(items.Length == 3 && items.All(item => item.Label.fontSize == 14 && ((RectTransform)item.transform).sizeDelta == new Vector2(218, 52)), "Gallery heroine geometry/type changed.");
                Need(items.All(item => item.IconTransform.GetComponent<RawImage>().texture != null), "A contact portrait is missing.");
                Capture("contacts"); UnityEngine.Object.DestroyImmediate(contacts);

                var now = new DateTime(2012, 11, 1);
                var calendar = new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), null, 0);
                var presentation = new LovePlusLoverCalendarPresentation(calendar, null, 0);
                var chosen = 0; var alive = true;
                var page = Page("Scheduled Calendar");
                Call("CreateAppointmentCalendar", page, now, now, presentation,
                    (Func<DateTime, bool>)(date => date == new DateTime(2012, 12, 1)), (Func<bool>)(() => alive),
                    (Action<DateTime>)(_ => chosen++), null);
                var view = page.GetComponentInChildren<LovePlusOriginalCalendarUi>();
                Need(view != null && page.GetComponentsInChildren<LovePlusTexturedButton>().Length == 0, "Calendar3 exposed telephone footer buttons.");
                view.MoveMonth(1); Need(chosen == 0, "Month navigation accepted an initial travel invitation.");
                var dateButton = page.GetComponentsInChildren<Button>().Single(button => button.transform.parent.name == "Date 2012-12-01");
                dateButton.onClick.Invoke(); Need(chosen == 1, "Calendar3 day activation was not accepted once.");
                alive = false; dateButton.onClick.Invoke(); Need(chosen == 1, "A retired calendar accepted a day.");
                Capture("travel-calendar"); UnityEngine.Object.DestroyImmediate(page);

                alive = true; chosen = 0;
                page = Page("Telephone Calendar");
                Call("CreateAppointmentCalendar", page, now, now, presentation,
                    (Func<DateTime, bool>)(date => date == new DateTime(2012, 12, 1)), (Func<bool>)(() => alive),
                    (Action<DateTime>)(_ => chosen++), (Action)(() => chosen = -1));
                view = page.GetComponentInChildren<LovePlusOriginalCalendarUi>();
                var confirm = page.transform.Find("Confirm Date").GetComponentInChildren<Button>();
                Need(!confirm.interactable, "Telephone enabled confirmation for an unavailable date.");
                view.MoveMonth(1);
                Need(chosen == 0 && confirm.interactable, "Telephone month navigation submitted a draft instead of updating its confirmation.");
                Capture("telephone-calendar");
                confirm.onClick.Invoke(); Need(chosen == 1, "Telephone confirmation lost its host callback.");
                alive = false; confirm.onClick.Invoke(); Need(chosen == 1, "A retired telephone calendar accepted a date.");
                UnityEngine.Object.DestroyImmediate(page);

                LovePlus.Scenario.Editor.LoverTravelSessionSmokeTest.Verify(Directory.GetCurrentDirectory());
                var clock = new DateTime(2012, 4, 15, 8, 0, 0);
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                var live = new LovePlusPersistentSession(store, localNowProvider: () => clock);
                live.Progression.LoverMode.CompleteConfession(0, live.Progression.Relationship(0), live.Progression.Calendar.OriginalDate);
                live.Progression.LoverMode.Appointments.BeginDraft(3);
                live.Progression.LoverMode.Appointments.SelectDate(clock);
                live.Progression.LoverMode.Appointments.CommitDraft(false);
                live.ScenarioState.WriteU8Flag(0x04000885, 1);
                var doc = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1, DateTimeOffset.UnixEpoch, live.StoryMode);
                doc.progression.profile_confession_date = clock.AddDays(-7).ToString("O");
                doc.story_mode.opening_completed = true; doc.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
                doc.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
                doc.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
                doc.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>(); doc.story_mode.lover_diary_separated = true;
                store.Save(live.SlotName, doc); Need(live.TryLoad(), "Isolated travel fixture failed to load.");
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
                using var session = new LovePlusLoverTravelSession(live.ScenarioState, live.Progression, live.StoryMode, clock, database);
                session.OpenHome(clock);
                Set("persistentSession", live); Set("loverTravelSession", session); Set("loverEditorClock", (Func<DateTime>)(() => clock));
                Call("CreateLoverOriginalHome");
                var referenceRoom = (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverHomeRoot", Private).GetValue(host);
                referenceRoom.SetActive(false);
                Call("RenderTravelHome", (object)null);
                page = (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverTravelRoot", Private).GetValue(host);
                Need(new[] { "Travel Sleep", "Travel Settings", "Travel Album", "Travel Save" }.All(name => page.GetComponentsInChildren<Transform>().Any(item => item.name == name)), "TripHome lost one of its four shared menu entries.");
                Need(page.GetComponentInChildren<LovePlusIconMenuItem>() != null && !page.GetComponentsInChildren<Text>().Any(text => text.text == "刷新行程"), "TripHome retained temporary action controls.");
                Capture("travel-home", verify: () =>
                {
                    var roomMenu = referenceRoom.transform.Find("Lover Myroom Content/Lover Main Menu");
                    var roomSleep = roomMenu.Find("Lover Main Menu Rows/Room Bar main_btn00/Shared Icon Menu");
                    var travelSleep = page.GetComponentsInChildren<LovePlusIconMenuItem>().Single(item => item.name == "Travel Sleep").transform;
                    SameSlot(roomSleep, travelSleep, "sleep/first main menu");
                    var roomGrid = referenceRoom.transform.Find("Lover Myroom Content/Lover Icon Grid");
                    var names = new[] { "Travel Settings", "Travel Album", "Travel Save" };
                    var ids = new[] { 9, 10, 8 };
                    for (var i = 0; i < names.Length; i++)
                        SameSlot(roomGrid.Find("Room Icon btn" + ids[i].ToString("00")),
                            page.GetComponentsInChildren<Transform>().Single(item => item.name == names[i]), names[i]);
                }, reflow: () => referenceRoom.GetComponentInChildren<LovePlusHomeMenuLayout>(true)
                    .SendMessage("OnRectTransformDimensionsChange"));
                void SameSlot(Transform expected, Transform actual, string name)
                {
                    var a = (RectTransform)expected; var b = (RectTransform)actual;
                    var positionA = canvas.transform.InverseTransformPoint(a.TransformPoint(a.rect.center));
                    var positionB = canvas.transform.InverseTransformPoint(b.TransformPoint(b.rect.center));
                    Need(Vector3.Distance(positionA, positionB) < .02f && Vector3.Distance(a.lossyScale, b.lossyScale) < .001f &&
                        Vector2.Distance(a.rect.size, b.rect.size) < .02f, "TripHome moved/resized the real room slot: " + name +
                        " expected=" + positionA + " actual=" + positionB);
                }
                page.SetActive(false); referenceRoom.SetActive(true);
                Capture("room-layout-reference", reflow: () => referenceRoom.GetComponentInChildren<LovePlusHomeMenuLayout>(true)
                    .SendMessage("OnRectTransformDimensionsChange"));
                referenceRoom.SetActive(false); page.SetActive(true);
                var oldPage = page;
                Call("RenderTravelHome", (object)null);
                Need(!oldPage.activeSelf, "Retired TripHome remained interactive.");
                clock = clock.AddDays(1); session.ObserveTravelClock(clock); session.Queue.Clear();
                session.State.WriteU8Flag(0x0400083c, 2); // Explicit end-boundary presentation fixture only.
                Call("ShowTravelReturnNotice");
                page = (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverTravelRoot", Private).GetValue(host);
                var notice = page.GetComponentInChildren<LovePlusInformationDialog>();
                Need(notice != null && notice.MessageLabel.text == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x1901, LovePlusLoverTravelReturn.CompletionNoticeTextIndex), "Return notice lost its common dialog or original text.");
                Capture("travel-return");
                page.SetActive(false); notice.ConfirmButton.onClick.Invoke();
                Need(session.ReturnNoticePending && !session.ReturnCompleted, "Hidden return notice published a travel result.");
                Debug.Log(CallingNameHostCompletionSmokeTest.RunChecks());
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new { passed = true, checks, scope = "Actual production UI builders with isolated presentation/session fixtures; no natural progression, Android, or user saves." }, Formatting.Indented));
                Debug.Log("LOVEPLUS_SHARED_MENU_REUSE_OK checks=" + checks + " output=" + output);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new { passed = false, checks, error = error.ToString() }, Formatting.Indented));
                Debug.LogException(error); throw;
            }
            finally
            {
                Set("loverTravelSession", null);
                UnityEngine.Object.DestroyImmediate(canvasRoot); UnityEngine.Object.DestroyImmediate(cameraRoot); UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
