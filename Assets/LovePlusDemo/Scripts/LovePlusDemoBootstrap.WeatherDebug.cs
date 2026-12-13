using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private static readonly string[] WeatherDebugNames = { "晴", "阴", "雨", "雪" };
        private static readonly string[] WeatherDebugCases = { "校门口：雨伞选项", "上学路：爱花早晨问候", "秋日回忆：红叶与树影" };
        private GameObject weatherDebugPage, weatherDebugControls;
        private LovePlusPersistentSession weatherDebugOriginal;
        private ScenarioRandomStream weatherDebugOriginalRandom;
        private LovePlusApplicationClockState weatherDebugOriginalClock;
        private LovePlusSkipSession weatherDebugOriginalSkip;
        private LovePlusPersistentSession weatherDebugOriginalSkipReturn;
        private DemoPlayMode weatherDebugOriginalMode;
        private string weatherDebugOriginalGalleryRoot, weatherDebugTemporaryRoot;
        private DateTime weatherDebugClock;
        private int weatherDebugCase, weatherDebugWeather = 2, weatherDebugWind;
        private bool weatherDebugStarting, weatherDebugFinishing;
        private IDisposable weatherDebugEnvironment;

        private void ShowWeatherDebugMenu() => BuildWeatherDebugMenu();

        private void BuildWeatherDebugMenu(string message = null)
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BuildWeatherDebugMenu(message))) return;
            settingsOverlay?.HideImmediately();
            RetireWeatherDebugUi(ref weatherDebugPage);
            if (gameDebugHost == LovePlusGameSettingsHost.Title)
            { EnsureTitleStoryBackground(); titleOptionsRoot.SetActive(false); }
            else HideLoverHome();
            var page = weatherDebugPage = CreateSolidPanel("Weather Debug Menu",
                gameDebugHost == LovePlusGameSettingsHost.Title ? titleRoot.transform : safeAreaRoot,
                gameDebugHost == LovePlusGameSettingsHost.Title ? Color.clear : Paper);
            if (gameDebugHost != LovePlusGameSettingsHost.Title)
                LovePlusUiOverlayLayer.Apply(page, canvas);
            AddText("Title", page.transform, "天气测试", 17, Ink, new Vector2(0, 182), new Vector2(230, 30), TextAnchor.MiddleCenter);
            for (var i = 0; i < 4; i++)
            {
                var weather = i;
                var button = LovePlusTexturedButton.Create(page.transform, uiFont, "Weather Debug Select " + i,
                    WeatherDebugNames[i], new Vector2(-87 + i * 58, 137), new Vector2(52, 25), () =>
                    { if (weatherDebugPage != page) return; weatherDebugWeather = weather; BuildWeatherDebugMenu(); }, fontSize: 11);
                button.interactable = weather != weatherDebugWeather;
            }
            for (var i = 0; i < WeatherDebugCases.Length; i++)
            {
                var index = i;
                LovePlusOptionMenuItem.Create(page.transform, uiFont, "Weather Debug Case " + i,
                    WeatherDebugCases[i], new Vector2(0, 83 - i * 57), () =>
                    { if (weatherDebugPage == page) StartWeatherDebugTest(index); }, alignment: TextAnchor.MiddleCenter);
            }
            AddText("Scope", page.transform, message ??
                "独立剧情测试，不写正式存档。\n播放中可切换天气、风力并重新播放。\n红叶：晴／阴；树影：晴。\n雨天看雨线；雪天看飘雪。",
                10, Ink, new Vector2(0, -113), new Vector2(228, 86), TextAnchor.MiddleCenter);
            LovePlusTexturedButton.CreateArced(page.transform, uiFont, "Weather Debug Back", "返回",
                new Vector2(-76, -193), true, () => { RetireWeatherDebugUi(ref weatherDebugPage); ReturnToGameDebugMenu(); });
        }

        private static void RetireWeatherDebugUi(ref GameObject page)
        {
            if (page == null) return;
            page.SetActive(false); Destroy(page); page = null;
        }

        private void StartWeatherDebugTest(int index)
        {
            if (weatherDebugStarting || weatherDebugOriginal != null) return;
            weatherDebugStarting = true;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("原剧情资源尚未就绪，请稍后重试。");
                weatherDebugCase = index;
                weatherDebugClock = new DateTime(2026, 11, 20, 8, 0, 0);
                weatherDebugTemporaryRoot = Path.Combine(Application.temporaryCachePath, "LovePlusWeatherDebug", Guid.NewGuid().ToString("N"));
                var original = persistentSession;
                var oldRandom = ProcessRandom;
                var testRandom = ScenarioRandomStream.FromLocalClock(weatherDebugClock);
                var test = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(weatherDebugTemporaryRoot, "saves")),
                    "weather-test", () => weatherDebugClock, processRandom: testRandom);
                test.StartNewGame(original.StoryMode.Profile ??
                    new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 5, 19), weatherDebugClock);
                weatherDebugOriginal = original;
                weatherDebugOriginalRandom = oldRandom;
                weatherDebugOriginalMode = activePlayMode;
                weatherDebugOriginalClock = applicationClock.Copy();
                weatherDebugOriginalSkip = skipSession; weatherDebugOriginalSkipReturn = skipReturnSession;
                weatherDebugOriginalGalleryRoot = gallerySaveRoot;
                persistentSession = test; SetProcessRandom(testRandom);
                weatherDebugEnvironment = backgroundPresentation.AcquireWeatherPreviewScope();
                skipSession = null; skipReturnSession = null;
                gallerySaveRoot = Path.Combine(weatherDebugTemporaryRoot, "gallery"); Directory.CreateDirectory(gallerySaveRoot);
                RecreateStoryModeSession();
                activeOpeningProfile = test.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                RetireWeatherDebugUi(ref weatherDebugPage);
                LovePlusEventGalleryEntry entry;
                LovePlusLoadedScenario loaded;
                if (index == 2)
                {
                    entry = LovePlusEventGalleryCatalog.LoadResource().RequireEntry("memory:0:17");
                    loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
                }
                else
                {
                    var script = index == 0 ? "t103" : "t099";
                    var obj = index == 0 ? 96 : 12; var selector = index == 0 ? 4 : 0;
                    var catalogEntry = scriptBankCatalog.entries.Single(value => value.script == script);
                    loaded = LovePlusScenarioPlayerLoader.Load(scriptBankScan, scriptBankCatalog, catalogEntry, obj, selector);
                    // Explicit debug fixture: private playback owners, not a Gallery unlock or live event.
                    entry = new LovePlusEventGalleryEntry { id="weather-debug-" + index, title=WeatherDebugCases[index],
                        category="minidrama", heroine=0, index=1, scriptOwner=script, objectIndex=obj,
                        entrySelector=selector, token="0", unlockHistoryId="0", replayFriendMode=false };
                }
                selectedScriptBankEntry = loaded.Entry; selectedScriptBankLoaded = loaded;
                scriptBankObjectIndex = loaded.ScenarioObject.index; scriptBankEntrySelector = entry.EntrySelector;
                StartScriptBankReplay(loaded, entry);
                BuildWeatherDebugControls();
                Debug.Log("LOVEPLUS_WEATHER_DEBUG_START: case=" + index + " weather=" + weatherDebugWeather + " wind=" + weatherDebugWind);
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_WEATHER_DEBUG_FAILED: " + error);
                if (!FinishWeatherDebugTest(error.Message)) BuildWeatherDebugMenu("测试无法开始：" + error.Message);
            }
            finally { weatherDebugStarting = false; }
        }

        private void ConfigureWeatherDebugRuntime(ScenarioRuntime runtime)
        {
            if (weatherDebugOriginal == null) return;
            runtime.ScriptWeather = (uint)weatherDebugWeather;
            runtime.GameState.NativeWeather.ChangeWeather((uint)weatherDebugWeather);
            runtime.GameState.NativeWeather.ChangeWind((uint)weatherDebugWind);
            backgroundPresentation.SetScriptWeather((uint)weatherDebugWeather);
            backgroundPresentation.SetWindStrength((uint)weatherDebugWind);
        }

        private void RestartWeatherDebugTest(int weather, int wind)
        {
            if (weatherDebugOriginal == null || weatherDebugStarting) return;
            var index = weatherDebugCase;
            weatherDebugWeather = weather; weatherDebugWind = wind;
            FinishWeatherDebugTest(showMenu: false);
            StartWeatherDebugTest(index);
        }

        private void BuildWeatherDebugControls()
        {
            RetireWeatherDebugUi(ref weatherDebugControls);
            var controls = weatherDebugControls = CreateRectObject("Weather Debug Controls", safeAreaRoot);
            var rect = (RectTransform)controls.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(0, -3); rect.sizeDelta = new Vector2(240, 93);
            controls.AddComponent<Image>().color = new Color32(245, 250, 250, 245);
            var layer = controls.AddComponent<Canvas>(); layer.overrideSorting = true; layer.sortingOrder = 30000;
            controls.AddComponent<GraphicRaycaster>();
            AddText("Case", rect, WeatherDebugCases[weatherDebugCase] + "（独立测试）", 10, Ink,
                new Vector2(0, -10), new Vector2(232, 19), TextAnchor.MiddleCenter);
            for (var i = 0; i < 4; i++)
            {
                var weather = i;
                var button = LovePlusTexturedButton.Create(rect, uiFont, "Weather Debug Live " + i, WeatherDebugNames[i],
                    new Vector2(-87 + i * 58, -31), new Vector2(52, 21), () =>
                    { if (weatherDebugControls == controls) RestartWeatherDebugTest(weather, weatherDebugWind); }, fontSize: 10);
                button.interactable = weather != weatherDebugWeather;
            }
            for (var i = 0; i < 3; i++)
            {
                var wind = i;
                var button = LovePlusTexturedButton.Create(rect, uiFont, "Weather Debug Wind " + i,
                    new[] { "无风", "弱风", "强风" }[i], new Vector2(-72 + i * 72, -54), new Vector2(66, 20), () =>
                    { if (weatherDebugControls == controls) RestartWeatherDebugTest(weatherDebugWeather, wind); }, fontSize: 10);
                button.interactable = wind != weatherDebugWind;
            }
            LovePlusTexturedButton.Create(rect, uiFont, "Weather Debug Replay", "重新播放", new Vector2(-77, -78),
                new Vector2(72, 21), () => { if (weatherDebugControls == controls) RestartWeatherDebugTest(weatherDebugWeather, weatherDebugWind); }, fontSize: 10);
            LovePlusTexturedButton.Create(rect, uiFont, "Weather Debug Choose", "更换剧情", new Vector2(0, -78),
                new Vector2(72, 21), () => { if (weatherDebugControls == controls) FinishWeatherDebugTest(); }, fontSize: 10);
            LovePlusTexturedButton.Create(rect, uiFont, "Weather Debug Finish", "结束测试", new Vector2(77, -78),
                new Vector2(72, 21), () => { if (weatherDebugControls == controls && FinishWeatherDebugTest(showMenu: false)) ReturnToGameDebugMenu(); }, fontSize: 10);
            // Child positions above are measured down from the controls' top edge.
            foreach (Transform child in rect) ((RectTransform)child).anchorMin = ((RectTransform)child).anchorMax = new Vector2(.5f, 1);
        }

        private bool FinishWeatherDebugTest(string error = null, bool showMenu = true)
        {
            if (weatherDebugOriginal == null || weatherDebugFinishing) return false;
            if (error != null) Debug.LogWarning("LOVEPLUS_WEATHER_DEBUG_RUNTIME_FAILED: " + error);
            weatherDebugFinishing = true;
            var original = weatherDebugOriginal;
            try
            {
                RetireWeatherDebugUi(ref weatherDebugControls);
                StopOriginalScenario();
            }
            finally
            {
                backgroundPresentation.SetBackgroundVisible(false);
                weatherDebugEnvironment?.Dispose(); weatherDebugEnvironment = null;
                persistentSession = original;
                SetProcessRandom(weatherDebugOriginalRandom);
                activePlayMode = weatherDebugOriginalMode;
                applicationClock.Publish(weatherDebugOriginalClock);
                skipSession = weatherDebugOriginalSkip; skipReturnSession = weatherDebugOriginalSkipReturn;
                gallerySaveRoot = weatherDebugOriginalGalleryRoot;
                weatherDebugOriginal = null; weatherDebugOriginalRandom = null;
                weatherDebugOriginalSkip = null; weatherDebugOriginalSkipReturn = null;
                RecreateStoryModeSession(); activeOpeningProfile = original.Progression.OpeningProfile;
                RefreshDialogueTextResolver(); weatherDebugFinishing = false;
            }
            characterRoot.SetActive(false); dialogueRoot.SetActive(false); backgroundPresentation.SetBackgroundVisible(false);
            try
            {
                if (Directory.Exists(weatherDebugTemporaryRoot)) Directory.Delete(weatherDebugTemporaryRoot, true);
            }
            catch (IOException cleanup) { Debug.LogWarning("LOVEPLUS_WEATHER_DEBUG_CACHE: " + cleanup.Message); }
            weatherDebugTemporaryRoot = null;
            if (showMenu) BuildWeatherDebugMenu(error == null ? null : "测试已结束：" + error);
            Debug.Log("LOVEPLUS_WEATHER_DEBUG_FINISH: original session and process RNG restored");
            return true;
        }
    }
}
