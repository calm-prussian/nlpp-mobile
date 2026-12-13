using System;
using System.Collections;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        // Pts_* coordinates below come from Package_05306/Web's portrait
        // component placements, translated together with the panel from -24 to 8.
        private static readonly Color LoverWebForecastInk = new Color(.16f, .16f, .16f, 1f);

        private void ShowLoverWeatherWeb()
        {
            CreateLoverWebPage("天气信息", 2);
            try
            {
                var lover = persistentSession.Progression.LoverMode;
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    persistentSession.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate, lover.GirlId);
                var today = LovePlusLoverWeatherResolver.LocalWebSummary(LoverWebDate, calendar.ForcedSunny(LoverWebDate));
                var weather = LovePlusLoverWeatherResolver.LocalWebWeek(LoverWebDate.AddDays(1), calendar.ForcedSunny);
                var panel = loverOriginalWeb.Part("Pts_Wea_Pnl", loverWebBody, new Vector2(0, 8));
                panel.name = "Weather Panel";
                ForecastText(panel, "Txt_Today00", LoverWebDate.ToString("MM/dd"), 12);
                ForecastText(panel, "Txt_Today01", WebText.Resolve(0xd001, 7 + (int)LoverWebDate.DayOfWeek), 12);
                var summary = ForecastText(panel, "Txt_Today02", WebText.Resolve(0x8700, today), 12);
                summary.rectTransform.anchoredPosition += new Vector2(-3, 4);
                var first = LoverWebDate.AddDays(1);
                var last = LoverWebDate.AddDays(7);
                ForecastText(panel, "Txt_Week", first.ToString("MM/dd") + "～" + last.ToString("MM/dd"),
                    11, TextAnchor.MiddleRight);

                var todayIcons = loverOriginalWeb.Part("Pts_Wea_Today", loverWebBody, new Vector2(0, 54));
                todayIcons.name = "Weather Today Icons";
                // User's single-screen refinement: original 32px symbols -> 26px.
                todayIcons.localScale = Vector3.one * (26f / 32f);
                loverOriginalWeb.Play(todayIcons, "Pts_Wea_Today_Tag_" + today.ToString("00"));
                for (var index = 0; index < 7; index++)
                {
                    var date = LoverWebDate.AddDays(index + 1);
                    ForecastText(panel, "Txt_Week_" + index.ToString("00"), date.Day.ToString(), 11);
                    ForecastText(panel, "Txt_Day_" + index.ToString("00"),
                        "日一二三四五六"[(int)date.DayOfWeek].ToString(), 10);
                    var symbols = loverOriginalWeb.Part("Pts_Wea_Week", loverWebBody,
                        new Vector2(-96 + index * 32, -51));
                    symbols.name = "Weather Week Icons " + index;
                    // Keep each compound-weather group together and inside its cell.
                    symbols.localScale = Vector3.one * (20f / 24f);
                    loverOriginalWeb.Play(symbols, "Pts_Wea_Week_Tag_" + weather[index].ToString("00"));
                }
                UpdateLoverWebRead(2);
            }
            catch (Exception error) { ShowLoverWebUnavailable(error); }
            AddLoverWebReturn("返回", ShowLoverLocalWebTop);
        }

        private Text ForecastText(RectTransform root, string pane, string value, int size,
            TextAnchor alignment = TextAnchor.MiddleCenter)
        {
            var text = loverOriginalWeb.TextInPane(root, pane, value, uiFont, size, LoverWebForecastInk, alignment);
            text.fontStyle = FontStyle.Bold;
            // Original 14px placeholders are shorter than the dynamic CJK
            // font's line metrics. Truncate hides the entire first line.
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private void ShowLoverWebFortune()
        {
            CreateLoverWebPage("今天的运气", 3);
            try
            {
                var fortune = LovePlusLocalWebPages.DailyFortune(LoverWebDate);
                var blood = LovePlusLocalWebPages.NativeBloodType(persistentSession.StoryMode.Profile.BloodType);
                var panel = loverOriginalWeb.Part("Pts_Blood_Pnl", loverWebBody, new Vector2(0, 8));
                panel.name = "Fortune Panel";
                var parts = new RectTransform[4];
                var ownRank = -1;
                for (var index = 0; index < parts.Length; index++)
                {
                    parts[index] = loverOriginalWeb.Part("Pts_Blood_L", loverWebBody,
                        new Vector2(26, 73 - index * 31));
                    parts[index].name = "Fortune Rank " + index;
                    if (blood.HasValue && fortune.Order[index] == blood.Value) ownRank = index;
                }
                // The original owns all four faces/mouths in one component: its
                // authored positions deliberately stagger alternate rows by 15px.
                var faces = loverOriginalWeb.Part("Pts_Blood_Fa", loverWebBody, new Vector2(-56, 8));
                faces.name = "Fortune Faces";
                loverOriginalWeb.Play(faces, "Pts_Blood_Fa_Tag_00");
                var smallBlood = loverOriginalWeb.Part("Pts_Blood_S", loverWebBody, new Vector2(12, -50));
                smallBlood.name = "Today's Blood Type";
                smallBlood.gameObject.SetActive(false);
                var text = loverOriginalWeb.TextInPane(panel, "Txt_Sentence",
                    ownRank >= 0 ? WebText.Resolve(0x8400, fortune.TextIds[ownRank]) : "尚未填写血型。",
                    uiFont, 12, LoverWebForecastInk, TextAnchor.MiddleCenter);
                // Center the line in the orange band, rather than below the panel.
                var sentencePane = loverOriginalWeb.Pane(panel, "Txt_Sentence");
                sentencePane.anchoredPosition = new Vector2(4, -75);
                sentencePane.sizeDelta = new Vector2(218, 22);
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Truncate;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 10;
                text.resizeTextMaxSize = 12;
                text.gameObject.SetActive(false);
                // Native 6d4398 supplies the NEW flag before the page clears it.
                // 2dbc44 goes straight to the final display on a read page.
                var order = fortune.Order.ToArray();
                var history = new LovePlusLocalWebReadState(persistentSession.ScenarioState);
                if (history.IsNew(3) == true)
                    loverOriginalWeb.StartCoroutine(AnimateLoverFortune(loverOriginalWeb, parts,
                        order, ownRank, blood, faces, smallBlood, text));
                else
                {
                    for (var index = 0; index < parts.Length; index++)
                        loverOriginalWeb.Play(parts[index], "Pts_Blood_L_Tag_" + order[index].ToString("00"));
                    ShowLoverFortuneResult(loverOriginalWeb, ownRank, blood, faces, smallBlood, text);
                }
                UpdateLoverWebRead(3);
            }
            catch (Exception error) { ShowLoverWebUnavailable(error); }
            AddLoverWebReturn("返回", ShowLoverLocalWebTop);
        }

        private IEnumerator AnimateLoverFortune(LovePlusOriginalWebUi view, RectTransform[] parts,
            int[] order, int ownRank, int? blood, RectTransform faces, RectTransform smallBlood, Text description)
        {
            // Original 2dbc44/2dbafc timing is retained: four rolling acts,
            // four-frame stagger, 20-frame lead, authored stop phase and five-frame gaps.
            var elapsed = new float[4];
            var targets = new[] { 23, 35, 0, 12 };
            yield return WaitForLoverFortuneRoll(2);
            for (var index = 0; index < parts.Length; index++)
            {
                view.Play(parts[index], "Pts_Blood_L_Tag_04");
                if (index == parts.Length - 1) break;
                yield return WaitForLoverFortuneRoll(4);
                for (var previous = 0; previous <= index; previous++) elapsed[previous] += 4;
            }
            yield return WaitForLoverFortuneRoll(20);
            for (var index = 0; index < parts.Length; index++) elapsed[index] += 20;
            for (var index = 0; index < parts.Length; index++)
            {
                var wait = (targets[order[index]] - (int)elapsed[index] % 48 + 48) % 48;
                yield return new WaitForSecondsRealtime(wait / 60f);
                for (var remaining = index; remaining < parts.Length; remaining++) elapsed[remaining] += wait;
                view.Play(parts[index], "Pts_Blood_L_Tag_" + order[index].ToString("00"));
                if (index < parts.Length - 1)
                {
                    yield return WaitForLoverFortuneRoll(5);
                    for (var remaining = index + 1; remaining < parts.Length; remaining++) elapsed[remaining] += 5;
                }
            }
            yield return new WaitForSecondsRealtime(15f / 60);
            if (ownRank >= 0)
                PlayUiSoundEffect(ownRank == 0 ? 0x01000502u : ownRank == 3 ? 0x0100032cu : 0x0100034cu);
            ShowLoverFortuneResult(view, ownRank, blood, faces, smallBlood, description);
        }

        private void ShowLoverFortuneResult(LovePlusOriginalWebUi view, int ownRank, int? blood,
            RectTransform faces, RectTransform smallBlood, Text description)
        {
            if (ownRank >= 0 && blood.HasValue)
            {
                var check = view.Part("Pts_Blood_Ch", loverWebBody, new Vector2(88, 73 - ownRank * 31));
                check.name = "Your Blood Type";
                view.Play(check, "Pts_Blood_Ch_Tag_00");
                smallBlood.gameObject.SetActive(true);
                view.Play(smallBlood, "Pts_Blood_S_Tag_" + blood.Value.ToString("00"));
                view.Play(faces, "Pts_Blood_Fa_Tag_" + (ownRank + 1).ToString("00"));
            }
            description.gameObject.SetActive(true);
        }

        private IEnumerator WaitForLoverFortuneRoll(int frames)
        {
            // Native 2dbc44 requests this cue once per countdown tick before the reveal.
            var start = Time.unscaledTimeAsDouble;
            for (var tick = 1; tick <= frames; tick++)
            {
                var target = start + tick / 60.0;
                while (Time.unscaledTimeAsDouble < target) yield return null;
                PlayUiSoundEffect(0x01000349u);
            }
        }
    }
}
