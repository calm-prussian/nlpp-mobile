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
            if (faceIndex < 1 || faceIndex > 3)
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
            if (faceIndex < 1 || faceIndex > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(faceIndex));
            }
            QuestId = questId;
            Heroine = heroine;
            FaceIndex = faceIndex;
        }

        public int QuestId { get; }
        public LovePlusTodoHeroine Heroine { get; }
        public string Title => explicitTitle ?? LovePlusTodoCatalog.ResolveNativeTitle(QuestId);
        public string Description => explicitDescription ?? LovePlusTodoCatalog.ResolveNativeDescription(QuestId);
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
            DateTime? completionDate = null)
        {
            Definition = definition;
            Lifecycle = lifecycle;
            ActionCount = actionCount;
            DeadlineDifference = deadlineDifference;
            IsNew = isNew;
            CompletionDate = completionDate;
        }

        public LovePlusTodoDefinition Definition { get; }
        public LovePlusTodoLifecycle Lifecycle { get; }
        public int ActionCount { get; }
        public int? DeadlineDifference { get; }
        public bool IsNew { get; }
        public DateTime? CompletionDate { get; }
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
            ResolveNativeText(NativeTitleCategory, questId, $"ToDo #{questId}");

        internal static string ResolveNativeDescription(int questId) =>
            ResolveNativeText(NativeDescriptionCategory, questId, $"ToDo #{questId}");

        private static string ResolveNativeText(ushort category, int questId, string fallback)
        {
            var catalog = LovePlusFriendMailTextCatalog.TryLoadFromResources();
            if (catalog == null) return fallback;
            var resolved = catalog.Resolve(category, questId);
            return string.IsNullOrEmpty(resolved) ? fallback : resolved;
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

        public static void MarkSeen(ScenarioGameState state, LovePlusTodoSnapshot item)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (item == null) throw new ArgumentNullException(nameof(item));
            LovePlusFriendQuestState.MarkSeen(state, item.Definition.QuestId, SeenSignature(item.Lifecycle, item.ActionCount));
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

    public sealed class LovePlusAchievementDefinition
    {
        public LovePlusAchievementDefinition(
            int number,
            string category,
            string condition,
            Func<ScenarioGameState, int, bool> isUnlocked = null)
        {
            Number = number;
            Category = category;
            Condition = condition;
            IsUnlocked = isUnlocked;
        }

        public int Number { get; }
        public string Category { get; }
        public string Condition { get; }
        public Func<ScenarioGameState, int, bool> IsUnlocked { get; }
    }

    /// <summary>
    /// Status-page catalog recovered from the original localized achievement
    /// strings. Unknown native counters deliberately remain locked rather than
    /// inventing progress; counters already owned by Unity are projected.
    /// </summary>
    public static class LovePlusAchievementCatalog
    {
        private static readonly List<LovePlusAchievementDefinition> Definitions = Build();

        public static IReadOnlyList<LovePlusAchievementDefinition> All => Definitions;
        public static IReadOnlyList<string> Categories => Definitions
            .Select(value => value.Category).Distinct().ToArray();

        public static bool IsUnlocked(
            LovePlusAchievementDefinition definition,
            ScenarioGameState state,
            int relationshipDays)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (state == null) throw new ArgumentNullException(nameof(state));
            return definition.IsUnlocked?.Invoke(state, Math.Max(0, relationshipDays)) == true;
        }

        private static bool OwnsSpecialItem(ScenarioGameState state, uint item)
        {
            var items = new LovePlusLoverSpecialItemState(state);
            return items.IsAvailable && items.TryOwns(item, out var owned) && owned;
        }

        private static List<LovePlusAchievementDefinition> Build()
        {
            var result = new List<LovePlusAchievementDefinition>();
            var number = 1;
            var friendConditions = new[]
            {
                "完成青春的一页", "约会达到10次", "约会达到50次", "约会大师",
                "放学后约会达到20次", "放学后约会达到50次", "放学后约会达到100次",
                "放学后约会达到300次", "完成爱花的朋友阶段", "完成凛子的朋友阶段",
                "完成宁宁的朋友阶段"
            };
            for (var i = 0; i < friendConditions.Length; i++)
            {
                var itemId = (uint)(i + 1);
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Friend Part", friendConditions[i],
                    (state, _) => OwnsSpecialItem(state, itemId)));
            }
            var loverConditions = new (string Condition, uint? SpecialItemId, Func<ScenarioGameState, int, bool> Extra)[]
            {
                ("高级约会达到15次", 10, null),
                ("累计接吻50次", 12, null),
                ("累计接吻100次", 13, null),
                ("累计接吻500次", 14, null),
                ("累计接吻1000次", 15, null),
                ("累计接吻5000次", 16, null),
                ("拍摄50张照片", 20, null),
                ("拍摄100张照片", 21, null),
                ("拍摄500张照片", 22, null),
                ("解锁全部约会地点", 24, null),
                ("全部约会地点达到等级2", 25, null),
                ("湖畔餐厅常客", 48, null),
                ("海边小屋常客", 49, null),
                ("日式餐馆常客", 50, null),
                ("看过很多迷你梦境", 26, null),
                ("收到10份以上礼物", 46, null),
                ("送出50种礼物", 47, null),
                ("LOVEPLUS is My Life", 45, (state, _) =>
                    LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 0) >= 240 ||
                    LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 1) >= 240 ||
                    LovePlusLoverSpecialItemState.CountGirlSeenEvents(state, 2) >= 240),
                ("学会20个食谱", 51, (state, _) => LovePlusFoodCollection.Read(state).Count >= 20),
                ("学会50个食谱", 52, (state, _) => LovePlusFoodCollection.Read(state).Count >= 50),
                ("学会80个食谱", 53, (state, _) => LovePlusFoodCollection.Read(state).Count >= 80),
                ("女朋友是烹饪大师", 54, null),
                ("单人通关拼拼球", 60, null),
                ("拼拼球获得50000分", 61, null),
                ("拼拼球获得65000分", 62, null),
                ("独自通关兵蜂＋", 63, null),
                ("兵蜂＋获得450000分", 64, null),
                ("兵蜂＋获得600000分", 65, null),
                ("超越凛子之人", 66, null),
                ("拯救十羽野之人", 67, null),
                ("前往遥远彼方的乐园", 68, null)
            };
            foreach (var entry in loverConditions)
            {
                var itemId = entry.SpecialItemId;
                var extra = entry.Extra;
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Lover Part", entry.Condition,
                    (state, days) => (itemId.HasValue && OwnsSpecialItem(state, itemId.Value)) ||
                                     (extra != null && extra(state, days))));
            }
            result.Add(new LovePlusAchievementDefinition(
                number++, "Lover Part", "ToDo积分500以上",
                (state, _) => LovePlusFriendQuestState.ReadQuestPoints(state) >= 500 || OwnsSpecialItem(state, 73)));
            var dayItems = new uint[] { 74, 75, 76, 77, 78, 79, 80, 81 };
            var dayThresholds = new[] { 365, 500, 1000, 2000, 3000, 5000, 7500, 10000 };
            for (var i = 0; i < dayThresholds.Length; i++)
            {
                var threshold = dayThresholds[i];
                var dayItem = dayItems[i];
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Lover Part", $"交往{threshold}天",
                    (state, relationshipDays) => relationshipDays >= threshold || OwnsSpecialItem(state, dayItem)));
            }
            var prefectures = new[]
            {
                "北海道", "青森县", "岩手县", "宫城县", "秋田县", "山形县", "福岛县",
                "茨城县", "栃木县", "群马县", "埼玉县", "千叶县", "东京都", "神奈川县",
                "新潟县", "富山县", "石川县", "福井县", "山梨县", "长野县", "岐阜县",
                "静冈县", "爱知县", "三重县", "滋贺县", "京都府", "大阪府", "兵库县",
                "奈良县", "和歌山县", "鸟取县", "岛根县", "冈山县", "广岛县", "山口县",
                "德岛县", "香川县", "爱媛县", "高知县", "福冈县", "佐贺县", "长崎县",
                "熊本县", "大分县", "宫崎县", "鹿儿岛县", "冲绳县"
            };
            for (var i = 0; i < prefectures.Length; i++)
            {
                var prefItem = (uint)(82 + i);
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Communication", $"与{prefectures[i]}居民交换名片",
                    (state, _) => OwnsSpecialItem(state, prefItem)));
            }
            var commExtras = new (string Condition, uint SpecialItemId)[]
            {
                ("瞬缘连接100人", 130), ("瞬缘连接200人", 131), ("瞬缘连接300人", 132),
                ("进行女友介绍", 136), ("进行女友介绍20次", 137), ("介绍女友50次", 138)
            };
            foreach (var entry in commExtras)
            {
                var itemId = entry.SpecialItemId;
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Communication", entry.Condition,
                    (state, _) => OwnsSpecialItem(state, itemId)));
            }
            var memoryConditions = new (string Condition, uint? SpecialItemId, Func<ScenarioGameState, int, bool> Extra)[]
            {
                ("回忆季节", 139, null),
                ("正确完成回忆模式", 142, null),
                ("知晓回忆的全部结局", 141, null),
                ("第100天通关", 143, null),
                ("热恋二人组", 140, (state, _) =>
                    state.ReadBitFlag(0x94003177) != 0 || state.ReadBitFlag(0x8b0031c1) != 0 || state.ReadBitFlag(0x8100313d) != 0),
                ("初次交往", 1, (state, days) => days > 0),
                ("第一次去热海", 133, (state, _) => state.ReadU8Flag(0x0400083b) == 1),
                ("第一次去鬼怒川・日光", 134, (state, _) => state.ReadU8Flag(0x0400083b) == 2),
                ("初访箱根", 135, (state, _) => state.ReadU8Flag(0x0400083b) == 3),
                ("事件全部观看", 44, null),
                ("崭新的日子", 144, (state, days) => days >= 1),
                ("热海的回忆", 136, null),
                ("鬼怒川・日光的回忆", 137, null),
                ("箱根的回忆", 138, null),
                ("最爱浪漫", 18, null),
                ("浪漫沉迷", 19, null)
            };
            foreach (var entry in memoryConditions)
            {
                var itemId = entry.SpecialItemId;
                var extra = entry.Extra;
                result.Add(new LovePlusAchievementDefinition(
                    number++, "Memories", entry.Condition,
                    (state, days) => (itemId.HasValue && OwnsSpecialItem(state, itemId.Value)) ||
                                     (extra != null && extra(state, days))));
            }
            return result;
        }

        private static void Add(
            ICollection<LovePlusAchievementDefinition> target,
            ref int number,
            string category,
            IEnumerable<string> conditions)
        {
            foreach (var condition in conditions)
            {
                target.Add(new LovePlusAchievementDefinition(number++, category, condition));
            }
        }
    }
}
