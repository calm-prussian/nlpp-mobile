using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LovePlus.Scenario
{
    internal static partial class LovePlusOriginal3dsSaveImporter
    {
        // Retail 3a9d9c -> 3a9224 -> summary1/typed event/word/Fashion codecs.
        // The first summary is the sentinel; the next twenty are physical slots.
        internal static LovePlusLoverDiaryDaySnapshot[] ReadSdDiaries(byte[] bank, DateTime observed,
            out LovePlusLoverDiaryDaySnapshot current) =>
            ReadSdDiariesCore(bank, observed, out current, allowStaleCurrentDay: false);

        internal static LovePlusLoverDiaryDaySnapshot[] ReadSdDiariesCore(byte[] bank, DateTime observed,
            out LovePlusLoverDiaryDaySnapshot current, bool allowStaleCurrentDay) =>
            ReadSdDiariesTolerant(bank, observed, out current, null);

        internal static LovePlusLoverDiaryDaySnapshot[] ReadSdDiariesTolerant(byte[] bank, DateTime observed,
            out LovePlusLoverDiaryDaySnapshot current, List<string> warnings)
        {
            current = null;
            if (bank == null || bank.Length != 0xba9000)
            {
                AddWarning(warnings, "SD 日记文件长度无效，已跳过日记");
                return Array.Empty<LovePlusLoverDiaryDaySnapshot>();
            }
            var days = new SortedDictionary<DateTime, LovePlusLoverDiaryDaySnapshot>();
            var skippedDays = 0;
            for (var monthIndex = 0; monthIndex < 12; monthIndex++)
            {
                var start = 0x258000 + monthIndex * 0x90800;
                if (U32(bank, start) != 1u)
                {
                    if (HasNonZeroByte(bank.AsSpan(start, 12))) skippedDays++;
                    continue;
                }
                var year = I32(bank, start + 4);
                var month = I32(bank, start + 8);
                if (year == 0 && month == 0) continue;
                if (year < 2000 || year > 9999 || month < 1 || month > 12)
                {
                    skippedDays++;
                    continue;
                }
                for (var day = 0; day < 31; day++)
                {
                    try
                    {
                        var value = ReadSdDiary(bank.AsSpan(start + 12 + day * 0x4a13, 0x4a13));
                        if (value == null) continue;
                        var date = DateTime.ParseExact(value.date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        if (date.Year != year || date.Month != month || date.Day != day + 1)
                        {
                            skippedDays++;
                            continue;
                        }
                        if (!days.ContainsKey(date)) days.Add(date, value);
                    }
                    catch (Exception ex) when (IsRecoverableImportError(ex))
                    {
                        skippedDays++;
                    }
                }
            }
            // Independent retained Diary blocks remain useful after their month
            // expires. A live monthly owner takes precedence for the same date.
            foreach (var start in new[] { 0, 0x950000 })
                for (var index = 0; index < 120; index++)
                {
                    try
                    {
                        var value = ReadSdDiary(bank.AsSpan(start + index * 0x5000, 0x4a13));
                        if (value == null) continue;
                        var date = DateTime.ParseExact(value.date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        if (!days.ContainsKey(date)) days.Add(date, value);
                    }
                    catch (Exception ex) when (IsRecoverableImportError(ex))
                    {
                        skippedDays++;
                    }
                }
            if (U32(bank, 0x91e000) == 1u)
            {
                try
                {
                    current = ReadSdDiary(bank.AsSpan(0x91e004, 0x4a13));
                }
                catch (Exception ex) when (IsRecoverableImportError(ex))
                {
                    skippedDays++;
                    current = null;
                }
            }
            if (current != null)
            {
                // Retail game day rolls at 05:00; saves between 00:00 and 04:59 may
                // legitimately carry the preceding logical day in the current diary.
                // Lover Skip Mode, mid-Travel saves, or post-Retrospect saves may also
                // retain an older RTM day at 0x91e004; archive it into historical days
                // instead of rejecting the import.
                var calendarDay = observed.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var logicalDay = (observed.Hour < 5 ? observed.Date.AddDays(-1) : observed.Date)
                    .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (current.date != calendarDay && current.date != logicalDay)
                {
                    if (DateTime.TryParseExact(current.date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var staleDate) && !days.ContainsKey(staleDate))
                    {
                        days.Add(staleDate, current);
                    }
                    current = null;
                }
            }
            if (skippedDays > 0) AddWarning(warnings, $"跳过 {skippedDays} 条异常 SD 日记记录");
            return days.Values.ToArray();
        }

        internal static LovePlusLoverDiaryDaySnapshot ReadSdDiary(ReadOnlySpan<byte> data)
        {
            if (data.Length < 0x4a13) throw new InvalidDataException("SD 日记记录不完整。");
            SdVersion(data, 0, 2);
            if (data[4] == 0) return null;
            var date = Clock(data, 6);
            if (!date.HasValue || date.Value.Year < 2000)
            {
                if (U16(data, 18) != 0) throw new InvalidDataException("SD 日记日期无效。");
                return null; // Unused 1900 constructor clock in an unopened slot.
            }
            var count = U16(data, 18);
            if (count > 18) throw new InvalidDataException("SD 日记摘要数无效。");
            var indices = new ushort[count];
            for (var i = 0; i < count; i++) indices[i] = U16(data, 20 + i * 2);
            SdVersion(data, 76, 1);
            var entries = new LovePlusLoverArchiveSummaryState.Entry[20];
            for (var i = 0; i < 20; i++) entries[i] = ReadSdSummary(data.Slice(80 + (i + 1) * 262, 262));
            var summary = new LovePlusLoverArchiveSummaryState.Snapshot
            {
                schema = 1, count = entries.Count(entry => entry.used != 0),
                head = U16(data, 80 + 40), record_18 = 0,
                entries = entries
            };
            if (!LovePlusLoverArchiveSummaryState.TryRestore(summary, out _))
                throw new InvalidDataException("SD 日记摘要链不完整。");
            //3a93dc tests the preceding node's locked byte, beginning with
            //the sentinel. Preserve that native load result, including its
            //last-node behavior, rather than substituting a lock population.
            var precedingLocked = data[80 + 5];
            for (var index = summary.head.Value; index != ushort.MaxValue; index = entries[index].next.Value)
            {
                if (precedingLocked != 0) summary.record_18++;
                precedingLocked = entries[index].locked.Value;
            }
            var slots = new LovePlusLoverDiarySlotSnapshot[4];
            for (var i = 0; i < 4; i++)
            {
                var offset = 56 + i * 5;
                slots[i] = new LovePlusLoverDiarySlotSnapshot
                {
                    category = data[offset], grade = data[offset + 1], present = data[offset + 4],
                    event_index = ushort.MaxValue, archive_summary_index = U16(data, offset + 2)
                };
            }
            var result = new LovePlusLoverDiaryDaySnapshot
            {
                date = DayText(date.Value), native_flags = data[4],
                native_observed_clock = LovePlusLoverArchiveSummaryState.EncodeClock(date.Value),
                slots = slots, events = Array.Empty<LovePlusLoverDiaryEventSnapshot>(),
                archive_summaries = summary, archive_summary_indices = indices, typed_archive = ReadSdTypedArchive(data)
            };
            // Validate graph ownership and portable consumers before publishing.
            return LovePlusLoverDiaryDay.Restore(result).CaptureSnapshot();
        }

        private static LovePlusLoverArchiveSummaryState.Entry ReadSdSummary(ReadOnlySpan<byte> row)
        {
            SdVersion(row, 0, 1);
            var used = row[4];
            return new LovePlusLoverArchiveSummaryState.Entry
            {
                used = used, locked = row[5], prefetch = row[6],
                clock = SdClock(row, 7), observed_clock = SdClock(row, 19),
                root = U16(row, 31), subtype = row[33], flags = U32(row, 34),
                previous = U16(row, 38), next = U16(row, 40),
                record_2c = U32(row, 42), record_30 = U32(row, 46),
                context = used == 0 ? null : ReadSdContext(row)
            };
        }

        private static ulong SdClock(ReadOnlySpan<byte> row, int offset)
        {
            var date = Clock(row, offset);
            return date.HasValue ? LovePlusLoverArchiveSummaryState.EncodeClock(date.Value) : 0;
        }

        private static LovePlusLoverDiaryContextSnapshot ReadSdContext(ReadOnlySpan<byte> row)
        {
            SdVersion(row, 50, 1); SdVersion(row, 97, 1);
            SdVersion(row, 161, 1); SdVersion(row, 189, 1); SdVersion(row, 195, 1);
            var girl = unchecked((sbyte)row[193]);
            if (girl < 0 || girl > 2) throw new InvalidDataException("SD 日记角色无效。");
            var codes = new uint[5];
            for (var i = 0; i < codes.Length; i++) codes[i] = U32(row, 54 + i * 4);
            var abilities = new int[4]; var flags = new byte[8];
            for (var i = 0; i < 4; i++)
            {
                var offset = 101 + i * 14;
                SdVersion(row, offset, 1);
                abilities[i] = Math.Max(0, Math.Min(255, (int)I16(row, offset + 4)));
                flags[i * 2] = row[offset + 8]; flags[i * 2 + 1] = row[offset + 9];
            }
            var natural = girl == 2 ? 2 : 3;
            var personality = LovePlusNativePersonalityState.CreateFriend((uint)girl);
            personality.first = (short)Math.Max(0, Math.Min(255, (int)I16(row, 199)));
            personality.previous_first = (short)Math.Max(0, Math.Min(255, (int)I16(row, 201)));
            personality.second = (short)Math.Max(0, Math.Min(255, (int)I16(row, 203)));
            personality.previous_second = (short)Math.Max(0, Math.Min(255, (int)I16(row, 205)));
            personality.kind = row[207] < 4 && row[207] != girl + 1 ? row[207] : natural;
            personality.pending = row[194] < 4 && row[194] != girl + 1 ? row[194] : natural;
            personality.change = row[208] < 5 ? row[208] : (byte)0;
            var playerKind = row[173] < 4 ? row[173] :
                (I16(row, 169) > 127 ? (I16(row, 165) > 127 ? 0 : 2) : (I16(row, 165) > 127 ? 1 : 3));
            return new LovePlusLoverDiaryContextSnapshot
            {
                girl = girl, abilities = abilities, ability_flags = flags,
                calling_names = new LovePlusPlayerCallingNameArchive
                {
                    codes = codes, kind = U32(row, 74),
                    custom_24 = row[78], custom_28 = U32(row, 79), custom_2c = row[83], custom_2d = row[84],
                    daily = new byte[] { (byte)Math.Min(20, row[85] & 127), 0, 0, 20, (byte)(row[85] >> 7) }
                },
                player_type = LovePlusLoverDiaryPlayerType.CopyCurrent(
                    Math.Max(0, Math.Min(255, (int)I16(row, 165))), Math.Max(0, Math.Min(255, (int)I16(row, 169))),
                    playerKind, row[174] < 5 ? row[174] : (byte)0),
                shared = new LovePlusLoverTransitionSource
                {
                    native_personality = personality, character_type = personality.kind,
                    axis_1c = personality.first, axis_28 = personality.second,
                    change_byte = personality.change, pending_type = personality.pending,
                    byte_40 = (byte)(row[223] & 1)
                },
                feeling = I16(row, 227), record_50 = row[229],
                summary_record_30 = U32(row, 46)
            };
        }

        private static LovePlusLoverDateArchive.Snapshot ReadSdTypedArchive(ReadOnlySpan<byte> row)
        {
            const int events = 5582, words = 10784, descriptors = 16946;
            SdVersion(row, events, 1); SdVersion(row, words, 0); SdVersion(row, descriptors, 1);
            var result = LovePlusLoverDateArchive.CreateNew().CaptureSnapshot();
            for (var i = 0; i < 192; i++)
            {
                var p = events + 4 + i * 27;
                result.events[i] = new LovePlusLoverDateArchive.Event
                {
                    used = row[p], token = U64(row, p + 1), background = U16(row, p + 9),
                    descriptor = U16(row, p + 11), word = U16(row, p + 13), ordinal = U16(row, p + 15),
                    next = U16(row, p + 17), weather = U32(row, p + 19), lighting = U32(row, p + 23)
                };
                var item = result.events[i];
                if (item.used > 1 || item.descriptor != ushort.MaxValue && item.descriptor >= 32 ||
                    item.word != ushort.MaxValue && item.word >= 1024 || item.next != ushort.MaxValue && item.next >= 192)
                    throw new InvalidDataException("SD 日记事件池索引无效。");
            }
            ReadSdCursor(row, events + 4 + 192 * 27, result.event_cursor);
            for (var i = 0; i < 1024; i++)
            {
                var p = words + 4 + i * 6;
                result.words[i] = new LovePlusLoverDateArchive.Word
                    { sequence = U16(row, p), value = U16(row, p + 2), next = U16(row, p + 4) };
                if (result.words[i].next != ushort.MaxValue && result.words[i].next >= 1024)
                    throw new InvalidDataException("SD 日记参数池索引无效。");
            }
            ReadSdCursor(row, words + 4 + 1024 * 6, result.word_cursor);
            for (var i = 0; i < 32; i++)
            {
                var p = descriptors + 4 + i * 61;
                result.descriptors[i] = new LovePlusLoverDateArchive.Descriptor
                    { references = U32(row, p), semantic = row.Slice(p + 4, 42).ToArray() };
            }
            return LovePlusLoverDateArchive.FromSnapshot(result).CaptureSnapshot();
        }

        private static void ReadSdCursor(ReadOnlySpan<byte> row, int p, LovePlusLoverDateArchive.Cursor cursor)
        { cursor.previous = U16(row, p); cursor.current = U16(row, p + 2); cursor.search = U16(row, p + 4); }

        private static void SdVersion(ReadOnlySpan<byte> row, int p, uint version)
        {
            if (p < 0 || p + 4 > row.Length || U32(row, p) != version)
                throw new InvalidDataException("SD 扩展数据版本不符（偏移 0x" + p.ToString("X") + "）。");
        }
    }
}
