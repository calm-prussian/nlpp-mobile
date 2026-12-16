using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// One exact 0x14-byte condition.mlp record consumed by code.bin
    /// FUN_002805c4/FUN_00280750. Unknown bytes remain exposed instead of being
    /// assigned guessed meanings.
    /// </summary>
    public sealed class LovePlusFriendMailConditionRecord
    {
        internal LovePlusFriendMailConditionRecord(int nativeMailId, byte[] raw)
        {
            NativeMailId = nativeMailId;
            Raw = Array.AsReadOnly((byte[])raw.Clone());
            EligibilityMask = ReadUInt32(raw, 0);
            Dedupe = raw[4] != 0;
            RelationshipDelta = unchecked((sbyte)raw[5]);
            ReplyToMailId = ReadUInt16(raw, 6);
            ReplyOptionIds = Array.AsReadOnly(new[]
            {
                ReadUInt16(raw, 8),
                ReadUInt16(raw, 10),
                ReadUInt16(raw, 12)
            });
            TriggerCategory = raw[14];
            SendType = raw[16];
        }

        public int NativeMailId { get; }
        public IReadOnlyList<byte> Raw { get; }
        public uint EligibilityMask { get; }
        public bool Dedupe { get; }
        public sbyte RelationshipDelta { get; }
        public ushort ReplyToMailId { get; }
        public IReadOnlyList<ushort> ReplyOptionIds { get; }
        // Compatibility aliases for snapshots/tests written before the exact
        // FUN_00281fa4 reply-chain use of these words was recovered.
        public ushort RestrictedValue => ReplyToMailId;
        public ushort AttachmentValue => ReplyOptionIds[0];
        public byte TriggerCategory { get; }
        public byte SendType { get; }
        // 274b78: condition+10 is the displayed sender; value 3 delegates
        // to the stored related-girl byte. NPC/ToDo senders are not girls.
        public int SenderSelector(int girlSelector) => SendType == 3 ? girlSelector : SendType;
        public bool UsesDateSeededProbability => (EligibilityMask & 0x01000000u) != 0;
        public bool UsesClockProbability => (EligibilityMask & 0x02000000u) != 0;
        public bool SetsNativeMailState2A => (EligibilityMask & 0x04000000u) != 0;
        public bool RejectsBeforeSeven => (EligibilityMask & 0x08000000u) != 0;

        private static ushort ReadUInt16(byte[] data, int offset) =>
            (ushort)(data[offset] | data[offset + 1] << 8);

        private static uint ReadUInt32(byte[] data, int offset) =>
            (uint)(data[offset] | data[offset + 1] << 8 |
                   data[offset + 2] << 16 | data[offset + 3] << 24);
    }

    /// <summary>
    /// One exact three-byte sendinfo.mlp row. FUN_0027fd54 copies the first
    /// two bytes as a ushort and the third byte separately; signed business
    /// meaning is applied only at the native consumer.
    /// </summary>
    public sealed class LovePlusFriendMailSendInfoRecord
    {
        internal LovePlusFriendMailSendInfoRecord(int index, byte first, byte second, byte third)
        {
            Index = index;
            First = first;
            Second = second;
            Third = third;
        }

        public int Index { get; }
        public byte First { get; }
        public byte Second { get; }
        public byte Third { get; }
        public sbyte SignedFirst => unchecked((sbyte)First);
        public sbyte SignedSecond => unchecked((sbyte)Second);
        public sbyte SignedThird => unchecked((sbyte)Third);
    }

    public sealed class LovePlusFriendMailNativeCatalog
    {
        public const int ConditionRecordSize = 0x14;
        public const int OriginalConditionCount = 0x728;
        public const int OriginalSendInfoCount = 0x287;

        private static readonly byte[,] CharacterTypeClasses =
        {
            { 3, 2, 0 },
            { 3, 1, 0 },
            { 2, 1, 0 }
        };

        // code.bin 0x007bd4b2, indexed by the half-hour value produced in
        // FUN_00280750. The native integer conversion advances the index by
        // two once minute >= 30, so odd entries are retained as evidence even
        // though the normal Friend Mode clock path does not select them.
        private static readonly byte[] ClockProbabilityByHalfHour =
        {
            10, 10, 10, 10, 5, 5, 5, 5, 5, 5, 10, 10,
            10, 20, 50, 60, 70, 40, 70, 40, 70, 40, 70, 40,
            70, 40, 70, 40, 70, 50, 40, 40, 40, 40, 70, 70,
            30, 50, 30, 70, 70, 70, 70, 70, 50, 40, 30, 20
        };

        // code.bin 0x007bd46c, indexed by FUN_0027dea4's 0..4 relationship
        // stage. Later bytes belong to adjacent data and are not part of this
        // table.
        private static readonly byte[] ClockProbabilityByRelationshipStage =
            { 0, 0, 10, 15, 30 };

        // code.bin 0x007bd4a8. FUN_00280750 caps rank >= 11 at the same 50
        // points used by the final entry.
        private static readonly byte[] ClockProbabilityByRelationshipRank =
            { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50 };

        private readonly IReadOnlyList<LovePlusFriendMailConditionRecord> conditions;
        private readonly IReadOnlyList<LovePlusFriendMailSendInfoRecord> sendInfo;

        private LovePlusFriendMailNativeCatalog(
            IReadOnlyList<LovePlusFriendMailConditionRecord> conditions,
            IReadOnlyList<LovePlusFriendMailSendInfoRecord> sendInfo)
        {
            this.conditions = conditions;
            this.sendInfo = sendInfo;
        }

        public IReadOnlyList<LovePlusFriendMailConditionRecord> Conditions => conditions;
        public IReadOnlyList<LovePlusFriendMailSendInfoRecord> SendInfo => sendInfo;

        public LovePlusFriendMailConditionRecord Condition(int nativeMailId)
        {
            if (nativeMailId < 1 || nativeMailId > conditions.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(nativeMailId));
            }
            return conditions[nativeMailId - 1];
        }

        public LovePlusFriendMailSendInfoRecord SendInfoAt(int index)
        {
            if (index < 0 || index >= sendInfo.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return sendInfo[index];
        }

        private static LovePlusFriendMailNativeCatalog resourceCatalog;

        public static LovePlusFriendMailNativeCatalog LoadFromResources()
        {
            if (resourceCatalog != null) return resourceCatalog;
            var condition = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/condition");
            var effects = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/sendinfo");
            if (condition == null || effects == null)
            {
                throw new FileNotFoundException(
                    "Staged original condition.mlp/sendinfo.mlp mail data is missing.");
            }
            resourceCatalog = Parse(condition, effects);
            return resourceCatalog;
        }

        public static LovePlusFriendMailNativeCatalog Parse(
            byte[] conditionBytes,
            byte[] sendInfoBytes)
        {
            if (conditionBytes == null) throw new ArgumentNullException(nameof(conditionBytes));
            if (sendInfoBytes == null) throw new ArgumentNullException(nameof(sendInfoBytes));
            if (conditionBytes.Length != OriginalConditionCount * ConditionRecordSize)
            {
                throw new FormatException(
                    $"condition.mlp is {conditionBytes.Length} bytes, expected " +
                    $"{OriginalConditionCount * ConditionRecordSize}.");
            }
            if (sendInfoBytes.Length != OriginalSendInfoCount * 3)
            {
                throw new FormatException(
                    $"sendinfo.mlp is {sendInfoBytes.Length} bytes, expected " +
                    $"{OriginalSendInfoCount * 3}.");
            }

            var parsedConditions = new List<LovePlusFriendMailConditionRecord>(
                OriginalConditionCount);
            for (var index = 0; index < OriginalConditionCount; index++)
            {
                var raw = new byte[ConditionRecordSize];
                Buffer.BlockCopy(
                    conditionBytes, index * ConditionRecordSize, raw, 0, raw.Length);
                parsedConditions.Add(new LovePlusFriendMailConditionRecord(index + 1, raw));
            }

            var parsedEffects = new List<LovePlusFriendMailSendInfoRecord>(
                OriginalSendInfoCount);
            for (var index = 0; index < OriginalSendInfoCount; index++)
            {
                var offset = index * 3;
                parsedEffects.Add(new LovePlusFriendMailSendInfoRecord(
                    index,
                    sendInfoBytes[offset],
                    sendInfoBytes[offset + 1],
                    sendInfoBytes[offset + 2]));
            }
            return new LovePlusFriendMailNativeCatalog(
                parsedConditions.AsReadOnly(), parsedEffects.AsReadOnly());
        }

        /// <summary>
        /// FUN_00280750 for Friend Mode's scheduled slots and day-end band 6, including its
        /// date-seeded xorshift128 probability gate. Ordinary Friend Mode mail
        /// asks for flags 0xff, but no category-3/4 condition row uses the
        /// separate clock/rank flag; that flag is consumed by reply chains.
        /// </summary>
        public bool IsDeterministicallyEligible(
            LovePlusFriendMailConditionRecord record,
            LovePlusProgressionState progression,
            int girlSelector,
            byte triggerCategory,
            bool requireNoReplyParent = true,
            int? nativeTimeBand = null)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }
            if (record.NativeMailId == 0x71f ||
                (requireNoReplyParent && record.ReplyToMailId != 0) ||
                (triggerCategory != 0 && record.TriggerCategory != triggerCategory))
            {
                return false;
            }
            if (record.Dedupe && (progression.FriendMode.Communications.HasReceivedContactMail(
                    girlSelector, record.NativeMailId) || progression.FriendMode.Communications.Mail.Any(
                    value => value.GirlSelector == girlSelector &&
                             value.NativeMailId == record.NativeMailId)))
            {
                return false;
            }

            var relationship = progression.Relationship(checked((uint)girlSelector));
            var characterType = relationship.CharacterType;
            if (characterType < 0 || characterType > 3)
            {
                return false;
            }
            // FUN_0027dea4 calls FUN_00726a30 on the heroine record: the
            // five-level value comes from signed +0x48 Feeling, not +0x5c.
            var stage = RelationshipStage(characterType, relationship.Feeling);
            var timeBand = nativeTimeBand ?? progression.Calendar.DayPart + 2;
            if (timeBand < 2 || timeBand > 6)
                throw new ArgumentOutOfRangeException(nameof(nativeTimeBand));
            var date = progression.Calendar.OriginalDate;
            // 27dfb0 reads the Friend saved weekday (+0x58), not RTC weekday.
            var weekday = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
            if (record.UsesDateSeededProbability)
            {
                var chance = stage * 5 + Math.Max(
                    0,
                    (relationship.Feeling - 0x7f) / 16) * 3;
                var seed = checked((uint)(
                    date.Year + date.Month + date.Day + weekday + timeBand));
                if (ScenarioGameState.NativeDateSeededRandom(seed, 100) >= chance)
                {
                    return false;
                }
            }
            if (!HasBit(record.EligibilityMask, stage)) return false;

            var characterClass = CharacterTypeClass(girlSelector, characterType);
            if (!HasBit(record.EligibilityMask, 5 + characterClass)) return false;

            // FUN_0054b81c maps slots 0..3 to 2..5; FUN_0028062c maps
            // the completed-day owner byte >=4 to band 6.
            if (!HasBit(record.EligibilityMask, 9 + timeBand - 1)) return false;

            // 00280c8c..00280ca4: holiday (weekday == 0) tests bit 16, weekday tests bit 15.
            if (!HasBit(record.EligibilityMask, weekday == 0 ? 16 : 15)) return false;
            if (!HasBit(record.EligibilityMask, 17 + Season(date.Month))) return false;

            // In scheduled Friend Mode the queried heroine is the active
            // relationship record, which selects native context bit 21.
            return HasBit(record.EligibilityMask, 21);
        }

        public LovePlusFriendMailConditionRecord SelectDeterministic(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            int girlSelector,
            byte triggerCategory)
        {
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            var candidates = conditions.Where(value => IsDeterministicallyEligible(
                value, progression, girlSelector, triggerCategory)).ToArray();
            if (candidates.Length == 0) return null;
            return candidates[checked((int)scenarioState.NextRandom(
                checked((uint)candidates.Length)))];
        }

        public IReadOnlyList<int> ReplyOptions(int nativeMailId)
        {
            return Condition(nativeMailId).ReplyOptionIds
                .Where(value => value > 0 && value < OriginalSendInfoCount)
                .Select(value => checked((int)value))
                .Distinct()
                .ToArray();
        }

        /// <summary>
        /// The first half of code.bin FUN_00281fa4: scan every 0x14-byte row
        /// and collect rows whose +6 ushort names the player's outgoing mail.
        /// The native routine may append additional story-specific candidates
        /// in its switch before applying FUN_0028068c.
        /// </summary>
        public IReadOnlyList<LovePlusFriendMailConditionRecord> AutoResponseCandidates(
            int outgoingMailId)
        {
            if (outgoingMailId <= 0 || outgoingMailId >= OriginalSendInfoCount)
            {
                throw new ArgumentOutOfRangeException(nameof(outgoingMailId));
            }
            var list = conditions.Where(value => value.ReplyToMailId == outgoingMailId)
                .Take(32)
                .ToList();
            if (list.Count < 32)
            {
                // FUN_00281fa4: Quest #168 (0xa8) wrong-answer quiz options have
                // ReplyToMailId == 0 in condition.mlp and are appended by the switch.
                int extra;
                switch (outgoingMailId)
                {
                    case 554:
                    case 555:
                        extra = 1747;
                        break;
                    case 557:
                    case 558:
                        extra = 1750;
                        break;
                    case 560:
                    case 561:
                        extra = 1753;
                        break;
                    case 563:
                    case 564:
                        extra = 1756;
                        break;
                    case 566:
                    case 567:
                        extra = 1759;
                        break;
                    default:
                        extra = 0;
                        break;
                }
                if (extra != 0 && extra <= conditions.Count)
                {
                    list.Add(Condition(extra));
                }
            }
            return list.ToArray();
        }

        /// <summary>
        /// Deterministic portion of FUN_0028068c/FUN_00280750 used for a
        /// reply-chain candidate. Unlike ordinary scheduled mail, the native
        /// caller does not request +6 parent rejection or date-seeded probability.
        /// Friend mode (72693c == -1) uses bit 21, not the Lover bits 22/23.
        /// </summary>
        public bool IsAutoResponseEligible(
            LovePlusFriendMailConditionRecord record,
            LovePlusProgressionState progression,
            int girlSelector,
            int? nativeTimeBand = null,
            int? nativeDayKind = null)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (record.NativeMailId == 0x71f) return false;

            var relationship = progression.Relationship(checked((uint)girlSelector));
            var characterType = relationship.CharacterType;
            if (characterType < 0 || characterType > 3) return false;
            // 280bb4..280bc4 caps the Friend eligibility mask at stage 2;
            // the preceding probability calculation still uses all five stages.
            var stage = Math.Min(2, RelationshipStage(characterType, relationship.Feeling));
            if (!HasBit(record.EligibilityMask, stage)) return false;
            if (!HasBit(record.EligibilityMask,
                    5 + CharacterTypeClass(girlSelector, characterType))) return false;

            var timeBand = nativeTimeBand ?? progression.Calendar.DayPart + 2;
            if (!HasBit(record.EligibilityMask, 9 + timeBand - 1)) return false;
            var date = progression.Calendar.OriginalDate;
            var dayKind = nativeDayKind ?? LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
            if (!HasBit(record.EligibilityMask, dayKind == 0 ? 16 : 15)) return false;
            if (!HasBit(record.EligibilityMask, 17 + Season(date.Month))) return false;

            return HasBit(record.EligibilityMask, 21);
        }

        /// <summary>
        /// Exact Friend Mode threshold used by the eligibility-mask
        /// 0x02000000 branch in FUN_00280750. The native branch compares a
        /// random value in [0, 99] against this sum and accepts when random is
        /// strictly smaller. Hour/minute are supplied explicitly so contract
        /// tests and replay tools do not depend on the workstation clock.
        /// </summary>
        public static int ClockProbabilityThreshold(
            LovePlusProgressionState progression,
            int girlSelector,
            int hour,
            int minute,
            int? nativeDayKind = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour));
            if (minute < 0 || minute > 59) throw new ArgumentOutOfRangeException(nameof(minute));

            var relationship = progression.Relationship(checked((uint)girlSelector));
            var characterType = relationship.CharacterType;
            if (characterType < 0 || characterType > 3)
            {
                return 0;
            }

            // 280a2c..280ae4 first rounds the minute by the original integer
            // expression, then applies holiday/Saturday overrides. 24:00
            // wraps the lookup INDEX to zero; it does not return value zero.
            var roundedHour = hour + (minute >= 30 ? 1 : 0);
            var halfHourIndex = checked(roundedHour * 2);
            var clock = halfHourIndex < ClockProbabilityByHalfHour.Length
                ? ClockProbabilityByHalfHour[halfHourIndex]
                : ClockProbabilityByHalfHour[0];
            var dayKind = nativeDayKind ?? LovePlusFriendModeDayKindResolver.Resolve(
                progression.Calendar);
            // Original float-bit intervals 41000000..418c0000 (holiday),
            // 41480000..41500000 / 41500000..41580000 / 41580000..41880000
            // (Saturday). roundedHour is integral, so the first Saturday
            // interval [12.5,13) cannot be selected by this clock path.
            if (dayKind == 0 && roundedHour >= 8 && roundedHour <= 17) clock = 50;
            else if (dayKind == 6 && roundedHour == 13) clock = 70;
            else if (dayKind == 6 && roundedHour >= 14 && roundedHour <= 16) clock = 40;
            var stage = RelationshipStage(
                characterType,
                relationship.Feeling);
            // 280b1c: no active lover selects rank 1. Friend affection is not
            // the Lover rank input used by 726b58.
            return clock +
                   ClockProbabilityByRelationshipStage[stage] +
                   ClockProbabilityByRelationshipRank[0];
        }

        public LovePlusFriendMailConditionRecord SelectAutoResponse(
            int outgoingMailId,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            int girlSelector)
        {
            var now = DateTime.Now;
            return SelectAutoResponse(
                outgoingMailId,
                progression,
                scenarioState,
                girlSelector,
                now.Hour,
                now.Minute);
        }

        public LovePlusFriendMailConditionRecord SelectAutoResponse(
            int outgoingMailId,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            int girlSelector,
            int originalClockHour,
            int originalClockMinute)
        {
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            // FUN_00281fa4 consumes this roll before it filters response
            // candidates. Friend Mode's ordinary incoming mail can expose
            // only outgoing IDs 6, 7, and 8; those cases do not append a
            // candidate, but FUN_0027ba4c applies this exact Feeling delta.
            var replyEffect = FriendReplyRelationshipDelta(
                outgoingMailId,
                scenarioState.NextRandom(100), scheduledContext: true);
            if (replyEffect != 0)
            {
                progression.Relationship(checked((uint)girlSelector))
                    .AddFeeling(replyEffect);
            }
            var ownerSlot = LovePlusFriendQuestMailResolver.ObservedOwnerSlot(
                scenarioState, progression.Calendar.DayPart);
            var timeBand = ownerSlot < 4 ? ownerSlot + 2 : 6;
            var dayKind = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
            var candidates = new List<LovePlusFriendMailConditionRecord>();
            foreach (var value in AutoResponseCandidates(outgoingMailId))
            {
                if (value.NativeMailId == 0x71f) continue;
                // 280a04 precedes 280b80: every probability-marked candidate
                // consumes its roll BEFORE deterministic masks reject it.
                if (value.UsesClockProbability && scenarioState.NextRandom(100) >=
                    ClockProbabilityThreshold(progression, girlSelector,
                        originalClockHour, originalClockMinute, dayKind)) continue;
                if (IsAutoResponseEligible(value, progression, girlSelector, timeBand, dayKind))
                    candidates.Add(value);
            }
            if (candidates.Count == 0) return null;
            return candidates[checked((int)scenarioState.NextRandom(
                checked((uint)candidates.Count)))];
        }

        /// <summary>
        /// The complete FUN_00281fa4 switch surface reachable from ordinary
        /// Friend Mode mail. IDs 6/7/8 use one 0..99 roll and call
        /// FUN_0027ba4c with 4/8/16. That helper reaches FUN_0026aaf8's
        /// bounded Feeling scalar, as does condition.mlp byte +5.
        /// </summary>
        public static int FriendReplyRelationshipDelta(
            int outgoingMailId,
            uint probabilityRoll,
            bool scheduledContext = false)
        {
            if (probabilityRoll >= 100)
                throw new ArgumentOutOfRangeException(nameof(probabilityRoll));

            var delta = outgoingMailId switch
            {
                6 => probabilityRoll < 70 ? 4 : 8,
                7 => probabilityRoll < 30 ? 4 :
                    probabilityRoll < 70 ? 8 : 16,
                8 => probabilityRoll < 60 ? 8 : 16,
                _ => 0
            };
            if (!scheduledContext || delta == 0) return delta;

            // FUN_0027ba4c divides the effect by four in a scheduled-mail
            // context and promotes a zero result to one.
            var reduced = delta / 4;
            return reduced == 0 ? 1 : reduced;
        }

        /// <summary>
        /// Applies the ToDo progress side effect from FUN_00281fa4's extended
        /// outgoing-mail switch. The generated mail-to-flag table is read
        /// directly from code.bin; FUN_0027e6f8 increments the selected U8
        /// flag and saturates it at 0xff.
        /// </summary>
        public static uint ApplyFriendToDoProgress(
            int outgoingMailId,
            ScenarioGameState scenarioState)
        {
            if (scenarioState == null)
                throw new ArgumentNullException(nameof(scenarioState));

            // FUN_00281fa4: all 15 quiz reply options (553..567) for Quest #168 (0xa8)
            // execute FUN_004400c0(0xa8, 1) to advance the quest's answered-mail counter.
            if (outgoingMailId >= 553 && outgoingMailId <= 567)
            {
                var actionKey = LovePlusFriendQuestState.ActionCountKey(168u);
                scenarioState.WriteNativeValue(
                    actionKey,
                    unchecked(scenarioState.ReadNativeValue(actionKey) + 1u) & 0xffffu);
            }

            var index = outgoingMailId - LovePlusFriendModeNativeContract
                .FriendMailTodoProgressFirstMailId;
            if (index < 0 ||
                index >= LovePlusFriendModeNativeContract
                    .FriendMailTodoProgressFlags.Length)
            {
                return 0;
            }

            var flagId = LovePlusFriendModeNativeContract
                .FriendMailTodoProgressFlags[index];
            if (flagId == 0)
            {
                return 0;
            }

            var current = scenarioState.ReadU8Flag(flagId);
            scenarioState.WriteU8Flag(
                flagId,
                current < byte.MaxValue ? current + 1u : byte.MaxValue);
            return flagId;
        }

        public static int RelationshipStage(int characterType, int score)
        {
            return LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(
                characterType, score);
        }

        public static int CharacterTypeClass(int girlSelector, int characterType)
        {
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (characterType < 0 || characterType > 3)
                throw new ArgumentOutOfRangeException(nameof(characterType));
            if (CharacterTypeClasses[girlSelector, 0] == characterType) return 3;
            if (CharacterTypeClasses[girlSelector, 1] == characterType) return 2;
            if (CharacterTypeClasses[girlSelector, 2] == characterType) return 0;
            return 3;
        }

        public static int Season(int month)
        {
            if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month));
            if (month >= 3 && month <= 5) return 0;
            if (month >= 6 && month <= 8) return 1;
            if (month >= 9 && month <= 11) return 2;
            return 3;
        }

        private static bool HasBit(uint value, int bit) => (value & (1u << bit)) != 0;
    }
}
