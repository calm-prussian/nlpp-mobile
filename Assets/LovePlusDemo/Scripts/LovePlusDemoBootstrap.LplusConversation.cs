using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLplusToolPanel lplusToolsPanel;
        private LovePlusLplusReadingMonthContext lplusReadingMonth;
        private uint? lplusProcessWeather;
#if UNITY_EDITOR
        private Func<float?> lplusEditorBattery;
#endif
        private void PrepareLplusSharedUpgrade()
        {
            if (activeScenarioState.LplusShared == null)
            {
                var known = LovePlusLplusSharedState.MigrateKnownLegacy(activeScenarioState.SnapshotNativeValues());
                if (known != null) activeScenarioState.RestoreLplusShared(known.CaptureSnapshot());
            }
            var upgrading = activeScenarioState.LplusShared == null || activeScenarioState.LplusShared.HasUnknownFields;
            activeScenarioState.UpgradeMissingLplusFeaturesWithNativeDefaults();
            if (upgrading) Debug.Log("LOVEPLUS_LPLUS_SAVE_UPGRADE: initialized missing shared records from original constructor; preserved observed fields; native_defaults_upgrade=true");
        }

        private void BindLplusConversation(LovePlusLplusHomeSession session)
        {
            var shared = activeScenarioState.LplusShared ?? throw new InvalidOperationException("L+ shared owner was not initialized.");
            LovePlusLplusSettings.EnableVoiceRecognitionForFirstVoicePortUse(activeScenarioState);
            LovePlusLplusSettings.EnableTouchHintsForFirstPortableUse(activeScenarioState);
            shared.Enter(ReadLplusClock());
            if (!ReadLplusBattery().HasValue)
                Debug.Log("LOVEPLUS_LPLUS_BATTERY_UNAVAILABLE: device exposes no battery data; low-battery reminder disabled for this session, saved preference preserved.");
            // Restore Reading Month runtime context from Section 17 sub-record 5 / native 922 if started,
            // falling back to 49d074(NULL) native constructor defaults when unstarted.
            lplusReadingMonth = LovePlusBookMonthSession.ReadReadingMonthContext(activeScenarioState);
            //4b99b4 captures Home Context+10;3f46d8 copies it to B5+5c.
            //1f875c refreshes the Process clock only, not this weather field.
            var entryClock = storyModeSession.LoverCurrentDay?.ObservedAt ?? ReadLplusClock();
            if (!LovePlusLoverWeatherResolver.TryResolve(entryClock, lplusCalendar.ForcedSunny(entryClock), out var entryWeather, out _))
                throw new NotSupportedException("Original L+ Home weather snapshot is unavailable.");
            lplusProcessWeather = entryWeather.selected;
            var tools = new LovePlusLplusTimeTools(shared, ReadLplusClock,
                () => LplusNativeWeekday(session.Current.Clock));
            tools.ScheduleChanged += () => SyncLplusSystemNotifications();
            var lover = persistentSession.Progression.LoverMode;
            var feedback = new LovePlusLplusKeywordFeedback(new LovePlusLplusKeywordFeedback.Inputs
            {
                Shared = shared, TimeTools = tools, Lover = lover,
                Active = persistentSession.Progression.PlayerActive, Clock = ReadLplusClock,
                ActivePresent = persistentSession.Progression.PlayerActive != null ? (bool?)true : null,
                NextRandom = bound => (int)activeScenarioState.NextRandom((uint)bound),
                SetInteractionStarted = session.ObserveInteractionStarted,
                SetLastInteraction = session.ObserveLastTimedRequest,
                AddResponseCount = session.AddResponse, ClearResponseCount = session.ClearResponse,
                SetFeedbackKind = session.ObserveFeedbackKind, RequestContextChange = session.RequestContextChange,
                Validate = () => RequireLplusConversation(session)
            });
            var keyword = new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(session.Current.Girl),
                new LovePlusLplusKeywordSession.Inputs
                {
                    ReadMode = () => session.Current.Mode,
                    ReadChannel = () => unchecked((sbyte)session.Current.Keywords.Channel),
                    ReadSharedFlags = () => shared.Flags, Clock = ReadLplusClock,
                    NextRandom = bound => (int)activeScenarioState.NextRandom((uint)bound),
                    Query = (group, captured) => QueryLplusKeywords(session, shared, group, captured),
                    ApplyFeedback = feedback.Apply, AfterFeedback = () => tools.Tick(),
                    ReadCallingNameAliases = () => ResolveActiveLplusCallingNameAliases(session.Current.Girl),
                    Validate = () => RequireLplusConversation(session)
                });
            session.ConversationMonotonicClock = () => (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1000000000.0 / System.Diagnostics.Stopwatch.Frequency));
            session.OpenConversationMinigame = OpenLplusGame;
            session.BindConversation(shared, keyword, tools);
        }
        private (string[] JapaneseAliases, string[] ChineseAliases) ResolveActiveLplusCallingNameAliases(int girl)
        {
            var lover = persistentSession?.Progression?.LoverMode;
            if (activeScenarioState == null || lover == null ||
                !LovePlusLoverHerNameSession.TryReadName(activeScenarioState, lover, girl, out var callingIdx))
                return (null, null);

            var ja = new System.Collections.Generic.List<string>();
            var zh = new System.Collections.Generic.List<string>();
            if (LovePlusScriptRecognitionVoiceSession.TryGetHeroineCallingAliases(girl, callingIdx, out var kata, out var zhBase))
            {
                if (!string.IsNullOrWhiteSpace(kata)) ja.Add(kata);
                if (zhBase != null)
                {
                    foreach (var item in zhBase)
                        if (!string.IsNullOrWhiteSpace(item) && !zh.Contains(item))
                            zh.Add(item);
                }
            }
            try
            {
                var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                if (catalog != null)
                {
                    var category = (ushort)(0x0202 + girl);
                    var localized = catalog.Resolve(category, callingIdx);
                    if (!string.IsNullOrWhiteSpace(localized) && !zh.Contains(localized))
                        zh.Add(localized.Trim());
                    var raw = catalog.ResolveRaw(category, callingIdx);
                    if (!string.IsNullOrWhiteSpace(raw) && !ja.Contains(raw))
                        ja.Add(raw.Trim());
                }
            }
            catch
            {
                // Ignore if text catalog is not mounted in isolated headless unit tests.
            }
            return (ja.Count > 0 ? ja.ToArray() : null, zh.Count > 0 ? zh.ToArray() : null);
        }

        private void RequireLplusConversation(LovePlusLplusHomeSession session)
        {
            if (!ReferenceEquals(lplusHomeSession, session) || activePlayMode != DemoPlayMode.LplusHome)
                throw new InvalidOperationException("L+ conversation belongs to a retired task.");
        }
        private byte LplusNativeWeekday(DateTime at)
        {
            foreach (var query in new[] { 115, 121, 127, 111 })
            {
                if (!lplusCalendar.TryIsDay(at, query, out var holiday))
                    throw new NotSupportedException("L+ holiday observation is unavailable: " + query);
                if (holiday) return 0;
            }
            return (byte)at.DayOfWeek;
        }
        private float? ReadLplusBattery()
        {
#if UNITY_EDITOR
            if (lplusEditorBattery != null) return lplusEditorBattery();
#endif
            var value = SystemInfo.batteryLevel;
            return value < 0 ? (float?)null : value;
        }
        private IReadOnlyCollection<ushort> QueryLplusKeywords(LovePlusLplusHomeSession session,
            LovePlusLplusSharedState shared, ushort group, DateTime captured)
        {
            RequireLplusConversation(session);
            var lover = persistentSession.Progression.LoverMode;
            var features = new LovePlusLplusFeatureConditions(new LovePlusLplusFeatureConditions.Inputs
            {
                State = activeScenarioState, Lover = lover, Clock = () => captured,
                Progression = persistentSession.Progression, Calendar = lplusCalendar,
                Weather = () => lplusProcessWeather ?? throw new NotSupportedException("The actual L+ Process weather is unavailable."),
                Fashion = fashionDatabase,
                CurrentBodyDescriptorPresent = () => scenarioFashionSession.HasVisiblePublishedAppearance ? (bool?)true : null,
                CurrentBodyDescriptor = () => ReadLplusBodyDescriptor(session.Current),
                RawBackground = () => unchecked((short)backgroundPresentation.CurrentRawBackground),
                //16d074 initializes both application flags to zero. These
                //are actual application defaults, not missing-save defaults.
                CookingDebugOverride = false,
                StatisticsPresent = true, RelationshipPresent = true,
                ItemMasterPresent = true, Category6Present = true, Inventory = lover.Inventory,
                //L+ is the independent Home task, with no global DatePlay.
                SelectedDateMap = () => -1, DateType = () => 5,
                FreeTimeTask = () => lplusScriptRuntime?.LoverScriptProcess?.CurrentFreeTimeTask,
                Validate = () => RequireLplusConversation(session)
            });
            var conditions = new LovePlusLplusKeywordConditionContext(activeScenarioState,
                persistentSession.Progression, persistentSession.StoryMode.Profile,
                storyModeSession.LoverCurrentDay, captured, 255, shared,
                new LovePlusLplusKeywordConditionContext.Inputs
                {
                    KeywordMode = () => session.Conversation.KeywordMode,
                    InteractionStartedMilliseconds = () => session.InteractionStartedMilliseconds,
                    LastTimedRequestMilliseconds = () => session.LastTimedRequestMilliseconds,
                    ResponseCount = () => session.ResponseCount,
                    BatteryLevel = ReadLplusBattery,
                    LowBatteryReminderAvailable = () => ReadLplusBattery().HasValue,
                    ReadingMonth = lplusReadingMonth,
                    HardwareClock = ReadLplusClock,
                    AdditionalCondition = predicate => features.TryEvaluate(predicate, out var result) ? (bool?)result : null,
                    //16d074 clears the new application owner's RAM byte+b0.
                    ApplicationFlagB0 = 0
                });
            return conditions.QueryGroup(lplusConditions, group);
        }
        private LovePlusLplusBodyDescriptor ReadLplusBodyDescriptor(LovePlusLplusHomeSession.Context context)
        {
            if (!scenarioFashionSession.HasVisiblePublishedAppearance)
                throw new NotSupportedException("L+ has no observed published C2 body descriptor.");
            var visible = fashionPresentation.CaptureCommittedCoordinateAppearance((uint)context.Girl) ??
                throw new NotSupportedException("L+ published actor has no actual visible descriptor.");
            return new LovePlusLplusBodyDescriptor(unchecked((short)visible.Cloth[0]), unchecked((byte)visible.Variants[0]));
        }
        private string ResolveLplusToolText(int category, int item)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            return category == 0x23 ? text.Resolve(0x1901, LovePlusLplusPresentation.DialogTextIndex(category, item)) :
                text.Resolve((ushort)category, (ushort)item);
        }
        private LovePlusLplusHomeSession.IToolWait ShowLplusTools(LovePlusLplusSharedState shared, LovePlusLplusTimeTools tools)
        {
            var session = lplusHomeSession ?? throw new InvalidOperationException("L+ tools task has retired.");
            lplusToolsPanel?.Dispose();
            var menu = new LovePlusLplusToolMenu(shared, tools, ReadLplusClock, ApplyLplusAudioSettings,
                () => RequireLplusConversation(session), () => ReadLplusBattery().HasValue,
                () => gameSettings == null || gameSettings.EnableVoiceRecognition);
            lplusToolsPanel = new LovePlusLplusToolPanel(safeAreaRoot, uiFont, menu, ResolveLplusToolText);
            //RequestTools has already entered state17. Retire the main
            //footer in this input frame before the transparent modal draws.
            lplusHomePanel?.Refresh(session);
            return lplusToolsPanel;
        }
    }
}
