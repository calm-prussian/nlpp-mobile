using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPersistentSession dateTravelDebugOriginal;
        private LovePlusApplicationClockState dateTravelDebugApplicationClock;
        private LovePlusSkipSession dateTravelDebugOriginalSkip;
        private LovePlusPersistentSession dateTravelDebugOriginalSkipReturn;
        private DateTime dateTravelDebugClock;
        private DemoPlayMode dateTravelDebugOriginalMode;
        private string dateTravelDebugGalleryRoot, dateTravelDebugTemporaryRoot;
        private GameObject dateTravelDebugPage, dateTravelDebugExit;
        private bool dateTravelDebugStarting, dateTravelDebugFinishing;
        private int dateTravelDebugGirl = -1, dateTravelDebugPageIndex;
        private string dateTravelDebugGroup;
        private int travelDebugOutfitMode;
        private int travelDebugHairFamilyMode = -1;
        private int travelDebugHairStyleChoice = -1;
        private IReadOnlyList<LovePlusDateTravelDebugCase> dateTravelDebugCases;

        private static readonly string[] TravelDebugOutfitLabels =
        {
            "默认(春·初)", "春装·A", "春装·B", "夏装·A", "夏装·B",
            "秋装·A", "秋装·B", "冬装·A", "冬装·B", "随机"
        };

        private static readonly string[] TravelDebugOutfitShortLabels =
        {
            "春初", "春A", "春B", "夏A", "夏B", "秋A", "秋B", "冬A", "冬B", "随机"
        };

        private static int[] GetDistinctTravelDebugHairStyles(int girl, int family)
        {
            var styles = new List<int>(20);
            var seen = new HashSet<int>();
            var g = Mathf.Clamp(girl, 0, 2);
            var f = Mathf.Clamp(family, 0, 2);
            for (var style = 0; style < 24; style++)
            {
                var selector = LovePlusLoverDateHair.Selector(g, f, style);
                if (selector >= 0 && seen.Add(selector))
                    styles.Add(style);
            }
            return styles.Count > 0 ? styles.ToArray() : new[] { 0 };
        }

        private int EffectiveTravelDebugHairFamilyForUi(int girl)
        {
            if (travelDebugHairFamilyMode >= 0 && travelDebugHairFamilyMode <= 2)
                return travelDebugHairFamilyMode;
            return LovePlusLoverClothingSelection.DefaultHair((uint)Mathf.Clamp(girl, 0, 2));
        }

        private string TravelDebugHairFamilyLabel(bool compact = false)
        {
            var prefix = compact ? "发:" : "发长: ";
            return prefix + (travelDebugHairFamilyMode switch
            {
                0 => "短发",
                1 => "中发",
                2 => "长发",
                3 => "随机",
                _ => "默认"
            });
        }

        private string TravelDebugHairStyleLabel(int girl, bool compact = false)
        {
            var prefix = compact ? "款:" : "发型: ";
            if (travelDebugHairStyleChoice == -1) return prefix + "默认";
            if (travelDebugHairStyleChoice == -2) return prefix + "随机";
            var styles = GetDistinctTravelDebugHairStyles(girl, EffectiveTravelDebugHairFamilyForUi(girl));
            var idx = Mathf.Clamp(travelDebugHairStyleChoice, 0, styles.Length - 1);
            return compact ? $"{prefix}{idx + 1}/{styles.Length}" : $"{prefix}款式 {idx + 1}/{styles.Length}";
        }

        private string TravelDebugOutfitLabel(bool compact = false)
        {
            var mode = Mathf.Clamp(travelDebugOutfitMode, 0, TravelDebugOutfitLabels.Length - 1);
            return compact ? "装:" + TravelDebugOutfitShortLabels[mode] : "服装: " + TravelDebugOutfitLabels[mode];
        }

        private void CycleTravelDebugOutfitMode()
        {
            travelDebugOutfitMode = (travelDebugOutfitMode + 1) % TravelDebugOutfitLabels.Length;
        }

        private void CycleTravelDebugHairFamilyMode(int girl)
        {
            // -1 (默认) -> 0 (短发) -> 1 (中发) -> 2 (长发) -> 3 (随机) -> -1
            travelDebugHairFamilyMode = travelDebugHairFamilyMode >= 3 ? -1 : travelDebugHairFamilyMode + 1;
            if (travelDebugHairStyleChoice >= 0)
            {
                var styles = GetDistinctTravelDebugHairStyles(girl, EffectiveTravelDebugHairFamilyForUi(girl));
                if (travelDebugHairStyleChoice >= styles.Length)
                    travelDebugHairStyleChoice = 0;
            }
        }

        private void CycleTravelDebugHairStyleChoice(int girl)
        {
            // -1 (默认) -> -2 (随机) -> 0 .. N-1 -> -1
            var styles = GetDistinctTravelDebugHairStyles(girl, EffectiveTravelDebugHairFamilyForUi(girl));
            if (travelDebugHairStyleChoice == -1) travelDebugHairStyleChoice = -2;
            else if (travelDebugHairStyleChoice == -2) travelDebugHairStyleChoice = 0;
            else if (travelDebugHairStyleChoice + 1 < styles.Length) travelDebugHairStyleChoice++;
            else travelDebugHairStyleChoice = -1;
        }

        private void RandomizeTravelDebugAppearance(int girl)
        {
            travelDebugOutfitMode = UnityEngine.Random.Range(1, 9);
            travelDebugHairFamilyMode = UnityEngine.Random.Range(0, 3);
            var styles = GetDistinctTravelDebugHairStyles(girl, travelDebugHairFamilyMode);
            travelDebugHairStyleChoice = UnityEngine.Random.Range(0, styles.Length);
        }

        private void ResetTravelDebugAppearance()
        {
            travelDebugOutfitMode = 0;
            travelDebugHairFamilyMode = -1;
            travelDebugHairStyleChoice = -1;
        }

        private bool HasCustomTravelDebugAppearance =>
            travelDebugOutfitMode != 0 || travelDebugHairFamilyMode != -1 || travelDebugHairStyleChoice != -1;

        private void ResolveTravelDebugAppearance(int girl, int defaultMonth, int defaultDay,
            out int month, out int day, out int? previousTrips, out int? hairFamily, out int? hairStyle)
        {
            var mode = travelDebugOutfitMode == 9 ? UnityEngine.Random.Range(1, 9) : travelDebugOutfitMode;
            var variant = 0;
            if (mode <= 0)
            {
                month = defaultMonth;
                day = defaultDay;
            }
            else
            {
                variant = (mode - 1) & 1;
                switch ((mode - 1) / 2)
                {
                    case 0: month = 4; day = 18; break;
                    case 1: month = 7; day = 18; break;
                    case 2: month = 10; day = 17; break;
                    default: month = 1; day = 17; break;
                }
            }

            if (travelDebugHairFamilyMode == -1 && travelDebugHairStyleChoice == -1)
            {
                hairFamily = null;
                hairStyle = null;
                previousTrips = mode <= 0 ? (int?)null : (variant == 1 ? 1 : 2);
                return;
            }

            var resolvedFamily = travelDebugHairFamilyMode == 3
                ? UnityEngine.Random.Range(0, 3)
                : EffectiveTravelDebugHairFamilyForUi(girl);
            var styles = GetDistinctTravelDebugHairStyles(girl, resolvedFamily);
            var resolvedStyle = travelDebugHairStyleChoice == -2
                ? styles[UnityEngine.Random.Range(0, styles.Length)]
                : travelDebugHairStyleChoice < 0
                    ? 0
                    : styles[Mathf.Clamp(travelDebugHairStyleChoice, 0, styles.Length - 1)];
            hairFamily = resolvedFamily;
            hairStyle = resolvedStyle;
            // For Atami (kind==1), previousTrips==0 forces the first-trip event hairstyle fallback;
            // previousTrips==2 preserves variant 0 (2 & 1 == 0) while letting the chosen hairstyle show.
            previousTrips = variant == 1 ? 1 : 2;
        }

        private IReadOnlyList<LovePlusDateTravelDebugCase> DateTravelDebugCases
        {
            get
            {
                if (dateTravelDebugCases != null) return dateTravelDebugCases;
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                string MapName(int map) => LovePlusLoverDateTextScope.TryMapResource(map, out var category, out var index)
                    ? text.Resolve(category, index) : "地点 " + map;
                return dateTravelDebugCases = LovePlusDateTravelDebugCatalog.Build(MapName, i => text.Resolve(0x400, i));
            }
        }

        private void RetireDateTravelDebugPage()
        {
            if (dateTravelDebugPage == null) return;
            dateTravelDebugPage.SetActive(false); Destroy(dateTravelDebugPage); dateTravelDebugPage = null;
        }

        private void ShowDateTravelDebugCategories()
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(ShowDateTravelDebugCategories)) return;
            settingsOverlay?.HideImmediately();
            if (dateTravelDebugGirl < 0) dateTravelDebugGirl = Mathf.Clamp(persistentSession.Progression.LoverMode.GirlId, 0, 2);
            dateTravelDebugGroup = null; dateTravelDebugPageIndex = 0;
            BuildDateTravelDebugPage();
        }

        private void BuildDateTravelDebugPage(string message = null)
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BuildDateTravelDebugPage(message))) return;
            RetireDateTravelDebugPage();
            if (gameDebugHost == LovePlusGameSettingsHost.Title)
            {
                EnsureTitleStoryBackground();
                titleOptionsRoot.SetActive(false);
            }
            else HideLoverHome();
            dateTravelDebugPage = CreateSolidPanel("Date Travel Debug Catalog",
                gameDebugHost == LovePlusGameSettingsHost.Title ? titleRoot.transform : safeAreaRoot,
                gameDebugHost == LovePlusGameSettingsHost.Title ? Color.clear : Paper);
            if (gameDebugHost != LovePlusGameSettingsHost.Title)
                LovePlusUiOverlayLayer.Apply(dateTravelDebugPage, canvas);
            var page = dateTravelDebugPage;
            AddText("Title", page.transform, dateTravelDebugGroup ?? "约会／旅行测试", 16, Ink,
                new Vector2(0, 190), new Vector2(230, 30), TextAnchor.MiddleCenter);
            var names = new[] { "爱花", "凛子", "宁宁" };
            for (var girl = 0; girl < 3; girl++)
            {
                var chosen = girl;
                var button = LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Activity Girl " + girl,
                    names[girl], new Vector2(-76 + girl * 76, 151), new Vector2(68, 25), () =>
                    { if (dateTravelDebugPage != page) return; dateTravelDebugGirl = chosen; BuildDateTravelDebugPage(); }, fontSize: 11);
                button.interactable = girl != dateTravelDebugGirl;
            }
            if (dateTravelDebugGroup == null)
            {
                for (var i = 0; i < LovePlusDateTravelDebugCatalog.Groups.Length; i++)
                {
                    var group = LovePlusDateTravelDebugCatalog.Groups[i];
                    var count = DateTravelDebugCases.Count(r => r.Group == group);
                    var item = LovePlusOptionMenuItem.Create(page.transform, uiFont, "Debug Activity Group " + i,
                        group + "（" + count + "）", new Vector2(0, 119 - i * 36), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            dateTravelDebugGroup = group; dateTravelDebugPageIndex = 0; BuildDateTravelDebugPage();
                        }, width: 280, alignment: TextAnchor.MiddleCenter);
                    // The shared frame has a fixed 44-unit drawing profile.
                    // Scale the whole row instead of truncating its Rect height.
                    item.transform.localScale = new Vector3(.8f, .8f, 1);
                }
            }
            else
            {
                const int pageSize = 5;
                var rows = DateTravelDebugCases.Where(r => r.Group == dateTravelDebugGroup).ToArray();
                var last = Math.Max(0, (rows.Length - 1) / pageSize);
                dateTravelDebugPageIndex = Mathf.Clamp(dateTravelDebugPageIndex, 0, last);
                for (var i = 0; i < pageSize && dateTravelDebugPageIndex * pageSize + i < rows.Length; i++)
                {
                    var entry = rows[dateTravelDebugPageIndex * pageSize + i];
                    var allowed = entry.RequiredGirl < 0 || entry.RequiredGirl == dateTravelDebugGirl;
                    var item = LovePlusOptionMenuItem.Create(page.transform, uiFont, "Debug Activity Case " + entry.Id,
                        entry.Label + (allowed ? "" : "（仅" + names[entry.RequiredGirl] + "）"),
                        new Vector2(0, 103 - i * 43), () =>
                        { if (dateTravelDebugPage == page) StartDateTravelDebugTest(entry); }, alignment: TextAnchor.MiddleCenter);
                    item.interactable = allowed;
                }
                LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Activity Previous", "上一页",
                    new Vector2(-78, -125), new Vector2(67, 25), () =>
                    { if (dateTravelDebugPage != page) return; dateTravelDebugPageIndex--; BuildDateTravelDebugPage(); }, fontSize: 10).interactable = dateTravelDebugPageIndex > 0;
                LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Activity Next", "下一页",
                    new Vector2(78, -125), new Vector2(67, 25), () =>
                    { if (dateTravelDebugPage != page) return; dateTravelDebugPageIndex++; BuildDateTravelDebugPage(); }, fontSize: 10).interactable = dateTravelDebugPageIndex < last;
                AddText("Page", page.transform, $"{dateTravelDebugPageIndex + 1} / {last + 1}", 10, Ink,
                    new Vector2(0, -125), new Vector2(60, 24), TextAnchor.MiddleCenter);
                if (dateTravelDebugGroup == LovePlusDateTravelDebugCatalog.TravelGroup)
                {
                    LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Travel Outfit",
                        TravelDebugOutfitLabel(), new Vector2(-56, -28), new Vector2(108, 24), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            CycleTravelDebugOutfitMode();
                            BuildDateTravelDebugPage();
                        }, fontSize: 9);
                    LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Travel Hair Length",
                        TravelDebugHairFamilyLabel(), new Vector2(56, -28), new Vector2(108, 24), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            CycleTravelDebugHairFamilyMode(dateTravelDebugGirl);
                            BuildDateTravelDebugPage();
                        }, fontSize: 9);
                    LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Travel Hair Style",
                        TravelDebugHairStyleLabel(dateTravelDebugGirl), new Vector2(-56, -57), new Vector2(108, 24), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            CycleTravelDebugHairStyleChoice(dateTravelDebugGirl);
                            BuildDateTravelDebugPage();
                        }, fontSize: 9);
                    LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Travel Randomize",
                        "随机换装＋发型", new Vector2(56, -57), new Vector2(108, 24), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            RandomizeTravelDebugAppearance(dateTravelDebugGirl);
                            BuildDateTravelDebugPage();
                        }, fontSize: 9);
                    LovePlusTexturedButton.Create(page.transform, uiFont, "Debug Travel Reset Appearance",
                        "恢复默认装扮", new Vector2(0, -86), new Vector2(116, 22), () =>
                        {
                            if (dateTravelDebugPage != page) return;
                            ResetTravelDebugAppearance();
                            BuildDateTravelDebugPage();
                        }, fontSize: 9).interactable = HasCustomTravelDebugAppearance;
                }
            }
            AddText("Scope", page.transform, message ?? "临时测试副本：不保存到正式存档\n选择初始条件后，实际原脚本决定后续分支。", 10, Ink,
                new Vector2(0, -166), new Vector2(228, 42), TextAnchor.MiddleCenter);
            var back = LovePlusTexturedButton.CreateArced(page.transform, uiFont, "Debug Activity Back", "返回",
                Vector2.zero, true, () => BackFromDateTravelDebugPage(page));
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            page.transform.SetAsLastSibling();
        }

        private void BackFromDateTravelDebugPage(GameObject page)
        {
            if (dateTravelDebugPage != page) return;
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BackFromDateTravelDebugPage(page))) return;
            if (dateTravelDebugGroup != null) { dateTravelDebugGroup = null; BuildDateTravelDebugPage(); }
            else { RetireDateTravelDebugPage(); ReturnToGameDebugMenu(); }
        }

        private DateTime DateTravelDebugInitialClock(LovePlusDateTravelDebugCase entry)
        {
            var clock = new DateTime(2026, entry.Month, entry.Day, entry.Hour, 0, 0);
            if (entry.Special == "玩家生日")
            {
                var profile = persistentSession.StoryMode?.Profile ??
                    new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 5, 19);
                clock = new DateTime(2026, profile.BirthMonth,
                    Math.Min(profile.BirthDay, DateTime.DaysInMonth(2026, profile.BirthMonth)), 18, 37, 0);
            }
            if (entry.Special == "女友生日")
            {
                var day = LovePlusTitleNativeDocument.Load().Date(2026, dateTravelDebugGirl).days.Single();
                clock = new DateTime(2026, day / 100, day % 100, 18, 37, 0);
            }
            if (entry.Special == "交往周年") clock = new DateTime(2026, 10, 30, 18, 37, 0);
            if (entry.Special == "情人节") clock = new DateTime(2026, 2, 14, 8, 30, 0);
            if (entry.Special == "白色情人节") clock = new DateTime(2026, 3, 14, 8, 30, 0);
            if (entry.Special == "圣诞节") clock = new DateTime(2026, 12, 24, 21, 30, 0);
            if (entry.Special == "新年初诣") clock = new DateTime(2026, 1, 1, 10, 0, 0);
            if (entry.Special == "烟花大会")
            {
                var profile = persistentSession.StoryMode?.Profile ??
                    new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 5, 19);
                var calendar = new LovePlusLoverCalendar(profile, null, dateTravelDebugGirl);
                clock = Enumerable.Range(1, 31).Select(day => new DateTime(2026, 8, day, 18, 0, 0))
                    .Single(date => calendar.TryIsDay(date, 91, out var matches) && matches);
            }
            return clock;
        }

        private void StartDateTravelDebugTest(LovePlusDateTravelDebugCase entry)
        {
            if (dateTravelDebugOriginal != null) return;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("原剧情资源尚未就绪。");
                int? travelTripsOverride = null, hairFamilyOverride = null, hairStyleOverride = null;
                DateTime clock;
                if (entry.TravelKind != 0)
                {
                    ResolveTravelDebugAppearance(dateTravelDebugGirl, entry.Month, entry.Day,
                        out var travelMonth, out var travelDay,
                        out travelTripsOverride, out hairFamilyOverride, out hairStyleOverride);
                    clock = new DateTime(2026, travelMonth, travelDay, entry.Hour, 0, 0);
                }
                else
                {
                    clock = DateTravelDebugInitialClock(entry);
                }
                dateTravelDebugTemporaryRoot = Path.Combine(Application.temporaryCachePath, "LovePlusDateTravelDebug", Guid.NewGuid().ToString("N"));
                var test = persistentSession.CreateDateTravelDebugCopy(
                    new LovePlusJsonSaveStore(Path.Combine(dateTravelDebugTemporaryRoot, "saves")),
                    entry, dateTravelDebugGirl, clock, storyModeContent,
                    allowWithoutActiveLover: gameDebugHost == LovePlusGameSettingsHost.Title,
                    travelPreviousTripsOverride: travelTripsOverride,
                    hairFamilyOverride: hairFamilyOverride,
                    hairStyleOverride: hairStyleOverride);
                dateTravelDebugOriginal = persistentSession;
                dateTravelDebugOriginalMode = activePlayMode;
                dateTravelDebugApplicationClock = applicationClock.Copy();
                dateTravelDebugOriginalSkip = skipSession;
                dateTravelDebugOriginalSkipReturn = skipReturnSession;
                dateTravelDebugGalleryRoot = gallerySaveRoot;
                dateTravelDebugClock = clock;
                persistentSession = test;
                skipSession = null; skipReturnSession = null;
                gallerySaveRoot = Path.Combine(dateTravelDebugTemporaryRoot, "gallery");
                Directory.CreateDirectory(gallerySaveRoot);
                RecreateStoryModeSession();
                activeOpeningProfile = test.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                RetireDateTravelDebugPage();
                dateTravelDebugStarting = true;
                if (entry.TravelKind != 0)
                {
                    StartLoverTravel();
                    if (loverTravelSession == null) throw new InvalidOperationException("旅行测试初始化未完成。");
                    StartTravelEvent();
                }
                else if (entry.Calling) StartCallingDate(clock);
                else if (entry.HomeEvent)
                {
                    StartDateTravelDebugSpecial(entry);
                }
                else BeginRealtimeLoverDate(clock);
                dateTravelDebugStarting = false;
                Debug.Log("LOVEPLUS_DATE_TRAVEL_DEBUG_START: " + entry.Id + " girl=" + dateTravelDebugGirl + " clock=" + clock.ToString("O"));
            }
            catch (Exception error)
            {
                dateTravelDebugStarting = false;
                Debug.LogWarning("LOVEPLUS_DATE_TRAVEL_DEBUG_FAILED: " + error);
                if (!FinishDateTravelDebugTest(error.Message)) BuildDateTravelDebugPage("测试无法开始：" + error.Message);
            }
        }

        private void StartDateTravelDebugSpecial(LovePlusDateTravelDebugCase entry)
        {
            // Special fixtures use the production Home/refine and scheduled
            // resolver. Never run a raw script without its actual event owner.
            if (entry.Special == "情人节" || entry.Special == "白色情人节" ||
                entry.Special == "新年初诣" || entry.Special == "烟花大会")
            {
                loverPlanningSession = PrepareLoverSchedulePlanningSessionSync();
                var slot = LovePlusLoverScheduleDirectory.SlotAt(dateTravelDebugClock);
                var selected = loverPlanningSession?.Candidates[slot].SingleOrDefault();
                if (selected?.Category != 29 || (selected.Event?.Token ?? 0) == 0)
                    throw new InvalidOperationException("原日历没有生成本次节日的固定日程。");
                if (!loverPlanningSession.TryCommit(Enumerable.Range(0, 4).Select(i =>
                    LovePlusLoverOutingMap.Cost(loverPlanningSession.Selection(i))).ToArray(),
                    Enumerable.Range(0, 4).Select(i => LovePlusLoverOutingMap.Cost(
                        storyModeSession.LoverCurrentDay.Plan.Record(i).Action)).ToArray(), out _))
                    throw new InvalidOperationException("测试副本的节日日程无法确认。");
                StopLoverScheduleUi();
                DispatchLoverDueAction();
            }
            else ShowLoverHome();
            // The script host loads asynchronously. Its real event owner is
            // established before scenarioSessionActive becomes true.
            if (!storyModeSession.IsExecutingLoverHomeInterrupt && !storyModeSession.IsExecutingLoverAction)
                throw new NotSupportedException("当前初始条件未选出该特殊事件。");
            Debug.Log("LOVEPLUS_DATE_TRAVEL_DEBUG_SPECIAL: " + entry.Special + " token=" +
                storyModeSession.CurrentExecutingEvent.Token.ToString("x16"));
        }

        private bool FinishDateTravelDebugTest(string error = null)
        {
            if (FinishDateBenchmarkIfActive(error)) return true;
            if (dateTravelDebugOriginal == null || dateTravelDebugFinishing) return false;
            dateTravelDebugFinishing = true;
            var original = dateTravelDebugOriginal;
            try
            {
                if (dateTravelDebugExit != null) { dateTravelDebugExit.SetActive(false); Destroy(dateTravelDebugExit); dateTravelDebugExit = null; }
                StopOriginalScenario();
                StopLoverTravel();
            }
            finally
            {
                persistentSession = original;
                skipSession = dateTravelDebugOriginalSkip;
                skipReturnSession = dateTravelDebugOriginalSkipReturn;
                dateTravelDebugOriginalSkip = null; dateTravelDebugOriginalSkipReturn = null;
                activePlayMode = dateTravelDebugOriginalMode;
                applicationClock.Publish(dateTravelDebugApplicationClock);
                gallerySaveRoot = dateTravelDebugGalleryRoot;
                dateTravelDebugOriginal = null;
                dateTravelDebugStarting = dateTravelDebugFinishing = false;
                RecreateStoryModeSession();
                activeOpeningProfile = original.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
            }
            characterRoot.SetActive(false); dialogueRoot.SetActive(false); fullBleedBackdrop.SetActive(true);
            try
            {
                if (!string.IsNullOrEmpty(dateTravelDebugTemporaryRoot) && Directory.Exists(dateTravelDebugTemporaryRoot))
                    Directory.Delete(dateTravelDebugTemporaryRoot, true);
            }
            catch (IOException cleanupError) { Debug.LogWarning("LOVEPLUS_DATE_TRAVEL_DEBUG_CACHE: " + cleanupError.Message); }
            dateTravelDebugTemporaryRoot = null;
            BuildDateTravelDebugPage(error == null ? "测试已结束，正式存档保持原样。" : "测试已结束：" + error);
            return true;
        }
    }
}
