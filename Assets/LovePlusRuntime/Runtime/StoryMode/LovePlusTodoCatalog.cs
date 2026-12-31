using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum LovePlusTodoHeroine
    {
        Manaka,
        Rinko,
        Nene
    }

    public enum LovePlusTodoLifecycle
    {
        Active,
        Finished,
        Failed,
        Cancelled
    }

    public sealed class LovePlusTodoDefinition
    {
        private readonly string explicitTitle;
        private readonly string explicitDescription;

        public LovePlusTodoDefinition(
            int questId,
            LovePlusTodoHeroine heroine,
            string title,
            string description,
            int faceIndex)
        {
            if (faceIndex < 0 || faceIndex > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(faceIndex));
            }
            QuestId = questId;
            Heroine = heroine;
            explicitTitle = title ?? throw new ArgumentNullException(nameof(title));
            explicitDescription = description ?? throw new ArgumentNullException(nameof(description));
            FaceIndex = faceIndex;
        }

        internal LovePlusTodoDefinition(
            int questId,
            LovePlusTodoHeroine heroine,
            int faceIndex)
        {
            if (faceIndex < 0 || faceIndex > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(faceIndex));
            }
            QuestId = questId;
            Heroine = heroine;
            FaceIndex = faceIndex;
        }

        public int QuestId { get; }
        public LovePlusTodoHeroine Heroine { get; }
        private string cachedTitle;
        private string cachedDescription;
        public string Title => explicitTitle ?? LovePlusTodoCatalog.ResolveCachedNativeTitle(QuestId, ref cachedTitle);
        public string Description => explicitDescription ?? LovePlusTodoCatalog.ResolveCachedNativeDescription(QuestId, ref cachedDescription);
        public int FaceIndex { get; }
    }

    public sealed class LovePlusTodoSnapshot
    {
        public LovePlusTodoSnapshot(
            LovePlusTodoDefinition definition,
            LovePlusTodoLifecycle lifecycle,
            int actionCount,
            int? deadlineDifference,
            bool isNew,
            DateTime? completionDate = null,
            DateTime? deadlineDate = null,
            byte loverNoticeState = 0)
        {
            Definition = definition;
            Lifecycle = lifecycle;
            ActionCount = actionCount;
            DeadlineDifference = deadlineDifference;
            IsNew = isNew;
            CompletionDate = completionDate;
            DeadlineDate = deadlineDate;
            LoverNoticeState = loverNoticeState;
        }

        public LovePlusTodoDefinition Definition { get; }
        public LovePlusTodoLifecycle Lifecycle { get; }
        public int ActionCount { get; }
        public int? DeadlineDifference { get; }
        public bool IsNew { get; }
        public DateTime? CompletionDate { get; }
        public DateTime? DeadlineDate { get; }
        public byte LoverNoticeState { get; }
    }

    /// <summary>
    /// User-facing projection of the 45 Friend quest records recovered from
    /// quest.btbl and code.bin. The source record remains the single owner of
    /// lifecycle, deadline and points; this class only supplies localized UI
    /// copy and portable per-state unread markers.
    /// </summary>
    public static class LovePlusTodoCatalog
    {
        private const ushort NativeTitleCategory = 0x6000;
        private const ushort NativeDescriptionCategory = 0x6001;

        private static readonly LovePlusTodoDefinition[] Definitions = BuildDefinitions();

        private static LovePlusTodoDefinition[] BuildDefinitions()
        {
            var list = new List<LovePlusTodoDefinition>(45);
            for (var id = 120; id <= 134; id++)
                list.Add(new LovePlusTodoDefinition(id, LovePlusTodoHeroine.Manaka, 1));
            for (var id = 140; id <= 154; id++)
                list.Add(new LovePlusTodoDefinition(id, LovePlusTodoHeroine.Rinko, 2));
            for (var id = 160; id <= 174; id++)
                list.Add(new LovePlusTodoDefinition(id, LovePlusTodoHeroine.Nene, 3));
            return list.ToArray();
        }

        internal static string ResolveNativeTitle(int questId) =>
            ResolveNativeText(NativeTitleCategory, questId, $"ToDo #{questId}", out _);

        internal static string ResolveNativeDescription(int questId) =>
            ResolveNativeText(NativeDescriptionCategory, questId, $"ToDo #{questId}", out _);

        internal static string ResolveCachedNativeTitle(int questId, ref string cache)
        {
            if (!string.IsNullOrEmpty(cache)) return cache;
            var resolved = ResolveNativeText(NativeTitleCategory, questId, $"ToDo #{questId}", out var fromCatalog);
            if (fromCatalog) cache = resolved;
            return resolved;
        }

        internal static string ResolveCachedNativeDescription(int questId, ref string cache)
        {
            if (!string.IsNullOrEmpty(cache)) return cache;
            var resolved = ResolveNativeText(NativeDescriptionCategory, questId, $"ToDo #{questId}", out var fromCatalog);
            if (fromCatalog) cache = resolved;
            return resolved;
        }

        private static string ResolveNativeText(ushort category, int questId, string fallback, out bool fromCatalog)
        {
            var catalog = LovePlusFriendMailTextCatalog.TryLoadFromResources();
            if (catalog == null)
            {
                fromCatalog = false;
                return fallback;
            }
            var resolved = catalog.Resolve(category, questId);
            if (string.IsNullOrEmpty(resolved))
            {
                fromCatalog = false;
                return fallback;
            }
            fromCatalog = true;
            return resolved;
        }

        public static IReadOnlyList<LovePlusTodoDefinition> All => Definitions;

        public static IReadOnlyList<LovePlusTodoSnapshot> Active(
            ScenarioGameState state,
            int currentGameDay) => Build(state, currentGameDay, true);

        public static IReadOnlyList<LovePlusTodoSnapshot> History(
            ScenarioGameState state,
            int currentGameDay) => Build(state, currentGameDay, false);

        public static bool HasNew(ScenarioGameState state, int currentGameDay) =>
            Active(state, currentGameDay).Concat(History(state, currentGameDay))
                .Any(item => item.IsNew);

        public static void MarkSeen(ScenarioGameState state, LovePlusTodoSnapshot item) =>
            TryMarkSeen(state, item);

        public static bool TryMarkSeen(ScenarioGameState state, LovePlusTodoSnapshot item)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (item == null) throw new ArgumentNullException(nameof(item));
            var signature = SeenSignature(item.Lifecycle, item.ActionCount);
            if (LovePlusFriendQuestState.ReadSeenState(state, item.Definition.QuestId) == signature)
                return false;
            LovePlusFriendQuestState.MarkSeen(state, item.Definition.QuestId, signature);
            return true;
        }

        private static IReadOnlyList<LovePlusTodoSnapshot> Build(
            ScenarioGameState state,
            int currentGameDay,
            bool active)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (currentGameDay < 0) throw new ArgumentOutOfRangeException(nameof(currentGameDay));
            var result = new List<LovePlusTodoSnapshot>();
            foreach (var definition in Definitions)
            {
                if (!TryReadLifecycle(state, definition.QuestId, out var lifecycle) ||
                    (lifecycle == LovePlusTodoLifecycle.Active) != active)
                {
                    continue;
                }
                int? deadline = null;
                if (LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                        state, definition.QuestId, currentGameDay, out var difference))
                {
                    deadline = difference;
                }
                var actionCount = LovePlusFriendQuestState.ReadActionCount(state, definition.QuestId);
                var signature = SeenSignature(lifecycle, actionCount);
                DateTime? completionDate = null;
                if (lifecycle == LovePlusTodoLifecycle.Finished &&
                    LovePlusFriendQuestState.TryGetCompletionDate(state, definition.QuestId, out var completedOn))
                    completionDate = completedOn;
                result.Add(new LovePlusTodoSnapshot(
                    definition,
                    lifecycle,
                    actionCount,
                    deadline,
                    LovePlusFriendQuestState.ReadSeenState(state, definition.QuestId) != signature,
                    completionDate));
            }
            return result;
        }

        private static bool TryReadLifecycle(
            ScenarioGameState state,
            int questId,
            out LovePlusTodoLifecycle lifecycle)
        {
            if (LovePlusFriendQuestState.IsFinished(state, questId))
            {
                lifecycle = LovePlusTodoLifecycle.Finished;
                return true;
            }
            if (LovePlusFriendQuestState.IsCancelled(state, questId))
            {
                lifecycle = LovePlusTodoLifecycle.Cancelled;
                return true;
            }
            if (LovePlusFriendQuestState.IsFailed(state, questId))
            {
                lifecycle = LovePlusTodoLifecycle.Failed;
                return true;
            }
            if (LovePlusFriendQuestState.IsActive(state, questId))
            {
                lifecycle = LovePlusTodoLifecycle.Active;
                return true;
            }
            lifecycle = default;
            return false;
        }

        private static uint SeenSignature(LovePlusTodoLifecycle lifecycle, int actionCount) =>
            LovePlusFriendQuestState.SeenProgressSignature((uint)lifecycle + 1u, actionCount);

        private static LovePlusTodoDefinition Todo(
            int id,
            LovePlusTodoHeroine heroine,
            string title,
            string description,
            int faceIndex = 0) => new LovePlusTodoDefinition(
                id,
                heroine,
                title,
                description,
                faceIndex == 0 ? checked((int)heroine + 1) : faceIndex);
    }

    public sealed class LovePlusLoverTodoSyncResult
    {
        internal LovePlusLoverTodoSyncResult(
            bool mutated,
            IReadOnlyList<int> availableQuestIds,
            IReadOnlyList<int> expiredQuestIds,
            IReadOnlyList<int> cancelledReservedQuestIds,
            IReadOnlyList<int> completedNoticeQuestIds,
            IReadOnlyList<int> newlyOfferedQuestIds,
            bool hasNewAvailable)
        {
            Mutated = mutated;
            AvailableQuestIds = availableQuestIds;
            ExpiredQuestIds = expiredQuestIds;
            CancelledReservedQuestIds = cancelledReservedQuestIds;
            CompletedNoticeQuestIds = completedNoticeQuestIds;
            NewlyOfferedQuestIds = newlyOfferedQuestIds;
            HasNewAvailable = hasNewAvailable;
        }

        public bool Mutated { get; }
        public IReadOnlyList<int> AvailableQuestIds { get; }
        public IReadOnlyList<int> ExpiredQuestIds { get; }
        public IReadOnlyList<int> CancelledReservedQuestIds { get; }
        public IReadOnlyList<int> CompletedNoticeQuestIds { get; }
        public IReadOnlyList<int> NewlyOfferedQuestIds { get; }
        public bool HasNewAvailable { get; }
    }

    /// <summary>
    /// Original Lover Mode MenuQuest / Home ToDo runtime (FUN_003c40a8,
    /// FUN_003c4210, FUN_003c3c48, FUN_0040e4e4 + vtable 0x0081d944/0x0040edbc,
    /// FUN_003c45ac, FUN_003c0ba0, FUN_003bff2c, FUN_003c0ed8).
    /// </summary>
    public static class LovePlusLoverTodoRuntime
    {
        public const uint NoticeFlagStart = 0x04000821u;
        private const uint PendingExpiredQuestKey = 0xa5f2d010u;
        private const uint PendingCancelledReservedQuestKey = 0xa5f2d011u;
        private static readonly string[] GirlCodes = { "tkn", "kby", "ang" };
        private static readonly int[] NoticeCanonicalIds =
        {
            1, 2, 3, 4, 5, 13, 14, 15, 16, 17, 18, 19, 116, 117, 118, 119, 135, 136, 137, 138
        };

        // Exact DAT_007cb878[0..2] (token -> questId) tables from code.bin 0x007cb498..0x007cb858.
        private static readonly (int QuestId, ulong Token)[][] OfferTokenTables =
        {
            new[]
            {
                (1, 0x1003cb000a00000bUL), (2, 0x1003cb001400000bUL), (3, 0x1003cb001e00000bUL),
                (4, 0x1003cb002800000bUL), (5, 0x1003cb003200000bUL), (13, 0x1003cb008200000bUL),
                (14, 0x1003cb008c00000bUL), (15, 0x1003cb009600000bUL), (16, 0x1003cb00a000000bUL),
                (17, 0x1003cb00aa00000bUL), (18, 0x1003cb00b400000bUL), (19, 0x1003cb00be00000bUL),
                (116, 0x1003cb0488000002UL), (117, 0x1003cb0492000002UL), (118, 0x1003cb049c000002UL),
                (119, 0x1003cb04a6000002UL), (135, 0x1403cb0546000002UL), (136, 0x1403cb0550000002UL),
                (137, 0x1403cb055a000002UL), (138, 0x1403cb0564000002UL)
            },
            new[]
            {
                (155, 0x0b03cb0546000002UL), (156, 0x0b03cb0550000002UL), (157, 0x0b03cb055a000002UL),
                (158, 0x0b03cb0564000002UL), (1, 0x1003cb000a00000bUL), (2, 0x1003cb001400000bUL),
                (3, 0x1003cb001e00000bUL), (4, 0x1003cb002800000bUL), (5, 0x1003cb003200000bUL),
                (13, 0x1003cb008200000bUL), (14, 0x1003cb008c00000bUL), (15, 0x1003cb009600000bUL),
                (16, 0x1003cb00a000000bUL), (17, 0x1003cb00aa00000bUL), (18, 0x1003cb00b400000bUL),
                (19, 0x1003cb00be00000bUL), (116, 0x1003cb0488000002UL), (117, 0x1003cb0492000002UL),
                (118, 0x1003cb049c000002UL), (119, 0x1003cb04a6000002UL)
            },
            new[]
            {
                (175, 0x0103cb0546000002UL), (176, 0x0103cb0550000002UL), (177, 0x0103cb055a000002UL),
                (178, 0x0103cb0564000002UL), (1, 0x1003cb000a00000bUL), (2, 0x1003cb001400000bUL),
                (3, 0x1003cb001e00000bUL), (4, 0x1003cb002800000bUL), (5, 0x1003cb003200000bUL),
                (13, 0x1003cb008200000bUL), (14, 0x1003cb008c00000bUL), (15, 0x1003cb009600000bUL),
                (16, 0x1003cb00a000000bUL), (17, 0x1003cb00aa00000bUL), (18, 0x1003cb00b400000bUL),
                (19, 0x1003cb00be00000bUL), (116, 0x1003cb0488000002UL), (117, 0x1003cb0492000002UL),
                (118, 0x1003cb049c000002UL), (119, 0x1003cb04a6000002UL)
            }
        };

        private static readonly LovePlusTodoDefinition[][] DefinitionsByGirl =
        {
            BuildGirlDefinitions(0),
            BuildGirlDefinitions(1),
            BuildGirlDefinitions(2)
        };

        private static LovePlusTodoDefinition[] BuildGirlDefinitions(int loverGirl)
        {
            var heroine = (LovePlusTodoHeroine)loverGirl;
            var list = new List<LovePlusTodoDefinition>(20);
            for (var questId = 1; questId <= 200; questId++)
            {
                if (IsLoverMenuQuest(questId, loverGirl))
                {
                    list.Add(new LovePlusTodoDefinition(questId, heroine, ResolveNativeFaceIndex(questId)));
                }
            }
            return list.ToArray();
        }

        // FUN_006d54c0: 120..139 -> 1 (Manaka), 140..159 -> 2 (Rinko), 160..179 -> 3 (Nene), others -> 0 (Pic_Icon only).
        public static int ResolveNativeFaceIndex(int questId)
        {
            if (questId >= 120 && questId <= 139) return 1;
            if (questId >= 140 && questId <= 159) return 2;
            if (questId >= 160 && questId <= 179) return 3;
            return 0;
        }

        // FUN_003c40a8
        public static bool IsLoverMenuQuest(int questId, int loverGirl)
        {
            if (loverGirl < 0 || loverGirl > 2) return false;
            if ((questId >= 1 && questId <= 5) ||
                (questId >= 13 && questId <= 19) ||
                (questId >= 116 && questId <= 119))
            {
                return true;
            }
            return loverGirl switch
            {
                0 => questId >= 135 && questId <= 138,
                1 => questId >= 155 && questId <= 158,
                2 => questId >= 175 && questId <= 178,
                _ => false
            };
        }

        public static IReadOnlyList<LovePlusTodoDefinition> Definitions(int loverGirl)
        {
            if (loverGirl < 0 || loverGirl > 2) return Array.Empty<LovePlusTodoDefinition>();
            return DefinitionsByGirl[loverGirl];
        }

        public static LovePlusTodoDefinition FindDefinition(int loverGirl, int questId)
        {
            var list = Definitions(loverGirl);
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].QuestId == questId) return list[i];
            }
            return null;
        }

        // FUN_003c4210
        public static uint NoticeFlagId(int questId, int loverGirl)
        {
            if (!IsLoverMenuQuest(questId, loverGirl)) return 0u;
            var canonical = questId >= 135 ? questId - loverGirl * 20 : questId;
            var index = Array.IndexOf(NoticeCanonicalIds, canonical);
            return index < 0 ? 0u : NoticeFlagStart + (uint)index;
        }

        public static byte ReadNotice(ScenarioGameState state, int questId, int loverGirl)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var flag = NoticeFlagId(questId, loverGirl);
            return flag == 0u ? (byte)0 : unchecked((byte)state.ReadU8Flag(flag));
        }

        public static void WriteNotice(ScenarioGameState state, int questId, int loverGirl, byte value)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var flag = NoticeFlagId(questId, loverGirl);
            if (flag != 0u) state.WriteU8Flag(flag, value);
        }

        // FUN_003c3c48
        public static int PointsForQuest(int questId)
        {
            if (questId >= 1 && questId <= 5) return 15;
            if (questId >= 13 && questId <= 19) return 20;
            if ((questId >= 116 && questId <= 119) ||
                (questId >= 135 && questId <= 138) ||
                (questId >= 155 && questId <= 158) ||
                (questId >= 175 && questId <= 178))
            {
                return 10;
            }
            return 4;
        }

        public static int ArrangementDays(int questId)
        {
            LovePlusFriendQuestNativeTable.ReadDeadlineEntry(questId, out _, out var delay);
            return delay;
        }

        // Subclass vtable DAT_0081d944 method 0x0040edbc: MenuQuest availability
        // bypasses time-of-day selectors 35/46 and the 20 Lover ToDo notice bytes.
        public static bool EvaluateMenuPredicate(
            LovePlusFriendConditionPredicate predicate,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            if (baseEvaluate == null) throw new ArgumentNullException(nameof(baseEvaluate));
            if (predicate.Selector == 35 || predicate.Selector == 46) return true;
            if (predicate.Selector == 32 && unchecked(predicate.Argument - NoticeFlagStart) < 20u) return true;
            try
            {
                return baseEvaluate(predicate);
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        // FUN_0040e4e4
        public static IReadOnlyList<int> EvaluateAvailableQuestIds(
            ScenarioGameState state,
            int loverGirl,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate,
            LovePlusFriendConditionDatabase database = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2) return Array.Empty<int>();
            var matchedQuests = new HashSet<int>();
            if (baseEvaluate != null)
            {
                if (database == null)
                {
                    try { database = LovePlusFriendConditionDatabase.LoadFromResources(); }
                    catch (System.IO.FileNotFoundException) { database = null; }
                }
                if (database != null)
                {
                    Func<LovePlusFriendConditionPredicate, bool> menuEval =
                        predicate => EvaluateMenuPredicate(predicate, baseEvaluate);
                    var heroineQuery = "condition_971" + GirlCodes[loverGirl] + "_quest";
                    CollectOfferTokens(database, state, heroineQuery, loverGirl, menuEval, matchedQuests);
                    CollectOfferTokens(database, state, "condition_971ply_quest_lover_event", loverGirl, menuEval, matchedQuests);
                }
            }

            var ordered = new List<int>();
            var definitions = DefinitionsByGirl[loverGirl];
            for (var i = 0; i < definitions.Length; i++)
            {
                var questId = definitions[i].QuestId;
                if (ReadNotice(state, questId, loverGirl) == 3 || matchedQuests.Contains(questId))
                {
                    ordered.Add(questId);
                }
            }
            return ordered;
        }

        private static void CollectOfferTokens(
            LovePlusFriendConditionDatabase database,
            ScenarioGameState state,
            string queryName,
            int loverGirl,
            Func<LovePlusFriendConditionPredicate, bool> menuEvaluate,
            ISet<int> output)
        {
            if (!database.ContainsQuery(queryName)) return;
            var hash = LovePlusFriendConditionDatabase.NameHash(queryName);
            var candidates = LovePlusLoverDateEventResolver.MergeQualifiedQueries(
                new[] { hash },
                h => database.Evaluate(h, menuEvaluate, LovePlusFriendConditionDatabase.OriginalResultCount, state.ReadBitFlag),
                filterByHighestPriority: false);
            var table = OfferTokenTables[loverGirl];
            for (var i = 0; i < candidates.Count; i++)
            {
                var token = candidates[i].Token;
                for (var j = 0; j < table.Length; j++)
                {
                    if (table[j].Token != token) continue;
                    if (IsLoverMenuQuest(table[j].QuestId, loverGirl))
                    {
                        output.Add(table[j].QuestId);
                    }
                    break;
                }
            }
        }

        // FUN_003c45ac (Home sync) and FUN_003c0ba0 + FUN_003bff2c (MenuQuest open sync)
        public static LovePlusLoverTodoSyncResult SyncHomeState(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate = null,
            LovePlusFriendConditionDatabase database = null) =>
            SyncCore(state, loverGirl, now, baseEvaluate, database, consumeMenuNotices: false);

        public static LovePlusLoverTodoSyncResult PrepareMenuOpen(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate = null,
            LovePlusFriendConditionDatabase database = null) =>
            SyncCore(state, loverGirl, now, baseEvaluate, database, consumeMenuNotices: true);

        private static LovePlusLoverTodoSyncResult SyncCore(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate,
            LovePlusFriendConditionDatabase database,
            bool consumeMenuNotices)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2)
            {
                return new LovePlusLoverTodoSyncResult(
                    false, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(),
                    Array.Empty<int>(), Array.Empty<int>(), false);
            }

            var mutated = false;
            var hasNewAvailable = false;
            var expired = new List<int>();
            var cancelledReserved = new List<int>();
            var completedNotices = new List<int>();
            var newlyOffered = new List<int>();
            var definitions = DefinitionsByGirl[loverGirl];

            // FUN_003c19c8: consume pending Home expiry / reservation-cancelled notices on MenuQuest open.
            if (consumeMenuNotices)
            {
                var pendingExpired = (int)state.ReadNativeValue(PendingExpiredQuestKey);
                if (pendingExpired > 0)
                {
                    if (IsLoverMenuQuest(pendingExpired, loverGirl)) expired.Add(pendingExpired);
                    state.WriteNativeValue(PendingExpiredQuestKey, 0u);
                    mutated = true;
                }
                var pendingCancelled = (int)state.ReadNativeValue(PendingCancelledReservedQuestKey);
                if (pendingCancelled > 0)
                {
                    if (IsLoverMenuQuest(pendingCancelled, loverGirl)) cancelledReserved.Add(pendingCancelled);
                    state.WriteNativeValue(PendingCancelledReservedQuestKey, 0u);
                    mutated = true;
                }
            }

            for (var i = 0; i < definitions.Length; i++)
            {
                var questId = definitions[i].QuestId;
                var active = LovePlusFriendQuestState.IsActive(state, questId);
                var notice = ReadNotice(state, questId, loverGirl);
                if (!active)
                {
                    if (notice == 3)
                    {
                        WriteNotice(state, questId, loverGirl, 0);
                        mutated = true;
                    }
                    else if (notice == 4)
                    {
                        completedNotices.Add(questId);
                        if (consumeMenuNotices)
                        {
                            WriteNotice(state, questId, loverGirl, 0);
                            mutated = true;
                        }
                        else
                        {
                            hasNewAvailable = true;
                        }
                    }
                }
                else
                {
                    if (notice != 3)
                    {
                        WriteNotice(state, questId, loverGirl, 3);
                        notice = 3;
                        mutated = true;
                    }
                    if (LovePlusFriendQuestState.TryGetDeadlineDate(state, questId, out var dueDate) &&
                        dueDate.Date < now.Date)
                    {
                        if (!expired.Contains(questId)) expired.Add(questId);
                        LovePlusFriendQuestState.FailFromScenario(state, questId);
                        WriteNotice(state, questId, loverGirl, 0);
                        if (!consumeMenuNotices)
                        {
                            state.WriteNativeValue(PendingExpiredQuestKey, (uint)questId);
                        }
                        mutated = true;
                    }
                }
            }

            IReadOnlyList<int> available = Array.Empty<int>();
            if (baseEvaluate != null)
            {
                available = EvaluateAvailableQuestIds(state, loverGirl, baseEvaluate, database);
                var availableSet = new HashSet<int>(available);
                for (var i = 0; i < available.Count; i++)
                {
                    var questId = available[i];
                    var notice = ReadNotice(state, questId, loverGirl);
                    if (notice == 0)
                    {
                        hasNewAvailable = true;
                        if (consumeMenuNotices)
                        {
                            WriteNotice(state, questId, loverGirl, 1);
                            newlyOffered.Add(questId);
                            mutated = true;
                        }
                    }
                    else if (notice == 4)
                    {
                        hasNewAvailable = true;
                    }
                }

                for (var i = 0; i < definitions.Length; i++)
                {
                    var questId = definitions[i].QuestId;
                    if (availableSet.Contains(questId)) continue;
                    var notice = ReadNotice(state, questId, loverGirl);
                    if (notice == 1)
                    {
                        WriteNotice(state, questId, loverGirl, 0);
                        mutated = true;
                    }
                    else if (notice == 2)
                    {
                        if (!cancelledReserved.Contains(questId)) cancelledReserved.Add(questId);
                        WriteNotice(state, questId, loverGirl, 0);
                        if (!consumeMenuNotices)
                        {
                            state.WriteNativeValue(PendingCancelledReservedQuestKey, (uint)questId);
                        }
                        mutated = true;
                    }
                }
            }
            else
            {
                var fallback = new List<int>();
                for (var i = 0; i < definitions.Length; i++)
                {
                    var questId = definitions[i].QuestId;
                    var notice = ReadNotice(state, questId, loverGirl);
                    if (LovePlusFriendQuestState.IsActive(state, questId) || (notice >= 1 && notice <= 3))
                    {
                        fallback.Add(questId);
                    }
                }
                available = fallback;
            }

            return new LovePlusLoverTodoSyncResult(
                mutated, available, expired, cancelledReserved, completedNotices, newlyOffered, hasNewAvailable);
        }

        public static bool HasNew(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            Func<LovePlusFriendConditionPredicate, bool> baseEvaluate = null,
            LovePlusFriendConditionDatabase database = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2) return false;
            var pendingExp = (int)state.ReadNativeValue(PendingExpiredQuestKey);
            if (pendingExp > 0 && IsLoverMenuQuest(pendingExp, loverGirl)) return true;
            var pendingCan = (int)state.ReadNativeValue(PendingCancelledReservedQuestKey);
            if (pendingCan > 0 && IsLoverMenuQuest(pendingCan, loverGirl)) return true;
            var definitions = DefinitionsByGirl[loverGirl];
            for (var i = 0; i < definitions.Length; i++)
            {
                var questId = definitions[i].QuestId;
                var notice = ReadNotice(state, questId, loverGirl);
                if (notice == 4) return true;
                if (LovePlusFriendQuestState.IsActive(state, questId) &&
                    LovePlusFriendQuestState.TryGetDeadlineDate(state, questId, out var dueDate) &&
                    dueDate.Date < now.Date)
                {
                    return true;
                }
            }
            if (History(state, loverGirl).Any(item => item.IsNew)) return true;
            if (baseEvaluate == null) return false;
            var available = EvaluateAvailableQuestIds(state, loverGirl, baseEvaluate, database);
            var availableSet = new HashSet<int>(available);
            for (var i = 0; i < available.Count; i++)
            {
                var notice = ReadNotice(state, available[i], loverGirl);
                if (notice == 0 || notice == 4) return true;
            }
            for (var i = 0; i < definitions.Length; i++)
            {
                var questId = definitions[i].QuestId;
                if (!availableSet.Contains(questId) && ReadNotice(state, questId, loverGirl) == 2)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool TryFindCurrentOrReserved(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            out LovePlusTodoSnapshot snapshot)
        {
            snapshot = null;
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2) return false;
            var pendingExp = (int)state.ReadNativeValue(PendingExpiredQuestKey);
            if (pendingExp > 0 && IsLoverMenuQuest(pendingExp, loverGirl)) return true;
            var pendingCan = (int)state.ReadNativeValue(PendingCancelledReservedQuestKey);
            if (pendingCan > 0 && IsLoverMenuQuest(pendingCan, loverGirl)) return true;
            var definitions = DefinitionsByGirl[loverGirl];
            for (var i = 0; i < definitions.Length; i++)
            {
                var def = definitions[i];
                var active = LovePlusFriendQuestState.IsActive(state, def.QuestId);
                var notice = ReadNotice(state, def.QuestId, loverGirl);
                if (!active && notice != 2 && notice != 3) continue;
                DateTime? dueDate = null;
                int? diff = null;
                if (active && LovePlusFriendQuestState.TryGetDeadlineDate(state, def.QuestId, out var due))
                {
                    dueDate = due.Date;
                    diff = (due.Date - now.Date).Days;
                }
                snapshot = new LovePlusTodoSnapshot(
                    def,
                    LovePlusTodoLifecycle.Active,
                    LovePlusFriendQuestState.ReadActionCount(state, def.QuestId),
                    diff,
                    false,
                    null,
                    dueDate,
                    active ? (byte)3 : notice);
                return true;
            }
            return false;
        }

        // FUN_003c0ed8 reservation mutation
        public static bool TryReserve(
            ScenarioGameState state,
            int loverGirl,
            int questId,
            DateTime now,
            out string errorMessage)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (!IsLoverMenuQuest(questId, loverGirl))
            {
                errorMessage = "当前ToDo不在可接受列表中。";
                return false;
            }
            var currentNotice = ReadNotice(state, questId, loverGirl);
            if (LovePlusFriendQuestState.IsActive(state, questId) || currentNotice == 2 || currentNotice == 3)
            {
                errorMessage = "这个ToDo已经在预约或进行中了。";
                return false;
            }
            if (TryFindCurrentOrReserved(state, loverGirl, now, out _))
            {
                errorMessage = "已经有其他预约或进行中的ToDo了。";
                return false;
            }
            WriteNotice(state, questId, loverGirl, 2);
            errorMessage = null;
            return true;
        }

        public static IReadOnlyList<LovePlusTodoSnapshot> AvailableList(
            ScenarioGameState state,
            int loverGirl,
            DateTime now,
            IReadOnlyList<int> availableQuestIds,
            ISet<int> newlyOfferedQuestIds = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2 || availableQuestIds == null)
                return Array.Empty<LovePlusTodoSnapshot>();
            var list = new List<LovePlusTodoSnapshot>(availableQuestIds.Count);
            for (var i = 0; i < availableQuestIds.Count; i++)
            {
                var questId = availableQuestIds[i];
                var def = FindDefinition(loverGirl, questId);
                if (def == null) continue;
                var active = LovePlusFriendQuestState.IsActive(state, questId);
                var notice = active ? (byte)3 : ReadNotice(state, questId, loverGirl);
                if (notice == 0) notice = 1;
                DateTime? dueDate = null;
                int? diff = null;
                if (active && LovePlusFriendQuestState.TryGetDeadlineDate(state, questId, out var due))
                {
                    dueDate = due.Date;
                    diff = (due.Date - now.Date).Days;
                }
                var isNew = newlyOfferedQuestIds != null && newlyOfferedQuestIds.Contains(questId);
                list.Add(new LovePlusTodoSnapshot(
                    def,
                    LovePlusTodoLifecycle.Active,
                    LovePlusFriendQuestState.ReadActionCount(state, questId),
                    diff,
                    isNew,
                    null,
                    dueDate,
                    notice));
            }
            return list;
        }

        // FUN_003c0768 + FUN_003c05ac Lover ToDo History: finished quests among the 20 Lover ToDos.
        public static IReadOnlyList<LovePlusTodoSnapshot> History(
            ScenarioGameState state,
            int loverGirl)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (loverGirl < 0 || loverGirl > 2) return Array.Empty<LovePlusTodoSnapshot>();
            var result = new List<LovePlusTodoSnapshot>();
            var definitions = DefinitionsByGirl[loverGirl];
            for (var i = 0; i < definitions.Length; i++)
            {
                var def = definitions[i];
                if (!LovePlusFriendQuestState.IsFinished(state, def.QuestId)) continue;
                var actionCount = LovePlusFriendQuestState.ReadActionCount(state, def.QuestId);
                var signature = LovePlusFriendQuestState.SeenProgressSignature(
                    (uint)LovePlusTodoLifecycle.Finished + 1u, actionCount);
                DateTime? completionDate = null;
                if (LovePlusFriendQuestState.TryGetCompletionDate(state, def.QuestId, out var completedOn))
                {
                    completionDate = completedOn;
                }
                result.Add(new LovePlusTodoSnapshot(
                    def,
                    LovePlusTodoLifecycle.Finished,
                    actionCount,
                    null,
                    LovePlusFriendQuestState.ReadSeenState(state, def.QuestId) != signature,
                    completionDate));
            }
            return result;
        }
    }

    public sealed class LovePlusAchievementDefinition
    {
        private readonly string fallbackCondition;
        private string cachedCondition;
        private string cachedUnlockedTitle;

        public LovePlusAchievementDefinition(
            int number,
            string category,
            string condition,
            Func<ScenarioGameState, int, bool> isUnlocked = null,
            uint specialItemId = 0)
        {
            Number = number;
            Category = category;
            fallbackCondition = condition ?? $"成就 #{number:000}";
            SpecialItemId = specialItemId;
            IsUnlocked = isUnlocked;
        }

        public int Number { get; }
        public uint SpecialItemId { get; }
        public string Category { get; }
        public string Condition => SpecialItemId > 0
            ? LovePlusAchievementCatalog.ResolveCachedText(0x0600, (int)(SpecialItemId - 1), fallbackCondition, ref cachedCondition)
            : fallbackCondition;
        public string UnlockedTitle => SpecialItemId > 0
            ? LovePlusAchievementCatalog.ResolveCachedText(0x0601, (int)(SpecialItemId - 1), Condition, ref cachedUnlockedTitle)
            : Condition;
        public string GetDisplayText(bool unlocked) => unlocked ? UnlockedTitle : Condition;
        public Func<ScenarioGameState, int, bool> IsUnlocked { get; }
    }

    /// <summary>
    /// Complete 188-entry Status-page achievement catalog matching 3DS AbilityView
    /// (FUN_004a2554 returning 0xbc = 188, FUN_002ed260, and FUN_006d18bc mapping
    /// row 0..187 -> SpecialItem 1..135 and 139..191 while skipping discontinued
    /// New Love Plus items 136..138). Locked rows display TextResource 0x0600 and
    /// unlocked rows display TextResource 0x0601.
    /// </summary>
    public static class LovePlusAchievementCatalog
    {
        public const int TotalCount = 188;
        private static readonly List<LovePlusAchievementDefinition> Definitions = Build();

        public static IReadOnlyList<LovePlusAchievementDefinition> All => Definitions;
        public static IReadOnlyList<string> Categories => Definitions
            .Select(value => value.Category).Distinct().ToArray();

        internal static string ResolveCachedText(ushort category, int textIndex, string fallback, ref string cache)
        {
            if (!string.IsNullOrEmpty(cache)) return cache;
            var catalog = LovePlusFriendMailTextCatalog.TryLoadFromResources();
            if (catalog == null) return fallback;
            try
            {
                var resolved = catalog.Resolve(category, textIndex);
                if (!string.IsNullOrEmpty(resolved))
                {
                    resolved = resolved.Replace("\r\n", "\n").TrimEnd('\n');
                    cache = resolved;
                    return resolved;
                }
            }
            catch
            {
                // Keep fallback when a minimal synthetic TRB fixture omits 0x0600/0x0601.
            }
            return fallback;
        }

        public static bool IsUnlocked(
            LovePlusAchievementDefinition definition,
            ScenarioGameState state,
            int relationshipDays)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (state == null) throw new ArgumentNullException(nameof(state));
            return definition.IsUnlocked?.Invoke(state, Math.Max(0, relationshipDays)) == true;
        }

        public static uint MapRowNumberToSpecialItemId(int number)
        {
            if (number < 1 || number > TotalCount)
                throw new ArgumentOutOfRangeException(nameof(number));
            // FUN_006d18bc: DAT_008a4620[row] is row + 1; if (id > 0x87) id += 3 (skipping 136..138).
            return number <= 135 ? (uint)number : (uint)(number + 3);
        }

        private static bool OwnsSpecialItem(ScenarioGameState state, uint item)
        {
            var items = new LovePlusLoverSpecialItemState(state);
            return items.IsAvailable && items.TryOwns(item, out var owned) && owned;
        }

        private static string ClassifyCategory(uint specialItemId)
        {
            if (specialItemId == 1 || specialItemId == 142 || specialItemId == 143)
                return "Friend Part";
            if (specialItemId >= 82 && specialItemId <= 135)
                return "Communication";
            if ((specialItemId >= 139 && specialItemId <= 141) || (specialItemId >= 182 && specialItemId <= 187))
                return "Memories";
            return "Lover Part";
        }

        private static Func<ScenarioGameState, int, bool> BuildLiveFallbackPredicate(uint specialItemId)
        {
            switch (specialItemId)
            {
                case 1:
                    return (state, _) =>
                        state.ReadBitFlag(0x94001e01) != 0 ||
                        state.ReadBitFlag(0x8b001e0c) != 0 ||
                        state.ReadBitFlag(0x81001df5) != 0;
                case 12: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k12) && k12 >= 50;
                case 13: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k13) && k13 >= 100;
                case 14: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k14) && k14 >= 500;
                case 15: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k15) && k15 >= 1000;
                case 16: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k16) && k16 >= 5000;
                case 17: return (state, _) => LovePlusRenewalKissStatistics.TryReadTotal(state, out var k17) && k17 >= 10000;
                case 45:
                    return (state, _) =>
                        LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 0) >= 240 ||
                        LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 1) >= 240 ||
                        LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 2) >= 240;
                case 56: return (state, _) => LovePlusFoodCollection.Read(state).Count >= 20;
                case 57: return (state, _) => LovePlusFoodCollection.Read(state).Count >= 50;
                case 58: return (state, _) => LovePlusFoodCollection.Read(state).Count >= 80;
                case 73: return (state, _) => LovePlusFriendQuestState.ReadQuestPoints(state) >= 500;
                case 74: return (_, days) => days >= 365;
                case 75: return (_, days) => days >= 500;
                case 76: return (_, days) => days >= 1000;
                case 77: return (_, days) => days >= 2000;
                case 78: return (_, days) => days >= 3000;
                case 79: return (_, days) => days >= 5000;
                case 80: return (_, days) => days >= 7500;
                case 81: return (_, days) => days >= 10000;
                case 133: return (state, _) => state.ReadU8Flag(0x0400081d) >= 10;
                case 134: return (state, _) => state.ReadU8Flag(0x0400081d) >= 50;
                case 135: return (state, _) => state.ReadU8Flag(0x0400081d) >= 100;
                case 140:
                    return (state, _) =>
                        state.ReadBitFlag(0x94003177) != 0 ||
                        state.ReadBitFlag(0x8b0031c1) != 0 ||
                        state.ReadBitFlag(0x8100313d) != 0;
                case 167: return (_, days) => days >= 1;
                case 182: return (state, _) => state.ReadU8Flag(0x04000886) >= 1;
                case 183: return (state, _) => state.ReadU8Flag(0x04000886) >= 2;
                case 184: return (state, _) => state.ReadU8Flag(0x04000887) >= 1;
                case 185: return (state, _) => state.ReadU8Flag(0x04000887) >= 2;
                case 186: return (state, _) => state.ReadU8Flag(0x04000888) >= 1;
                case 187: return (state, _) => state.ReadU8Flag(0x04000888) >= 2;
                default: return null;
            }
        }

        private static List<LovePlusAchievementDefinition> Build()
        {
            var result = new List<LovePlusAchievementDefinition>(TotalCount);
            for (var number = 1; number <= TotalCount; number++)
            {
                var itemId = MapRowNumberToSpecialItemId(number);
                var category = ClassifyCategory(itemId);
                var extra = BuildLiveFallbackPredicate(itemId);
                result.Add(new LovePlusAchievementDefinition(
                    number,
                    category,
                    $"成就 #{number:000}",
                    (state, days) => OwnsSpecialItem(state, itemId) || (extra != null && extra(state, days)),
                    specialItemId: itemId));
            }
            return result;
        }
    }
}
