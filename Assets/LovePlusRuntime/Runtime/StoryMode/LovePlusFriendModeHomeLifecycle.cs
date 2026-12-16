using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Friend quest result, hint and counter branches of FUN_002848ec.
    /// Operands and story-route flags come from the locked ARM contract.
    /// </summary>
    public static class LovePlusFriendQuestMailResolver
    {
        private const uint PreviousOwnerSlotKey = 0xa5f40000u;
        private const uint HistoryInitializedKey = 0xa5f40001u;
        private const uint HistoryKeyBase = 0xa5f41000u;

        public static int ObservedOwnerSlot(ScenarioGameState state, int fallback)
        {
            var saved = state.ReadNativeValue(PreviousOwnerSlotKey);
            if (saved > LovePlusCalendarState.OriginalDayPartCount + 1)
                throw new InvalidOperationException("Saved Friend mail owner slot is invalid.");
            return saved == 0 ? fallback : (int)saved - 1;
        }

        // FUN_00285b08 compares the owner byte, NOT the Calendar's four slots.
        // FUN_0028062c maps 0..3 to bands 2..5 and owner >=4 to band 6.
        public static void ObserveOwnerSlot(
            LovePlusProgressionState progression, ScenarioGameState state,
            int ownerSlot, LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (ownerSlot < 0 || ownerSlot > LovePlusCalendarState.OriginalDayPartCount)
                throw new ArgumentOutOfRangeException(nameof(ownerSlot));
            if (!progression.FriendMode.IsActive) return;
            LovePlusFriendTimeFlags.SetClock(state, progression.Calendar.Day,
                LovePlusFriendTimeFlags.HourForOwnerSlot(ownerSlot));
            var previous = state.ReadNativeValue(PreviousOwnerSlotKey);
            state.WriteNativeValue(PreviousOwnerSlotKey, checked((uint)ownerSlot + 1));
            // Native previous==-1 initializes the observer without producing
            // a slot-change event. Saved observers must not replay on load.
            if (previous == 0 || previous == ownerSlot + 1) return;
            // 285b08 sets context +0x6c bit 8 on every owner-slot change;
            // 288120 consumes pending replies before generating slot mail.
            LovePlusFriendModeMailReplyResolver.RecordSentInOwnerSlot(progression, state, false);
            progression.FriendMode.Communications.PendingMail.AdvanceOwner(
                progression, updates: 0, slotChanged: true, catalog: catalog, state: state, ownerSlot: ownerSlot);
            var band = ownerSlot < 4 ? ownerSlot + 2 : 6;
            GenerateForTimeBand(progression, state, band, catalog);
            LovePlusFriendContactMailResolver.ObserveMailOwner(progression, band, catalog);
        }

        public static void GenerateForTimeBand(
            LovePlusProgressionState progression, ScenarioGameState state,
            int band, LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (band < 2 || band > 6) throw new ArgumentOutOfRangeException(nameof(band));
            if (!progression.FriendMode.IsActive) return;
            var communications = progression.FriendMode.Communications;
            EnsureHistory(state, communications);
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            if (band == LovePlusFriendQuestNativeTable.ResultBand)
                ResolveOverdueResults(progression, state, Deliver);
            var hints = LovePlusFriendQuestNativeTable.MailHints;
            for (var i = 0; i < hints.GetLength(0); i++)
            {
                if (!LovePlusFriendQuestState.IsActive(state, (int)hints[i, 0]) ||
                    state.ReadBitFlag(hints[i, 10]) != 0) continue;
                var first = (int)hints[i, 2];
                if (band != LovePlusFriendQuestNativeTable.MailMorningBand)
                {
                    // Native scans physical slots, not insertion order. A
                    // deleted/reused slot can change which hint wins last.
                    foreach (var mail in communications.Mail.OrderBy(value => value.NativeSlotIndex))
                    {
                        if (mail.NativeMailId < first || mail.NativeMailId >= first + hints[i, 5] ||
                            LovePlusFriendModeMailReplyResolver.Options(mail, catalog).Count == 0) continue;
                        if (hints[i, 6] != 0 && mail.NativeMailId < hints[i, 6])
                            state.WriteU8Flag(hints[i, 7], (uint)(mail.NativeMailId - first + 1));
                        mail.CloseReplyWindow();
                    }
                    continue;
                }
                var weekday = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
                if ((hints[i, 13] != 0 && (weekday == 0 || weekday == 6)) ||
                    state.ReadBitFlag(hints[i, 9]) != 0 ||
                    LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, hints[i, 11],
                        new LovePlusProgressDayCounterState(state).ReadForFriend(progression),
                        (int)hints[i, 12])) continue;
                if (hints[i, 7] == 0)
                {
                    var id = first + (state.ReadNativeValue(HistoryKeyBase + (uint)first) != 0 ? 1 : 0);
                    Deliver(id, (int)hints[i, 1]);
                    // Alternation clears the other history bit even if full.
                    state.WriteNativeValue(HistoryKeyBase + (uint)(first + (id == first ? 1 : 0)), 0);
                }
                else
                {
                    var pool = state.ReadU8Flag(hints[i, 7]) == 0 ? hints[i, 3] : hints[i, 4];
                    if (Deliver(first + (int)state.NextRandom(pool), (int)hints[i, 1]))
                        state.WriteU8Flag(hints[i, 8], 0);
                }
            }
            if (state.ReadBitFlag(LovePlusFriendQuestNativeTable.MailElapsedFlag) != 0) return;
            if (LovePlusFriendQuestState.IsActive(state, LovePlusFriendQuestNativeTable.MailMorningQuest))
            {
                if (band == LovePlusFriendQuestNativeTable.MailMorningBand)
                {
                    Deliver(LovePlusFriendQuestNativeTable.MailMorningFirst + (int)state.NextRandom(
                        (uint)LovePlusFriendQuestNativeTable.MailMorningCount),
                        LovePlusFriendQuestNativeTable.MailMorningGirl);
                }
                else
                {
                    foreach (var mail in communications.Mail)
                    {
                        if (mail.NativeMailId >= LovePlusFriendQuestNativeTable.MailMorningFirst &&
                            mail.NativeMailId <= LovePlusFriendQuestNativeTable.MailMorningFirst +
                                LovePlusFriendQuestNativeTable.MailCloseLastOffset)
                            mail.CloseReplyWindow();
                    }
                }
            }
            if (LovePlusFriendQuestState.IsActive(state, LovePlusFriendQuestNativeTable.MailSequenceQuest) &&
                band == LovePlusFriendQuestNativeTable.MailSequenceBand)
            {
                var index = 0;
                for (; index < LovePlusFriendQuestNativeTable.MailSequenceCount; index++)
                {
                    var id = SequenceId(index);
                    if (state.ReadNativeValue(HistoryKeyBase + (uint)id) != 0) continue;
                    Deliver(id, LovePlusFriendQuestNativeTable.MailSequenceGirl);
                    break;
                }
                // Native reset follows the index, even when delivery failed.
                if (index >= LovePlusFriendQuestNativeTable.MailSequenceResetIndex)
                    for (var i = 0; i < LovePlusFriendQuestNativeTable.MailSequenceCount; i++)
                        state.WriteNativeValue(HistoryKeyBase + (uint)SequenceId(i), 0);
            }
            if (LovePlusFriendQuestState.IsActive(state, LovePlusFriendQuestNativeTable.MailEveningQuest) &&
                band == LovePlusFriendQuestNativeTable.MailEveningBand)
                Deliver(LovePlusFriendQuestNativeTable.MailEveningFirst + (int)state.NextRandom(
                    (uint)LovePlusFriendQuestNativeTable.MailEveningCount),
                    LovePlusFriendQuestNativeTable.MailEveningGirl);

            bool Deliver(int id, int girl)
            {
                catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
                var row = catalog.Condition(id);
                // These original rows have raw[4]==0: the sequence's explicit
                // history lookup above is separate from condition deduplication.
                if (!catalog.IsDeterministicallyEligible(row, progression, girl, 0,
                        requireNoReplyParent: false, nativeTimeBand: band)) return false;
                if (LovePlusGeneratedMailReceiver.TryReceive(progression, state, girl, id, band - 2) == null) return false;
                state.WriteNativeValue(HistoryKeyBase + (uint)id, 1);
                LovePlusFriendMailCallbackState.ApplyIncomingEffects(progression, girl, row.RelationshipDelta);
                return true;
            }
        }

        private static void ResolveOverdueResults(LovePlusProgressionState progression,
            ScenarioGameState state, Func<int, int, bool> deliver)
        {
            var first = LovePlusFriendQuestNativeTable.ResultFirstQuest;
            var end = Math.Min(LovePlusFriendQuestNativeTable.RecordCount,
                first + LovePlusFriendQuestNativeTable.ResultQuestCount);
            // Native manager enumerates record IDs ascending. Successful result
            // delivery removes an active record and restarts enumeration at 0.
            for (var quest = first; quest < end; quest++)
            {
                if (!LovePlusFriendQuestState.IsActive(state, quest) ||
                    !LovePlusFriendQuestState.TryGetNativeDeadlineDifference(state, quest,
                        progression.Calendar.Day, out var difference) || difference >= 0) continue;
                var girl = (quest - first) / LovePlusFriendQuestNativeTable.ResultQuestsPerGirl;
                var passed = state.ReadBitFlag(LovePlusFriendQuestNativeTable.ResultSuccessFlags[girl]) != 0;
                var count = LovePlusFriendQuestState.ReadActionCount(state, quest);
                var overrides = LovePlusFriendQuestNativeTable.ResultCounterOverrides;
                for (var i = 0; i < overrides.GetLength(0); i++)
                {
                    if (overrides[i, 0] != quest) continue;
                    count = (int)state.ReadU8Flag(overrides[i, 1]);
                    passed = count >= LovePlusFriendQuestNativeTable.ResultRequiredCount;
                    break;
                }
                var route = LovePlusFriendModeNativeRules.ResolveQuestResultRoute((uint)girl, state);
                var outcome = passed ? 0 : 1;
                if (!deliver(LovePlusFriendQuestNativeTable.ResultMailIds[route, outcome], girl)) continue;
                var localIndex = (quest - first) % LovePlusFriendQuestNativeTable.ResultQuestsPerGirl;
                var rewardClass = Array.IndexOf(LovePlusFriendQuestNativeTable.ResultSmallRewardIndices,
                    localIndex) >= 0 ? 0 : 1;
                var relationship = progression.Relationship((uint)girl);
                relationship.SetTokimeki(LovePlusFriendModeNativeRules.ApplyFriendModeAffectionDelta(
                    relationship.Tokimeki, LovePlusFriendQuestNativeTable.ResultAffection[rewardClass, outcome],
                    (uint)girl, state));
                // Incoming mail's own Feeling delta has already been applied.
                relationship.AddFeeling(passed ? LovePlusFriendQuestNativeTable.ResultSuccessFeeling[route] :
                    LovePlusFriendQuestNativeTable.ResultFailureFeeling[Math.Min(count, 2)]);
                var completionDate = progression.Calendar.OriginalDate;
                LovePlusFriendQuestState.ResolveFromOwner(state, quest, passed,
                    new DateTime(completionDate.Year, completionDate.Month, completionDate.Day));
                if (passed) LovePlusFriendQuestState.AddQuestPoints(state,
                    LovePlusFriendQuestNativeTable.ResultQuestPoints);
                quest = first - 1;
            }
        }

        // FUN_00285834 writes these flags when an unread, replyable hint is
        // opened. It neither requires the quest to remain active nor waits
        // for the player to choose a reply.
        public static bool OpenMail(LovePlusProgressionState progression, ScenarioGameState state,
            string id, LovePlusFriendMailNativeCatalog catalog = null)
        {
            var mail = progression.FriendMode.Communications.Mail.Single(value => value.Id == id);
            if (mail.IsRead) return false;
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            if (LovePlusFriendModeMailReplyResolver.Options(mail, catalog).Count != 0)
            {
                var hints = LovePlusFriendQuestNativeTable.MailHints;
                for (var i = 0; i < hints.GetLength(0); i++)
                {
                    var first = (int)hints[i, 2];
                    if (hints[i, 8] == 0 || mail.NativeMailId < first ||
                        mail.NativeMailId >= first + hints[i, 5]) continue;
                    state.WriteU8Flag(hints[i, 8], mail.NativeMailId < hints[i, 6]
                        ? (uint)(mail.NativeMailId - first + 1) : state.ReadU8Flag(hints[i, 7]));
                }
            }
            progression.FriendMode.Communications.MarkRead(id);
            progression.Relationship((uint)mail.GirlSelector).RecordMailRead();
            return true;
        }

        private static int SequenceId(int index) => LovePlusFriendQuestNativeTable.MailSequenceFirst +
            index * LovePlusFriendQuestNativeTable.MailSequenceStride;

        private static void EnsureHistory(ScenarioGameState state, LovePlusFriendModeCommunications communications)
        {
            var version = state.ReadNativeValue(HistoryInitializedKey);
            if (version >= 2) return;
            // Older saves have no native delivery history. Preserve only
            // demonstrable deliveries; deleted pre-upgrade mail is unknowable.
            for (var i = 0; version == 0 && i < LovePlusFriendQuestNativeTable.MailSequenceCount; i++)
            {
                var id = SequenceId(i);
                if (communications.Mail.Any(mail => mail.NativeMailId == id &&
                        mail.Direction == LovePlusFriendMailDirection.Incoming))
                    state.WriteNativeValue(HistoryKeyBase + (uint)id, 1);
            }
            var first = (int)LovePlusFriendQuestNativeTable.MailHints[0, 2];
            for (var id = first; id < first + LovePlusFriendQuestNativeTable.MailHints[0, 3]; id++)
                if (communications.Mail.Any(mail => mail.NativeMailId == id &&
                        mail.Direction == LovePlusFriendMailDirection.Incoming))
                    state.WriteNativeValue(HistoryKeyBase + (uint)id, 1);
            state.WriteNativeValue(HistoryInitializedKey, 2);
        }
    }

    /// <summary>
    /// Exact p050 route identities recovered from each original SBN2 object.
    /// Token catalog only. Neither these dialogue objects nor ordinary action
    /// category 0x21 are evidence of contact qualification (see 4cdcd0).
    /// </summary>
    public static class LovePlusFriendModeContactExchangeResolver
    {
        public const string ManakaEventId = "friend-mode:manaka:p050-object0";
        public const string RinkoEventId = "friend-mode:rinko:p050-object1";
        public const string NeneEventId = "friend-mode:nene:p050-object2";

        private static readonly ulong[] RouteTokens =
        {
            0x1000320000000000ul,
            0x1000320001000000ul,
            0x1000320002000000ul
        };

        private static readonly string[] StableEventIds =
        {
            ManakaEventId,
            RinkoEventId,
            NeneEventId
        };

        public static string EventIdForGirl(int girlSelector)
        {
            if (girlSelector < 0 || girlSelector >= RouteTokens.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }
            return StableEventIds[girlSelector];
        }

        public static bool TryResolveGirl(ulong token, out int girlSelector)
        {
            for (var index = 0; index < RouteTokens.Length; index++)
            {
                if (RouteTokens[index] != token)
                {
                    continue;
                }
                girlSelector = index;
                return true;
            }
            girlSelector = -1;
            return false;
        }

        public static ulong TokenForGirl(int girlSelector)
        {
            if (girlSelector < 0 || girlSelector >= RouteTokens.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }
            return RouteTokens[girlSelector];
        }
    }

    public sealed class LovePlusFriendModeDayEndMailResolution
    {
        internal LovePlusFriendModeDayEndMailResolution(
            int girlSelector,
            uint pendingFlag,
            LovePlusFriendMail receivedMail = null)
        {
            GirlSelector = girlSelector;
            PendingFlag = pendingFlag;
            ReceivedMail = receivedMail;
        }

        public int GirlSelector { get; }
        public uint PendingFlag { get; }
        public LovePlusFriendMail ReceivedMail { get; }
        public int MessageSelector => checked((int)(PendingFlag & 0xffu));
        public bool HasPendingMail => GirlSelector >= 0;
    }

    /// <summary>
    /// Reproduces FriendModeHome's state-11 scan at 0x004b19ec and
    /// 0x00257bb0. The first eligible pending flag wins; no random draw occurs
    /// at day end.
    /// </summary>
    public static class LovePlusFriendModeDayEndMailResolver
    {
        private static readonly uint[] BlockerFlags =
        {
            0x01000020u,
            0x02000020u,
            0x03000020u
        };

        private static readonly uint[][] PendingFlags =
        {
            new[] { 0x94000036u, 0x94000037u, 0x94000038u },
            new[] { 0x8b000036u, 0x8b000037u, 0x8b000038u },
            new[] { 0x81000036u, 0x81000037u, 0x81000038u }
        };

        public static LovePlusFriendModeDayEndMailResolution Resolve(
            ScenarioGameState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            for (var girl = 0; girl < PendingFlags.Length; girl++)
            {
                if (state.ReadBitFlag(BlockerFlags[girl]) != 0)
                {
                    continue;
                }

                var pending = PendingFlags[girl].FirstOrDefault(
                    flag => state.ReadBitFlag(flag) != 0);
                if (pending != 0)
                {
                    return new LovePlusFriendModeDayEndMailResolution(girl, pending);
                }
            }

            return new LovePlusFriendModeDayEndMailResolution(-1, 0u);
        }

        public static LovePlusFriendModeDayEndMailResolution Consume(
            ScenarioGameState state,
            LovePlusProgressionState progression)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }

            var resolution = Resolve(state);
            if (!resolution.HasPendingMail)
            {
                return resolution;
            }

            var received = progression.FriendMode.Communications.Receive(
                resolution.GirlSelector,
                resolution.MessageSelector,
                resolution.PendingFlag,
                progression.Calendar.Day,
                progression.Calendar.DayPart);
            state.WriteBitFlag(resolution.PendingFlag, 0u);
            return new LovePlusFriendModeDayEndMailResolution(
                resolution.GirlSelector,
                resolution.PendingFlag,
                received);
        }
    }

    /// <summary>
    /// Original ordinary-mail update branch from FUN_00288120. It runs once in
    /// Friend Mode's morning band, chooses a heroine, promotes category 3 to 4
    /// at the native stage-dependent 5/10 percent rates, then delegates the
    /// 1..0x728 scan and uniform candidate draw to FUN_00281cac's port.
    /// </summary>
    public static class LovePlusFriendModeOrdinaryMailResolver
    {
        public static LovePlusFriendMail TryGenerateForCurrentDay(
            ScenarioGameState state,
            LovePlusProgressionState progression,
            LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (progression.Calendar.DayPart != 0 ||
                !progression.FriendMode.MarkOrdinaryMailChecked(
                    progression.Calendar.Day))
            {
                return null;
            }

            var girl = checked((int)state.NextRandom(
                LovePlusProgressionState.GirlCount));
            // FUN_00288120: suppress Rinko's morning ordinary mail while Quest #145 (0x91) is active.
            if (girl == 1 && LovePlusFriendQuestState.IsActive(state, 0x91))
            {
                return null;
            }
            var relationship = progression.Relationship(checked((uint)girl));
            if (!progression.FriendMode.Communications.IsMailContactEnabled(girl) || relationship.CharacterType < 0)
            {
                return null;
            }

            var stage = LovePlusFriendMailNativeCatalog.RelationshipStage(
                relationship.CharacterType,
                relationship.Feeling);
            byte category = 3;
            if ((stage == 3 && state.NextRandom(100) < 5) ||
                (stage == 4 && state.NextRandom(100) < 10))
            {
                category = 4;
            }

            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var selected = catalog.SelectDeterministic(
                progression,
                state,
                girl,
                category);
            if (selected == null && category == 4)
            {
                selected = catalog.SelectDeterministic(
                    progression,
                    state,
                    girl,
                    3);
            }
            if (selected == null) return null;

            var mail = LovePlusGeneratedMailReceiver.TryReceive(progression, state,
                girl, selected.NativeMailId, progression.Calendar.DayPart);
            if (mail == null) return null;
            LovePlusFriendMailCallbackState.ApplyIncomingEffects(progression, girl, selected.RelationshipDelta);
            return mail;
        }
    }

    public sealed class LovePlusFriendMailReplyResolution
    {
        internal LovePlusFriendMailReplyResolution(
            LovePlusFriendMail outgoingMail,
            LovePlusFriendMail automaticResponse,
            int feelingDelta,
            int callback10Delta,
            int callback1CDelta)
        {
            OutgoingMail = outgoingMail;
            AutomaticResponse = automaticResponse;
            FeelingDelta = feelingDelta;
            Callback10Delta = callback10Delta;
            Callback1CDelta = callback1CDelta;
        }

        public LovePlusFriendMail OutgoingMail { get; }
        // Retained for existing consumers; native replies are now queued and
        // delivered by the mail owner, never returned by the send operation.
        public LovePlusFriendMail AutomaticResponse { get; }
        public int FeelingDelta { get; }
        // No original callback in this send transaction writes heroine Evaluation.
        public int EvaluationDelta => 0;
        public int Callback10Delta { get; }
        public int Callback1CDelta { get; }
    }

    /// <summary>
    /// Reply words at condition.mlp +8/+10/+12 and their sendinfo.mlp effects.
    /// FUN_00288770 applies byte 2 through callback slot +0x28 and byte 3
    /// through +0x2c after recording the outgoing native mail ID.
    /// </summary>
    public static class LovePlusFriendModeMailReplyResolver
    {
        private const uint SentInOwnerSlotObservedKey = 0xa5f40002u;
        internal const uint RetrospectSentInOwnerSlotKey = 0xa5f40003u;
        public const string ProactiveLimitNotice = "（……可能发太多邮件了吧。回头再说吧。）"; // p079 object 0

        public static bool CanStartProactive(LovePlusProgressionState progression, ScenarioGameState state)
        {
            // 6cf474 reads the same private bit that 288770 writes. Retail imports
            // already contain that bit. Earlier Unity saves never wrote it in Friend.
            var box = progression.FriendMode.Communications;
            if (box.IsRetrospectBank)
            {
                if (state.TryReadNativeValue(RetrospectSentInOwnerSlotKey, out var sent)) return sent == 0;
            }
            else
            {
                var flags = new LovePlusLoverMailNotificationState(state);
                if (flags.TryReadPrivateFlag(15, out var sent) && sent) return false;
                if (state.ReadNativeValue(SentInOwnerSlotObservedKey) != 0 ||
                    state.ReadNativeValue(LovePlusOriginal3dsSaveImporter.OriginalMailBankKey) != 0) return true;
            }

            var calendar = progression.Calendar;
            var ownerSlot = LovePlusFriendQuestMailResolver.ObservedOwnerSlot(state, calendar.DayPart);
            var dayPart = Math.Min(ownerSlot, LovePlusCalendarState.OriginalDayPartCount - 1);
            return !box.Mail.Any(mail =>
                mail.Direction == LovePlusFriendMailDirection.Outgoing && mail.NativeMailId != 0 &&
                mail.GameDay == calendar.Day && mail.DayPart == dayPart);
        }

        internal static void RecordSentInOwnerSlot(LovePlusProgressionState progression, ScenarioGameState state, bool sent)
        {
            if (progression.FriendMode.Communications.IsRetrospectBank)
                state.WriteNativeValue(RetrospectSentInOwnerSlotKey, sent ? 1u : 0u);
            else
            {
                new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(15, sent);
                state.WriteNativeValue(SentInOwnerSlotObservedKey, 1);
            }
        }

        public const int FriendComposeCategory = LovePlusFriendModeNativeContract.FriendProactiveMailCategory;
        public const int OriginalFixedCallback10Delta =
            LovePlusFriendModeNativeContract.MailCallbackFixedFirstDelta;

        public static IReadOnlyList<int> Options(
            LovePlusFriendMail mail,
            LovePlusFriendMailNativeCatalog catalog = null)
        {
            if (mail == null) throw new ArgumentNullException(nameof(mail));
            if (mail.Direction != LovePlusFriendMailDirection.Incoming ||
                mail.NativeMailId <= 0 || mail.IsReplied || mail.IsReplyWindowClosed)
            {
                return Array.Empty<int>();
            }
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            return catalog.ReplyOptions(mail.NativeMailId);
        }

        public static IReadOnlyList<int> ProactiveOptions(int category) =>
            ProactiveOptions(category, null, -1, -1);

        public static IReadOnlyList<int> ProactiveOptions(
            int category,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            int girlSelector)
        {
            var ownerSlot = progression == null
                ? -1
                : LovePlusFriendQuestMailResolver.ObservedOwnerSlot(scenarioState, progression.Calendar.DayPart);
            return ProactiveOptions(category, scenarioState, girlSelector, ownerSlot);
        }

        public static IReadOnlyList<int> ProactiveOptions(
            int category,
            ScenarioGameState scenarioState,
            int girlSelector,
            int ownerSlot)
        {
            if (category < 0 || category >= 4)
            {
                throw new ArgumentOutOfRangeException(nameof(category));
            }
            // 6cc510..6cc540: Friend owner +2c != 0 and +30/+34 == 0
            // permits (category == 0 && id != 577), not merely id != 577.
            // Other categories belong to non-Friend owner contexts.
            if (category != FriendComposeCategory) return Array.Empty<int>();
            var result = new List<int>(5);
            for (var phrase = 0; phrase < 5; phrase++)
            {
                var mailId = LovePlusFriendModeNativeContract
                    .ProactiveMailTemplates[category, phrase];
                // FUN_006cc4d0: active Quest #145 (0x91) overrides phrases 0..2 to 571..573
                // for Rinko in morning slot 0; active Quest #174 (0xae) overrides phrases 0..2
                // to 574..576 for Nene in night/bedtime slots (>= 4).
                if (phrase < 3 && scenarioState != null)
                {
                    if (LovePlusFriendQuestState.IsActive(scenarioState, 0x91) &&
                        ownerSlot == 0 && girlSelector == 1)
                    {
                        mailId = 0x23b + phrase;
                    }
                    else if (LovePlusFriendQuestState.IsActive(scenarioState, 0xae) &&
                             ownerSlot >= 4 && girlSelector == 2)
                    {
                        mailId = 0x23e + phrase;
                    }
                }
                // Both exceptions come from the generated code.bin contract:
                // ID 5 needs an appointment owner left null by both Friend initializers;
                // ID 577 is suppressed by the exact Friend owner context.
                if (mailId != 0 &&
                    mailId != LovePlusFriendModeNativeContract
                        .OwnerGatedProactiveMailId &&
                    mailId != LovePlusFriendModeNativeContract
                        .FriendSuppressedProactiveMailId)
                {
                    result.Add(mailId);
                }
            }
            return result;
        }

        public static LovePlusFriendMailReplyResolution SendProactive(
            LovePlusProgressionState progression,
            int girlSelector,
            int nativeMailId,
            ScenarioGameState scenarioState,
            LovePlusFriendMailNativeCatalog catalog = null,
            int emojiIndex = -1,
            DateTime? originalLocalClock = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (!progression.FriendMode.Communications.IsMailContactEnabled(girlSelector))
                throw new InvalidOperationException("The heroine is not an available mail contact.");
            var ownerSlot = LovePlusFriendQuestMailResolver.ObservedOwnerSlot(
                scenarioState, progression.Calendar.DayPart);
            if (!IsProactiveTemplate(nativeMailId, scenarioState, girlSelector, ownerSlot))
                throw new InvalidOperationException("Mail ID is not in the original compose table.");
            if (!CanStartProactive(progression, scenarioState))
                throw new InvalidOperationException(ProactiveLimitNotice);
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            return SendNativeAndApplyEffects(
                progression, girlSelector, nativeMailId, scenarioState, catalog, emojiIndex,
                originalLocalClock: originalLocalClock);
        }

        public static LovePlusFriendMailReplyResolution Send(
            LovePlusProgressionState progression,
            string incomingMailId,
            int replyMailId,
            ScenarioGameState scenarioState,
            LovePlusFriendMailNativeCatalog catalog = null,
            int emojiIndex = -1,
            DateTime? originalLocalClock = null)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            catalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var communications = progression.FriendMode.Communications;
            var incoming = communications.Mail.SingleOrDefault(value =>
                string.Equals(value.Id, incomingMailId, StringComparison.Ordinal));
            if (incoming == null)
                throw new InvalidOperationException("Incoming mail does not exist.");
            if (!Options(incoming, catalog).Contains(replyMailId))
                throw new InvalidOperationException("Reply is not offered by condition.mlp.");
            // Compatibility-retained old outboxes can be entirely unavailable.
            // Reject before mutating the incoming record; normal native boxes
            // always retain at least 20 unprotected recyclable records.
            if (!communications.CanStore(LovePlusFriendMailDirection.Outgoing))
                throw new InvalidOperationException("Release or delete a retained outgoing mail before replying.");

            LovePlusFriendQuestMailResolver.OpenMail(progression, scenarioState, incoming.Id, catalog);
            communications.MarkReplied(incoming.Id);
            return SendNativeAndApplyEffects(
                progression, incoming.GirlSelector, replyMailId,
                scenarioState, catalog, emojiIndex, incoming.NativeSequence, originalLocalClock);
        }

        private static bool IsProactiveTemplate(
            int nativeMailId,
            ScenarioGameState scenarioState = null,
            int girlSelector = -1,
            int ownerSlot = -1)
        {
            // Apply the same native FUN_006cc4d0 context gate at the mutation boundary.
            foreach (var offered in ProactiveOptions(FriendComposeCategory, scenarioState, girlSelector, ownerSlot))
            {
                if (offered == nativeMailId) return true;
            }
            return false;
        }

        private static LovePlusFriendMailReplyResolution SendNativeAndApplyEffects(
            LovePlusProgressionState progression,
            int girlSelector,
            int nativeMailId,
            ScenarioGameState scenarioState,
            LovePlusFriendMailNativeCatalog catalog,
            int emojiIndex,
            uint parentSequence = 0,
            DateTime? originalLocalClock = null)
        {
            var communications = progression.FriendMode.Communications;
            var outgoing = communications.SendNative(
                girlSelector,
                nativeMailId,
                progression.Calendar.Day,
                progression.Calendar.DayPart, parentSequence);
            outgoing.ObserveLoverAtReceipt(false);
            outgoing.ObserveNativeEmoji(emojiIndex);
            if (originalLocalClock.HasValue) outgoing.ObserveNativeTimestamp(originalLocalClock.Value);
            RecordSentInOwnerSlot(progression, scenarioState, true);
            LovePlusFriendMailNativeCatalog.ApplyFriendToDoProgress(
                nativeMailId,
                scenarioState);
            var effects = catalog.SendInfoAt(nativeMailId);
            var relationship = progression.Relationship(checked((uint)girlSelector));
            var beforeFeeling = relationship.Feeling;
            var callbacks = progression.FriendMode.MailCallbacks;
            var before10 = callbacks.Value10;
            var before1C = callbacks.Value1C;
            // FUN_00288770:0x00288908..0x00288944 enters this branch when
            // there is no active Lover Mode heroine, then calls the original
            // bounded affection writer FUN_002683c4 with delta +2.
            relationship.SetTokimeki(
                LovePlusFriendModeNativeRules.ApplyFriendModeAffectionDelta(
                    relationship.Tokimeki, 2,
                    checked((uint)girlSelector), scenarioState));
            if (scenarioState != null)
            {
                // Production keeps the native local-clock input. Replays may
                // supply it explicitly so workstation time cannot silently
                // change response selection or downstream RNG consumption.
                var clock = originalLocalClock ?? DateTime.Now;
                var selected = catalog.SelectAutoResponse(
                    nativeMailId,
                    progression,
                    scenarioState,
                    girlSelector,
                    clock.Hour,
                    clock.Minute);
                if (selected != null)
                {
                    communications.PendingMail.Enqueue(selected.NativeMailId, girlSelector, scenarioState,
                        outgoing.NativeSequence);
                }
            }
            // 288770 calls 281fa4 (genuine heroine reply Feeling + candidate
            // selection + delay RNG) BEFORE the independent owner callbacks.
            // 4b1e8c -> 72eb98 -> 3e4dc4/3e5a4c proves their target is NOT
            // the heroine: vtable 81d1e0+28/+2c -> slots +10/+1c.
            callbacks.Add10(OriginalFixedCallback10Delta);
            callbacks.Add1C(effects.SignedThird);
            callbacks.Add10(effects.SignedSecond);
            callbacks.ApplyEmoji(progression, girlSelector, emojiIndex);
            return new LovePlusFriendMailReplyResolution(
                outgoing,
                null,
                relationship.Feeling - beforeFeeling,
                callbacks.Value10 - before10,
                callbacks.Value1C - before1C);
        }
    }

    /// <summary>
    /// Existing telephone playback and legacy-save gate. The native Home
    /// selection/qualification chain is still unresolved; p050 completion
    /// must not manufacture this flag, nor may the mail-menu gate replace it.
    /// </summary>
    public static class LovePlusFriendModeTelephoneResolver
    {
        public const int NormalFriendTelephoneType = 9;

        // FUN_005d6138's DAT_005d64ec table at code.bin 0x007e08e0.
        // The bank byte selects t955/k955/a955 and FUN_0026a72c selects
        // object 1..3 from the heroine's current character type.
        private static readonly ulong[] TelephoneBankPrefixes =
        {
            0x1403bb0000000000ul,
            0x0b03bb0000000000ul,
            0x0103bb0000000000ul
        };

        public static bool IsEnabled(LovePlusProgressionState progression)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }

            // 4d94f0 -> vtable 821fcc +88 -> 4d90f4: selection 2
            // returns to Home, unlike RealTime's 4d95cc. The generated
            // operands come from that jump table and the process registry.
            return LovePlusFriendModeNativeContract.FriendHomeTelephoneSelectionProcess ==
                LovePlusFriendModeNativeContract.TelephoneSequenceProcess;
        }

        public static IReadOnlyList<int> CallableGirlSelectors(
            LovePlusProgressionState progression)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }

            if (!IsEnabled(progression)) return Array.Empty<int>();
            return Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                .Where(girl => progression.Relationship((uint)girl).ContactUnlocked)
                .ToArray();
        }

        public static LovePlusFriendTelephoneCall RecordCall(
            LovePlusProgressionState progression,
            int girlSelector,
            int telephoneType = 0,
            LovePlusFriendTelephoneOutcome outcome =
                LovePlusFriendTelephoneOutcome.Placed)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }

            var relationship = progression.Relationship(checked((uint)girlSelector));
            if (!IsEnabled(progression) || !relationship.ContactUnlocked)
            {
                throw new InvalidOperationException(
                    "Original Friend Home does not dispatch TelephoneSequence.");
            }
            relationship.RecordTelephoneCall();
            return progression.FriendMode.Communications.RecordCall(
                girlSelector,
                telephoneType,
                outcome,
                progression.Calendar.Day,
                progression.Calendar.DayPart);
        }

        public static ulong ConversationToken(
            LovePlusProgressionState progression,
            int girlSelector)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            var relationship = progression.Relationship(checked((uint)girlSelector));
            if (!IsEnabled(progression) || !relationship.ContactUnlocked)
                throw new InvalidOperationException(
                    "Original Friend Home does not dispatch TelephoneSequence.");
            if (relationship.CharacterType < 0)
                throw new InvalidOperationException(
                    "TelephoneSequence requires a resolved native character type.");
            var scriptNumber = LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(
                checked((uint)girlSelector), relationship.CharacterType);
            return TelephoneBankPrefixes[girlSelector] |
                   0x000000000a000000ul |
                   (checked((ulong)scriptNumber) << 16);
        }
    }

}
