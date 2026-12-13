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
            if ((flags & 8) == 0 || ReadWord(offset + 4) != mail.NativeSequence ||
                (ReadByte(offset + 8) | ReadByte(offset + 9) << 8) != mail.NativeMailId ||
                ReadByte(offset + 0x14) != mail.GirlSelector) return false;
            metadata = new OriginalMailMetadata(ReadByte(offset), ReadByte(offset + 1),
                ReadByte(offset + 2), ReadByte(offset + 3), flags);
            return true;
        }

        private static void ImportMail(ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target,
            ScenarioGameState state, DateTime? observedFallback = null)
        {
            if (bytes.Length != 0x3f07 || target == null)
                throw new InvalidDataException("原版邮件数据长度无效。");
            var records = new List<LovePlusFriendMailSnapshot>();
            for (var direction = 0; direction < 2; direction++)
            {
                var offset = direction == 0 ? 0x0c : 0x2154;
                var stride = direction == 0 ? 0x47 : 0x19;
                for (var slot = 0; slot < 120; slot++)
                {
                    var row = bytes.Slice(offset + slot * stride, stride);
                    if ((row[0x15] & 8) == 0) continue; //278158 / 277a28 occupancy.
                    var id = U16(row, 8);
                    var nameKind = row[0x0e];
                    if (id > LovePlusFriendMailNativeCatalog.OriginalConditionCount || row[0x14] >= 3 || nameKind > 4)
                        throw new InvalidDataException("原版邮件的角色或正文编号无效。");
                    int[] selections = null;
                    if (direction == 0 && LovePlusGeneratedMailReceiver.IsGenerated(id))
                    {
                        //2748bc copies raw+19 -> RAM+30; 274934/289a20 use
                        //five eight-byte groups and the count at raw+41.
                        var count = row[0x41];
                        if (count == 0 || count > 5)
                            throw new InvalidDataException("原版动态邮件的正文记录无效。");
                        selections = new int[count * 4];
                        for (var index = 0; index < selections.Length; index++)
                            selections[index] = U16(row, 0x19 + index * 2);
                    }
                    var sequence = U32(row, 4);
                    records.Add(new LovePlusFriendMailSnapshot
                    {
                        id = "3ds-mail:" + direction + ":" + slot + ":" + sequence,
                        girl_selector = row[0x14], direction = direction,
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
                        native_player_name_code = unchecked((int)U32(row, 0x10)),
                        native_downloaded_group = direction == 0 ? (byte?)row[0x17] : null,
                        native_month = row[0] is >= 1 and <= 12 ? (byte?)row[0] : null,
                        native_day = row[1] is >= 1 and <= 31 ? (byte?)row[1] : null,
                        native_hour = row[2] <= 23 ? (byte?)row[2] : null,
                        native_minute = row[3] <= 59 ? (byte?)row[3] : null,
                        native_lover_at_receipt = (row[0x15] & 0x40) != 0,
                        native_has_attachment = direction == 0 && (row[0x15] & 0x20) != 0
                    });
                }
            }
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
            var pendingCount = bytes[0x2eb9];
            if (pendingCount > 4 || bytes[0x2eb8] > 4)
                throw new InvalidDataException("原版邮件待发列表数量无效。");
            target.pending_mail = new LovePlusFriendPendingMailSnapshot[pendingCount];
            target.pending_mail_elapsed_units = 0;
            target.pending_mail_suppress_next_pulse = false;
            for (var index = 0; index < pendingCount; index++)
            {
                var row = bytes.Slice(0x2e44 + index * 0x1b, 0x1b);
                target.pending_mail[index] = new LovePlusFriendPendingMailSnapshot
                {
                    native_mail_id = U16(row, 8), girl_selector = row[0x14],
                    parent_sequence = U32(row, 0x0a), remaining_ticks = U16(row, 0x19)
                };
            }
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
            for (uint category = 0; category < 6; category++)
            {
                var selected = bytes[0x2ec0 + (int)category];
                if (selected > 32) throw new InvalidDataException("原版邮件铃声设置无效。");
                state.WriteNativeValue(0x4c4d0b05 + category, selected);
            }
            var requests = new LovePlusLoverDateMailRequests.Request[bytes[0x2eb8]];
            for (var index = 0; index < requests.Length; index++)
                requests[index] = new LovePlusLoverDateMailRequests.Request
                    { girl = bytes[0x2e3c + index * 2], kind = bytes[0x2e3d + index * 2] };
            new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                { category = bytes[0x2eba], requests = requests }).StoreInGameState(state);
            new LovePlusLoverMailFeelingClock(state).ObserveOriginalClock(ReadMailClock(bytes, 6));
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
        //40 incoming (+0x2f36), 40 outgoing (+0x3a4e), 4 pending (+0x3e8e),
        //sequences (+0x3efa/+0x3efe) and counts (+0x3f02/+0x3f03).
        private static void ImportRetrospectMail(ReadOnlySpan<byte> bytes, LovePlusFriendModeSnapshot target,
            LovePlusFriendModeSnapshot sharedNormalMail)
        {
            if (bytes.Length != 0x3f07 || target == null || sharedNormalMail == null)
                throw new InvalidDataException("原版回想邮件数据长度无效。");
            var records = new List<LovePlusFriendMailSnapshot>();
            for (var direction = 0; direction < 2; direction++)
            {
                var offset = direction == 0 ? 0x2f36 : 0x3a4e;
                var stride = direction == 0 ? 0x47 : 0x19;
                for (var slot = 0; slot < 40; slot++)
                {
                    var row = bytes.Slice(offset + slot * stride, stride);
                    if ((row[0x15] & 8) == 0) continue;
                    var id = U16(row, 8);
                    var nameKind = row[0x0e];
                    if (id > LovePlusFriendMailNativeCatalog.OriginalConditionCount || row[0x14] >= 3 || nameKind > 4)
                        throw new InvalidDataException("原版回想邮件的角色或正文编号无效。");
                    int[] selections = null;
                    if (direction == 0 && LovePlusGeneratedMailReceiver.IsGenerated(id))
                    {
                        var count = row[0x41];
                        if (count == 0 || count > 5)
                            throw new InvalidDataException("原版回想动态邮件的正文记录无效。");
                        selections = new int[count * 4];
                        for (var index = 0; index < selections.Length; index++)
                            selections[index] = U16(row, 0x19 + index * 2);
                    }
                    var sequence = U32(row, 4);
                    records.Add(new LovePlusFriendMailSnapshot
                    {
                        id = "3ds-retrospect-mail:" + direction + ":" + slot + ":" + sequence,
                        girl_selector = row[0x14], direction = direction,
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
                        native_player_name_code = unchecked((int)U32(row, 0x10)),
                        native_downloaded_group = direction == 0 ? (byte?)row[0x17] : null,
                        native_month = row[0] is >= 1 and <= 12 ? (byte?)row[0] : null,
                        native_day = row[1] is >= 1 and <= 31 ? (byte?)row[1] : null,
                        native_hour = row[2] <= 23 ? (byte?)row[2] : null,
                        native_minute = row[3] <= 59 ? (byte?)row[3] : null,
                        native_lover_at_receipt = (row[0x15] & 0x40) != 0,
                        native_has_attachment = direction == 0 && (row[0x15] & 0x20) != 0
                    });
                }
            }
            foreach (var incoming in records.Where(record => record.direction == 0))
                incoming.replied = records.Any(record => record.direction == 1 && record.parent_sequence != 0 &&
                    record.parent_sequence == incoming.native_sequence && record.girl_selector == incoming.girl_selector);
            target.retrospect_mail_bank = true;
            target.mail = records.ToArray();
            target.incoming_mail_sequence = U32(bytes, 0x3efa);
            target.outgoing_mail_sequence = U32(bytes, 0x3efe);
            target.contact_mail_flags = sharedNormalMail.contact_mail_flags;
            target.contact_mail_receipt_history = sharedNormalMail.contact_mail_receipt_history;
            target.generated_mail_history = (byte[])sharedNormalMail.generated_mail_history.Clone();
            var pendingCount = bytes[0x3f03];
            if (pendingCount > 4 || bytes[0x3f02] > 4)
                throw new InvalidDataException("原版回想邮件待发列表数量无效。");
            target.pending_mail = new LovePlusFriendPendingMailSnapshot[pendingCount];
            target.pending_mail_elapsed_units = 0;
            target.pending_mail_suppress_next_pulse = false;
            for (var index = 0; index < pendingCount; index++)
            {
                var row = bytes.Slice(0x3e8e + index * 0x1b, 0x1b);
                target.pending_mail[index] = new LovePlusFriendPendingMailSnapshot
                {
                    native_mail_id = U16(row, 8), girl_selector = row[0x14],
                    parent_sequence = U32(row, 0x0a), remaining_ticks = U16(row, 0x19)
                };
            }
            LovePlusFriendModeCommunications.FromSnapshot(target.mail, target.telephone_calls,
                incomingSequence: target.incoming_mail_sequence, outgoingSequence: target.outgoing_mail_sequence,
                retrospectBank: true);
        }

        private static DateTime ReadMailClock(ReadOnlySpan<byte> bytes, int offset)
        {
            var year = U16(bytes, offset);
            try { return new DateTime(year, bytes[offset + 2], bytes[offset + 3], bytes[offset + 4], bytes[offset + 5], 0); }
            catch (ArgumentOutOfRangeException exception) { throw new InvalidDataException("原版邮件时钟无效。", exception); }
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
