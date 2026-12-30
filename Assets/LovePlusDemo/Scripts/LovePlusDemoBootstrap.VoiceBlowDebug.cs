using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        internal enum VoiceBlowDebugSceneKind
        {
            Photo3DBlowAndVoice = 0,
            TravelSteamTripleBlow = 1,
            OrdinaryDreamBlow = 2,
            OrdinaryDreamSpeech = 3,
            LplusRealtimeVoice = 4,
            ScriptCallHeroine922 = 5,
            ScriptApology925 = 6,
            ScriptConfession925 = 7,
        }

        internal readonly struct VoiceBlowDebugEntry
        {
            public readonly string Id;
            public readonly string Label;
            public readonly VoiceBlowDebugSceneKind Kind;
            public readonly bool NeedsBlowMeter;

            public VoiceBlowDebugEntry(string id, string label, VoiceBlowDebugSceneKind kind, bool needsBlowMeter)
            {
                Id = id;
                Label = label;
                Kind = kind;
                NeedsBlowMeter = needsBlowMeter;
            }
        }

        internal static readonly VoiceBlowDebugEntry[] VoiceBlowDebugEntries =
        {
            new VoiceBlowDebugEntry("photo-3d", "1. 3D拍照：吹风＋29词语音＋喊「哇」", VoiceBlowDebugSceneKind.Photo3DBlowAndVoice, true),
            new VoiceBlowDebugEntry("travel-steam", "2. 旅行梦境：温泉三连吹雾（吹气×3）", VoiceBlowDebugSceneKind.TravelSteamTripleBlow, true),
            new VoiceBlowDebugEntry("dream-blow", "3. 普通梦境：梦境吹气互动", VoiceBlowDebugSceneKind.OrdinaryDreamBlow, true),
            new VoiceBlowDebugEntry("dream-speech", "4. 普通梦境：77词中日语音问答", VoiceBlowDebugSceneKind.OrdinaryDreamSpeech, false),
            new VoiceBlowDebugEntry("lplus-voice", "5. L+实时房间：面对面自由语音对话", VoiceBlowDebugSceneKind.LplusRealtimeVoice, false),
            new VoiceBlowDebugEntry("script-922", "6. 剧本语音：上学偶遇呼唤她 (922)", VoiceBlowDebugSceneKind.ScriptCallHeroine922, false),
            new VoiceBlowDebugEntry("script-925-apology", "7. 剧本语音：重开惩罚语音道歉 (925)", VoiceBlowDebugSceneKind.ScriptApology925, false),
            new VoiceBlowDebugEntry("script-925-love", "8. 剧本语音：大声说「我最喜欢你」(925)", VoiceBlowDebugSceneKind.ScriptConfession925, false),
        };

        private static readonly ulong[] VoiceBlowPhotoRoutes =
        {
            0x1403841b65000000UL,
            0x0b03841b65000000UL,
            0x0103841b65000000UL,
        };

        private static readonly ulong[] VoiceBlowCall922Routes =
        {
            0x14039a0000040000UL,
            0x0b039a0000040000UL,
            0x01039a0000040000UL,
        };

        private static readonly ulong[] VoiceBlowRecovery925BaseRoutes =
        {
            0x14039d0000010000UL,
            0x0b039d0000010000UL,
            0x01039d0000010000UL,
        };

        private static readonly string[] VoiceBlowDreamSpeechEntryIds =
        {
            "dream:0:0",
            "dream:1:0",
            "dream:2:4",
        };

        private GameObject voiceBlowDebugPage;
        private GameObject voiceBlowDebugHud;
        private LovePlusMicrophoneService.Lease voiceBlowPageMeterLease;
        private LovePlusMicrophoneService.Lease voiceBlowHudMeterLease;
        private LovePlusPersistentSession voiceBlowDebugOriginal;
        private LovePlusApplicationClockState voiceBlowDebugApplicationClock;
        private LovePlusSkipSession voiceBlowDebugOriginalSkip;
        private LovePlusPersistentSession voiceBlowDebugOriginalSkipReturn;
        private DemoPlayMode voiceBlowDebugOriginalMode;
        private string voiceBlowDebugGalleryRoot;
        private string voiceBlowDebugTemporaryRoot;
        private int voiceBlowDebugGirl = -1;
        private bool voiceBlowDebugStarting;
        private bool voiceBlowDebugFinishing;

        internal bool IsVoiceBlowDebugActive => voiceBlowDebugOriginal != null;
        internal bool IsVoiceBlowDebugPageVisible => voiceBlowDebugPage != null && voiceBlowDebugPage.activeInHierarchy;

        private void RetireVoiceBlowDebugPage()
        {
            voiceBlowPageMeterLease?.Dispose();
            voiceBlowPageMeterLease = null;
            if (voiceBlowDebugPage == null) return;
            voiceBlowDebugPage.SetActive(false);
            Destroy(voiceBlowDebugPage);
            voiceBlowDebugPage = null;
        }

        private void RetireVoiceBlowDebugHud()
        {
            voiceBlowHudMeterLease?.Dispose();
            voiceBlowHudMeterLease = null;
            if (voiceBlowDebugHud == null) return;
            voiceBlowDebugHud.SetActive(false);
            Destroy(voiceBlowDebugHud);
            voiceBlowDebugHud = null;
        }

        internal void ShowVoiceBlowDebugMenu()
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(ShowVoiceBlowDebugMenu)) return;
            settingsOverlay?.HideImmediately();
            if (voiceBlowDebugGirl < 0)
            {
                var currentGirl = persistentSession?.Progression?.LoverMode?.IsActive == true
                    ? persistentSession.Progression.LoverMode.GirlId
                    : 0;
                voiceBlowDebugGirl = Mathf.Clamp(currentGirl, 0, 2);
            }
            BuildVoiceBlowDebugPage();
        }

        private void BuildVoiceBlowDebugPage(string message = null)
        {
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BuildVoiceBlowDebugPage(message))) return;
            RetireVoiceBlowDebugPage();
            if (gameDebugHost == LovePlusGameSettingsHost.Title)
            {
                EnsureTitleStoryBackground();
                titleOptionsRoot.SetActive(false);
            }
            else
            {
                HideLoverHome();
            }

            var page = voiceBlowDebugPage = CreateSolidPanel("Voice Blow Debug Page",
                gameDebugHost == LovePlusGameSettingsHost.Title ? titleRoot.transform : safeAreaRoot,
                gameDebugHost == LovePlusGameSettingsHost.Title ? Color.clear : Paper);
            if (gameDebugHost != LovePlusGameSettingsHost.Title)
                LovePlusUiOverlayLayer.Apply(page, canvas);

            AddText("Title", page.transform, "语音／吹气场景测试", 15, Ink,
                new Vector2(0f, 192f), new Vector2(230f, 24f), TextAnchor.MiddleCenter);

            var statusText = AddText("Live Mic Status", page.transform, string.Empty, 9,
                new Color32(28, 108, 104, 255), new Vector2(0f, 171f), new Vector2(232f, 18f), TextAnchor.MiddleCenter);

            var mic = EnsureMicrophoneService();
            mic.Asr.InvalidateModelDiscovery();
            mic.Asr.RequestAsyncLoad();
            if (gameSettings != null && gameSettings.EnableMicrophoneBlow)
                voiceBlowPageMeterLease = mic.AcquireLease("voice-blow-debug-page", needBlow: true, needSpeech: false);

            var updater = page.AddComponent<VoiceBlowTelemetryUpdater>();
            updater.RefreshAction = () =>
            {
                if (statusText == null) return;
                statusText.text = FormatVoiceBlowMenuStatus(mic, gameSettings);
            };
            statusText.text = FormatVoiceBlowMenuStatus(mic, gameSettings);

            var names = new[] { "爱花", "凛子", "宁宁" };
            for (var girl = 0; girl < 3; girl++)
            {
                var chosen = girl;
                var btn = LovePlusTexturedButton.Create(page.transform, uiFont, "Voice Blow Girl " + girl,
                    names[girl], new Vector2(-84f + girl * 51f, 149f), new Vector2(48f, 21f), () =>
                    {
                        if (voiceBlowDebugPage != page) return;
                        voiceBlowDebugGirl = chosen;
                        BuildVoiceBlowDebugPage();
                    }, fontSize: 10);
                btn.interactable = girl != voiceBlowDebugGirl;
            }

            LovePlusTexturedButton.Create(page.transform, uiFont, "Voice Blow Open Settings",
                "语音设置", new Vector2(76f, 149f), new Vector2(60f, 21f), () =>
                {
                    if (voiceBlowDebugPage != page || settingsOverlay == null) return;
                    RetireVoiceBlowDebugPage();
                    settingsOverlay.ShowVoiceMicStandalone(gameDebugHost, () => BuildVoiceBlowDebugPage());
                }, fontSize: 9);

            const float startY = 119f;
            const float step = 25.2f;
            for (var i = 0; i < VoiceBlowDebugEntries.Length; i++)
            {
                var entry = VoiceBlowDebugEntries[i];
                var item = LovePlusOptionMenuItem.Create(page.transform, uiFont, "Voice Blow Case " + entry.Id,
                    entry.Label, new Vector2(0f, startY - i * step), () =>
                    {
                        if (voiceBlowDebugPage == page)
                            StartVoiceBlowDebugTest(entry);
                    }, width: 218f, alignment: TextAnchor.MiddleCenter, height: 22.5f);
                item.Label.resizeTextForBestFit = true;
                item.Label.resizeTextMinSize = 8;
                item.Label.resizeTextMaxSize = 11;
            }

            var scopeHint = message ??
                "独立临时副本测试，不修改正式存档。\n" +
                "进入场景后顶部实时显示吹气音量、识别文本与推荐试说词；\n" +
                "可随时点击右上角「退出测试」返回本列表。";
            var footer = AddText("Scope", page.transform, scopeHint, 8, Ink,
                new Vector2(0f, -112f), new Vector2(230f, 52f), TextAnchor.MiddleCenter);
            footer.lineSpacing = 1.1f;

            var back = LovePlusTexturedButton.CreateArced(page.transform, uiFont, "Voice Blow Debug Back", "返回",
                Vector2.zero, true, () => BackFromVoiceBlowDebugPage(page));
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = backRect.pivot = Vector2.zero;
            page.transform.SetAsLastSibling();
        }

        private static string FormatVoiceBlowMenuStatus(LovePlusMicrophoneService mic, LovePlusGameSettingsState settings)
        {
            var blowOn = settings == null || settings.EnableMicrophoneBlow;
            var voiceOn = settings == null || settings.EnableVoiceRecognition;
            var sens = settings?.MicrophoneSensitivity ?? LovePlusGameSettingsState.DefaultMicrophoneSensitivity;
            var vol = mic != null && blowOn ? mic.Processor.ReadVolume3() : 0;
            var hasMicDevice = LovePlusMicrophoneService.HasCachedSystemMicrophone();
            var blowPart = !blowOn
                ? "吹气:已关"
                : !hasMicDevice
                    ? "吹气:无麦克风"
                    : $"实时吹气:{vol:00}(敏{sens}·阈值20)";

            string voicePart;
            var discoveredPath = mic?.Asr.PeekDiscoveredModelPath() ?? string.Empty;
            if (!voiceOn)
            {
                voicePart = "语音:已关";
            }
            else if (mic != null && mic.Asr.IsLoading)
            {
                voicePart = "语音:加载中…";
            }
            else if (mic != null && (mic.Asr.IsReady || !string.IsNullOrEmpty(discoveredPath)))
            {
                var modelName = Path.GetFileNameWithoutExtension(
                    !string.IsNullOrEmpty(mic.Asr.ActiveModelPath) ? mic.Asr.ActiveModelPath : discoveredPath);
                if (modelName.StartsWith("ggml-", StringComparison.OrdinalIgnoreCase))
                    modelName = modelName.Substring(5);
                voicePart = $"语音:就绪({modelName})";
            }
            else
            {
                voicePart = "语音:未导入.bin模型";
            }

            return $"{blowPart} | {voicePart}";
        }

        internal void BackFromVoiceBlowDebugPage(GameObject page)
        {
            if (voiceBlowDebugPage != page) return;
            if (gameDebugHost == LovePlusGameSettingsHost.Title &&
                TryTitleSettingsTransition(() => BackFromVoiceBlowDebugPage(page))) return;
            RetireVoiceBlowDebugPage();
            ReturnToGameDebugMenu();
        }

        private static string ResolveVoiceBlowSceneHint(VoiceBlowDebugSceneKind kind, int girl)
        {
            switch (kind)
            {
                case VoiceBlowDebugSceneKind.Photo3DBlowAndVoice:
                    return "持续吹气≥1.5秒吹风 | 试说: 看这边 / 笑一个 / 茄子 / 拍照 / 哇!";
                case VoiceBlowDebugSceneKind.TravelSteamTripleBlow:
                    return "水雾出现后：对麦克风连续吹气 3 次（每次音量≥20）吹散水雾";
                case VoiceBlowDebugSceneKind.OrdinaryDreamBlow:
                    return girl == 1
                        ? "原版凛子普通梦境无吹气，已载入日光梦境：等待时吹气（音量≥20）"
                        : "梦境停顿等待互动时：对麦克风吹气（音量≥20，或点吹气按钮）";
                case VoiceBlowDebugSceneKind.OrdinaryDreamSpeech:
                    return girl switch
                    {
                        0 => "出现提问时试说: 「好的 / 嗯 / 是的 / はい」",
                        1 => "出现提问时试说: 「凛子 / 小凛子 / リンコ」",
                        _ => "出现提问时试说: 「不要 / 不行 / 不是 / いいえ」",
                    };
                case VoiceBlowDebugSceneKind.LplusRealtimeVoice:
                    return girl switch
                    {
                        0 => "先喊「爱花/高岭/喂」叫她过来，再读底部飘出的白色气泡",
                        1 => "先喊「凛子/喂」叫她过来，再读底部飘出的白色气泡",
                        _ => "先喊「宁宁/喂」叫她过来，再读底部飘出的白色气泡",
                    };
                case VoiceBlowDebugSceneKind.ScriptCallHeroine922:
                    return girl switch
                    {
                        0 => "出现选项时试喊: 「爱花 / 高岭同学 / 小爱花 / マナカ / 高嶺さん」",
                        1 => "出现选项时试喊: 「凛子 / 小早川 / 小凛 / リンコ / 小早川さん」",
                        _ => "出现选项时试喊: 「宁宁 / 宁宁姐 / 姊崎学姐 / ネネさん / 姉ヶ崎さん」",
                    };
                case VoiceBlowDebugSceneKind.ScriptApology925:
                    return "出现选项时试说: 「对不起 / 抱歉 / 非常抱歉 / ごめんなさい」";
                case VoiceBlowDebugSceneKind.ScriptConfession925:
                    return "大声表白(共2轮): 「我最喜欢你 / 最喜欢你了 / 我爱你 / 大好き」";
                default:
                    return string.Empty;
            }
        }

        private void StartVoiceBlowDebugTest(VoiceBlowDebugEntry entry)
        {
            if (voiceBlowDebugStarting || voiceBlowDebugOriginal != null) return;
            voiceBlowDebugStarting = true;
            try
            {
                if (!EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("原剧情资源尚未就绪，请先挂载资源包后重试。");

                var girl = Mathf.Clamp(voiceBlowDebugGirl, 0, 2);
                var clock = entry.Kind == VoiceBlowDebugSceneKind.LplusRealtimeVoice
                    ? new DateTime(2026, 5, 10, 16, 0, 0)
                    : new DateTime(2026, 5, 10, 10, 0, 0);

                voiceBlowDebugTemporaryRoot = Path.Combine(
                    Application.temporaryCachePath, "LovePlusVoiceBlowDebug", Guid.NewGuid().ToString("N"));
                var isTravelDream = entry.Kind == VoiceBlowDebugSceneKind.TravelSteamTripleBlow ||
                    (entry.Kind == VoiceBlowDebugSceneKind.OrdinaryDreamBlow && girl == 1);

                var fixtureCase = new LovePlusDateTravelDebugCase
                {
                    Id = "voice-blow-debug-" + entry.Id,
                    Group = isTravelDream ? LovePlusDateTravelDebugCatalog.TravelGroup : LovePlusDateTravelDebugCatalog.Groups[5],
                    Label = entry.Label,
                    TravelKind = isTravelDream ? 2 : 0,
                    HomeEvent = !isTravelDream,
                    Month = clock.Month,
                    Day = clock.Day,
                    Hour = clock.Hour,
                };

                var test = persistentSession.CreateDateTravelDebugCopy(
                    new LovePlusJsonSaveStore(Path.Combine(voiceBlowDebugTemporaryRoot, "saves")),
                    fixtureCase, girl, clock, storyModeContent,
                    allowWithoutActiveLover: true);

                voiceBlowDebugOriginal = persistentSession;
                voiceBlowDebugOriginalMode = activePlayMode;
                voiceBlowDebugApplicationClock = applicationClock.Copy();
                voiceBlowDebugOriginalSkip = skipSession;
                voiceBlowDebugOriginalSkipReturn = skipReturnSession;
                voiceBlowDebugGalleryRoot = gallerySaveRoot;

                persistentSession = test;
                skipSession = null;
                skipReturnSession = null;
                gallerySaveRoot = Path.Combine(voiceBlowDebugTemporaryRoot, "gallery");
                Directory.CreateDirectory(gallerySaveRoot);
                RecreateStoryModeSession();
                activeOpeningProfile = test.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                EnsureMicrophoneService().Asr.ClearLastTranscriptSummary();

                RetireVoiceBlowDebugPage();
                SetPrimaryPanelsInactive();
                titlePresentation?.Hide();

                switch (entry.Kind)
                {
                    case VoiceBlowDebugSceneKind.Photo3DBlowAndVoice:
                        LaunchVoiceBlowScheduledPhotography(test, girl, clock);
                        break;

                    case VoiceBlowDebugSceneKind.TravelSteamTripleBlow:
                        LaunchVoiceBlowTravelDream(test, girl, clock, 0x00009b006e000000UL, entry.Label);
                        break;

                    case VoiceBlowDebugSceneKind.OrdinaryDreamBlow:
                        if (girl == 1)
                            LaunchVoiceBlowTravelDream(test, girl, clock, 0x00009b0064000000UL, "日光旅行梦境・吹气");
                        else
                            LaunchVoiceBlowDreamGallery(girl == 0 ? "dream:0:3" : "dream:2:5");
                        break;

                    case VoiceBlowDebugSceneKind.OrdinaryDreamSpeech:
                        LaunchVoiceBlowDreamGallery(VoiceBlowDreamSpeechEntryIds[girl]);
                        break;

                    case VoiceBlowDebugSceneKind.LplusRealtimeVoice:
                        StartLplusHome();
                        break;

                    case VoiceBlowDebugSceneKind.ScriptCallHeroine922:
                        LaunchVoiceBlowDirectScript(VoiceBlowCall922Routes[girl], girl);
                        break;

                    case VoiceBlowDebugSceneKind.ScriptApology925:
                        LaunchVoiceBlowDirectScript(VoiceBlowRecovery925BaseRoutes[girl] | 4UL, girl);
                        break;

                    case VoiceBlowDebugSceneKind.ScriptConfession925:
                        LaunchVoiceBlowDirectScript(VoiceBlowRecovery925BaseRoutes[girl] | 5UL, girl);
                        break;
                }

                BuildVoiceBlowDebugHud(ResolveVoiceBlowSceneHint(entry.Kind, girl), entry.NeedsBlowMeter);
                Debug.Log($"LOVEPLUS_VOICE_BLOW_DEBUG_START: id={entry.Id}, girl={girl}");
            }
            catch (Exception error)
            {
                Debug.LogWarning("LOVEPLUS_VOICE_BLOW_DEBUG_FAILED: " + error);
                if (!FinishVoiceBlowDebugTest(error.Message))
                    BuildVoiceBlowDebugPage("测试无法开始：" + error.Message);
            }
            finally
            {
                voiceBlowDebugStarting = false;
            }
        }

        private void LaunchVoiceBlowScheduledPhotography(LovePlusPersistentSession test, int girl, DateTime clock)
        {
            var route = VoiceBlowPhotoRoutes[girl];
            LovePlusFriendTimeFlags.SetClockFrozen(test.ScenarioState, false);
            var planner = new LovePlusLoverSchedulePlanningSession(test.Progression, test.ScenarioState,
                storyModeSession.LoverCurrentDay, (_, __) => new IReadOnlyList<LovePlusLoverScheduleCandidate>[]
                {
                    new[] { new LovePlusLoverScheduleCandidate(12) },
                    new[] { new LovePlusLoverScheduleCandidate(0) },
                    new[] { new LovePlusLoverScheduleCandidate(0) },
                    new[] { new LovePlusLoverScheduleCandidate(0) },
                });
            if (!planner.TryCommit(null, null, out _) ||
                !storyModeSession.TryBeginDueLoverAction(clock,
                    (_, __, ___, time) => new LovePlusLoverScheduleEvent(3, 1, route, time),
                    out var selected, out _) || selected == null)
                throw new InvalidOperationException("无法准备 3D 拍照测试场景。");
            StartScheduledStoryEvent(selected);
        }

        private void LaunchVoiceBlowTravelDream(LovePlusPersistentSession test, int girl, DateTime departureClock,
            ulong tokenLow, string label)
        {
            var dreamClock = departureClock.Date.AddHours(21);
            var token = TravelDreamGirlPrefixes[girl] | tokenLow;
            var session = LovePlusLoverTravelSession.CreateDebugDirectScript(
                test.ScenarioState, test.Progression, test.StoryMode,
                departureClock, dreamClock, token,
                LovePlusFriendConditionDatabase.LoadFromResources());
            loverTravelSession = session;
            loverTravelToken = token;
            loverTravelScriptClock = dreamClock;

            var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
            var scene = new LovePlusDemoSceneDefinition(
                "voice-blow-travel-dream", "voice-blow-travel-dream", route.Entry.sceneId,
                route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz",
                label, "旅行",
                presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                visibleInSceneSelect: false, openingCharacter: -1);
            StartScene(scene, DemoPlayMode.LoverTravel, 0, "voice-blow-travel-dream", route);
        }

        private void LaunchVoiceBlowDreamGallery(string dreamEntryId)
        {
            var catalog = dreamGalleryCatalog ?? (dreamGalleryCatalog = LovePlusDreamGalleryCatalog.LoadResource());
            var entry = catalog.RequireEntry(dreamEntryId);
            if (!LovePlusDreamGalleryPlayback.Supports(entry))
                throw new InvalidOperationException("该梦境资源不可用：" + dreamEntryId);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
            StopOriginalScenario();
            SetPrimaryPanelsInactive();
            characterRoot.SetActive(false);
            fullBleedBackdrop.SetActive(false);
            backgroundPresentation.SetBackgroundVisible(false);
            var root = CreateRectObject("Dream Gallery Debug Playback", canvas.transform);
            Stretch((RectTransform)root.transform);
            dreamGalleryPlayback = root.AddComponent<LovePlusDreamGalleryPlayback>();
            dreamGalleryPlayback.BindMicrophoneService(EnsureMicrophoneService());
            dreamGalleryPlayback.Play(
                entry, loaded, uiFont, audioPresentation.Document,
                scenarioPresentation.VoiceResolver, gameSettings,
                null,
                failure => FinishVoiceBlowDebugTest(failure),
                callingProfile: ReadGalleryPlayerProfile());
        }

        private void LaunchVoiceBlowDirectScript(ulong token, int girl)
        {
            var selector = (int)(token & 0xffffUL);
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token);
            LovePlusScenarioPlayerLoader.PrepareStaticDependencies(loaded, scriptBankScan, scriptBankCatalog, selector);
            selectedScriptBankEntry = loaded.Entry;
            selectedScriptBankLoaded = loaded;
            scriptBankObjectIndex = loaded.ScenarioObject.index;
            scriptBankEntrySelector = selector;
            StartScriptBankReplay(loaded, galleryEntry: null);
            fashionPresentation.ResetAllCharacters();
            ConfigureOpeningCharacter(girl);
        }

        private void BuildVoiceBlowDebugHud(string hint, bool keepBlowMeterLease)
        {
            RetireVoiceBlowDebugHud();
            var host = voiceBlowDebugHud = CreateRectObject("Voice Blow Debug HUD", safeAreaRoot);
            Stretch((RectTransform)host.transform);
            var layer = host.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = 30000;
            host.AddComponent<GraphicRaycaster>();

            var mic = EnsureMicrophoneService();
            if (keepBlowMeterLease && gameSettings != null && gameSettings.EnableMicrophoneBlow)
                voiceBlowHudMeterLease = mic.AcquireLease("voice-blow-debug-hud", needBlow: true, needSpeech: false);

            var pill = CreateRectObject("Voice Blow Telemetry Pill", host.transform);
            var pillRect = (RectTransform)pill.transform;
            pillRect.anchorMin = pillRect.anchorMax = pillRect.pivot = new Vector2(0f, 1f);
            pillRect.anchoredPosition = new Vector2(4f, -32f);
            pillRect.sizeDelta = new Vector2(172f, 34f);
            var pillBg = pill.AddComponent<Image>();
            pillBg.color = new Color32(18, 28, 34, 184);
            pillBg.raycastTarget = false;

            var telemetryLine = AddText("Telemetry", pill.transform, string.Empty, 8,
                new Color32(174, 244, 238, 255), new Vector2(0f, 8f), new Vector2(166f, 14f), TextAnchor.MiddleLeft);
            telemetryLine.raycastTarget = false;

            var hintLine = AddText("Hint", pill.transform, hint ?? string.Empty, 8,
                new Color32(255, 244, 214, 255), new Vector2(0f, -7f), new Vector2(166f, 16f), TextAnchor.MiddleLeft);
            hintLine.raycastTarget = false;
            hintLine.resizeTextForBestFit = true;
            hintLine.resizeTextMinSize = 7;
            hintLine.resizeTextMaxSize = 8;

            var peakHold = 0;
            var peakHoldUntil = 0f;
            var updater = pill.AddComponent<VoiceBlowTelemetryUpdater>();
            updater.RefreshAction = () =>
            {
                if (telemetryLine == null || mic == null) return;
                var vol3 = mic.Processor.ReadVolume3();
                var vol10 = mic.Processor.ReadVolume10();
                var cur = Mathf.Max(vol3, vol10);
                if (cur >= peakHold || Time.unscaledTime >= peakHoldUntil)
                {
                    peakHold = cur;
                    peakHoldUntil = Time.unscaledTime + 1.8f;
                }
                var transcript = mic.Asr.LastTranscriptSummary;
                var speechStatus = !string.IsNullOrEmpty(transcript)
                    ? "识别:" + transcript
                    : mic.Asr.IsReady
                        ? (mic.HasAnySpeechLease ? "语音:监听中" : "语音:就绪")
                        : "语音:无模型";
                telemetryLine.text = $"吹气:{cur:00}(峰{peakHold:00}) | {speechStatus}";

                if (hintLine != null && lplusHomeSession != null && activePlayMode == DemoPlayMode.LplusHome)
                    hintLine.text = FormatActiveLplusVoiceHint(lplusHomeSession, hint);
            };

            var exitHost = CreateRectObject("Voice Blow Exit Container", host.transform);
            var exitRect = (RectTransform)exitHost.transform;
            // Place below the top-left telemetry pill so the top-right fast-forward button (▶▶)
            // and the top-right 7-frame microphone indicator stay completely unobstructed.
            exitRect.anchorMin = exitRect.anchorMax = exitRect.pivot = new Vector2(0f, 1f);
            exitRect.anchoredPosition = new Vector2(4f, -68f);
            exitRect.sizeDelta = new Vector2(56f, 21f);
            LovePlusTexturedButton.Create(exitRect, uiFont, "Voice Blow Debug Exit", "退出测试",
                Vector2.zero, new Vector2(56f, 21f), () =>
                {
                    if (voiceBlowDebugHud == host)
                        FinishVoiceBlowDebugTest();
                }, fontSize: 9);
        }

        private static string FormatActiveLplusVoiceHint(LovePlusLplusHomeSession session, string fallbackHint)
        {
            if (session?.Conversation == null || !session.CanListenVoiceKeywords)
                return "请先关掉引导弹窗或等待女友说话结束…";

            var samples = new List<string>(5);
            if (session.ShowingKeywordAnswers)
            {
                foreach (var ans in session.Conversation.AnswerChoices)
                {
                    if (string.IsNullOrWhiteSpace(ans.Caption) || ans.Caption.StartsWith("NULL", StringComparison.Ordinal))
                        continue;
                    if (!samples.Contains(ans.Caption))
                        samples.Add(ans.Caption);
                    if (samples.Count >= 4) break;
                }
                return samples.Count > 0 ? "可回答: " + string.Join(" / ", samples) : fallbackHint;
            }

            foreach (var choice in session.Conversation.Choices)
            {
                if (string.IsNullOrWhiteSpace(choice.Caption) || choice.Caption.StartsWith("NULL", StringComparison.Ordinal))
                    continue;
                if (!samples.Contains(choice.Caption))
                    samples.Add(choice.Caption);
                if (samples.Count >= 4) break;
            }
            if (samples.Count == 0)
                return fallbackHint;
            var prefix = session.NativeState == 9 ? "先喊她: " : "当前可说: ";
            return prefix + string.Join(" / ", samples);
        }

        internal bool FinishVoiceBlowDebugTest(string error = null, bool showMenu = true)
        {
            if (voiceBlowDebugOriginal == null || voiceBlowDebugFinishing) return false;
            voiceBlowDebugFinishing = true;
            var original = voiceBlowDebugOriginal;
            try
            {
                RetireVoiceBlowDebugHud();
                StopActiveScriptVoiceWait();
                StopStoryRecoveryVoiceListener();
                if (dreamGalleryPlayback != null)
                    StopDreamGalleryPlayback();
                if (lplusHomeSession != null || lplusEntering || lplusReturnCoroutine != null)
                    StopLplusHome();
                StopOriginalScenario();
                if (loverTravelSession != null)
                    StopLoverTravel();
            }
            finally
            {
                persistentSession = original;
                skipSession = voiceBlowDebugOriginalSkip;
                skipReturnSession = voiceBlowDebugOriginalSkipReturn;
                voiceBlowDebugOriginalSkip = null;
                voiceBlowDebugOriginalSkipReturn = null;
                activePlayMode = voiceBlowDebugOriginalMode;
                applicationClock.Publish(voiceBlowDebugApplicationClock);
                gallerySaveRoot = voiceBlowDebugGalleryRoot;
                voiceBlowDebugOriginal = null;
                voiceBlowDebugStarting = false;
                voiceBlowDebugFinishing = false;
                RecreateStoryModeSession();
                activeOpeningProfile = original.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                RefreshScenarioChromeVisibility();
            }

            characterRoot.SetActive(false);
            dialogueRoot.SetActive(false);
            backgroundPresentation.SetBackgroundVisible(false);
            screenPresentation?.ResetAtPortableBoundary();
            fullBleedBackdrop.SetActive(true);

            try
            {
                if (!string.IsNullOrEmpty(voiceBlowDebugTemporaryRoot) && Directory.Exists(voiceBlowDebugTemporaryRoot))
                    Directory.Delete(voiceBlowDebugTemporaryRoot, true);
            }
            catch (IOException cleanup)
            {
                Debug.LogWarning("LOVEPLUS_VOICE_BLOW_DEBUG_CACHE: " + cleanup.Message);
            }
            voiceBlowDebugTemporaryRoot = null;

            if (showMenu)
            {
                BuildVoiceBlowDebugPage(string.IsNullOrEmpty(error)
                    ? "测试已结束，正式存档保持原样。"
                    : "测试已结束：" + error);
            }
            return true;
        }

        private sealed class VoiceBlowTelemetryUpdater : MonoBehaviour
        {
            public Action RefreshAction;

            private void Update()
            {
                RefreshAction?.Invoke();
            }
        }
    }
}
