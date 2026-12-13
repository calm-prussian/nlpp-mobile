using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusFriendModeDebugAbility
    {
        public int selector;
        public string name;
        public int value;
        public int last_delta;
    }

    [Serializable]
    public sealed class LovePlusFriendModeDebugRelationship
    {
        public int girl;
        public string name;
        public bool encountered;
        public int affection_stage;
        public int condition_relationship_stage;
        public int affection_cap;
        public int friendship;
        public int friendship_rank;
        public int tokimeki;
        public int feeling;
        public int feeling_level;
        public int evaluation;
        public int native_candidate_score;
        public int native_tie_break_score;
        public int encounter_count;
        public bool contact_unlocked;
        public int mail_qualification_kind;
        public bool mail_contact_notified;
        public bool mail_menu_enabled;
        public bool mail_446_received;
        public bool mail_448_received;
        public int character_type;
        public int natural_character_type;
        public int[] character_type_points = Array.Empty<int>();
        public int wanted_character_type;
        public int character_type_change_state;
        public int mail_read_count;
        public int telephone_call_count;
    }

    [Serializable]
    public sealed class LovePlusFriendModeDebugQuest
    {
        public int quest_id;
        public int state;
        public string state_name;
        public int current_action_count;
        public int native_mode;
        public int native_deadline_days;
        public bool has_deadline;
        public int deadline_difference;
    }

    [Serializable]
    public sealed class LovePlusFriendModeDebugCandidate
    {
        public int slot;
        public int index;
        public bool committed;
        public string source;
        public int category;
        public int variant;
        public int extra;
        public int event_type;
        public int event_subtype;
        public string token;
        public int heroine;
        public int metadata;
        public string stable_event_id;
    }

    [Serializable]
    public sealed class LovePlusFriendModeDebugChange
    {
        public long sequence;
        public string source;
        public string host_writer;
        public string script_owner;
        public int script_object = -1;
        public int token_call_depth;
        public string token;
        public int source_offset = -1;
        public int native_command = -1;
        public string native_command_name;
        public long choice_ticket_id = -1;
        public int choice_index = -1;
        public uint choice_value;
        public string choice_encoding;
        public string path;
        public string before;
        public string after;
        public bool has_numeric_delta;
        public int numeric_delta;
    }

    /// <summary>
    /// Read-only provenance captured at an authoritative runtime write boundary.
    /// Values describe the original script VM execution; they never drive game
    /// state or scheduling.
    /// </summary>
    [Serializable]
    public sealed class LovePlusFriendModeDebugWriteSource
    {
        public string source;
        public string host_writer;
        public string script_owner;
        public int script_object = -1;
        public int token_call_depth;
        public string token;
        public int source_offset = -1;
        public int native_command = -1;
        public string native_command_name;
        public long choice_ticket_id = -1;
        public int choice_index = -1;
        public uint choice_value;
        public string choice_encoding;

        public static LovePlusFriendModeDebugWriteSource Observation(string source) =>
            new LovePlusFriendModeDebugWriteSource
            {
                source = string.IsNullOrWhiteSpace(source) ? "debug-observer" : source
            };

        public static LovePlusFriendModeDebugWriteSource HostWrite(string writer) =>
            new LovePlusFriendModeDebugWriteSource
            {
                source = "host-write",
                host_writer = string.IsNullOrWhiteSpace(writer)
                    ? "unspecified"
                    : writer
            };
    }

    /// <summary>
    /// Read-only Development Build projection of the authoritative Friend Mode
    /// owners. Capturing this object does not query conditions or consume RNG.
    /// </summary>
    [Serializable]
    public sealed class LovePlusFriendModeDebugSnapshot
    {
        public const string Schema = "loveplus-friend-mode-debug-snapshot-v2";

        public string schema = Schema;
        public string native_contract_schema = LovePlusFriendModeNativeContract.Schema;
        public string code_bin_sha256 = LovePlusFriendModeNativeContract.SourceSha256;
        public long save_revision;
        public int game_day;
        public int day_part;
        public int original_year;
        public int original_month;
        public int original_day;
        public string story_phase;
        public string friend_mode_phase;
        public uint raw_game_over_value;
        public int lover_girl = -1;
        public string active_event_id;
        public uint[] random_state_words = Array.Empty<uint>();
        public ScenarioStateValue[] bit_flags = Array.Empty<ScenarioStateValue>();
        public ScenarioStateValue[] u8_flags = Array.Empty<ScenarioStateValue>();
        public ScenarioStateValue[] native_values = Array.Empty<ScenarioStateValue>();
        public LovePlusFriendModeDebugAbility[] abilities =
            Array.Empty<LovePlusFriendModeDebugAbility>();
        public LovePlusFriendModeDebugRelationship[] relationships =
            Array.Empty<LovePlusFriendModeDebugRelationship>();
        public LovePlusFriendModeDebugQuest[] quests =
            Array.Empty<LovePlusFriendModeDebugQuest>();
        public LovePlusFriendModeDebugCandidate[] schedule_candidates =
            Array.Empty<LovePlusFriendModeDebugCandidate>();
        public int mailbox_count;
        public int unread_mail_count;
        public LovePlusFriendPendingMailSnapshot[] pending_mail = Array.Empty<LovePlusFriendPendingMailSnapshot>();
        public long pending_mail_elapsed_units;
        public bool pending_mail_suppress_next_pulse;
        public int mail_callback_value_10;
        public int mail_callback_value_1c;
        public int telephone_history_count;
        public int quest_points;
        public LovePlusFriendModeDebugChange[] observed_changes =
            Array.Empty<LovePlusFriendModeDebugChange>();

        public static LovePlusFriendModeDebugSnapshot Capture(
            long saveRevision,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusStoryModeState storyMode)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            if (storyMode == null) throw new ArgumentNullException(nameof(storyMode));

            var date = progression.Calendar.OriginalDate;
            var stateSnapshot = scenarioState.CaptureSnapshot();
            var result = new LovePlusFriendModeDebugSnapshot
            {
                save_revision = saveRevision,
                game_day = progression.Calendar.Day,
                day_part = progression.Calendar.DayPart,
                original_year = date.Year,
                original_month = date.Month,
                original_day = date.Day,
                story_phase = storyMode.Phase.ToString(),
                friend_mode_phase = progression.FriendMode.Phase.ToString(),
                raw_game_over_value = progression.FriendMode.RawGameOverValue,
                lover_girl = progression.FriendMode.LoverGirlId,
                active_event_id = progression.ActiveEventId,
                random_state_words = (uint[])stateSnapshot.random_state_words.Clone(),
                bit_flags = stateSnapshot.bit_flags,
                u8_flags = stateSnapshot.u8_flags,
                native_values = stateSnapshot.native_values,
                abilities = CaptureAbilities(scenarioState, storyMode.LastNormalResult),
                relationships = CaptureRelationships(progression, scenarioState),
                quests = CaptureQuests(progression, scenarioState),
                quest_points = LovePlusFriendQuestState.ReadQuestPoints(scenarioState),
                schedule_candidates = CaptureSchedule(storyMode.CurrentDaySchedule),
                mailbox_count = progression.FriendMode.Communications.Mail.Count,
                unread_mail_count = progression.FriendMode.Communications.UnreadCount,
                pending_mail = progression.FriendMode.Communications.PendingMail.Capture(),
                pending_mail_elapsed_units = progression.FriendMode.Communications.PendingMail.ElapsedUnits,
                pending_mail_suppress_next_pulse = progression.FriendMode.Communications.PendingMail.SuppressNextPulse,
                mail_callback_value_10 = progression.FriendMode.MailCallbacks.Value10,
                mail_callback_value_1c = progression.FriendMode.MailCallbacks.Value1C,
                telephone_history_count =
                    progression.FriendMode.Communications.TelephoneCalls.Count
            };
            return result;
        }

        private static LovePlusFriendModeDebugAbility[] CaptureAbilities(
            ScenarioGameState scenarioState,
            LovePlusNormalActionResult lastResult)
        {
            var names = new[] { "运动", "知识", "感性", "魅力" };
            var state = new LovePlusPlayerAbilityState(scenarioState);
            var deltas = lastResult?.AbilityDeltas;
            return Enumerable.Range(0, LovePlusPlayerAbilityState.AbilityCount)
                .Select(index => new LovePlusFriendModeDebugAbility
                {
                    selector = index,
                    name = names[index],
                    value = state.Get(index),
                    last_delta = deltas != null && index < deltas.Count
                        ? deltas[index]
                        : 0
                })
                .ToArray();
        }

        private static LovePlusFriendModeDebugRelationship[] CaptureRelationships(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState)
        {
            var names = new[] { "爱花", "凛子", "宁宁" };
            return Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                .Select(index =>
                {
                    var girl = checked((uint)index);
                    var relation = progression.Relationship(girl);
                    var points = (int[])relation.CharacterTypePoints.Clone();
                    return new LovePlusFriendModeDebugRelationship
                    {
                        girl = index,
                        name = names[index],
                        encountered = LovePlusFriendModeNativeRules
                            .IsEncounterHeroineAvailable(girl, scenarioState),
                        affection_stage = LovePlusFriendModeNativeRules
                            .ResolveAffectionStage(girl, scenarioState),
                        condition_relationship_stage = LovePlusFriendModeNativeRules
                            .ConditionRelationshipStage(girl, relation.NativeCandidateScore, scenarioState),
                        affection_cap = LovePlusFriendModeNativeRules
                            .AffectionCap(girl, scenarioState),
                        friendship = relation.Friendship,
                        friendship_rank = LovePlusFriendModeNativeRules
                            .RelationshipRank(relation.Friendship),
                        tokimeki = relation.Tokimeki,
                        feeling = relation.Feeling,
                        feeling_level = LovePlusFriendModeNativeRules
                            .GirlFeelingFiveLevel(
                                relation.CharacterType, relation.Feeling),
                        evaluation = relation.Evaluation,
                        native_candidate_score = relation.NativeCandidateScore,
                        native_tie_break_score = relation.NativeTieBreakScore,
                        encounter_count = relation.EncounterCount,
                        contact_unlocked = relation.ContactUnlocked,
                        mail_qualification_kind = LovePlusFriendContactMailResolver.QualificationKind(scenarioState, (int)girl),
                        mail_contact_notified = (progression.FriendMode.Communications.ContactMailFlags & (1u << (int)girl)) != 0,
                        mail_menu_enabled = progression.FriendMode.Communications.IsMailContactEnabled((int)girl),
                        mail_446_received = progression.FriendMode.Communications.HasReceivedContactMail((int)girl, LovePlusFriendModeNativeContract.ContactInitialMail),
                        mail_448_received = progression.FriendMode.Communications.HasReceivedContactMail((int)girl, LovePlusFriendModeNativeContract.ContactFollowupMail),
                        character_type = relation.CharacterType,
                        natural_character_type = LovePlusFriendModeNativeRules
                            .NaturalCharacterType(girl),
                        character_type_points = points,
                        wanted_character_type = LovePlusFriendModeNativeRules
                            .ResolveWantedCharacterType(girl, points),
                        character_type_change_state = relation.CharacterTypeChangeState,
                        mail_read_count = relation.MailReadCount,
                        telephone_call_count = relation.TelephoneCallCount
                    };
                })
                .ToArray();
        }

        private static LovePlusFriendModeDebugQuest[] CaptureQuests(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState)
        {
            const uint questStateKeyBase = 0xA5F20000u;
            const uint maximumQuestId = 999u;
            var rows = new List<LovePlusFriendModeDebugQuest>();
            foreach (var pair in scenarioState.SnapshotNativeValues()
                         .OrderBy(value => value.Key))
            {
                if (pair.Key < questStateKeyBase ||
                    pair.Key > questStateKeyBase + maximumQuestId)
                {
                    continue;
                }
                var questId = checked((int)(pair.Key - questStateKeyBase));
                var bits = LovePlusFriendQuestState.ReadRecordBits(scenarioState, questId);
                var failed = LovePlusFriendQuestState.IsFailed(scenarioState, questId);
                if (bits == 0 && !failed) continue;
                var hasDeadline = LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                    scenarioState,
                    questId,
                    progression.Calendar.Day,
                    out var difference);
                var hasNativeRow = LovePlusFriendQuestNativeTable.TryGet(
                    questId, out var nativeMode, out var nativeDays);
                rows.Add(new LovePlusFriendModeDebugQuest
                {
                    quest_id = questId,
                    state = checked((int)bits),
                    state_name = QuestStateName(bits, failed),
                    current_action_count = LovePlusFriendQuestState.ReadActionCount(
                        scenarioState, questId),
                    native_mode = hasNativeRow ? nativeMode : 0,
                    native_deadline_days = hasNativeRow ? nativeDays : 0,
                    has_deadline = hasDeadline,
                    deadline_difference = difference
                });
            }
            return rows.ToArray();
        }

        private static string QuestStateName(uint state, bool failed)
        {
            var names = new List<string>();
            if ((state & LovePlusFriendQuestNativeTable.ActiveMask) != 0) names.Add("进行中");
            if ((state & LovePlusFriendQuestNativeTable.FinishedMask) != 0) names.Add("完成位");
            if ((state & LovePlusFriendQuestNativeTable.CancelledMask) != 0) names.Add("取消位");
            if (failed) names.Add("最近回调：失败");
            return names.Count == 0 ? "原始状态 " + state : string.Join(" / ", names);
        }

        private static LovePlusFriendModeDebugCandidate[] CaptureSchedule(
            LovePlusDaySchedule schedule)
        {
            if (schedule == null)
            {
                return Array.Empty<LovePlusFriendModeDebugCandidate>();
            }
            var rows = new List<LovePlusFriendModeDebugCandidate>();
            foreach (var slot in schedule.Slots)
            {
                for (var index = 0; index < slot.Candidates.Count; index++)
                {
                    var candidate = slot.Candidates[index];
                    var eventState = candidate.EventState;
                    rows.Add(new LovePlusFriendModeDebugCandidate
                    {
                        slot = slot.Slot,
                        index = index,
                        committed = slot.CommittedIndex == index,
                        source = candidate.Source.ToString(),
                        category = candidate.Action.Category,
                        variant = candidate.Action.Variant,
                        extra = candidate.Action.Extra,
                        event_type = eventState.Type,
                        event_subtype = eventState.Subtype,
                        token = eventState.Token == 0
                            ? null
                            : "0x" + eventState.Token.ToString("x16"),
                        heroine = eventState.HeroineIndex,
                        metadata = eventState.MetadataIndex,
                        stable_event_id = eventState.StableEventId
                    });
                }
            }
            return rows.ToArray();
        }
    }

    /// <summary>
    /// Development-only observer for state already owned by the real Friend
    /// Mode runtime. It never subscribes to or replaces production writes and
    /// never evaluates a condition, so observation cannot consume RNG or alter
    /// scheduling. Changes are net changes between UI-safe observation points.
    /// </summary>
    public sealed class LovePlusFriendModeDebugChangeTracker
    {
        private const int DefaultCapacity = 64;

        private readonly int capacity;
        private readonly List<LovePlusFriendModeDebugChange> history =
            new List<LovePlusFriendModeDebugChange>();
        private LovePlusFriendModeDebugSnapshot previous;
        private LovePlusFriendModeDebugWriteSource activeSource;
        private long nextSequence = 1;

        public LovePlusFriendModeDebugChangeTracker(int capacity = DefaultCapacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            this.capacity = capacity;
        }

        public LovePlusFriendModeDebugSnapshot Observe(
            LovePlusFriendModeDebugSnapshot current,
            string source)
        {
            return Observe(
                current,
                LovePlusFriendModeDebugWriteSource.Observation(source));
        }

        public LovePlusFriendModeDebugSnapshot Observe(
            LovePlusFriendModeDebugSnapshot current,
            LovePlusFriendModeDebugWriteSource source)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            source = source ?? LovePlusFriendModeDebugWriteSource.Observation(null);
            if (string.IsNullOrWhiteSpace(source.source)) source.source = "debug-observer";

            activeSource = source;
            try
            {
                if (previous != null)
                {
                    Compare(previous, current, source.source);
                }
                previous = current;
                current.observed_changes = history.ToArray();
                return current;
            }
            finally
            {
                activeSource = null;
            }
        }

        public LovePlusFriendModeDebugChange[] SnapshotHistory() => history.ToArray();

        public void Reset()
        {
            previous = null;
            history.Clear();
            nextSequence = 1;
        }

        private void Compare(
            LovePlusFriendModeDebugSnapshot before,
            LovePlusFriendModeDebugSnapshot after,
            string source)
        {
            AddNumeric(source, "calendar.day", before.game_day, after.game_day);
            AddNumeric(source, "calendar.part", before.day_part, after.day_part);
            AddText(source, "story.phase", before.story_phase, after.story_phase);
            AddText(source, "friend.phase", before.friend_mode_phase, after.friend_mode_phase);
            AddNumeric(source, "friend.game_over", before.raw_game_over_value,
                after.raw_game_over_value);
            AddNumeric(source, "friend.lover_girl", before.lover_girl, after.lover_girl);
            AddText(source, "event.active", before.active_event_id, after.active_event_id);
            CompareRawValues(before.bit_flags, after.bit_flags, "bit_flag", source);
            CompareRawValues(before.u8_flags, after.u8_flags, "u8_flag", source);
            CompareRawValues(before.native_values, after.native_values, "native_value", source);

            CompareAbilities(before, after, source);
            CompareRelationships(before, after, source);
            CompareQuests(before, after, source);
            AddNumeric(source, "quest.points", before.quest_points, after.quest_points);
            AddNumeric(source, "mailbox.count", before.mailbox_count, after.mailbox_count);
            AddNumeric(source, "mailbox.unread", before.unread_mail_count,
                after.unread_mail_count);
            AddNumeric(source, "mailbox.pending", before.pending_mail.Length, after.pending_mail.Length);
            AddNumeric(source, "mailbox.suppress_next_pulse", before.pending_mail_suppress_next_pulse ? 1 : 0,
                after.pending_mail_suppress_next_pulse ? 1 : 0);
            AddNumeric(source, "mail_callback_owner.+10", before.mail_callback_value_10, after.mail_callback_value_10);
            AddNumeric(source, "mail_callback_owner.+1c", before.mail_callback_value_1c, after.mail_callback_value_1c);
            AddNumeric(source, "telephone.history", before.telephone_history_count,
                after.telephone_history_count);
        }

        private void CompareAbilities(
            LovePlusFriendModeDebugSnapshot before,
            LovePlusFriendModeDebugSnapshot after,
            string source)
        {
            var oldValues = before.abilities.ToDictionary(value => value.selector);
            foreach (var value in after.abilities)
            {
                if (oldValues.TryGetValue(value.selector, out var oldValue))
                {
                    AddNumeric(source, $"ability.{value.selector}.{value.name}",
                        oldValue.value, value.value);
                }
            }
        }

        private void CompareRawValues(
            ScenarioStateValue[] before,
            ScenarioStateValue[] after,
            string kind,
            string source)
        {
            var oldValues = before.ToDictionary(value => value.id, value => value.value);
            var newValues = after.ToDictionary(value => value.id, value => value.value);
            foreach (var key in oldValues.Keys.Union(newValues.Keys).OrderBy(value => value))
            {
                oldValues.TryGetValue(key, out var oldValue);
                newValues.TryGetValue(key, out var newValue);
                AddNumeric(source, kind + ".0x" + key.ToString("x8"),
                    oldValue, newValue);
            }
        }

        private void CompareRelationships(
            LovePlusFriendModeDebugSnapshot before,
            LovePlusFriendModeDebugSnapshot after,
            string source)
        {
            var oldValues = before.relationships.ToDictionary(value => value.girl);
            foreach (var value in after.relationships)
            {
                if (!oldValues.TryGetValue(value.girl, out var oldValue)) continue;
                var root = $"girl.{value.girl}.{value.name}";
                AddText(source, root + ".encountered",
                    oldValue.encountered.ToString(), value.encountered.ToString());
                AddNumeric(source, root + ".affection_stage",
                    oldValue.affection_stage, value.affection_stage);
                AddNumeric(source, root + ".condition_relationship_stage",
                    oldValue.condition_relationship_stage, value.condition_relationship_stage);
                AddNumeric(source, root + ".affection_cap",
                    oldValue.affection_cap, value.affection_cap);
                AddNumeric(source, root + ".friendship",
                    oldValue.friendship, value.friendship);
                AddNumeric(source, root + ".friendship_rank",
                    oldValue.friendship_rank, value.friendship_rank);
                AddNumeric(source, root + ".tokimeki", oldValue.tokimeki, value.tokimeki);
                AddNumeric(source, root + ".feeling", oldValue.feeling, value.feeling);
                AddNumeric(source, root + ".feeling_level",
                    oldValue.feeling_level, value.feeling_level);
                AddNumeric(source, root + ".evaluation", oldValue.evaluation, value.evaluation);
                AddNumeric(source, root + ".candidate.primary",
                    oldValue.native_candidate_score, value.native_candidate_score);
                AddNumeric(source, root + ".candidate.tie_break",
                    oldValue.native_tie_break_score, value.native_tie_break_score);
                AddNumeric(source, root + ".encounter_count",
                    oldValue.encounter_count, value.encounter_count);
                AddText(source, root + ".contact_unlocked",
                    oldValue.contact_unlocked.ToString(), value.contact_unlocked.ToString());
                AddNumeric(source, root + ".mail.qualification_kind", oldValue.mail_qualification_kind, value.mail_qualification_kind);
                AddText(source, root + ".mail.contact_notified", oldValue.mail_contact_notified.ToString(), value.mail_contact_notified.ToString());
                AddText(source, root + ".mail.menu_enabled", oldValue.mail_menu_enabled.ToString(), value.mail_menu_enabled.ToString());
                AddText(source, root + ".mail.received_446", oldValue.mail_446_received.ToString(), value.mail_446_received.ToString());
                AddText(source, root + ".mail.received_448", oldValue.mail_448_received.ToString(), value.mail_448_received.ToString());
                AddNumeric(source, root + ".character_type",
                    oldValue.character_type, value.character_type);
                AddNumeric(source, root + ".wanted_character_type",
                    oldValue.wanted_character_type, value.wanted_character_type);
                AddNumeric(source, root + ".character_type_change_state",
                    oldValue.character_type_change_state, value.character_type_change_state);
                AddNumeric(source, root + ".mail_read_count",
                    oldValue.mail_read_count, value.mail_read_count);
                AddNumeric(source, root + ".telephone_call_count",
                    oldValue.telephone_call_count, value.telephone_call_count);
                var pointCount = Math.Min(
                    oldValue.character_type_points.Length,
                    value.character_type_points.Length);
                for (var index = 0; index < pointCount; index++)
                {
                    AddNumeric(source, root + $".character_type_point.{index}",
                        oldValue.character_type_points[index],
                        value.character_type_points[index]);
                }
            }
        }

        private void CompareQuests(
            LovePlusFriendModeDebugSnapshot before,
            LovePlusFriendModeDebugSnapshot after,
            string source)
        {
            var oldValues = before.quests.ToDictionary(value => value.quest_id);
            var newValues = after.quests.ToDictionary(value => value.quest_id);
            foreach (var questId in oldValues.Keys.Union(newValues.Keys).OrderBy(value => value))
            {
                oldValues.TryGetValue(questId, out var oldValue);
                newValues.TryGetValue(questId, out var newValue);
                AddNumeric(source, $"quest.{questId}.state",
                    oldValue?.state ?? 0, newValue?.state ?? 0);
                AddText(source, $"quest.{questId}.status",
                    oldValue?.state_name ?? "", newValue?.state_name ?? "");
                AddNumeric(source, $"quest.{questId}.count",
                    oldValue?.current_action_count ?? 0,
                    newValue?.current_action_count ?? 0);
                AddText(source, $"quest.{questId}.deadline",
                    DeadlineValue(oldValue), DeadlineValue(newValue));
            }
        }

        private static string DeadlineValue(LovePlusFriendModeDebugQuest value) =>
            value != null && value.has_deadline
                ? value.deadline_difference.ToString()
                : "none";

        private void AddNumeric(string source, string path, uint before, uint after)
        {
            if (before == after) return;
            Add(source, path, before.ToString(), after.ToString(),
                unchecked((int)(after - before)), true);
        }

        private void AddNumeric(string source, string path, int before, int after)
        {
            if (before == after) return;
            Add(source, path, before.ToString(), after.ToString(),
                checked(after - before), true);
        }

        private void AddText(string source, string path, string before, string after)
        {
            before = before ?? "<null>";
            after = after ?? "<null>";
            if (string.Equals(before, after, StringComparison.Ordinal)) return;
            Add(source, path, before, after, 0, false);
        }

        private void Add(
            string source,
            string path,
            string before,
            string after,
            int delta,
            bool hasNumericDelta)
        {
            history.Add(new LovePlusFriendModeDebugChange
            {
                sequence = nextSequence++,
                source = source,
                host_writer = activeSource?.host_writer,
                script_owner = activeSource?.script_owner,
                script_object = activeSource?.script_object ?? -1,
                token_call_depth = activeSource?.token_call_depth ?? 0,
                token = activeSource?.token,
                source_offset = activeSource?.source_offset ?? -1,
                native_command = activeSource?.native_command ?? -1,
                native_command_name = activeSource?.native_command_name,
                choice_ticket_id = activeSource?.choice_ticket_id ?? -1,
                choice_index = activeSource?.choice_index ?? -1,
                choice_value = activeSource?.choice_value ?? 0,
                choice_encoding = activeSource?.choice_encoding,
                path = path,
                before = before,
                after = after,
                has_numeric_delta = hasNumericDelta,
                numeric_delta = delta
            });
            while (history.Count > capacity)
            {
                history.RemoveAt(0);
            }
        }
    }
}
