using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testTitleV12;
        private static int titleV12Step, titleV12Girl;
        private static double titleV12ReadyAt;
        public static void RunTitleV12FromCommandLine()
        {
            foreach (var method in new[] { "EnsureTitleAssets", "EnsureFileSelectAssets" })
                typeof(LovePlusDemoBuilder).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { Directory.GetCurrentDirectory() });
            AssetDatabase.Refresh();
            testTitleV12 = true; titleV12Step = 0; titleV12Girl = 0; titleV12ReadyAt = 0;
            Run(false);
        }
        private static void CaptureTitleVersion12(string name)
        {
            typeof(LovePlusHomeUiSmokeTest).GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { host, output, name, (Action)(() =>
                {
                    //The capture helper resizes the UI and its RT synchronously;
                    //render the new portrait target before composing the Canvas.
                    var composite = UnityEngine.Object.FindObjectOfType<LovePlusTitleGirlComposite>();
                    Require(composite != null, "Title portrait composite is missing.");
                    composite.RefreshViewport();
                    var camera = (Camera)typeof(LovePlusTitleGirlComposite).GetField("portraitCamera", Private).GetValue(composite);
                    Require(camera != null && camera.enabled, "Title portrait camera is hidden.");
                    camera.Render();
                    var target = camera.targetTexture;
                    var previous = RenderTexture.active;
                    var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                    try
                    {
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                        Require(pixels.GetPixels32().Count(pixel => pixel.a > 200) > target.width * target.height / 100,
                            "Title actor has no visible opaque pixels.");
                    }
                    finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(pixels); }
                }) });
        }
        private static void TickTitleV12(LovePlusPersistentSession ignored)
        {
            if (EditorApplication.timeSinceStartup < titleV12ReadyAt) return;
            if (titleV12Step == 0)
            {
                if (Get<bool>("titleLoading")) return;
                Call("StopOriginalScenario", true);
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                for (var girl = 0; girl < 3; girl++)
                {
                    var session = new LovePlusPersistentSession(store, "save0" + (girl + 1), () => DateTime.Now);
                    session.StartNewGame();
                    session.Progression.OpeningProfile.SetCharacter(girl);
                    session.Progression.OpeningProfile.SetRoomStyle(1);
                    session.StoryMode.BeginOpening(); session.StoryMode.CompleteOpening();
                    session.Progression.FriendMode.Complete(girl);
                    session.Progression.LoverMode.CompleteConfession(girl,
                        session.Progression.Relationship((uint)girl), session.Progression.Calendar.OriginalDate);
                    session.StoryMode.CompleteFriendMode();
                    session.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(session.ScenarioState);
                    var scheduler = new LovePlusStoryModeSession(session.Progression, session.ScenarioState,
                        session.StoryMode, LovePlusStoryModeDemoContent.Create());
                    scheduler.InitializeLoverHome(observedTime: DateTime.Now);
                    //Explicit QA Clock+10 and friendship; no fabricated play completion.
                    session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey, 7);
                    session.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey + 1, (uint)(45 + girl));
                    session.Progression.LoverMode.AddFriendshipDelta(99000);
                    session.Save();
                }
                titleV12Step = 1;
            }
            if (titleV12Step == 1)
            {
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")),
                    "save0" + (titleV12Girl + 1), () => DateTime.Now);
                Require(session.TryLoad(), "Title lover fixture missing.");
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(host, session);
                Call("RecreateStoryModeSession");
                Call("ShowTitle");
                titleV12Step = 2; titleV12ReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (titleV12Step == 2)
            {
                if (Get<bool>("titleLoading") || Get<bool>("titleLoverAppearanceLoading")) return;
                var title = Get<LovePlusTitlePresentationController>("titlePresentation");
                if (title.Phase != LovePlusTitlePhase.TouchStart) return;
                var external = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                Require(external.IsActive, "Title silently fell back to embedded clothing.");
                if (external.IsAppearanceLoading || external.CurrentMotionSelector == 0) return;
                var playback = Get<LovePlusTitleGirlPlayback>("titleGirlPlayback");
                if (!playback.GreetingComplete || title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                Require(external.ActiveFashionComponentIds.Count > 0, "No Title original clothing components.");
                CaptureTitleVersion12("v12-title-girl-" + titleV12Girl);
                Call("ShowSaveSelect");
                typeof(LovePlusDemoBootstrap).GetField("selectedSaveSlot", Private).SetValue(host, titleV12Girl);
                Call("RefreshSaveSelect");
                titleV12Step = 3; titleV12ReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (titleV12Step == 3)
            {
                var save = Get<GameObject>("saveSelectRoot");
                Require(save.activeInHierarchy, "File select is hidden.");
                var info = Get<Text>("saveSlotInformationText").text;
                Require(info.Contains("交往时间：" + (45 + titleV12Girl) + "日") && info.Contains("称　　号："), "Wrong original lover Clock/rank text: " + info);
                Require(save.GetComponentsInChildren<Image>().Count(x => x.name.StartsWith("Relationship Rank Star ")) == 10,
                    "File select must display10 native rank medals.");
                var portrait = Get<RectTransform[]>("saveSlotCards")[titleV12Girl].Find("Lover Portrait").GetComponent<Image>();
                Require(portrait.gameObject.activeInHierarchy && portrait.sprite != null, "Missing native lover portrait.");
                var information = Get<Text>("saveSlotInformationText");
                var paper = (RectTransform)information.transform.parent.Find("Upper Information Paper");
                Require(information.preferredHeight <= information.rectTransform.rect.height + .1f,
                    "Lover information rows exceed their text rectangle.");
                foreach (var medal in save.GetComponentsInChildren<Image>().Where(x => x.name.StartsWith("Relationship Rank Star ")))
                {
                    var corners = new Vector3[4]; medal.rectTransform.GetWorldCorners(corners);
                    Require(corners.All(corner => paper.rect.Contains(paper.InverseTransformPoint(corner))),
                        "Lover rank medal lies outside its information paper.");
                }
                CaptureVersion12("v12-save-girl-" + titleV12Girl);
                titleV12Girl++;
                if (titleV12Girl < 3) { titleV12Step = 1; return; }
                //Exercise original TClyt/BCLAN binding of all background variants.
                var title = Get<LovePlusTitlePresentationController>("titlePresentation");
                foreach (var variant in new[] {0,2,5,7,9,10,11,12})
                {
                    Call("SetPrimaryPanelsInactive", false);
                    title.Show(new DateTime(2026, 10, 27), false, true, variant);
                    Call("RefreshTitleBackground", variant);
                    Require(title.BackgroundVariant == variant && title.UsesOriginalBackgroundAnimation, "Original Title background unavailable: " + variant);
                    CaptureVersion12("v12-title-background-" + variant);
                }
                testTitleV12 = false; Finish();
            }
        }
    }
}
