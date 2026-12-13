using System;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly struct TravelDreamDebugEntry
        {
            public readonly string Id;
            public readonly string Label;
            public readonly int TravelKind;
            public readonly bool IsOvernight;
            public readonly ulong TokenLow;

            public TravelDreamDebugEntry(string id, string label, int travelKind, bool isOvernight, ulong tokenLow = 0)
            {
                Id = id;
                Label = label;
                TravelKind = travelKind;
                IsOvernight = isOvernight;
                TokenLow = tokenLow;
            }
        }

        private static readonly TravelDreamDebugEntry[] TravelDreamDebugEntries =
        {
            new TravelDreamDebugEntry("overnight-1", "热海过夜（实时互动 · 1209-010）", 1, isOvernight: true),
            new TravelDreamDebugEntry("overnight-2", "鬼怒川／日光过夜（实时互动）", 2, isOvernight: true),
            new TravelDreamDebugEntry("overnight-3", "箱根过夜（实时互动）", 3, isOvernight: true),
            new TravelDreamDebugEntry("dream-nikko-story", "鬼怒川／日光・梦境", 2, isOvernight: false, tokenLow: 0x00009b0064000000UL),
            new TravelDreamDebugEntry("dream-nikko-steam", "鬼怒川／日光・温泉吹雾", 2, isOvernight: false, tokenLow: 0x00009b006e000000UL),
            new TravelDreamDebugEntry("dream-hakone-story", "箱根・梦境", 3, isOvernight: false, tokenLow: 0x00009b00c8000000UL),
            new TravelDreamDebugEntry("dream-hakone-steam", "箱根・温泉吹雾", 3, isOvernight: false, tokenLow: 0x00009b00d2000000UL),
            new TravelDreamDebugEntry("dream-nikko-bed-1", "鬼怒川／日光・睡前写实 1", 2, isOvernight: false, tokenLow: 0x00009700c0000000UL),
            new TravelDreamDebugEntry("dream-nikko-bed-2", "鬼怒川／日光・睡前写实 2", 2, isOvernight: false, tokenLow: 0x00009700c1000000UL),
        };

        private static readonly ulong[] TravelDreamGirlPrefixes =
        {
            0x1400000000000000UL, // Manaka (t)
            0x0b00000000000000UL, // Rinko  (k)
            0x0100000000000000UL, // Nene   (a)
        };

        private GameObject travelDreamDebugPage;
        private GameObject travelDreamDebugExit;
        private LovePlusPersistentSession travelDreamDebugOriginal;
        private LovePlusApplicationClockState travelDreamDebugApplicationClock;
        private LovePlusSkipSession travelDreamDebugOriginalSkip;
        private LovePlusPersistentSession travelDreamDebugOriginalSkipReturn;
        private DemoPlayMode travelDreamDebugOriginalMode;
        private string travelDreamDebugGalleryRoot;
        private string travelDreamDebugTemporaryRoot;
        private DateTime travelDreamDebugClock;
        private int travelDreamDebugGirl = -1;
        private bool travelDreamDebugStarting;
        private bool travelDreamDebugFinishing;

        private void RetireTravelDreamDebugPage()
        {
            if (travelDreamDebugPage == null) return;
            travelDreamDebugPage.SetActive(false);
            Destroy(travelDreamDebugPage);
            travelDreamDebugPage = null;
        }

        private void RetireTravelDreamDebugExit()
        {
            if (travelDreamDebugExit == null) return;
            travelDreamDebugExit.SetActive(false);
            Destroy(travelDreamDebugExit);
            travelDreamDebugExit = null;
        }

        private void ShowTravelDreamDebugMenu()
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(ShowTravelDreamDebugMenu)) return;
            settingsOverlay?.HideImmediately();
            if (travelDreamDebugGirl < 0)
            {
                var currentGirl = persistentSession?.Progression?.LoverMode?.IsActive == true
                    ? persistentSession.Progression.LoverMode.GirlId
                    : 0;
                travelDreamDebugGirl = Mathf.Clamp(currentGirl, 0, 2);
            }
            BuildTravelDreamDebugPage();
        }

        private void BuildTravelDreamDebugPage(string message = null)
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BuildTravelDreamDebugPage(message))) return;
            RetireTravelDreamDebugPage();
            if (gameDebugHost == LovePlusGameSettingsHost.Title)
            {
                EnsureTitleStoryBackground();
                titleOptionsRoot.SetActive(false);
            }
            else HideLoverHome();

            var page = travelDreamDebugPage = CreateSolidPanel("Travel Dream Debug Page",
                gameDebugHost == LovePlusGameSettingsHost.Title ? titleRoot.transform : safeAreaRoot,
                gameDebugHost == LovePlusGameSettingsHost.Title ? Color.clear : Paper);
            if (gameDebugHost != LovePlusGameSettingsHost.Title)
                LovePlusUiOverlayLayer.Apply(page, canvas);
            AddText("Title", page.transform, "旅行梦境／过夜测试", 15, Ink,
                new Vector2(0, 190), new Vector2(230, 28), TextAnchor.MiddleCenter);

            var names = new[] { "爱花", "凛子", "宁宁" };
            for (var girl = 0; girl < 3; girl++)
            {
                var chosen = girl;
                var button = LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Dream Girl " + girl,
                    names[girl], new Vector2(-76 + girl * 76, 158), new Vector2(68, 23), () =>
                    {
                        if (travelDreamDebugPage != page) return;
                        travelDreamDebugGirl = chosen;
                        BuildTravelDreamDebugPage();
                    }, fontSize: 11);
                button.interactable = girl != travelDreamDebugGirl;
            }

            LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Dream Outfit",
                TravelDebugOutfitLabel(compact: true), new Vector2(-81, 132), new Vector2(52, 21), () =>
                {
                    if (travelDreamDebugPage != page) return;
                    CycleTravelDebugOutfitMode();
                    BuildTravelDreamDebugPage();
                }, fontSize: 8);
            LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Dream Hair Length",
                TravelDebugHairFamilyLabel(compact: true), new Vector2(-27, 132), new Vector2(52, 21), () =>
                {
                    if (travelDreamDebugPage != page) return;
                    CycleTravelDebugHairFamilyMode(travelDreamDebugGirl);
                    BuildTravelDreamDebugPage();
                }, fontSize: 8);
            LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Dream Hair Style",
                TravelDebugHairStyleLabel(travelDreamDebugGirl, compact: true), new Vector2(27, 132), new Vector2(52, 21), () =>
                {
                    if (travelDreamDebugPage != page) return;
                    CycleTravelDebugHairStyleChoice(travelDreamDebugGirl);
                    BuildTravelDreamDebugPage();
                }, fontSize: 8);
            LovePlusTexturedButton.Create(page.transform, uiFont, "Travel Dream Randomize",
                "随机搭配", new Vector2(81, 132), new Vector2(52, 21), () =>
                {
                    if (travelDreamDebugPage != page) return;
                    RandomizeTravelDebugAppearance(travelDreamDebugGirl);
                    BuildTravelDreamDebugPage();
                }, fontSize: 8);

            const float startY = 104f;
            const float step = 26.5f;
            for (var i = 0; i < TravelDreamDebugEntries.Length; i++)
            {
                var entry = TravelDreamDebugEntries[i];
                var item = LovePlusOptionMenuItem.Create(page.transform, uiFont, "Travel Dream Case " + entry.Id,
                    entry.Label, new Vector2(0, startY - i * step), () =>
                    {
                        if (travelDreamDebugPage == page) StartTravelDreamDebugTest(entry);
                    }, width: 214, alignment: TextAnchor.MiddleCenter, height: 24);
                item.Label.resizeTextForBestFit = true;
                item.Label.resizeTextMinSize = 8;
                item.Label.resizeTextMaxSize = 11;
            }

            AddText("Scope", page.transform,
                message ?? "临时独立测试：不修改正式存档。过夜可点左上角「起床」返回。", 9, Ink,
                new Vector2(0, -152), new Vector2(226, 26), TextAnchor.MiddleCenter);

            var back = LovePlusTexturedButton.CreateArced(page.transform, uiFont, "Travel Dream Back", "返回",
                Vector2.zero, true, () => BackFromTravelDreamDebugPage(page));
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            page.transform.SetAsLastSibling();
        }

        private void BackFromTravelDreamDebugPage(GameObject page)
        {
            if (travelDreamDebugPage != page) return;
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BackFromTravelDreamDebugPage(page))) return;
            RetireTravelDreamDebugPage();
            ReturnToGameDebugMenu();
        }

        private void StartTravelDreamDebugTest(TravelDreamDebugEntry entry)
        {
            if (travelDreamDebugStarting || travelDreamDebugOriginal != null) return;
            travelDreamDebugStarting = true;
            try
            {
                if (!EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("原剧情资源尚未就绪，请稍后重试。");

                ResolveTravelDebugAppearance(travelDreamDebugGirl, 5, 2,
                    out var travelMonth, out var travelDay,
                    out var travelTripsOverride, out var hairFamilyOverride, out var hairStyleOverride);
                var departureClock = new DateTime(2026, travelMonth, travelDay, 8, 0, 0);
                travelDreamDebugClock = new DateTime(2026, travelMonth, travelDay, entry.IsOvernight ? 23 : 21, 0, 0);
                travelDreamDebugTemporaryRoot = Path.Combine(
                    Application.temporaryCachePath, "LovePlusTravelDreamDebug", Guid.NewGuid().ToString("N"));
                var dummyCase = new LovePlusDateTravelDebugCase
                {
                    Id = "travel-dream-debug-" + entry.Id,
                    Group = LovePlusDateTravelDebugCatalog.TravelGroup,
                    Label = entry.Label,
                    TravelKind = entry.TravelKind,
                    Month = travelMonth,
                    Day = travelDay,
                    Hour = 8
                };
                var test = persistentSession.CreateDateTravelDebugCopy(
                    new LovePlusJsonSaveStore(Path.Combine(travelDreamDebugTemporaryRoot, "saves")),
                    dummyCase, travelDreamDebugGirl, departureClock, storyModeContent,
                    allowWithoutActiveLover: true,
                    travelPreviousTripsOverride: travelTripsOverride,
                    hairFamilyOverride: hairFamilyOverride,
                    hairStyleOverride: hairStyleOverride);

                travelDreamDebugOriginal = persistentSession;
                travelDreamDebugOriginalMode = activePlayMode;
                travelDreamDebugApplicationClock = applicationClock.Copy();
                travelDreamDebugOriginalSkip = skipSession;
                travelDreamDebugOriginalSkipReturn = skipReturnSession;
                travelDreamDebugGalleryRoot = gallerySaveRoot;

                persistentSession = test;
                skipSession = null;
                skipReturnSession = null;
                gallerySaveRoot = Path.Combine(travelDreamDebugTemporaryRoot, "gallery");
                Directory.CreateDirectory(gallerySaveRoot);
                RecreateStoryModeSession();
                activeOpeningProfile = test.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                RetireTravelDreamDebugPage();
                SetPrimaryPanelsInactive();
                titlePresentation?.Hide();

                if (entry.IsOvernight)
                {
                    var session = new LovePlusLoverTravelSession(
                        test.ScenarioState, test.Progression, test.StoryMode,
                        departureClock, LovePlusFriendConditionDatabase.LoadFromResources());
                    session.OpenHome(departureClock);
                    loverTravelSession = session;
                    backgroundPresentation.SetBackgroundVisible(false);
                    characterRoot.SetActive(false);

                    var root = CreateRectObject("Travel Overnight Debug Playback", canvas.transform);
                    Stretch((RectTransform)root.transform);
                    root.transform.SetAsLastSibling();
                    var playback = root.AddComponent<LovePlusTravelOvernightPlayback>();
                    travelOvernight = playback;
                    bool IsCurrent() => ReferenceEquals(session, loverTravelSession) && ReferenceEquals(playback, travelOvernight);
                    playback.Play(this, session, () => travelDreamDebugClock,
                        token => LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token),
                        scenarioPresentation.VoiceResolver, audioPresentation.Document, gameSettings, dialogueTextResolver,
                        (_, __) => { },
                        () => { if (IsCurrent()) FinishTravelDreamDebugTest(); },
                        error => { if (IsCurrent()) FinishTravelDreamDebugTest(error); });
                }
                else
                {
                    var token = TravelDreamGirlPrefixes[travelDreamDebugGirl] | entry.TokenLow;
                    var session = LovePlusLoverTravelSession.CreateDebugDirectScript(
                        test.ScenarioState, test.Progression, test.StoryMode,
                        departureClock, travelDreamDebugClock, token,
                        LovePlusFriendConditionDatabase.LoadFromResources());
                    loverTravelSession = session;
                    loverTravelToken = token;
                    loverTravelScriptClock = travelDreamDebugClock;

                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
                    var scene = new LovePlusDemoSceneDefinition(
                        "travel-dream-debug", "travel-dream-debug", route.Entry.sceneId,
                        route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz",
                        entry.Label, "旅行",
                        presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                        visibleInSceneSelect: false, openingCharacter: -1);
                    StartScene(scene, DemoPlayMode.LoverTravel, 0, "travel-dream-debug", route);
                    BuildTravelDreamDebugExitButton();
                }

                Debug.Log($"LOVEPLUS_TRAVEL_DREAM_DEBUG_START: id={entry.Id}, girl={travelDreamDebugGirl}");
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_TRAVEL_DREAM_DEBUG_FAILED: " + error);
                if (!FinishTravelDreamDebugTest(error.Message))
                    BuildTravelDreamDebugPage("测试无法开始：" + error.Message);
            }
            finally
            {
                travelDreamDebugStarting = false;
            }
        }

        private void BuildTravelDreamDebugExitButton()
        {
            RetireTravelDreamDebugExit();
            var host = travelDreamDebugExit = CreateRectObject("Travel Dream Debug Exit", safeAreaRoot);
            var rect = (RectTransform)host.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-6f, -6f);
            rect.sizeDelta = new Vector2(58f, 20f);
            var layer = host.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = 30000;
            host.AddComponent<GraphicRaycaster>();
            LovePlusTexturedButton.Create(rect, uiFont, "Travel Dream Exit Button", "退出测试",
                Vector2.zero, new Vector2(58f, 20f), () =>
                {
                    if (travelDreamDebugExit == host) FinishTravelDreamDebugTest();
                }, fontSize: 9);
        }

        private bool FinishTravelDreamDebugTest(string error = null)
        {
            if (travelDreamDebugOriginal == null || travelDreamDebugFinishing) return false;
            travelDreamDebugFinishing = true;
            var original = travelDreamDebugOriginal;
            try
            {
                RetireTravelDreamDebugExit();
                StopOriginalScenario();
                StopLoverTravel();
            }
            finally
            {
                persistentSession = original;
                skipSession = travelDreamDebugOriginalSkip;
                skipReturnSession = travelDreamDebugOriginalSkipReturn;
                travelDreamDebugOriginalSkip = null;
                travelDreamDebugOriginalSkipReturn = null;
                activePlayMode = travelDreamDebugOriginalMode;
                applicationClock.Publish(travelDreamDebugApplicationClock);
                gallerySaveRoot = travelDreamDebugGalleryRoot;
                travelDreamDebugOriginal = null;
                travelDreamDebugStarting = false;
                travelDreamDebugFinishing = false;
                RecreateStoryModeSession();
                activeOpeningProfile = original.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
            }
            characterRoot.SetActive(false);
            dialogueRoot.SetActive(false);
            backgroundPresentation.SetBackgroundVisible(false);
            fullBleedBackdrop.SetActive(true);
            try
            {
                if (!string.IsNullOrEmpty(travelDreamDebugTemporaryRoot) && Directory.Exists(travelDreamDebugTemporaryRoot))
                    Directory.Delete(travelDreamDebugTemporaryRoot, true);
            }
            catch (IOException cleanup) { Debug.LogWarning("LOVEPLUS_TRAVEL_DREAM_DEBUG_CACHE: " + cleanup.Message); }
            travelDreamDebugTemporaryRoot = null;
            BuildTravelDreamDebugPage(error == null ? "测试已结束，正式存档保持原样。" : "测试已结束：" + error);
            return true;
        }
    }
}
