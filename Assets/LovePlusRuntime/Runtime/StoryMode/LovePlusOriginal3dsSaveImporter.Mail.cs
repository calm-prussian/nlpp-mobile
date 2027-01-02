using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LovePlus.Scenario
{
    internal static partial class LovePlusOriginal3dsSaveImporter
    {
        // Immutable source carrier. The length establishes the complete byte
        // range; absent words in this carrier mean zero, not unknown gameplay
        // state. Preserve the original month/day/hour/minute (no saved year),
        // flags not yet represented by the mail model, and alternate bank.
        internal const uint OriginalMailBankKey = 0x334d0000;

        internal readonly struct OriginalMailMetadata
        {
            internal readonly byte Month, Day, Hour, Minute, Flags;
            internal bool LoverAtReceipt => (Flags & 0x40) != 0;
            internal OriginalMailMetadata(byte month, byte day, byte hour, byte minute, byte flags)
            { Month = month; Day = day; Hour = hour; Minute = minute; Flags = flags; }
        }

        //The retail prefix has no year. Expose only observed components, and
        //only while this exact record still occupies the imported physical slot.
        internal static bool TryReadOriginalMailMetadata(ScenarioGameState state, LovePlusFriendMail mail,
            out OriginalMailMetadata metadata)
        {
            metadata = default;
            if (state == null || mail == null || state.ReadNativeValue(OriginalMailBankKey) != 0x3f07) return false;
            var retrospect = mail.Id != null && mail.Id.StartsWith("3ds-retrospect-mail:", StringComparison.Ordinal);
            var limit = retrospect ? 40 : 120;
            if (mail.NativeSlotIndex < 0 || mail.NativeSlotIndex >= limit) return false;
            var offset = retrospect
                ? (mail.Direction == LovePlusFriendMailDirection.Incoming
                    ? 0x2f36 + mail.NativeSlotIndex * 0x47 : 0x3a4e + mail.NativeSlotIndex * 0x19)
                : (mail.Direction == LovePlusFriendMailDirection.Incoming
                    ? 0x0c + mail.NativeSlotIndex * 0x47 : 0x2154 + mail.NativeSlotIndex * 0x19);
            byte ReadByte(int index) => (byte)(state.ReadNativeValue(OriginalMailBankKey + 1 + (uint)(index / 4)) >> ((index % 4) * 8));
            uint ReadWord(int index) => (uint)ReadByte(index) | (uint)ReadByte(index + 1) << 8 |
                (uint)ReadByte(index + 2) << 16 | (uint)ReadByte(index + 3) << 24;
            var flags = ReadByte(offset + 0x15);
            var rawGirl = ReadByte(offset + 0x14);
            if ((flags & 8) == 0 || ReadWord(offset + 4) != mail.NativeSequence ||
                (ReadByte(offset + 8) | ReadByte(offset + 9) << 8) != mail.NativeMailId ||
                (rawGirl != mail.GirlSelector && rawGirl < 3)) return false;
            metadata = new OriginalMailMetadata(ReadByte(offset), ReadByte(offset + 1),
                ReadByte(offset + 2), ReadByte(offset + 3), flags);
            return true;
        }

        private static void ImportMail(ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target,
            ScenarioGameState state, DateTime? observedFallback = null, int fallbackGirl = 0,
            List<string> warnings = null)
        {
            if (bytes.Length != 0x3f07 || target == null)
            {
                AddWarning(warnings, "邮件数据区缺失或长度异常，已跳过邮件");
                return;
            }
            var resolvedFallbackGirl = fallbackGirl is >= 0 and < 3 ? fallbackGirl : 0;
            var records = new List<LovePlusFriendMailSnapshot>();
            var skippedMails = 0;
            for (var direction = 0; direction < 2; direction++)
            {
                var offset = direction == 0 ? 0x0c : 0x2154;
                var stride = direction == 0 ? 0x47 : 0x19;
                for (var slot = 0; slot < 120; slot++)
                {
                    var row = bytes.Slice(offset + slot * stride, stride);
                    if ((row[0x15] & 8) == 0) continue; //278158 / 277a28 occupancy.
                    var id = U16(row, 8);
                    // 00275a3c / 00275c3c / 0027c010: row+0x0e (MailPrefix+0x14) is heroine calling name (0..48);
                    // row+0x0f (MailPrefix+0x15) is player calling-name kind (0..4); row+0x10 (MailPrefix+0x18) is
                    // player reading code (low 16 bits used by 002483cc, or -1).
                    // 00280e9c / 00280750: non-heroine NPC/shop/magazine mails in Friend/Retrospect store 0xFF at +0x14.
                    if (id == 0 || id > LovePlusFriendMailNativeCatalog.OriginalConditionCount)
                    {
                        skippedMails++;
                        continue;
                    }
                    var nameKind = row[0x0f] <= 4 ? row[0x0f] : (byte)0;
                    var rawCode = unchecked((int)U32(row, 0x10));
                    var nameCode = rawCode == -1 ? -1 : (int)(U32(row, 0x10) & 0xffffu);
                    var girlSelector = row[0x14] < 3 ? row[0x14] : resolvedFallbackGirl;
                    int[] selections = null;
                    if (direction == 0 && LovePlusGeneratedMailReceiver.IsGenerated(id))
                    {
                        //2748bc copies raw+19 -> RAM+30; 274934/289a20 use
                        //five eight-byte groups and the count at raw+41.
                        var count = row[0x41];
                        if (count == 0 || count > 5)
                        {
                            skippedMails++;
                            continue;
                        }
                        selections = new int[count * 4];
                        for (var index = 0; index < selections.Length; index++)
                            selections[index] = U16(row, 0x19 + index * 2);
                    }
                    var sequence = U32(row, 4);
                    records.Add(new LovePlusFriendMailSnapshot
                    {
                        id = "3ds-mail:" + direction + ":" + slot + ":" + sequence,
                        girl_selector = girlSelector, direction = direction,
                        native_mail_id = id, native_slot_index = slot,
                        native_sequence = sequence, parent_sequence = U32(row, 0x0a),
                        protected_mail = (row[0x15] & 2) != 0,
                        read = (row[0x15] & 1) != 0,
                        //0x04 enables the original reply gate. A generated
                        //body's 0x10 bit must not be treated as "replied".
                        reply_window_closed = (row[0x15] & 4) == 0,
                        generated_selections = selections,
                        native_body_style = direction == 0 ? row[0x16] : 0,
                        native_realtime_receipt = direction == 0 ? (bool?)((row[0x15] & 0x80) != 0) : null,
                        native_player_name_type = nameKind,
                        native_player_name_code = nameCode,
                        native_downloaded_group = direction == 0 ? (byte?)row[0x17] : null,
                        native_month = row[0] is >= 1 and <= 12 ? (byte?)row[0] : null,
                        native_day = row[1] is >= 1 and <= 31 ? (byte?)row[1] : null,
                        native_hour = row[2] <= 23 ? (byte?)row[2] : null,
                        native_minute = row[3] <= 59 ? (byte?)row[3] : null,
                        native_lover_at_receipt = (row[0x15] & 0x40) != 0,
                        native_has_attachment = direction == 0 && (row[0x15] & 0x20) != 0,
                        native_attachment_captured = direction == 0 && (row[0x15] & 0x20) != 0
                    });
                }
            }
            if (skippedMails > 0) AddWarning(warnings, $"跳过 {skippedMails} 封异常邮件");
            foreach (var incoming in records.Where(record => record.direction == 0))
                incoming.replied = records.Any(record => record.direction == 1 && record.parent_sequence != 0 &&
                    record.parent_sequence == incoming.native_sequence && record.girl_selector == incoming.girl_selector);
            target.mail = records.ToArray();
            target.incoming_mail_sequence = U32(bytes, 0x2eb0);
            target.outgoing_mail_sequence = U32(bytes, 0x2eb4);
            target.generated_mail_history = bytes.Slice(0x2ec7, 64).ToArray();
            target.contact_mail_flags = U32(bytes, 0x2e34) & 63u;
            target.contact_mail_receipt_history = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                //278300's per-girl map: IDs446/448 -> bits162/164. Read
                //the persisted history even when its letter was deleted.
                var localWord = U32(bytes, 0x2d0c + (girl * 6 + 5) * 4);
                if ((localWord & 4) != 0) target.contact_mail_receipt_history |= 1u << girl;
                if ((localWord & 16) != 0) target.contact_mail_receipt_history |= 1u << (girl + 3);
            }
            var rawPendingCount = bytes[0x2eb9];
            var pendingCount = Math.Min((int)rawPendingCount, 4);
            var skippedPending = rawPendingCount > 4 ? rawPendingCount - 4 : 0;
            var pendingList = new List<LovePlusFriendPendingMailSnapshot>(pendingCount);
            var seenPending = new HashSet<(int, int)>();
            for (var index = 0; index < pendingCount; index++)
            {
                var row = bytes.Slice(0x2e44 + index * 0x1b, 0x1b);
                var pendingId = (int)U16(row, 8);
                var pendingGirl = row[0x14] < 3 ? (int)row[0x14] : resolvedFallbackGirl;
                if (pendingId <= 0 || pendingId > LovePlusFriendMailNativeCatalog.OriginalConditionCount ||
                    !seenPending.Add((pendingId, pendingGirl)))
                {
                    skippedPending++;
                    continue;
                }
                pendingList.Add(new LovePlusFriendPendingMailSnapshot
                {
                    native_mail_id = pendingId, girl_selector = pendingGirl,
                    parent_sequence = U32(row, 0x0a), remaining_ticks = U16(row, 0x19)
                });
            }
            if (skippedPending > 0) AddWarning(warnings, "跳过部分异常待发邮件");
            target.pending_mail = pendingList.ToArray();
            target.pending_mail_elapsed_units = 0;
            target.pending_mail_suppress_next_pulse = false;
            //27666c / 2788c8 copy the 18 local and 52 shared receipt words
            //independently from the physical inbox, plus two private words.
            for (uint word = 0; word < 18; word++)
            {
                state.WriteNativeValue(0x4c4d0c00 + word, U32(bytes, 0x2d0c + (int)word * 4));
                state.WriteNativeValue(0x4c4d0c12 + word, uint.MaxValue);
            }
            for (uint word = 0; word < 52; word++)
            {
                state.WriteNativeValue(0x4c4d0801 + word, U32(bytes, 0x2d54 + (int)word * 4));
                state.WriteNativeValue(0x4c4d0835 + word, uint.MaxValue);
            }
            state.WriteNativeValue(0x4c4d0800, 1);
            for (uint word = 0; word < 2; word++)
            {
                state.WriteNativeValue(0x4c4d0408 + word, U32(bytes, 0x2e34 + (int)word * 4));
                state.WriteNativeValue(0x4c4d086e + word, word == 0 ? 0xffffffc0 : 0x7fffffff);
                state.WriteNativeValue(0x4c4d0b01 + word, U32(bytes, 0x2e24 + (int)word * 4));
                state.WriteNativeValue(0x4c4d0b03 + word, U32(bytes, 0x2e2c + (int)word * 4));
                state.WriteNativeValue(0x4c4d0b0b + word, uint.MaxValue);
                state.WriteNativeValue(0x4c4d0b0d + word, uint.MaxValue);
            }
            state.WriteNativeValue(0x4c4d0b00, 2);
            var clampedRingtone = false;
            for (uint category = 0; category < 6; category++)
            {
                var selected = bytes[0x2ec0 + (int)category];
                if (selected > 32)
                {
                    selected = 0;
                    clampedRingtone = true;
                }
                state.WriteNativeValue(0x4c4d0b05 + category, selected);
            }
            if (clampedRingtone) AddWarning(warnings, "邮件铃声设置超出范围，已重置为默认铃声");
            var requestCount = Math.Min((int)bytes[0x2eb8], 4);
            var requests = new LovePlusLoverDateMailRequests.Request[requestCount];
            for (var index = 0; index < requests.Length; index++)
                requests[index] = new LovePlusLoverDateMailRequests.Request
                    { girl = bytes[0x2e3c + index * 2], kind = bytes[0x2e3d + index * 2] };
            new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                { category = bytes[0x2eba], requests = requests }).StoreInGameState(state);
            var feelingClock = TryReadMailClock(bytes, 6) ?? observedFallback;
            if (feelingClock.HasValue)
                new LovePlusLoverMailFeelingClock(state).ObserveOriginalClock(feelingClock.Value);
            var normalMailClock = TryReadOptionalMailClock(bytes, 0);
            var baselineClock = normalMailClock.HasValue && normalMailClock.Value.Year > 2000
                ? normalMailClock.Value
                : (observedFallback.HasValue && observedFallback.Value.Year > 2000 ? observedFallback.Value : (DateTime?)null);
            if (baselineClock.HasValue)
                LovePlusLoverResultMailDelivery.ObserveTravelReturnClock(state, baselineClock.Value);
            new LovePlusLoverMailDateEffects(state).ObserveSpecialVisitCount(bytes[0x2ebe]);
            state.WriteNativeValue(0x4c4d0a01, bytes[0x2ebf]);
            state.WriteNativeValue(0x4c4d0a00, 1);
            //The native MailHost clocks are transient and separate from these
            //persisted owner clocks. Do not reconstruct a last poll from them.
            state.WriteNativeValue(0x4c4d0e00, 1);
            state.WriteNativeValue(0x4c4d0e01, bytes[0x2ebb]);
            state.WriteNativeValue(0x4c4d0e02, bytes[0x2f16]);
            state.WriteNativeValue(0x4c4d0e03, bytes[0x2f1c]);
            for (uint girl = 0; girl < 3; girl++) state.WriteNativeValue(0x4c4d0e05 + girl, bytes[0x2f19 + (int)girl]);
            for (uint index = 0; index < 18; index++) state.WriteNativeValue(0x4c4d0e08 + index, bytes[0x2f1d + (int)index]);
            // 00277488..002774b0 / 002791a8..002791c8: downloaded town-questionnaire
            // group/choice (+0x426f/+0x4270) follow +0x5821 (0x3f03) at 0x3f04..0x3f05
            // (0x3f06 is a 1-byte trailing stream skip to 0x3f07; 0xff is the 002791ec unset sentinel).
            if (bytes[0x3f04] != 0xff) state.WriteNativeValue(0x4c4d0e1bu, bytes[0x3f04]);
            if (bytes[0x3f05] != 0xff) state.WriteNativeValue(0x4c4d0e1cu, bytes[0x3f05]);

            // 0027666c / 00277fb8 / 0027e744: restore staged Photo Mail slot (+0x426e = bytes[0x2f2f]).
            var stagedPhotoSlot = bytes[0x2f2f];
            if (stagedPhotoSlot < 120)
            {
                var stagedRow = bytes.Slice(0x0c + stagedPhotoSlot * 0x47, 0x47);
                var stagedMailId = (int)U16(stagedRow, 8);
                if ((stagedRow[0x15] & 8) == 0 && LovePlusPhotoMailRules.IsPhotoMailId(stagedMailId))
                {
                    var stagedDate = baselineClock ?? feelingClock ?? new DateTime(2014, 4, 1);
                    LovePlusPhotoMailRules.StageExplicit(state, stagedDate, stagedMailId, stagedRow[0x17]);
                    state.WriteNativeValue(0x4c4d0f04u, stagedPhotoSlot);
                }
            }

            // Persist Retrospect's independent 18 per-girl received-mail words (0x3e36..0x3e7d, +0x57c0)
            // and 2 private-flag words (0x3e7e..0x3e85, +0x5808, bit 15 = 0x8000 sent-in-slot).
            for (uint word = 0; word < 18; word++)
                state.WriteNativeValue(0x4c4d1c00u + word, U32(bytes, 0x3e36 + (int)word * 4));
            for (uint word = 0; word < 2; word++)
                state.WriteNativeValue(0x4c4d1408u + word, U32(bytes, 0x3e7e + (int)word * 4));
            state.WriteNativeValue(
                LovePlusFriendModeMailReplyResolver.RetrospectSentInOwnerSlotKey,
                (U32(bytes, 0x3e7e) & 0x8000u) != 0 ? 1u : 0u);

            //Bind reply effects to actual physical identity, not the current
            //letter order. FromSnapshot performs its normal capacity checks.
            var box = LovePlusFriendModeCommunications.FromSnapshot(target.mail, target.telephone_calls,
                incomingSequence: target.incoming_mail_sequence, outgoingSequence: target.outgoing_mail_sequence);
            foreach (var mail in box.Mail)
                if (mail.Direction == LovePlusFriendMailDirection.Incoming)
                    new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail,
                        (bytes[0x0c + mail.NativeSlotIndex * 0x47 + 0x15] & 4) != 0);
            state.WriteNativeValue(OriginalMailBankKey, (uint)bytes.Length);
            for (var offset = 0; offset < bytes.Length; offset += 4)
            {
                uint word = 0;
                for (var part = 0; part < 4 && offset + part < bytes.Length; part++) word |= (uint)bytes[offset + part] << (part * 8);
                if (word != 0) state.WriteNativeValue(OriginalMailBankKey + 1 + (uint)(offset / 4), word);
            }
        }

        //0027666c / 002788c8 alternate Retrospect mailbox at +0x2f30..0x3f07:
        //40 incoming (+0x2f36), 40 outgoing (+0x3a4e), 18 per-girl received words (+0x3e36),
        //2 private-flag words (+0x3e7e), 4 pending (+0x3e8e),
        //sequences (+0x3efa/+0x3efe) and counts (+0x3f02/+0x3f03).
        private static void ImportRetrospectMail(ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target,
            LovePlusFriendModeSnapshot sharedNormalMail, int fallbackGirl = 0, List<string> warnings = null,
            ScenarioGameState retroState = null)
        {
            if (target == null) return;
            target.retrospect_mail_bank = true;
            if (bytes.Length != 0x3f07 || sharedNormalMail == null)
            {
                target.mail = Array.Empty<LovePlusFriendMailSnapshot>();
                target.pending_mail = Array.Empty<LovePlusFriendPendingMailSnapshot>();
                AddWarning(warnings, "回想邮件区缺失或异常，已跳过回想邮件");
                return;
            }
            var resolvedFallbackGirl = fallbackGirl is >= 0 and < 3 ? fallbackGirl : 0;
            var records = new List<LovePlusFriendMailSnapshot>();
            var skippedMails = 0;
            for (var direction = 0; direction < 2; direction++)
            {
                var offset = direction == 0 ? 0x2f36 : 0x3a4e;
                var stride = direction == 0 ? 0x47 : 0x19;
                for (var slot = 0; slot < 40; slot++)
                {
                    var row = bytes.Slice(offset + slot * stride, stride);
                    if ((row[0x15] & 8) == 0) continue;
                    var id = U16(row, 8);
                    if (id == 0 || id > LovePlusFriendMailNativeCatalog.OriginalConditionCount)
                    {
                        skippedMails++;
                        continue;
                    }
                    var nameKind = row[0x0f] <= 4 ? row[0x0f] : (byte)0;
                    var rawCode = unchecked((int)U32(row, 0x10));
                    var nameCode = rawCode == -1 ? -1 : (int)(U32(row, 0x10) & 0xffffu);
                    var girlSelector = row[0x14] < 3 ? row[0x14] : resolvedFallbackGirl;
                    int[] selections = null;
                    if (direction == 0 && LovePlusGeneratedMailReceiver.IsGenerated(id))
                    {
                        var count = row[0x41];
                        if (count == 0 || count > 5)
                        {
                            skippedMails++;
                            continue;
                        }
                        selections = new int[count * 4];
                        for (var index = 0; index < selections.Length; index++)
                            selections[index] = U16(row, 0x19 + index * 2);
                    }
                    var sequence = U32(row, 4);
                    records.Add(new LovePlusFriendMailSnapshot
                    {
                        id = "3ds-retrospect-mail:" + direction + ":" + slot + ":" + sequence,
                        girl_selector = girlSelector, direction = direction,
                        native_mail_id = id, native_slot_index = slot,
                        native_sequence = sequence, parent_sequence = U32(row, 0x0a),
                        // The 40-slot alternate bank has ProtectionLimit == 0.
                        protected_mail = false,
                        read = (row[0x15] & 1) != 0,
                        reply_window_closed = (row[0x15] & 4) == 0,
                        generated_selections = selections,
                        native_body_style = direction == 0 ? row[0x16] : 0,
                        native_realtime_receipt = direction == 0 ? (bool?)((row[0x15] & 0x80) != 0) : null,
                        native_player_name_type = nameKind,
                        native_player_name_code = nameCode,
                        native_downloaded_group = direction == 0 ? (byte?)row[0x17] : null,
                        native_month = row[0] is >= 1 and <= 12 ? (byte?)row[0] : null,
                        native_day = row[1] is >= 1 and <= 31 ? (byte?)row[1] : null,
                        native_hour = row[2] <= 23 ? (byte?)row[2] : null,
                        native_minute = row[3] <= 59 ? (byte?)row[3] : null,
                        native_lover_at_receipt = (row[0x15] & 0x40) != 0,
                        native_has_attachment = direction == 0 && (row[0x15] & 0x20) != 0,
                        native_attachment_captured = direction == 0 && (row[0x15] & 0x20) != 0
                    });
                }
            }
            if (skippedMails > 0) AddWarning(warnings, $"跳过 {skippedMails} 封异常回想邮件");
            foreach (var incoming in records.Where(record => record.direction == 0))
                incoming.replied = records.Any(record => record.direction == 1 && record.parent_sequence != 0 &&
                    record.parent_sequence == incoming.native_sequence && record.girl_selector == incoming.girl_selector);
            target.mail = records.ToArray();
            target.incoming_mail_sequence = U32(bytes, 0x3efa);
            target.outgoing_mail_sequence = U32(bytes, 0x3efe);
            // 00277be8 / 002889ec (+0x5be8 != 0): Retrospect owns independent per-girl received
            // mail words at 0x3e36..0x3e7d (+0x57c0) and private flags at 0x3e7e..0x3e85 (+0x5808).
            var retroPrivateWord0 = U32(bytes, 0x3e7e);
            var retroPrivateWord1 = U32(bytes, 0x3e82);
            target.contact_mail_flags = retroPrivateWord0 & 63u;
            target.contact_mail_receipt_history = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var localWord = U32(bytes, 0x3e36 + (girl * 6 + 5) * 4);
                if ((localWord & 4) != 0) target.contact_mail_receipt_history |= 1u << girl;
                if ((localWord & 16) != 0) target.contact_mail_receipt_history |= 1u << (girl + 3);
            }
            if (retroState != null)
            {
                for (uint word = 0; word < 18; word++)
                {
                    retroState.WriteNativeValue(0x4c4d0c00u + word, U32(bytes, 0x3e36 + (int)word * 4));
                    retroState.WriteNativeValue(0x4c4d0c12u + word, uint.MaxValue);
                }
                retroState.WriteNativeValue(0x4c4d0408u, retroPrivateWord0);
                retroState.WriteNativeValue(0x4c4d0409u, retroPrivateWord1);
                retroState.WriteNativeValue(0x4c4d086eu, 0xffffffc0u);
                retroState.WriteNativeValue(0x4c4d086fu, 0x7fffffffu);
                retroState.WriteNativeValue(
                    LovePlusFriendModeMailReplyResolver.RetrospectSentInOwnerSlotKey,
                    (retroPrivateWord0 & 0x8000u) != 0 ? 1u : 0u);
            }
            target.generated_mail_history = sharedNormalMail.generated_mail_history != null
                ? (byte[])sharedNormalMail.generated_mail_history.Clone()
                : new byte[64];
            var rawPendingCount = bytes[0x3f03];
            var pendingCount = Math.Min((int)rawPendingCount, 4);
            var skippedPending = rawPendingCount > 4 ? rawPendingCount - 4 : 0;
            var pendingList = new List<LovePlusFriendPendingMailSnapshot>(pendingCount);
            var seenPending = new HashSet<(int, int)>();
            for (var index = 0; index < pendingCount; index++)
            {
                var row = bytes.Slice(0x3e8e + index * 0x1b, 0x1b);
                var pendingId = (int)U16(row, 8);
                var pendingGirl = row[0x14] < 3 ? (int)row[0x14] : resolvedFallbackGirl;
                if (pendingId <= 0 || pendingId > LovePlusFriendMailNativeCatalog.OriginalConditionCount ||
                    !seenPending.Add((pendingId, pendingGirl)))
                {
                    skippedPending++;
                    continue;
                }
                pendingList.Add(new LovePlusFriendPendingMailSnapshot
                {
                    native_mail_id = pendingId, girl_selector = pendingGirl,
                    parent_sequence = U32(row, 0x0a), remaining_ticks = U16(row, 0x19)
                });
            }
            if (skippedPending > 0) AddWarning(warnings, "跳过部分异常回想待发邮件");
            target.pending_mail = pendingList.ToArray();
            target.pending_mail_elapsed_units = 0;
            target.pending_mail_suppress_next_pulse = false;
            LovePlusFriendModeCommunications.FromSnapshot(target.mail, target.telephone_calls,
                incomingSequence: target.incoming_mail_sequence, outgoingSequence: target.outgoing_mail_sequence,
                retrospectBank: true);
        }

        private static DateTime? TryReadMailClock(ReadOnlySpan<byte> bytes, int offset)
        {
            var year = U16(bytes, offset);
            if (year < 1900 || year > 9999) return null;
            try { return new DateTime(year, bytes[offset + 2], bytes[offset + 3], bytes[offset + 4], bytes[offset + 5], 0); }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private static DateTime? TryReadOptionalMailClock(ReadOnlySpan<byte> bytes, int offset)
        {
            var year = U16(bytes, offset);
            if (year < 2000 || year > 2099 || bytes[offset + 2] < 1 || bytes[offset + 2] > 12 ||
                bytes[offset + 3] < 1 || bytes[offset + 3] > 31 || bytes[offset + 4] > 23 || bytes[offset + 5] > 59)
                return null;
            try { return new DateTime(year, bytes[offset + 2], bytes[offset + 3], bytes[offset + 4], bytes[offset + 5], 0); }
            catch (ArgumentOutOfRangeException) { return null; }
        }
    }
}
