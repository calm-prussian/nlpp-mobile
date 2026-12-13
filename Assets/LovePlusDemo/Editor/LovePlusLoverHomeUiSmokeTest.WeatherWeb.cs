using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testWeather;
        private static ScenarioGameState weatherExpected;
        private static string weatherProgression;
        private static DateTime weatherObservedDate;
        private static byte[] weatherSavedBytes;
        private static int weatherStep;
        private static bool weatherReloaded;
        private static readonly List<uint> weatherFortuneSounds = new List<uint>();
        private static double weatherFortuneReopenedAt;

        public static void RunWeatherFromCommandLine()
        {
            Run(false);
            testWeather = true;
            weatherStep = 0;
            weatherReloaded = false;
            weatherFortuneSounds.Clear();
        }

        private static void OpenWeatherHome()
        {
            if (AdvanceHomeEntryScenario() || weatherReloaded || Get<bool>("titleLoading") ||
                !Get<GameObject>("titleRoot").activeInHierarchy) return;
            weatherReloaded = true;
            Call("StartOrContinueStory", true, true);
        }

        private static bool BeginWeatherUi(LovePlusPersistentSession persistent)
        {
            weatherExpected = ScenarioGameState.FromSnapshot(persistent.ScenarioState.CaptureSnapshot());
            weatherProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode).progression);
            weatherObservedDate = Get<LovePlusStoryModeSession>("storyModeSession").LoverCurrentDay.Date;
            weatherSavedBytes = File.ReadAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"));
            Capture("local-web-home-before");
            var home = Get<GameObject>("loverHomeRoot");
            if (!ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                .Single(control => control.name == "Room Icon btn05"))) return false;
            Get<UnityScenarioAudioSink>("audioPresentation").PlaybackStarted += (bus, entry) =>
            {
                if (bus == ScenarioAudioBus.SoundEffect) weatherFortuneSounds.Add(entry.selector);
            };
            return true;
        }

        private static void TickWeatherUi(LovePlusPersistentSession persistent)
        {
            var panel = Get<GameObject>("loverWeatherWebRoot");
            Require(panel != null && panel.activeInHierarchy, "Local Web page not visible.");
            if (panel.GetComponentsInChildren<LovePlusMenuSlide>().Any(slide => LovePlusMenuSlide.IsPlaying(slide.transform))) return;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            bool Click(string name) => ClickMailV12Part(panel, name);
            void Observe(int? category)
            {
                var read = new LovePlusLocalWebReadState(weatherExpected);
                read.Refresh(weatherObservedDate);
                if (category.HasValue) read.MarkRead(category.Value, weatherObservedDate);
                Require(JsonConvert.SerializeObject(weatherExpected.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()), "Local Web changed fields beyond original read/update owner.");
            }
            switch (weatherStep)
            {
                case 0:
                    if (!Click("TOWANO.NET")) return;
                    break;
                case 1:
                    Observe(null);
                    Capture("local-web-hub");
                    if (!Click("Local Web Category 0")) return;
                    break;
                case 2:
                case 3:
                    var news = weatherStep == 2;
                    Observe(news ? 0 : 1);
                    var articles = news ? LovePlusLocalWebPages.News(weatherObservedDate) :
                        LovePlusLocalWebPages.Programmes(weatherObservedDate);
                    var scroll = panel.GetComponentsInChildren<ScrollRect>().Single();
                    Require(articles.Count > 0, "The fixed Web fixture has no articles.");
                    var bodies = scroll.content.GetComponentsInChildren<Text>()
                        .Where(label => label.name.StartsWith("Article Body ", StringComparison.Ordinal)).ToArray();
                    Require(bodies.Length == articles.Count, "The scroll view dropped an article.");
                    for (var index = 0; index < bodies.Length; index++)
                    {
                        var body = bodies[index];
                        Require(body.text == articles[index].Body(text) && Mathf.Approximately(body.lineSpacing, 1.15f) &&
                            body.rectTransform.rect.height + .1f >= body.preferredHeight, "Spaced article text is incomplete or clipped.");
                        var article = (RectTransform)body.transform.parent;
                        var bottom = article.anchoredPosition.y + body.rectTransform.anchoredPosition.y - body.rectTransform.rect.height;
                        var nextTop = index + 1 < bodies.Length ? ((RectTransform)bodies[index + 1].transform.parent).anchoredPosition.y :
                            -scroll.content.rect.height;
                        Require(bottom >= nextTop, "Spaced articles overlap or exceed the scroll content.");
                    }
                    Capture(news ? "local-web-news-top" : "local-web-programmes");
                    if (news)
                    {
                        Canvas.ForceUpdateCanvases();
                        var before = scroll.verticalNormalizedPosition;
                        ExecuteEvents.Execute(scroll.gameObject,
                            new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, -8) }, ExecuteEvents.scrollHandler);
                        Require(scroll.verticalNormalizedPosition < before, "News scroll input did not move the content.");
                        Capture("local-web-news-scrolled");
                    }
                    if (!Click(news ? "Local Web Tab 1" : "Local Web Tab 2")) return;
                    break;
                case 4:
                    Observe(2);
                    var forecastLabels = panel.GetComponentsInChildren<Text>();
                    for (var index = 0; index < 7; index++)
                    {
                        var date = weatherObservedDate.AddDays(index + 1);
                        Require(forecastLabels.Any(label => label.transform.parent.name == $"Txt_Week_{index:D2}" &&
                            label.text == date.Day.ToString()) &&
                            panel.GetComponentsInChildren<RectTransform>().Any(part => part.name == "Weather Week Icons " + index),
                            "Web forecast is missing a dated weather group.");
                    }
                    Capture("local-web-seven-days");
                    if (!Click("Local Web Tab 3")) return;
                    break;
                case 5:
                    Observe(3);
                    var fortune = panel.GetComponentsInChildren<Text>()
                        .SingleOrDefault(label => label.transform.parent.name == "Txt_Sentence");
                    if (fortune == null || !fortune.isActiveAndEnabled) return;
                    var daily = LovePlusLocalWebPages.DailyFortune(weatherObservedDate);
                    var blood = LovePlusLocalWebPages.NativeBloodType(persistent.StoryMode.Profile.BloodType);
                    var rank = blood.HasValue ? Array.IndexOf(daily.Order, blood.Value) : -1;
                    Require(fortune.text == (rank < 0 ? "尚未填写血型。" : text.Resolve(0x8400, daily.TextIds[rank])),
                        "Daily fortune did not display the original text.");
                    var reveal = rank == 0 ? 0x01000502u : rank == 3 ? 0x0100032cu : 0x0100034cu;
                    if (rank >= 0 && !weatherFortuneSounds.Contains(reveal)) return;
                    Require(weatherFortuneSounds.Contains(0x01000349u), "The unread fortune did not start its roll sound.");
                    Capture("local-web-fortune");
                    if (!Click("Local Web Tab 2")) return;
                    break;
                case 6:
                    if (Get<UnityScenarioAudioSink>("audioPresentation").SoundEffectPool.IsBusy) return;
                    weatherFortuneSounds.Clear();
                    if (!Click("Local Web Tab 3")) return;
                    weatherFortuneReopenedAt = Time.unscaledTimeAsDouble;
                    break;
                case 7:
                    Require(panel.GetComponentsInChildren<Text>().Any(label =>
                        label.transform.parent.name == "Txt_Sentence" && label.isActiveAndEnabled),
                        "Reopening a read fortune did not show the result immediately.");
                    if (Time.unscaledTimeAsDouble - weatherFortuneReopenedAt < .7) return;
                    Require(weatherFortuneSounds.SequenceEqual(new[] { 0x0100031au }),
                        "Reopening a read fortune emitted more than its tab confirmation.");
                    Debug.Log("LOVEPLUS_WEB_FORTUNE_AUDIO_PASS unread roll and reveal, read tab confirmation only.");
                    if (!Click("Local Web Return")) return;
                    break;
                case 8:
                    if (!Click("Local Web Return")) return;
                    break;
                case 9:
                    Observe(null);
                    Require(weatherProgression == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                        persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode).progression), "Web changed progression.");
                    // Home resumes real-time polls as soon as the Web page closes.
                    // Compare the Web transaction above, before that independent work.
                    if (!Click("Local Web Return")) return;
                    Require(Get<GameObject>("loverHomeRoot").activeInHierarchy, "Local Web failed to return to Home.");
                    var folder = Path.Combine(output, "saves");
                    Require(File.ReadAllBytes(Path.Combine(folder, persistent.SlotName + ".json")).SequenceEqual(weatherSavedBytes),
                        "Reading Web pages wrote the story slot before manual save.");
                    Call("SaveFromUi");
                    var saved = new LovePlusJsonSaveStore(folder).Load(persistent.SlotName);
                    var actualRead = new LovePlusLocalWebReadState(LovePlusSaveCodec.Restore(saved).ScenarioState);
                    var expectedRead = new LovePlusLocalWebReadState(weatherExpected);
                    Require(Enumerable.Range(0, 4).All(page => actualRead.IsNew(page) == expectedRead.IsNew(page) &&
                        actualRead.LastRead(page) == expectedRead.LastRead(page)),
                        "Web read/update state did not survive manual save and disk reload.");
                    Capture("local-web-home-return");
                    Debug.Log("LOVEPLUS_LOCAL_WEB_GRAPHICS_OK: actual four tabs, complete spaced articles, scroll input, weather, fortune, Home return and disk reload.");
                    Finish();
                    return;
            }
            weatherStep++;
        }
    }
}
