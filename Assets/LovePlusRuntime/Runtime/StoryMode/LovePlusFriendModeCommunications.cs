using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum LovePlusFriendMailDirection
    {
        Incoming = 0,
        Outgoing = 1
    }

    public enum LovePlusFriendTelephoneOutcome
    {
        Placed = 0,
        Completed = 1,
        Unanswered = 2
    }

    [Serializable]
    public sealed class LovePlusFriendMailSnapshot
    {
        public string id;
        public int girl_selector;
        public int direction;
        public int native_mail_id;
        public int native_slot_index;
        public uint source_flag;
        public int game_day;
        public int day_part;
        public bool read;
        public bool replied;
        public bool reply_window_closed;
        public uint native_sequence;
        public uint parent_sequence;
        public bool protected_mail;
        public bool legacy_retained;
        public int[] generated_selections;
        public int native_body_style;
        public bool? native_realtime_receipt;
        public int native_player_name_type;
        public int native_player_name_code;
        public byte? native_downloaded_group;
        public byte? native_month;
        public byte? native_day;
        public byte? native_hour;
        public byte? native_minute;
        public bool? native_lover_at_receipt;
        public bool native_has_attachment;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string native_attachment_photo_id;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool native_attachment_captured;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public bool native_attachment_pending_capture;
        public int? native_emoji_index;
    }

    [Serializable]
    public sealed class LovePlusFriendTelephoneSnapshot
    {
        public int girl_selector;
        public int telephone_type;
        public int outcome;
        public int game_day;
        public int day_part;
    }

    public sealed class LovePlusFriendMail
    {
        internal LovePlusFriendMail(
            string id,
            int girlSelector,
            LovePlusFriendMailDirection direction,
            int nativeMailId,
            int nativeSlotIndex,
            uint sourceFlag,
            int gameDay,
            int dayPart,
            bool read,
            bool replied,
            bool replyWindowClosed = false,
            uint nativeSequence = 0,
            bool protectedMail = false,
            bool legacyRetained = false,
            uint parentSequence = 0,
            int[] generatedSelections = null, int nativeBodyStyle = 0,
            int nativePlayerNameType = 0, int nativePlayerNameCode = 0, bool? nativeRealtimeReceipt = null,
            byte? nativeDownloadedGroup = null,
            byte? nativeMonth = null, byte? nativeDay = null, byte? nativeHour = null, byte? nativeMinute = null,
            bool? nativeLoverAtReceipt = null, bool nativeHasAttachment = false, int? nativeEmojiIndex = null,
            string nativeAttachmentPhotoId = null, bool nativeAttachmentCaptured = false,
            bool nativeAttachmentPendingCapture = false)
        {
            if (string.IsNullOrWhiteSpace(id) ||
                girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount ||
                !Enum.IsDefined(typeof(LovePlusFriendMailDirection), direction) ||
                nativeMailId < 0 ||
                nativeMailId > LovePlusFriendMailNativeCatalog.OriginalConditionCount ||
                nativeSlotIndex < 0 || nativeSlotIndex >= MaximumNativeSlots || gameDay < 0 ||
                dayPart < 0 || dayPart >= LovePlusCalendarState.OriginalDayPartCount ||
                nativePlayerNameType < 0 || nativePlayerNameType > 4 ||
                nativePlayerNameCode < -1 || nativePlayerNameCode > ushort.MaxValue)
            {
                throw new ArgumentException("Friend Mode mail record is invalid.");
            }
            Id = id;
            GirlSelector = girlSelector;
            Direction = direction;
            NativeMailId = nativeMailId;
            NativeSlotIndex = nativeSlotIndex;
            SourceFlag = sourceFlag;
            GameDay = gameDay;
            DayPart = dayPart;
            IsRead = read;
            IsReplied = replied;
            IsReplyWindowClosed = replyWindowClosed;
            NativeSequence = nativeSequence;
            ParentSequence = parentSequence;
            IsProtected = protectedMail;
            IsLegacyRetained = legacyRetained;
            SetGeneratedSelections(generatedSelections);
            NativeBodyStyle = nativeBodyStyle;
            NativeRealtimeReceipt = nativeRealtimeReceipt;
            NativePlayerNameType = nativePlayerNameType;
            NativePlayerNameCode = nativePlayerNameCode;
            NativeDownloadedGroup = nativeDownloadedGroup;
            NativeMonth = nativeMonth;
            NativeDay = nativeDay;
            NativeHour = nativeHour;
            NativeMinute = nativeMinute;
            NativeLoverAtReceipt = nativeLoverAtReceipt;
            NativeHasAttachment = nativeHasAttachment;
            NativeAttachmentPhotoId = string.IsNullOrWhiteSpace(nativeAttachmentPhotoId) ? null : nativeAttachmentPhotoId;
            NativeAttachmentCaptured = nativeAttachmentCaptured;
            NativeAttachmentPendingCapture = nativeAttachmentPendingCapture;
            NativeEmojiIndex = nativeEmojiIndex;
        }

        public string Id { get; }
        public int GirlSelector { get; }
        public LovePlusFriendMailDirection Direction { get; }
        public int NativeMailId { get; }
        public const int MaximumNativeSlots = LovePlusFriendModeNativeContract.MailSlotsPerDirection;
        public int NativeSlotIndex { get; }
        public uint SourceFlag { get; }
        public int GameDay { get; }
        public int DayPart { get; }
        public bool IsRead { get; private set; }
        public bool IsReplied { get; private set; }
        // Native mail+0x2d bit 4 is independent of the read/replied flags.
        public bool IsReplyWindowClosed { get; private set; }
        public uint NativeSequence { get; }
        // Request +10 -> incoming record +20 / outgoing record +10.
        // Cross-direction native sequence, never a current list/slot index.
        public uint ParentSequence { get; }
        public bool IsProtected { get; private set; }
        // Compatibility retention is not the native protection bit and does
        // not consume the original protection quota. Only explicit release
        // by the player makes an old, incomplete record recyclable.
        public bool IsLegacyRetained { get; private set; }
        private int[] generatedSelections;
        public bool HasGeneratedBody => generatedSelections != null && generatedSelections.Length != 0;
        public int NativeBodyStyle { get; internal set; }
        //Incoming record+2d bit7. Old snapshots did not retain this source flag.
        public bool? NativeRealtimeReceipt { get; internal set; }
        // Original request +15/+18 -> incoming +25/+28. Friend producers
        // 28013c/27c11c initialize both to zero; 27bab0 overwrites only for
        // the active lover. Do not replace these with current profile codes.
        public int NativePlayerNameType { get; internal set; }
        public int NativePlayerNameCode { get; internal set; }
        public byte? NativeDownloadedGroup { get; internal set; }
        public byte? NativeMonth { get; internal set; }
        public byte? NativeDay { get; internal set; }
        public byte? NativeHour { get; internal set; }
        public byte? NativeMinute { get; internal set; }
        public bool? NativeLoverAtReceipt { get; internal set; }
        public bool NativeHasAttachment { get; internal set; }
        public string NativeAttachmentPhotoId { get; internal set; }
        public bool NativeAttachmentCaptured { get; internal set; }
        public bool NativeAttachmentPendingCapture { get; internal set; }
        public int? NativeEmojiIndex { get; internal set; }
        public bool HasNativeTimestamp =>
            NativeMonth is >= 1 and <= 12 && NativeDay is >= 1 and <= 31 &&
            NativeHour <= 23 && NativeMinute <= 59;
        public void ObserveNativeTimestamp(DateTime clock)
        {
            NativeMonth = (byte)clock.Month;
            NativeDay = (byte)clock.Day;
            NativeHour = (byte)clock.Hour;
            NativeMinute = (byte)clock.Minute;
        }
        public void ObserveNativeTimestamp(byte month, byte day, byte hour, byte minute)
        {
            if (month is < 1 or > 12 || day is < 1 or > 31 || hour > 23 || minute > 59) return;
            NativeMonth = month; NativeDay = day; NativeHour = hour; NativeMinute = minute;
        }
        public void ObserveLoverAtReceipt(bool loverAtReceipt) => NativeLoverAtReceipt = loverAtReceipt;
        public void ObserveNativeAttachment(bool hasAttachment) => NativeHasAttachment = hasAttachment;
        public void StageNativeAttachmentCapture()
        {
            NativeHasAttachment = true;
            NativeAttachmentPendingCapture = true;
            NativeAttachmentCaptured = false;
            NativeAttachmentPhotoId = null;
        }
        public void ObserveCapturedAttachment(string photoId)
        {
            NativeAttachmentPhotoId = string.IsNullOrWhiteSpace(photoId) ? null : photoId;
            NativeAttachmentCaptured = true;
            NativeAttachmentPendingCapture = false;
            NativeHasAttachment = true;
        }
        public void ClearMissingCapturedAttachment()
        {
            NativeAttachmentPhotoId = null;
            NativeAttachmentCaptured = true;
            NativeAttachmentPendingCapture = false;
            NativeHasAttachment = false;
        }
        public void ObserveNativeDownloadedGroup(byte group) => NativeDownloadedGroup = group;
        public void ObserveNativeEmoji(int emojiIndex) =>
            NativeEmojiIndex = emojiIndex >= 0 && emojiIndex < LovePlusFriendMailCallbackState.EmojiCount
                ? emojiIndex : (int?)null;
        public void ObserveNativePlayerName(int kind, int code)
        {
            if (Direction != LovePlusFriendMailDirection.Incoming || kind < 0 || kind > 4 || code < -1 || code > ushort.MaxValue)
                throw new ArgumentException("Invalid observed incoming-mail calling name.");
            NativePlayerNameType = kind;
            NativePlayerNameCode = code;
        }
        internal void SetGeneratedSelections(int[] values)
        {
            if (values != null && (values.Length == 0 || values.Length > 20 || values.Length % 4 != 0 ||
                values.Any(value => value < 0 || value > ushort.MaxValue) ||
                Direction != LovePlusFriendMailDirection.Incoming || !LovePlusGeneratedMailReceiver.IsGenerated(NativeMailId)))
                throw new ArgumentException("Invalid generated-mail selection record.");
            generatedSelections = values == null ? null : (int[])values.Clone();
        }
        public string RebuildGeneratedBody() => HasGeneratedBody
            ? LovePlusGeneratedMail.LoadFromResources().Rebuild(GirlSelector, generatedSelections)
            : "此旧版邮件未保存原版正文片段，无法重建。新收到的邮件不受影响。";
        internal void SetProtected(bool value) => IsProtected = value;
        internal void ReleaseLegacyRetention() => IsLegacyRetained = false;

        internal void CloseReplyWindow() => IsReplyWindowClosed = true;

        internal void MarkRead() => IsRead = true;
        internal void MarkReplied()
        {
            if (Direction != LovePlusFriendMailDirection.Incoming)
            {
                throw new InvalidOperationException("Only incoming mail can be replied to.");
            }
            IsRead = true;
            IsReplied = true;
        }

        internal LovePlusFriendMailSnapshot CaptureSnapshot() =>
            new LovePlusFriendMailSnapshot
            {
                id = Id,
                girl_selector = GirlSelector,
                direction = (int)Direction,
                native_mail_id = NativeMailId,
                native_slot_index = NativeSlotIndex,
                source_flag = SourceFlag,
                game_day = GameDay,
                day_part = DayPart,
                read = IsRead,
                replied = IsReplied,
                reply_window_closed = IsReplyWindowClosed,
                native_sequence = NativeSequence,
                parent_sequence = ParentSequence,
                protected_mail = IsProtected,
                legacy_retained = IsLegacyRetained,
                generated_selections = generatedSelections == null ? null : (int[])generatedSelections.Clone(),
                native_body_style = NativeBodyStyle,
                native_realtime_receipt = NativeRealtimeReceipt,
                native_player_name_type = NativePlayerNameType,
                native_player_name_code = NativePlayerNameCode,
                native_downloaded_group = NativeDownloadedGroup,
                native_month = NativeMonth,
                native_day = NativeDay,
                native_hour = NativeHour,
                native_minute = NativeMinute,
                native_lover_at_receipt = NativeLoverAtReceipt,
                native_has_attachment = NativeHasAttachment,
                native_attachment_photo_id = NativeAttachmentPhotoId,
                native_attachment_captured = NativeAttachmentCaptured,
                native_attachment_pending_capture = NativeAttachmentPendingCapture,
                native_emoji_index = NativeEmojiIndex
            };

        internal static LovePlusFriendMail FromSnapshot(LovePlusFriendMailSnapshot snapshot,
            bool legacy = false, uint legacySequence = 0)
        {
            if (snapshot == null ||
                !Enum.IsDefined(typeof(LovePlusFriendMailDirection), snapshot.direction))
            {
                throw new FormatException("Friend Mode mail snapshot is invalid.");
            }
            try
            {
                return new LovePlusFriendMail(
                    snapshot.id,
                    snapshot.girl_selector,
                    (LovePlusFriendMailDirection)snapshot.direction,
                    snapshot.native_mail_id,
                    snapshot.native_slot_index,
                    snapshot.source_flag,
                    snapshot.game_day,
                    snapshot.day_part,
                    snapshot.read,
                    snapshot.replied,
                    snapshot.reply_window_closed,
                    legacy ? legacySequence : snapshot.native_sequence,
                    !legacy && snapshot.protected_mail,
                    legacy || snapshot.legacy_retained,
                    snapshot.parent_sequence,
                    snapshot.generated_selections, snapshot.native_body_style,
                    snapshot.native_player_name_type, snapshot.native_player_name_code, snapshot.native_realtime_receipt,
                    snapshot.native_downloaded_group,
                    snapshot.native_month, snapshot.native_day, snapshot.native_hour, snapshot.native_minute,
                    snapshot.native_lover_at_receipt, snapshot.native_has_attachment, snapshot.native_emoji_index,
                    snapshot.native_attachment_photo_id, snapshot.native_attachment_captured,
                    snapshot.native_attachment_pending_capture);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException("Friend Mode mail snapshot is invalid.", exception);
            }
        }
    }

    public sealed class LovePlusFriendTelephoneCall
    {
        internal LovePlusFriendTelephoneCall(
            int girlSelector,
            int telephoneType,
            LovePlusFriendTelephoneOutcome outcome,
            int gameDay,
            int dayPart)
        {
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount ||
                telephoneType < 0 || telephoneType > 34 ||
                !Enum.IsDefined(typeof(LovePlusFriendTelephoneOutcome), outcome) ||
                gameDay < 0 || dayPart < 0 ||
                dayPart >= LovePlusCalendarState.OriginalDayPartCount)
            {
                throw new ArgumentException("Friend Mode telephone record is invalid.");
            }
            GirlSelector = girlSelector;
            TelephoneType = telephoneType;
            Outcome = outcome;
            GameDay = gameDay;
            DayPart = dayPart;
        }

        public int GirlSelector { get; }
        public int TelephoneType { get; }
        public LovePlusFriendTelephoneOutcome Outcome { get; private set; }
        public int GameDay { get; }
        public int DayPart { get; }

        internal LovePlusFriendTelephoneSnapshot CaptureSnapshot() =>
            new LovePlusFriendTelephoneSnapshot
            {
                girl_selector = GirlSelector,
                telephone_type = TelephoneType,
                outcome = (int)Outcome,
                game_day = GameDay,
                day_part = DayPart
            };

        internal void Complete(LovePlusFriendTelephoneOutcome outcome)
        {
            if (outcome == LovePlusFriendTelephoneOutcome.Placed ||
                !Enum.IsDefined(typeof(LovePlusFriendTelephoneOutcome), outcome))
            {
                throw new ArgumentOutOfRangeException(nameof(outcome));
            }
            if (Outcome != LovePlusFriendTelephoneOutcome.Placed)
            {
                throw new InvalidOperationException("Telephone call already has a final outcome.");
            }
            Outcome = outcome;
        }

        internal static LovePlusFriendTelephoneCall FromSnapshot(
            LovePlusFriendTelephoneSnapshot snapshot)
        {
            if (snapshot == null ||
                !Enum.IsDefined(typeof(LovePlusFriendTelephoneOutcome), snapshot.outcome))
            {
                throw new FormatException("Friend Mode telephone snapshot is invalid.");
            }
            try
            {
                return new LovePlusFriendTelephoneCall(
                    snapshot.girl_selector,
                    snapshot.telephone_type,
                    (LovePlusFriendTelephoneOutcome)snapshot.outcome,
                    snapshot.game_day,
                    snapshot.day_part);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException("Friend Mode telephone snapshot is invalid.", exception);
            }
        }
    }

    /// <summary>
    /// Persistent Friend Mode mailbox and call history. The original saved-mail
    /// owner exposes separate 120-record inbox/outbox arrays. Native sort
    /// 0x00278158 / 0x00277a28 drives recycling and protection quotas;
    /// the UI materializes up to 128 rows per view (0x00274440).
    /// </summary>
    public sealed class LovePlusFriendModeCommunications
    {
        public bool IsRetrospectBank { get; }
        public int Capacity => IsRetrospectBank ? 40 : MaximumStoredMail;
        public int ProtectionLimit => IsRetrospectBank ? 0 : MaximumProtectedMail;

        public LovePlusFriendModeCommunications(bool retrospectBank = false)
        {
            IsRetrospectBank = retrospectBank;
        }

        internal byte[] GeneratedMailHistory { get; } = new byte[64];
        // Capacity is per direction, not a shared inbox + outbox budget.
        public const int MaximumStoredMail = LovePlusFriendModeNativeContract.MailSlotsPerDirection;
        public const int MaximumProtectedMail = LovePlusFriendModeNativeContract.MailProtectionLimit;
        public uint IncomingSequence { get; private set; }
        public uint OutgoingSequence { get; private set; }
        // Recovered subset of native private flags (4108): qualification
        // bits 0..2 and compose-menu bits 3..5. Not relationship.ContactUnlocked.
        public uint ContactMailFlags { get; private set; }
        public uint ContactMailReceiptHistory { get; private set; }

        public bool IsMailContactEnabled(int girl) =>
            (ContactMailFlags & (1u << (girl + LovePlusFriendModeNativeContract.ContactMenuFlagBase))) != 0;

        internal void QualifyMailContact(int girl) => ContactMailFlags |= 1u << girl;

        public bool HasReceivedContactMail(int girl, int id) =>
            (ContactMailReceiptHistory & ContactReceiptBit(girl, id)) != 0;

        private static uint ContactReceiptBit(int girl, int id)
        {
            if (girl < 0 || girl >= LovePlusProgressionState.GirlCount) return 0;
            if (id == LovePlusFriendModeNativeContract.ContactInitialMail) return 1u << girl;
            if (id == LovePlusFriendModeNativeContract.ContactFollowupMail)
                return 1u << (girl + LovePlusFriendModeNativeContract.ContactMenuFlagBase);
            return 0;
        }

        private void RecordContactMailReceipt(LovePlusFriendMail record)
        {
            if (record.Direction != LovePlusFriendMailDirection.Incoming) return;
            ContactMailReceiptHistory |= ContactReceiptBit(record.GirlSelector, record.NativeMailId);
            // 280190 sets menu bits only AFTER successful storage of 448.
            if (record.NativeMailId == LovePlusFriendModeNativeContract.ContactFollowupMail)
                ContactMailFlags |= ContactReceiptBit(record.GirlSelector, record.NativeMailId);
        }

        internal void RestoreContactMailState(uint flags, uint receipts)
        {
            if ((flags & ~63u) != 0 || (receipts & ~63u) != 0)
                throw new FormatException("Invalid recovered contact mail flags.");
            ContactMailFlags |= flags;
            ContactMailReceiptHistory |= receipts;
        }
        public LovePlusFriendPendingMail PendingMail { get; } = new LovePlusFriendPendingMail();
        private readonly List<LovePlusFriendMail> mail = new List<LovePlusFriendMail>();
        private readonly List<LovePlusFriendTelephoneCall> calls =
            new List<LovePlusFriendTelephoneCall>();

        public IReadOnlyList<LovePlusFriendMail> Mail => mail.AsReadOnly();
        public IReadOnlyList<LovePlusFriendTelephoneCall> TelephoneCalls => calls.AsReadOnly();
        public int UnreadCount => mail.Count(value =>
            value.Direction == LovePlusFriendMailDirection.Incoming && !value.IsRead);

        public IReadOnlyList<LovePlusFriendMail> NativeOrder(LovePlusFriendMailDirection direction) =>
            mail.Where(value => value.Direction == direction)
                .OrderByDescending(value => value.NativeSequence)
                .ThenBy(value => value.NativeSlotIndex).ToArray();

        public bool CanStore(LovePlusFriendMailDirection direction) =>
            FindSlot(direction, out _) >= 0;

        private int FindSlot(LovePlusFriendMailDirection direction, out LovePlusFriendMail recycled)
        {
            recycled = null;
            var records = NativeOrder(direction);
            var used = new HashSet<int>(records.Select(value => value.NativeSlotIndex));
            for (var slot = 0; slot < Capacity; slot++)
                if (!used.Contains(slot)) return slot;
            // 2760ac takes the last eligible sorted pointer; 27851c scans
            // the same order backwards. Unsigned sequence ties choose the
            // higher physical slot, matching both original insertion sorts.
            recycled = records.LastOrDefault(value => !value.IsProtected && !value.IsLegacyRetained);
            return recycled?.NativeSlotIndex ?? -1;
        }

        public bool SetProtected(string id, bool value)
        {
            var record = RequireMail(id);
            if (record.IsProtected == value) return true;
            if (value && mail.Count(item => item.Direction == record.Direction && item.IsProtected) >=
                ProtectionLimit) return false;
            record.SetProtected(value);
            return true;
        }

        public void ReleaseLegacyRetention(string id) => RequireMail(id).ReleaseLegacyRetention();

        public LovePlusFriendMail Receive(
            int girlSelector,
            int nativeSlotIndex,
            uint sourceFlag,
            int gameDay,
            int dayPart,
            int nativeMailId = 0,
            uint parentSequence = 0)
        {
            if (nativeSlotIndex < 0 || nativeSlotIndex >= Capacity)
                throw new ArgumentOutOfRangeException(nameof(nativeSlotIndex));
            var slot = FindSlot(LovePlusFriendMailDirection.Incoming, out var recycled);
            if (slot < 0)
            {
                throw new InvalidOperationException(
                    "The original Friend Mode mailbox has no free saved-mail slot.");
            }
            // Legacy flag-based receipt supplies a preferred physical slot.
            // Never overwrite a live record just because it has that slot.
            if (recycled == null && !mail.Any(value => value.Direction == LovePlusFriendMailDirection.Incoming &&
                    value.NativeSlotIndex == nativeSlotIndex)) slot = nativeSlotIndex;
            var sequence = unchecked(IncomingSequence + 1);
            var result = new LovePlusFriendMail(
                $"mail:{girlSelector}:{nativeMailId}:{sourceFlag:x8}:{gameDay}:{dayPart}:{sequence}:{slot}",
                girlSelector,
                LovePlusFriendMailDirection.Incoming,
                nativeMailId,
                slot,
                sourceFlag,
                gameDay,
                dayPart,
                false,
                false,
                nativeSequence: sequence, parentSequence: parentSequence);
            if (recycled != null) mail.Remove(recycled);
            IncomingSequence = sequence;
            mail.Add(result);
            RecordContactMailReceipt(result);
            return result;
        }

        public LovePlusFriendMail ReceiveNative(
            int girlSelector,
            int nativeMailId,
            int gameDay,
            int dayPart,
            uint parentSequence = 0)
        {
            var slot = FindSlot(LovePlusFriendMailDirection.Incoming, out _);
            if (slot < 0)
            {
                throw new InvalidOperationException(
                    "The original Friend Mode mailbox has no free saved-mail slot.");
            }
            return Receive(
                girlSelector,
                slot,
                0u,
                gameDay,
                dayPart,
                nativeMailId, parentSequence);
        }

        /// <summary>
        /// Native 0x00280190 returns failure before delivery effects when
        /// 0x002760ac cannot allocate a record. Compatibility-retained old
        /// records are never silently evicted; new records use native order.
        /// </summary>
        public LovePlusFriendMail TryReceiveNative(
            int girlSelector,
            int nativeMailId,
            int gameDay,
            int dayPart,
            uint parentSequence = 0)
        {
            if (!CanStore(LovePlusFriendMailDirection.Incoming)) return null;
            return ReceiveNative(girlSelector, nativeMailId, gameDay, dayPart, parentSequence);
        }

        public LovePlusFriendMail SendNative(
            int girlSelector,
            int nativeMailId,
            int gameDay,
            int dayPart,
            uint parentSequence = 0)
        {
            var slot = FindSlot(LovePlusFriendMailDirection.Outgoing, out var recycled);
            if (slot < 0)
            {
                throw new InvalidOperationException(
                    "The original Friend Mode mailbox has no free saved-mail slot.");
            }
            var sequence = unchecked(OutgoingSequence + 1);
            var result = new LovePlusFriendMail(
                $"sent:{girlSelector}:{nativeMailId}:{gameDay}:{dayPart}:{sequence}:{slot}",
                girlSelector,
                LovePlusFriendMailDirection.Outgoing,
                nativeMailId,
                slot,
                0u,
                gameDay,
                dayPart,
                true,
                false,
                nativeSequence: sequence, parentSequence: parentSequence);
            if (recycled != null) mail.Remove(recycled);
            OutgoingSequence = sequence;
            mail.Add(result);
            return result;
        }

        public bool MarkRead(string id)
        {
            var result = RequireMail(id);
            if (result.IsRead)
            {
                return false;
            }
            result.MarkRead();
            return true;
        }
        public void MarkReplied(string id) => RequireMail(id).MarkReplied();

        /// <summary>
        /// Releases one of the original 120 saved-mail slots.  The original
        /// mail package exposes Pts_BtnDelete and the confirmation/result text
        /// for deleting a mail; removing the row also makes its native slot
        /// available to the next received or sent message.
        /// </summary>
        public bool Delete(string id)
        {
            var result = RequireMail(id);
            return mail.Remove(result);
        }

        public LovePlusFriendTelephoneCall RecordCall(
            int girlSelector,
            int telephoneType,
            LovePlusFriendTelephoneOutcome outcome,
            int gameDay,
            int dayPart)
        {
            var result = new LovePlusFriendTelephoneCall(
                girlSelector, telephoneType, outcome, gameDay, dayPart);
            calls.Add(result);
            return result;
        }

        public void CompleteCall(
            LovePlusFriendTelephoneCall call,
            LovePlusFriendTelephoneOutcome outcome)
        {
            if (call == null || !calls.Contains(call))
            {
                throw new ArgumentException(
                    "Telephone call is not owned by this history.", nameof(call));
            }
            call.Complete(outcome);
        }

        internal LovePlusFriendMailSnapshot[] CaptureMail() =>
            mail.Select(value => value.CaptureSnapshot()).ToArray();

        internal LovePlusFriendTelephoneSnapshot[] CaptureCalls() =>
            calls.Select(value => value.CaptureSnapshot()).ToArray();

        //A live Skip MailHost may receive while a ScriptProcess holds this
        //owner. Publish its staged mail fields without replacing Communications
        //or the PendingMail instance, and without retiring telephone history.
        internal void ApplyMailPulse(LovePlusFriendModeCommunications prepared)
        {
            if (prepared == null || prepared.IsRetrospectBank != IsRetrospectBank)
                throw new InvalidOperationException("Mail pulse belongs to another bank.");
            mail.Clear(); mail.AddRange(prepared.mail);
            IncomingSequence = prepared.IncomingSequence; OutgoingSequence = prepared.OutgoingSequence;
            ContactMailFlags = prepared.ContactMailFlags;
            ContactMailReceiptHistory = prepared.ContactMailReceiptHistory;
            Array.Copy(prepared.GeneratedMailHistory,GeneratedMailHistory,GeneratedMailHistory.Length);
            PendingMail.Restore(prepared.PendingMail.Capture(),prepared.PendingMail.ElapsedUnits,
                prepared.PendingMail.SuppressNextPulse);
        }

        internal static LovePlusFriendModeCommunications FromSnapshot(
            IEnumerable<LovePlusFriendMailSnapshot> mailSnapshots,
            IEnumerable<LovePlusFriendTelephoneSnapshot> callSnapshots,
            bool legacy = false, uint incomingSequence = 0, uint outgoingSequence = 0, bool retrospectBank = false)
        {
            var result = new LovePlusFriendModeCommunications(retrospectBank);
            foreach (var snapshot in mailSnapshots ?? Array.Empty<LovePlusFriendMailSnapshot>())
            {
                if (snapshot == null) throw new FormatException("Friend Mode mail snapshot is null.");
                var sequence = snapshot.direction == 0 ? ++result.IncomingSequence : ++result.OutgoingSequence;
                result.mail.Add(LovePlusFriendMail.FromSnapshot(snapshot, legacy, sequence));
                result.RecordContactMailReceipt(result.mail[result.mail.Count - 1]);
            }
            if (result.mail.Count > result.Capacity * (legacy ? 1 : 2) ||
                result.mail.Any(value => value.NativeSlotIndex >= result.Capacity) ||
                result.mail.Select(value => value.Id).Distinct(StringComparer.Ordinal).Count() !=
                result.mail.Count ||
                result.mail.GroupBy(value => legacy ? 0 : (int)value.Direction).Any(group =>
                    group.Count() > result.Capacity ||
                    group.Select(value => value.NativeSlotIndex).Distinct().Count() != group.Count()) ||
                result.mail.GroupBy(value => value.Direction).Any(group =>
                    group.Count(value => value.IsProtected) > result.ProtectionLimit))
            {
                throw new FormatException("Friend Mode mailbox exceeds or repeats native slots.");
            }
            if (!legacy)
            {
                result.IncomingSequence = incomingSequence;
                result.OutgoingSequence = outgoingSequence;
            }
            foreach (var snapshot in callSnapshots ??
                     Array.Empty<LovePlusFriendTelephoneSnapshot>())
            {
                result.calls.Add(LovePlusFriendTelephoneCall.FromSnapshot(snapshot));
            }
            return result;
        }

        private LovePlusFriendMail RequireMail(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Mail ID is empty.", nameof(id));
            }
            return mail.SingleOrDefault(value =>
                       string.Equals(value.Id, id, StringComparison.Ordinal)) ??
                   throw new KeyNotFoundException($"Mail {id} is not stored.");
        }
    }
}
