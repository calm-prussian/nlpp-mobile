using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LovePlus.Scenario
{
    public sealed class LovePlusFriendProgressCallee
    {
        public string Script { get; }
        public int Object { get; }
        public int Selector { get; }
        public IReadOnlyList<uint> PossibleSetFlags { get; }
        public string ShortLabel => Script + "/object" + Object;
        public string Label => Selector == 0 ? ShortLabel : $"{ShortLabel} (entry {Selector})";

        public LovePlusFriendProgressCallee(string script, int obj, int selector, uint[] possibleSetFlags)
        {
            Script = script;
            Object = obj;
            Selector = selector;
            PossibleSetFlags = Array.AsReadOnly(possibleSetFlags ?? Array.Empty<uint>());
        }
    }

    public sealed class LovePlusFriendProgressRoute
    {
        public ulong Token { get; }
        public string Script { get; }
        public int Object { get; }
        public int EntrySelector => checked((int)(Token & 0xffffUL));
        public IReadOnlyList<uint> PossibleSetFlags { get; }
        public IReadOnlyList<LovePlusFriendProgressCallee> CalleeStageWriters { get; }
        public string ShortLabel => Script + "/object" + Object;
        public string Label => EntrySelector == 0 ? ShortLabel : $"{ShortLabel} (entry {EntrySelector})";

        public LovePlusFriendProgressRoute(
            ulong token,
            string script,
            int obj,
            uint[] possibleSetFlags,
            LovePlusFriendProgressCallee[] calleeStageWriters = null)
        {
            Token = token;
            Script = script;
            Object = obj;
            PossibleSetFlags = Array.AsReadOnly(possibleSetFlags ?? Array.Empty<uint>());
            CalleeStageWriters = Array.AsReadOnly(calleeStageWriters ?? Array.Empty<LovePlusFriendProgressCallee>());
        }
    }

    public sealed class LovePlusFriendProgressCheck
    {
        public ushort Predicate { get; internal set; }
        public string Label { get; internal set; }
        public bool? Satisfied { get; internal set; }
    }

    public sealed class LovePlusFriendProgressEvent
    {
        public ulong Token { get; internal set; }
        public string Route { get; internal set; }
        public string CalleeRoute { get; internal set; }
        public string DisplayRoute => string.IsNullOrEmpty(CalleeRoute) ? Route : $"{Route} → {CalleeRoute}";
        public int MinimumScore { get; internal set; }
        public string Offered { get; internal set; }
        public bool IsOfferedToday { get; internal set; }
        public bool IsDateInvitation { get; internal set; }
        public IReadOnlyList<LovePlusFriendProgressCheck[]> Alternatives { get; internal set; }
        public bool Qualified => Alternatives.Any(path => path.All(p => p.Satisfied == true));
    }

    public sealed class LovePlusFriendProgressStageInfo
    {
        public int Stage { get; internal set; }
        public int Cap { get; internal set; }
        public IReadOnlyList<uint> Flags { get; internal set; }
        public bool Written { get; internal set; }
        public IReadOnlyList<uint> WrittenFlags { get; internal set; }
        public bool IsNextStage { get; internal set; }
        public bool HasDateInvitation { get; internal set; }
        public bool UnlocksEarlyMail { get; internal set; }
        public bool UnlocksLateMail { get; internal set; }
        public IReadOnlyList<LovePlusFriendProgressEvent> Events { get; internal set; }
        public string FlagsLabel => string.Join(" / ", Flags.Select(f => $"{f:x8}"));
    }

    public enum LovePlusFriendProgressSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class LovePlusFriendProgressAnomaly
    {
        public LovePlusFriendProgressSeverity Severity { get; internal set; }
        public string Title { get; internal set; }
        public string Detail { get; internal set; }
    }

    public sealed class LovePlusFriendProgressRuntimeInfo
    {
        public string ScreenLabel { get; set; }
        public bool IsPlayingScenario { get; set; }
        public bool CanFastForward { get; set; }
        public string FastForwardBlockReason { get; set; }
        public bool CanEditInRoom { get; set; }
        public string EditDisabledReason { get; set; }
        public string CurrentScript { get; set; }
        public int CurrentEntrySelector { get; set; } = -1;
        public string CurrentBlock { get; set; }
        public int CurrentSourceOffset { get; set; } = -1;
        public string CurrentRouteToken { get; set; }
        public string[] CallChain { get; set; } = Array.Empty<string>();
        public string VmStatus { get; set; }
        public string PendingTicketKind { get; set; }
        public uint PendingTicketPayload { get; set; }
        public string PendingTicketLabel { get; set; }
        public string VmError { get; set; }
        public int ExecutedSteps { get; set; }
        public string ActiveEventId { get; set; }
        public string SaveSlot { get; set; }
        public long SaveRevision { get; set; }
        public string AppVersion { get; set; }
        public string DeviceLabel { get; set; }
        public LovePlusFriendModeDebugChange[] ObservedChanges { get; set; } =
            Array.Empty<LovePlusFriendModeDebugChange>();
        public Func<ulong, string> ResolveTokenRoute { get; set; }

        public string FormatScriptHeadline()
        {
            if (!IsPlayingScenario)
                return string.IsNullOrEmpty(ScreenLabel) ? "非剧情画面" : ScreenLabel;
            var head = string.IsNullOrEmpty(CurrentScript) ? "未知脚本" : CurrentScript;
            var details = new List<string>();
            if (CurrentEntrySelector >= 0) details.Add("e" + CurrentEntrySelector);
            if (CurrentSourceOffset >= 0) details.Add($"0x{CurrentSourceOffset:x}");
            else if (!string.IsNullOrEmpty(CurrentBlock)) details.Add(CurrentBlock);
            return details.Count > 0 ? $"{head} ({string.Join(" · ", details)})" : head;
        }
    }

    /// <summary>
    /// A frozen, detached inspection. It never calls a scheduler, picker, writer
    /// or random predicate. Unknown conditions remain unknown, not eligible.
    /// </summary>
    public sealed class LovePlusFriendProgressDebug
    {
        private static readonly string[] Codes = { "tkn", "kby", "ang" };
        private static readonly string[] Names = { "爱花", "凛子", "宁宁" };
        private static readonly uint[] EarlyMailFlags = { 0x94000008u, 0x8b000007u, 0x81000008u };
        private static readonly uint[] LateMailFlags = { 0x94000012u, 0x8b000012u, 0x81000012u };
        private static readonly Dictionary<ulong, LovePlusFriendProgressRoute> Routes =
            LovePlusFriendProgressRoutes.All.ToDictionary(r => r.Token);
        private static readonly Dictionary<ulong, LovePlusFriendProgressRoute> RoutesByKey =
            LovePlusFriendProgressRoutes.All
                .GroupBy(r => r.Token & ~0xffffUL)
                .ToDictionary(g => g.Key, g => g.First());

        private readonly LovePlusLoadedSave owner;
        private readonly LovePlusFriendConditionDatabase database;
        private readonly LovePlusFriendConditionContext context;
        private readonly Dictionary<ushort, LovePlusFriendProgressCheck> checks = new();

        public LovePlusFriendModeDebugSnapshot Snapshot { get; }
        public LovePlusFriendProgressRuntimeInfo RuntimeInfo { get; }
        public LovePlusFriendModeDebugRelationship Relationship { get; }
        public int Girl { get; }
        public string GirlName => Names[Girl];
        public int Day { get; }
        public int DayKind { get; }
        public int Slot { get; }
        public byte Category { get; }
        public string ContextLabel => $"第{Day}天 · {DayName(DayKind)} · {SlotName(Slot)} · {ActionName(Category)}";
        public IReadOnlyList<LovePlusFriendProgressStageInfo> Stages { get; }
        public IReadOnlyList<LovePlusFriendProgressEvent> NextStage { get; }
        public IReadOnlyList<LovePlusFriendProgressEvent> Dates { get; }
        public IReadOnlyList<LovePlusFriendProgressEvent> Dreams { get; }
        public IReadOnlyList<LovePlusFriendProgressEvent> AfterDream { get; }
        public IReadOnlyList<LovePlusFriendProgressEvent> Declarations { get; }
        public bool HasPendingForcedDate { get; }
        public bool DreamCompleted { get; }
        public bool AfterDreamCompleted { get; }
        public IReadOnlyList<LovePlusFriendProgressAnomaly> Anomalies { get; }
        public int[] Caps => (int[])LovePlusFriendModeNativeContract.FriendModeAffectionCaps[Girl].Clone();

        public LovePlusFriendProgressDebug(
            LovePlusProgressionState progression,
            ScenarioGameState state,
            LovePlusStoryModeState story,
            LovePlusFriendConditionDatabase database,
            int girl,
            LovePlusFriendProgressRuntimeInfo runtimeInfo = null)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            this.database = database ?? throw new ArgumentNullException(nameof(database));
            Girl = girl;
            RuntimeInfo = runtimeInfo;

            // Diagnostic copies are detached; even a condition getter's
            // future lazy initialization cannot mutate the actual player.
            // A suspended live VM is observable but still cannot be saved.
            owner = new LovePlusLoadedSave(0, null, progression.CreateDiagnosticCopy(),
                ScenarioGameState.FromSnapshot(state.CaptureSnapshot()),
                LovePlusStoryModeState.FromSnapshot(story.CaptureSnapshot()));
            Snapshot = LovePlusFriendModeDebugSnapshot.Capture(
                runtimeInfo?.SaveRevision ?? 0, owner.Progression, owner.ScenarioState, owner.StoryMode);
            if (runtimeInfo?.ObservedChanges != null && runtimeInfo.ObservedChanges.Length > 0)
                Snapshot.observed_changes = (LovePlusFriendModeDebugChange[])runtimeInfo.ObservedChanges.Clone();

            Relationship = Snapshot.relationships[girl];
            Day = owner.Progression.Calendar.Day + 1;
            var schedule = owner.StoryMode.CurrentDaySchedule;
            DayKind = schedule?.DayKind ?? LovePlusFriendModeDayKindResolver.Resolve(owner.Progression.Calendar);
            Slot = Math.Min(3, owner.Progression.Calendar.DayPart);
            Category = schedule?.Slots[Slot].CommittedCandidate?.Action.Category ?? 0;
            var previous = Slot == 0 ? (byte)0 : schedule?.Slots[Slot - 1].CommittedCandidate?.Action.Category ?? 0;
            context = new LovePlusFriendConditionContext(owner.Progression, owner.ScenarioState,
                new LovePlusPlayerAbilityState(owner.ScenarioState), DayKind, Slot, Category, -1,
                schedule?.Slots.Select(s => s.Grade).ToArray(), previous);

            var main = Paths("001{0}_adv_00").Concat(Paths("000{0}_appearance_00"))
                .Concat(Paths("050{0}_chara_type_event")).Concat(Paths("050{0}_adv_append_cross_over")).ToArray();
            var forcedDateFlag = LovePlusFriendModeNativeContract.ForcedDateFlags[girl];
            HasPendingForcedDate = owner.ScenarioState.ReadBitFlag(forcedDateFlag) != 0;

            var caps = LovePlusFriendModeNativeContract.FriendModeAffectionCaps[girl];
            var stageList = new List<LovePlusFriendProgressStageInfo>(18);
            for (var stage = 1; stage <= 18; stage++)
            {
                var stageFlags = LovePlusFriendModeNativeContract.AffectionStageFlags[girl][stage - 1];
                var writtenFlags = stageFlags.Where(f => owner.ScenarioState.ReadBitFlag(f) != 0).ToArray();
                var stageEvents = BuildStageEvents(main, stageFlags, forcedDateFlag);
                stageList.Add(new LovePlusFriendProgressStageInfo
                {
                    Stage = stage,
                    Cap = caps[stage],
                    Flags = Array.AsReadOnly(stageFlags),
                    Written = writtenFlags.Length > 0,
                    WrittenFlags = Array.AsReadOnly(writtenFlags),
                    IsNextStage = Relationship.affection_stage + 1 == stage,
                    HasDateInvitation = stageEvents.Any(e => e.IsDateInvitation),
                    UnlocksEarlyMail = stageFlags.Contains(EarlyMailFlags[girl]),
                    UnlocksLateMail = stageFlags.Contains(LateMailFlags[girl]),
                    Events = stageEvents
                });
            }
            Stages = stageList.AsReadOnly();

            NextStage = Relationship.affection_stage < 18
                ? Stages[Relationship.affection_stage].Events
                : Array.Empty<LovePlusFriendProgressEvent>();
            Dates = Events(main.Where(p => Routes.TryGetValue(p.Result.Token, out var route) &&
                route.PossibleSetFlags.Contains(forcedDateFlag)), forcedDateFlag);
            Dreams = Events(Paths("042{0}_dream_friend"), forcedDateFlag);
            AfterDream = Events(Paths("037{0}_after_dream_friend"), forcedDateFlag);
            Declarations = Events(Paths("002{0}_declaration_00"), forcedDateFlag);

            DreamCompleted = HasAnyRouteFlagWritten(Dreams);
            AfterDreamCompleted = HasAnyRouteFlagWritten(AfterDream);
            Anomalies = BuildAnomalies().AsReadOnly();
        }

        public bool StageFlagWritten(int oneBasedStage) =>
            LovePlusFriendModeNativeContract.AffectionStageFlags[Girl][oneBasedStage - 1]
                .Any(flag => owner.ScenarioState.ReadBitFlag(flag) != 0);

        public string StageFlags(int oneBasedStage) => string.Join(" 或 ",
            LovePlusFriendModeNativeContract.AffectionStageFlags[Girl][oneBasedStage - 1].Select(f => $"{f:x8}"));

        public string ResolveTokenLabel(ulong token)
        {
            if (token == 0) return "-";
            var custom = RuntimeInfo?.ResolveTokenRoute?.Invoke(token);
            if (!string.IsNullOrEmpty(custom)) return custom;
            if (Routes.TryGetValue(token, out var exact)) return exact.Label;
            if (RoutesByKey.TryGetValue(token & ~0xffffUL, out var byKey))
            {
                var entry = (int)(token & 0xffffUL);
                return entry == 0 ? byKey.ShortLabel : $"{byKey.ShortLabel} (entry {entry})";
            }
            return $"0x{token:x16}";
        }

        public string ResolveTokenHexLabel(string tokenHex)
        {
            if (string.IsNullOrWhiteSpace(tokenHex)) return "-";
            var raw = tokenHex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? tokenHex.Substring(2) : tokenHex;
            return ulong.TryParse(raw, System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out var token)
                ? ResolveTokenLabel(token)
                : tokenHex;
        }

        public string BuildBugReportText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== LovePlus 朋友模式 Debug 诊断报告 ===");
            if (!string.IsNullOrEmpty(RuntimeInfo?.AppVersion) || !string.IsNullOrEmpty(RuntimeInfo?.DeviceLabel))
                sb.AppendLine($"版本/设备: {RuntimeInfo?.AppVersion ?? "?"} | {RuntimeInfo?.DeviceLabel ?? "?"}");
            sb.AppendLine($"存档: {RuntimeInfo?.SaveSlot ?? "?"} (rev {Snapshot.save_revision}) | 日期: 第{Day}天 ({Snapshot.original_year:0000}-{Snapshot.original_month:00}-{Snapshot.original_day:00} {DayName(DayKind)}) {SlotName(Slot)} | 行动: {ActionName(Category)}");
            sb.AppendLine($"状态: Story={Snapshot.story_phase} | Friend={Snapshot.friend_mode_phase} | 画面={RuntimeInfo?.ScreenLabel ?? "?"}");
            if (RuntimeInfo?.IsPlayingScenario == true)
            {
                sb.AppendLine($"当前剧情: {RuntimeInfo.FormatScriptHeadline()}");
                if (RuntimeInfo.CallChain?.Length > 1)
                    sb.AppendLine($"调用链: {string.Join(" -> ", RuntimeInfo.CallChain)}");
                if (!string.IsNullOrEmpty(RuntimeInfo.CurrentRouteToken))
                    sb.AppendLine($"路由Token: {RuntimeInfo.CurrentRouteToken} | 活动事件: {RuntimeInfo.ActiveEventId ?? Snapshot.active_event_id ?? "-"}");
                sb.AppendLine($"VM: {RuntimeInfo.VmStatus ?? "?"} | 步骤={RuntimeInfo.ExecutedSteps}" +
                    (string.IsNullOrEmpty(RuntimeInfo.PendingTicketKind)
                        ? ""
                        : $" | 等待={RuntimeInfo.PendingTicketKind}({RuntimeInfo.PendingTicketPayload}) {RuntimeInfo.PendingTicketLabel}"));
                if (!string.IsNullOrEmpty(RuntimeInfo.VmError))
                    sb.AppendLine($"VM异常: {RuntimeInfo.VmError}");
            }
            else if (!string.IsNullOrEmpty(Snapshot.active_event_id))
            {
                sb.AppendLine($"活动事件: {Snapshot.active_event_id}");
            }

            sb.AppendLine();
            sb.AppendLine("--- 玩家四维能力 ---");
            sb.AppendLine(string.Join(" | ", Snapshot.abilities.Select(a =>
                $"{a.name}:{a.value}" + (a.last_delta != 0 ? $"({(a.last_delta > 0 ? "+" : "")}{a.last_delta})" : ""))));

            sb.AppendLine();
            sb.AppendLine("--- 女主进度总览 ---");
            foreach (var r in Snapshot.relationships)
            {
                var type = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)r.girl, r.character_type);
                var typeStr = type >= 0 && type <= 2 ? "TYPE-" + (char)('A' + type) : $"raw{r.character_type}";
                var forced = owner.ScenarioState.ReadBitFlag(LovePlusFriendModeNativeContract.ForcedDateFlags[r.girl]) != 0;
                sb.AppendLine($"{(r.girl == Girl ? ">" : " ")} {r.name}: 好感 {r.native_candidate_score}/{r.affection_cap} | 主线 {r.affection_stage}/18 | 心情 {r.feeling}(Lv{r.feeling_level}) | {typeStr} | {(r.encountered ? "已认识" : "未认识")} | 联系={(r.contact_unlocked ? "开" : "关")}(446:{(r.mail_446_received ? "收" : "无")}/448:{(r.mail_448_received ? "收" : "无")})" +
                    (forced ? " | [待执行约会]" : ""));
            }

            sb.AppendLine();
            sb.AppendLine($"--- {GirlName} 下一步解锁条件 ---");
            if (Relationship.affection_stage < 18)
            {
                var next = Stages[Relationship.affection_stage];
                sb.AppendLine($"目标: 阶段 {next.Stage} (上限 {next.Cap}, flags: {next.FlagsLabel})");
                AppendPlainEvents(sb, next.Events);
            }
            else
            {
                sb.AppendLine($"主线已满 18/18 | 梦境={(DreamCompleted ? "已完成" : "未完成")} | 梦后前置={(AfterDreamCompleted ? "已完成" : "未完成")}");
                if (!DreamCompleted) { sb.AppendLine("[梦境]"); AppendPlainEvents(sb, Dreams); }
                else if (!AfterDreamCompleted) { sb.AppendLine("[梦后前置]"); AppendPlainEvents(sb, AfterDream); }
                else { sb.AppendLine("[告白]"); AppendPlainEvents(sb, Declarations); }
            }

            if (Snapshot.schedule_candidates.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 今日日程候选 ---");
                foreach (var c in Snapshot.schedule_candidates)
                {
                    var routeText = string.IsNullOrEmpty(c.token) ? $"cat={c.category:x2}" : ResolveTokenHexLabel(c.token);
                    var who = c.heroine >= 0 && c.heroine < 3 ? Names[c.heroine] : "-";
                    sb.AppendLine($"[{SlotName(Math.Clamp(c.slot, 0, 3))}] {(c.committed ? "*" : " ")} {ActionName((byte)c.category)} | {routeText} | {who} | {c.source}");
                }
            }

            sb.AppendLine();
            sb.AppendLine($"--- 邮件/任务 ---");
            sb.AppendLine($"收件箱: {Snapshot.mailbox_count} (未读 {Snapshot.unread_mail_count}) | 待发队列: {Snapshot.pending_mail.Length} | 通话: {Snapshot.telephone_history_count} | 任务点数: {Snapshot.quest_points}");
            if (Snapshot.quests.Length > 0)
            {
                foreach (var q in Snapshot.quests)
                    sb.AppendLine($"  Quest #{q.quest_id}: {q.state_name} (count={q.current_action_count}" +
                        (q.has_deadline ? $", deadlineDiff={q.deadline_difference}" : "") + ")");
            }

            if (Anomalies.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 体检发现 ---");
                foreach (var a in Anomalies)
                    sb.AppendLine($"[{a.Severity}] {a.Title}: {a.Detail}");
            }

            if (Snapshot.observed_changes.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 最近状态变更 (最多10条) ---");
                foreach (var ch in Snapshot.observed_changes.Reverse().Take(10))
                {
                    var origin = !string.IsNullOrEmpty(ch.script_owner)
                        ? $"{StripScriptPrefix(ch.script_owner)}/object{ch.script_object}"
                        : (ch.host_writer ?? ch.source);
                    var delta = ch.has_numeric_delta ? $" ({(ch.numeric_delta >= 0 ? "+" : "")}{ch.numeric_delta})" : "";
                    sb.AppendLine($"#{ch.sequence} [{origin}] {ch.path}: {ch.before} -> {ch.after}{delta}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        private static void AppendPlainEvents(StringBuilder sb, IReadOnlyList<LovePlusFriendProgressEvent> events)
        {
            if (events.Count == 0) { sb.AppendLine("  (无匹配路径)"); return; }
            foreach (var ev in events)
            {
                sb.AppendLine($"  {ev.DisplayRoute} | 最低好感 {ev.MinimumScore} | {(ev.Qualified ? "已满足" : "未满足")} | {ev.Offered}");
                if (ev.Alternatives.Count > 0)
                {
                    foreach (var check in ev.Alternatives[0])
                    {
                        var mark = check.Satisfied == true ? "已" : check.Satisfied == false ? "缺" : "?";
                        sb.AppendLine($"    [{mark}] {check.Label}");
                    }
                }
            }
        }

        private bool HasAnyRouteFlagWritten(IReadOnlyList<LovePlusFriendProgressEvent> events)
        {
            foreach (var ev in events)
                if (Routes.TryGetValue(ev.Token, out var route) &&
                    route.PossibleSetFlags.Any(f => owner.ScenarioState.ReadBitFlag(f) != 0))
                    return true;
            return false;
        }

        private IReadOnlyList<LovePlusFriendProgressEvent> BuildStageEvents(
            LovePlusFriendDebugConditionPath[] mainPaths,
            uint[] stageFlags,
            uint forcedDateFlag)
        {
            var matched = mainPaths.Where(p =>
            {
                if (!Routes.TryGetValue(p.Result.Token, out var route)) return false;
                if (route.PossibleSetFlags.Intersect(stageFlags).Any()) return true;
                return route.CalleeStageWriters.Any(c => c.PossibleSetFlags.Intersect(stageFlags).Any());
            });
            return Events(matched, forcedDateFlag, stageFlags);
        }

        private List<LovePlusFriendProgressAnomaly> BuildAnomalies()
        {
            var list = new List<LovePlusFriendProgressAnomaly>();
            if (RuntimeInfo != null && (!string.IsNullOrEmpty(RuntimeInfo.VmError) ||
                string.Equals(RuntimeInfo.VmStatus, "Faulted", StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Error,
                    Title = "剧情虚拟机报错",
                    Detail = $"{RuntimeInfo.FormatScriptHeadline()} · {RuntimeInfo.VmError ?? RuntimeInfo.VmStatus}"
                });
            }

            if (Relationship.affection_stage < 18 && Relationship.native_candidate_score >= Relationship.affection_cap)
            {
                var next = Stages[Relationship.affection_stage];
                var routes = next.Events.Count > 0
                    ? string.Join(" / ", next.Events.Select(e => e.DisplayRoute).Distinct())
                    : "无直接STAT入口";
                var missing = next.Events.SelectMany(e => e.Alternatives.FirstOrDefault() ?? Array.Empty<LovePlusFriendProgressCheck>())
                    .Where(c => c.Satisfied == false).Select(c => c.Label).Distinct().Take(2).ToArray();
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Warning,
                    Title = $"{GirlName}好感已达当前上限（{Relationship.native_candidate_score}/{Relationship.affection_cap}）",
                    Detail = $"需先推进阶段 {next.Stage}（{routes}）才能解锁上限 {next.Cap}" +
                        (missing.Length > 0 ? "；当前缺：" + string.Join("；", missing) : "")
                });
            }

            for (var g = 0; g < 3; g++)
            {
                if (owner.ScenarioState.ReadBitFlag(LovePlusFriendModeNativeContract.ForcedDateFlags[g]) != 0)
                {
                    list.Add(new LovePlusFriendProgressAnomaly
                    {
                        Severity = LovePlusFriendProgressSeverity.Info,
                        Title = $"{Names[g]}有待执行强制约会",
                        Detail = $"标志 [{LovePlusFriendModeNativeContract.ForcedDateFlags[g]:x8}] 已置位，下次休校日/周日日程将锁定为约会"
                    });
                }
            }

            if (Day >= 90 && Snapshot.lover_girl < 0)
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Warning,
                    Title = $"临近 100 天期限（当前第 {Day} 天）",
                    Detail = "朋友模式超过第 100 天仍未告白将触发无告白结局"
                });
            }

            if (Relationship.mail_qualification_kind > 0 && !Relationship.mail_446_received)
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Warning,
                    Title = $"{GirlName}已具联系资格但未收到446邮件",
                    Detail = $"资格类型={Relationship.mail_qualification_kind}，已通知={Relationship.mail_contact_notified}，待发邮件={Snapshot.pending_mail.Length}"
                });
            }
            else if (Relationship.mail_446_received && !Relationship.mail_448_received)
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"{GirlName}已收446，等待夜间后续邮件448",
                    Detail = $"发信菜单={(Relationship.mail_menu_enabled ? "已开" : "未开")}，待发队列={Snapshot.pending_mail.Length}"
                });
            }

            if (Snapshot.pending_mail.Length > 0)
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"待发邮件队列中有 {Snapshot.pending_mail.Length} 封邮件",
                    Detail = $"elapsed={Snapshot.pending_mail_elapsed_units}，suppressNextPulse={Snapshot.pending_mail_suppress_next_pulse}"
                });
            }

            if (RuntimeInfo?.IsPlayingScenario == true)
            {
                list.Add(new LovePlusFriendProgressAnomaly
                {
                    Severity = LovePlusFriendProgressSeverity.Info,
                    Title = $"剧情播放中：{RuntimeInfo.CurrentScript ?? "未知脚本"}",
                    Detail = "悬停于剧情VM时系统禁止中途写盘，关闭本窗口后将继续播放"
                });
            }

            return list;
        }

        private IEnumerable<LovePlusFriendDebugConditionPath> Paths(string pattern) =>
            database.DebugPaths("condition_" + string.Format(pattern, Codes[Girl]));

        private IReadOnlyList<LovePlusFriendProgressEvent> Events(
            IEnumerable<LovePlusFriendDebugConditionPath> paths,
            uint forcedDateFlag = 0,
            uint[] stageFlagsForCallee = null)
        {
            // Select this player's TYPE and actual normal/Retrospect owner. Keep
            // every other guard and every OR alternative; no score/flag injection.
            return paths.Where(path => path.Predicates.All(index =>
                !(database.Predicates[index].Selector is 59 or 60 or 61 or 114) || Check(index).Satisfied != false))
                .GroupBy(p => p.Result.Token).Select(group =>
                {
                    var token = group.Key;
                    var offered = owner.StoryMode.CurrentDaySchedule?.Slots.SelectMany(s =>
                        s.Candidates.Where(c => c.EventState.Token == token)
                            .Select(c => SlotName(s.Slot) + (s.CommittedCandidate == c ? "（已选）" : "（未选）"))).Distinct().ToArray();
                    Routes.TryGetValue(token, out var route);
                    string calleeRoute = null;
                    if (route != null && stageFlagsForCallee != null &&
                        !route.PossibleSetFlags.Intersect(stageFlagsForCallee).Any())
                    {
                        var callees = route.CalleeStageWriters
                            .Where(c => c.PossibleSetFlags.Intersect(stageFlagsForCallee).Any())
                            .Select(c => c.ShortLabel)
                            .Distinct()
                            .ToArray();
                        if (callees.Length > 0) calleeRoute = CompactCalleeLabels(callees);
                    }
                    return new LovePlusFriendProgressEvent
                    {
                        Token = token,
                        Route = route != null ? route.Label : $"token {token:x16}（路由来源未知）",
                        CalleeRoute = calleeRoute,
                        IsDateInvitation = forcedDateFlag != 0 && route != null && route.PossibleSetFlags.Contains(forcedDateFlag),
                        MinimumScore = group.SelectMany(p => p.Predicates).Select(i => database.Predicates[i])
                            .Where(p => p.Selector == 104 + Girl && p.Operand == 2 && p.Argument < 19)
                            .Select(p => LovePlusFriendModeNativeContract.FriendModeAffectionCaps[Girl][p.Argument])
                            .DefaultIfEmpty(0).Min(),
                        IsOfferedToday = offered?.Length > 0,
                        Offered = offered?.Length > 0 ? "已在日程提供：" + string.Join("、", offered) : "当前日程目录未提供此事件",
                        Alternatives = group.Select(p => p.Predicates.Select(Check)
                            .Where(c => database.Predicates[c.Predicate].Selector is not (0 or 13) &&
                                (database.Predicates[c.Predicate].Selector != 6 || c.Satisfied != true)).ToArray())
                            .OrderBy(path => path.Count(c => c.Satisfied != true)).ToArray()
                    };
                }).OrderBy(ev => ev.MinimumScore).ThenBy(ev => ev.Token).ToArray();
        }

        private static string CompactCalleeLabels(string[] labels)
        {
            if (labels.Length <= 2) return string.Join(" / ", labels);
            var prefix = labels[0].Split('/')[0];
            if (labels.All(l => l.StartsWith(prefix + "/object", StringComparison.Ordinal)))
            {
                var nums = labels.Select(l => l.Substring((prefix + "/object").Length)).ToArray();
                return $"{prefix}/object{nums[0]}..{nums[nums.Length - 1]}";
            }
            return string.Join(" / ", labels);
        }

        private static string StripScriptPrefix(string owner)
        {
            if (string.IsNullOrEmpty(owner)) return owner;
            const string prefix = "lp2:script:";
            return owner.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? owner.Substring(prefix.Length) : owner;
        }

        private LovePlusFriendProgressCheck Check(ushort index)
        {
            if (checks.TryGetValue(index, out var cached)) return cached;
            var predicate = database.Predicates[index];
            bool? satisfied = null;
            if (predicate.Selector != 194 && LovePlusFriendConditionContext.SupportsSelector(predicate.Selector))
                satisfied = context.Evaluate(predicate);
            var result = new LovePlusFriendProgressCheck
            { Predicate = index, Label = Describe(predicate), Satisfied = satisfied };
            checks.Add(index, result);
            return result;
        }

        private string Describe(LovePlusFriendConditionPredicate p)
        {
            var argument = p.Argument;
            var op = p.Operand >= 0 && p.Operand < 6 ? new[] { "=", "≠", "≥", "≤", ">", "<" }[p.Operand] : $"op{p.Operand}";
            var inverse = p.Operand == 1 ? "不属于：" : "";
            if (p.Selector is 18 or 19 or 22 or 23 or 26 or 27)
            {
                var actual = owner.ScenarioState.ReadBitFlag(argument);
                for (var girl = 0; girl < 3; girl++)
                {
                    if (argument == LovePlusFriendModeNativeContract.ForcedDateFlags[girl])
                        return Names[girl] + (p.AuxiliaryArgument == 1 ? "有待执行约会" : "没有待执行约会");
                    for (var stage = 0; stage < 18; stage++)
                        if (LovePlusFriendModeNativeContract.AffectionStageFlags[girl][stage].Contains(argument))
                            return $"{Names[girl]}阶段{stage + 1}的剧情标记{(p.AuxiliaryArgument == 1 ? "已置位" : "未置位")} [{argument:x8}]，当前{actual}";
                }
                return $"剧情标记 [{argument:x8}] {(p.AuxiliaryArgument == 1 ? "已置位" : "未置位")}，当前{actual}";
            }
            if (p.Selector is 21 or 25 or 29 or 33)
                return $"时间标记 [{argument:x8}] {(p.AuxiliaryArgument == 1 ? "有效" : "无效")}（按当前游戏日／时段）";
            if (p.Selector is 104 or 105 or 106)
            {
                var girl = p.Selector - 104;
                var relation = owner.Progression.Relationship((uint)girl);
                var cap = argument < 19 ? LovePlusFriendModeNativeContract.FriendModeAffectionCaps[girl][argument] : -1;
                return $"{Names[girl]}条件阶段 {op} {argument}（好感门槛{cap}，当前{relation.NativeCandidateScore}；需已认识且未拒绝）";
            }
            if (p.Selector is 59 or 60 or 61)
                return $"{Names[p.Selector - 59]}性格 {op} TYPE-{(char)('A' + argument)}";
            if (p.Selector == 35)
            {
                var names = new Dictionary<uint, string> { [1] = "上午08点", [2] = "下午12点", [3] = "傍晚15点", [4] = "夜间19点",
                    [13] = "上午／傍晚", [14] = "上午至傍晚", [15] = "下午／傍晚", [16] = "上午至夜间", [17] = "上午／下午", [19] = "傍晚／夜间" };
                return "时段" + inverse + (names.TryGetValue(argument, out var name) ? name : $"原组{argument}");
            }
            if (p.Selector == 44)
            {
                var days = new[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日", "周一至周五", "非周日", "周日或非周六", "休校日（周日）" };
                return "游戏星期" + inverse + (argument < days.Length ? days[argument] : $"原组{argument}");
            }
            if (p.Selector is 1 or 2)
            {
                var actions = new Dictionary<uint, string> { [8] = "打工(0e／11)", [9] = "外出／剧情决定(02)", [17] = "预习复习(03)",
                    [18] = "运动(04)", [19] = "睡觉(05)", [20] = "普通外出(06)", [29] = "强制约会(18)" };
                return (p.Selector == 1 ? "行动" : "前一行动") + inverse +
                    (actions.TryGetValue(argument, out var action) ? action : $"原行动组{argument}");
            }
            if (p.Selector is 85 or 86 or 87 or 88)
                return $"{new[] { "运动", "知识", "感性", "魅力" }[p.Selector - 85]} {op} {unchecked((short)argument)}";
            if (p.Selector == 101) return $"朋友模式一基日数 {op} {argument}（当前{Day}）";
            if (p.Selector == 114) return argument == 1 ? "回想保存类型" : "普通朋友模式保存类型";
            if (p.Selector == 194) return "随机概率条件（只读窗口不抽取，结果未知）";
            return $"原条件 {p.Selector} {op} {argument}，aux={p.AuxiliaryArgument} [COND#{p.Index}]";
        }

        public static string DayName(int value) => new[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" }[value % 7];
        public static string SlotName(int value) => new[] { "上午", "下午", "傍晚", "夜间" }[value];
        public static string ActionName(byte category) => category == 2 ? "外出／剧情决定(02)" :
            category == 0 ? "未确认行动" : LovePlusOriginalActionDisplayCatalog.ForCategory(category) + $"({category:x2})";
    }

    public sealed class LovePlusLoverDebugAppointment
    {
        public int Index { get; set; }
        public int Status { get; set; }
        public DateTime Date { get; set; }
        public int Spot { get; set; }
    }

    public sealed class LovePlusLoverDebugData
    {
        public bool IsSkipMode { get; set; }
        public string ModeTag => IsSkipMode ? "SKIP" : "REAL";
        public int GirlId { get; set; }
        public string GirlName { get; set; }
        public int CharacterType { get; set; }
        public int Friendship { get; set; }
        public int FriendshipRank { get; set; }
        public int Feeling { get; set; }
        public int FeelingLevel { get; set; }
        public bool HasWallet { get; set; }
        public int WalletBalance { get; set; }
        public int ActiveCurrent { get; set; }
        public int ActiveEffective { get; set; }
        public int ActiveMaximum { get; set; }
        public int[] Abilities { get; set; } = new int[4];
        public DateTime GameClock { get; set; }
        public DateTime DeviceClock { get; set; }
        public TimeSpan ClockOffset { get; set; }
        public DateTime? RelationshipStartedDate { get; set; }
        public int RelationshipDays { get; set; }
        public uint SkipDayOrdinal { get; set; }
        public int SkipWeekday { get; set; }
        public int SkipSlot { get; set; }
        public bool RoomLightOff { get; set; }
        public LovePlusLoverDebugAppointment[] Appointments { get; set; } =
            Array.Empty<LovePlusLoverDebugAppointment>();
        public LovePlusFriendProgressRuntimeInfo RuntimeInfo { get; set; }
        public LovePlusFriendProgressAnomaly[] Anomalies { get; set; } =
            Array.Empty<LovePlusFriendProgressAnomaly>();

        public string TypeLabel
        {
            get
            {
                var mode = GirlId >= 0 && GirlId < 3
                    ? LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)GirlId, CharacterType)
                    : -1;
                return mode >= 0 && mode <= 2 ? $"TYPE-{(char)('A' + mode)} (raw {CharacterType})" : $"raw {CharacterType}";
            }
        }

        public string BuildBugReportText()
        {
            var abilityNames = new[] { "运动", "知识", "感性", "魅力" };
            var sb = new StringBuilder();
            sb.AppendLine($"=== LovePlus 恋人模式 ({ModeTag}) Debug 诊断报告 ===");
            if (!string.IsNullOrEmpty(RuntimeInfo?.AppVersion) || !string.IsNullOrEmpty(RuntimeInfo?.DeviceLabel))
                sb.AppendLine($"版本/设备: {RuntimeInfo?.AppVersion ?? "?"} | {RuntimeInfo?.DeviceLabel ?? "?"}");
            sb.AppendLine($"存档: {RuntimeInfo?.SaveSlot ?? "?"} (rev {RuntimeInfo?.SaveRevision ?? 0}) | 模式: {ModeTag} | 画面: {RuntimeInfo?.ScreenLabel ?? "?"}");
            sb.AppendLine($"女友: {GirlName} | 性格: {TypeLabel} | 交往第 {RelationshipDays} 天 (始于 {RelationshipStartedDate?.ToString("yyyy-MM-dd") ?? "?"})");
            sb.AppendLine($"游戏时间: {GameClock:yyyy-MM-dd HH:mm} ({LovePlusFriendProgressDebug.DayName((int)GameClock.DayOfWeek)}) | 手机时间: {DeviceClock:yyyy-MM-dd HH:mm}");
            if (IsSkipMode)
                sb.AppendLine($"Skip进度: 第{SkipDayOrdinal}日目 · {LovePlusFriendProgressDebug.DayName(SkipWeekday)} · {LovePlusFriendProgressDebug.SlotName(Math.Clamp(SkipSlot, 0, 3))}");
            else if (Math.Abs(ClockOffset.TotalMinutes) >= 1)
                sb.AppendLine($"时间偏移: {(ClockOffset >= TimeSpan.Zero ? "+" : "-")}{Math.Abs((int)ClockOffset.TotalDays)}天 {Math.Abs(ClockOffset.Hours):00}:{Math.Abs(ClockOffset.Minutes):00}");

            if (RuntimeInfo?.IsPlayingScenario == true)
            {
                sb.AppendLine($"当前剧情: {RuntimeInfo.FormatScriptHeadline()}");
                if (RuntimeInfo.CallChain?.Length > 1)
                    sb.AppendLine($"调用链: {string.Join(" -> ", RuntimeInfo.CallChain)}");
                if (!string.IsNullOrEmpty(RuntimeInfo.CurrentRouteToken))
                    sb.AppendLine($"路由Token: {RuntimeInfo.CurrentRouteToken} | 活动事件: {RuntimeInfo.ActiveEventId ?? "-"}");
                sb.AppendLine($"VM: {RuntimeInfo.VmStatus ?? "?"} | 步骤={RuntimeInfo.ExecutedSteps}" +
                    (string.IsNullOrEmpty(RuntimeInfo.PendingTicketKind)
                        ? ""
                        : $" | 等待={RuntimeInfo.PendingTicketKind}({RuntimeInfo.PendingTicketPayload}) {RuntimeInfo.PendingTicketLabel}"));
                if (!string.IsNullOrEmpty(RuntimeInfo.VmError))
                    sb.AppendLine($"VM异常: {RuntimeInfo.VmError}");
            }

            sb.AppendLine();
            sb.AppendLine("--- 核心数值 ---");
            sb.AppendLine($"好感度: {Friendship} (Rank {FriendshipRank}) | 心情: {Feeling} (Lv{FeelingLevel})");
            sb.AppendLine($"金钱: {(HasWallet ? WalletBalance.ToString() : "无")} | 行动力: {ActiveEffective}/{ActiveMaximum} (raw {ActiveCurrent}) | 熄灯: {(RoomLightOff ? "是" : "否")}");
            sb.AppendLine("属性: " + string.Join(" | ", Enumerable.Range(0, 4).Select(i =>
                $"{abilityNames[i]}:{Abilities[i]}({LovePlusAbilityDisplay.GetHeartCount(Abilities[i])}心)")));

            if (Appointments.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 约会约定 ---");
                foreach (var a in Appointments)
                    sb.AppendLine($"约定 {a.Index + 1}: {a.Date:yyyy-MM-dd HH:mm} | 地点 {a.Spot} | 状态 {a.Status}");
            }

            if (Anomalies.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 体检发现 ---");
                foreach (var a in Anomalies)
                    sb.AppendLine($"[{a.Severity}] {a.Title}: {a.Detail}");
            }

            if (RuntimeInfo?.ObservedChanges?.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine("--- 最近状态变更 (最多10条) ---");
                foreach (var ch in RuntimeInfo.ObservedChanges.Reverse().Take(10))
                {
                    var origin = !string.IsNullOrEmpty(ch.script_owner)
                        ? $"{ch.script_owner.Replace("lp2:script:", "")}/object{ch.script_object}"
                        : (ch.host_writer ?? ch.source);
                    var delta = ch.has_numeric_delta ? $" ({(ch.numeric_delta >= 0 ? "+" : "")}{ch.numeric_delta})" : "";
                    sb.AppendLine($"#{ch.sequence} [{origin}] {ch.path}: {ch.before} -> {ch.after}{delta}");
                }
            }
            return sb.ToString().TrimEnd();
        }
    }

    public sealed class LovePlusRoomDebugEditRequest
    {
        public bool IsLoverMode { get; set; }
        public bool IsSkipMode { get; set; }
        public int Girl { get; set; }
        public int[] Abilities { get; set; } = new int[4];
        public int CharacterType { get; set; }
        public int Affection { get; set; }
        public int Feeling { get; set; }
        public int? Money { get; set; }
        public int? ActiveEnergy { get; set; }
        public int? FriendDay { get; set; }
        public int? FriendDayPart { get; set; }
        public DateTime? FriendOriginalDate { get; set; }
        public int? FriendDayKind { get; set; }
        public DateTime? LoverClock { get; set; }
        public bool FollowDeviceClock { get; set; }
        public int? SkipWeekday { get; set; }
        public int? SkipSlot { get; set; }
    }
}
