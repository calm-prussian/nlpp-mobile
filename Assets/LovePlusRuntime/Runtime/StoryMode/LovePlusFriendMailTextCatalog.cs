using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Reader for the original TextResource TRB pair used by
    /// FUN_006c0e7c/FUN_0066ed00. The main file's INDX chunk contains the
    /// relocated logical category tables; the standalone index TRB is not a
    /// direct logical-id-to-STRI mapping.
    /// </summary>
    public sealed class LovePlusFriendMailTextCatalog
    {
        private static LovePlusFriendMailTextCatalog resourceCatalog;
#if UNITY_5_3_OR_NEWER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetResourceCatalog() => resourceCatalog = null;
#endif
        private static readonly ushort[] IncomingCategories =
        {
            0x5001, 0x5003, 0x5005
        };
        private static readonly ushort[] OutgoingCategories =
        {
            0x5002, 0x5004, 0x5006
        };

        private readonly byte[] main;
        private readonly int stri;
        private readonly int striLength;
        private readonly int strb;
        private readonly int strbLength;
        private readonly int cdei;
        private readonly int cdeiLength;
        private readonly int cdeb;
        private readonly int cdebLength;
        private readonly int indx;
        private readonly int indxLength;
        private readonly IReadOnlyDictionary<int, string> localizedStrings;
        private const int ExtendedLookupFirstIndex = 3446;
        private const char ExtendedLookupPrivateUseFirst = '\ue000';

        private LovePlusFriendMailTextCatalog(
            byte[] data,
            IReadOnlyDictionary<int, string> localizedStrings = null)
        {
            main = (byte[])data.Clone();
            this.localizedStrings = localizedStrings ??
                new Dictionary<int, string>();
            LocateChunks(
                main,
                out stri, out striLength,
                out strb, out strbLength,
                out cdei, out cdeiLength,
                out cdeb, out cdebLength,
                out indx, out indxLength);
        }

        public static LovePlusFriendMailTextCatalog LoadFromResources()
        {
            if (resourceCatalog != null) return resourceCatalog;
            var originalBytes = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/textresource_jpn");
            if (originalBytes == null)
            {
                throw new InvalidOperationException(
                    "Staged original textresource_jpn.trb is missing.");
            }
            var localizedBytes = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/textresource_localized");
            return PrepareResourceData(originalBytes, localizedBytes);
        }

        public static LovePlusFriendMailTextCatalog TryLoadFromResources()
        {
            if (resourceCatalog != null) return resourceCatalog;
            var originalBytes = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/textresource_jpn");
            if (originalBytes == null || originalBytes.Length == 0)
            {
                return null;
            }
            var localizedBytes = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Mail/textresource_localized");
            return PrepareResourceData(originalBytes, localizedBytes);
        }

        // The same read-only TRB serves the HUD, schedules and mail. The
        // startup worker prepares it once; each consumer retains its own game
        // state while sharing the decoded text. No Unity API is used here.
        // When localizedBytes is omitted, strings are decoded directly from
        // the patched textresource_jpn.trb (STRI/STRB/CDEI/CDEB).
        public static LovePlusFriendMailTextCatalog PrepareResourceData(byte[] original)
        {
            return PrepareResourceData(original, null);
        }

        public static LovePlusFriendMailTextCatalog PrepareResourceData(byte[] original, byte[] localized)
        {
            return resourceCatalog ?? (resourceCatalog = new LovePlusFriendMailTextCatalog(
                original,
                localized != null && localized.Length > 0
                    ? ParseLocalizedWorkbook(localized)
                    : null));
        }

        public static LovePlusFriendMailTextCatalog Parse(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return new LovePlusFriendMailTextCatalog(data);
        }

        public string ResolveIncoming(int girlSelector, int nativeMailId)
        {
            if (girlSelector < 0 || girlSelector >= IncomingCategories.Length)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            return Resolve(IncomingCategories[girlSelector], nativeMailId);
        }

        public string ResolveOutgoing(int girlSelector, int nativeMailId)
        {
            if (girlSelector < 0 || girlSelector >= OutgoingCategories.Length)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            var resolved = Resolve(OutgoingCategories[girlSelector], nativeMailId);
            // Correct contextless Chinese 2.2.1 patch mistranslations for bento query 1178
            // (491 = "絶対いる" -> sets 0x0400039a & reply 1179; 492 = "明日はいい" -> declines & reply 1180).
            if (nativeMailId == 491 && resolved == "绝对在") return "一定要带！";
            if (nativeMailId == 492 && resolved == "明天可以") return "明天就不用了";
            return resolved;
        }

        /// <summary>
        /// Friend-mode display binding, after native generated-body rebuild.
        /// 2870e8 binds Rinko's slot 0x27 to category 020c, index 0 before
        /// becoming lovers; 6c1290 obtains the token from category 0200.
        /// Received friend mail has no 0x40 lover-at-receipt bit. A future
        /// lover-mode reader must persist that bit, not use today's partner.
        /// The player argument has already been formatted from the mail's
        /// saved calling-name fields by ResolvePlayerCallingName.
        /// </summary>
        public string ResolveFriendDisplay(string body, int girlSelector, string playerCallingName)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            if (girlSelector < 0 || girlSelector >= IncomingCategories.Length)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (girlSelector == 1)
                body = body.Replace(Resolve(0x0200, 0x27), Resolve(0x020c, 0));
            return body.Replace(Resolve(0x0200, 4), playerCallingName ?? string.Empty);
        }

        /// <summary>
        /// Full mail display binding matching code.bin 0x002870e8 + 0x00285690
        /// (player calling name, Rinko 0x40 lover-at-receipt self-reference,
        /// first-person pronoun, family name, girl names, downloaded area, and
        /// date-spot request parameter). StreetPass handle names are left untouched.
        /// </summary>
        public string ResolveMailDisplay(
            string body,
            int girlSelector,
            string playerCallingName,
            bool loverAtReceipt,
            LovePlusPlayerProfile profile = null,
            ScenarioGameState state = null,
            LovePlusLoverModeState lover = null,
            LovePlusFriendMail mail = null)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            if (girlSelector < 0 || girlSelector >= IncomingCategories.Length)
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            if (girlSelector == 1)
                body = body.Replace(Resolve(0x0200, 0x27), Resolve(0x020c, loverAtReceipt ? 1 : 0));
            body = body.Replace(Resolve(0x0200, 4), playerCallingName ?? string.Empty);

            if (profile != null && !string.IsNullOrEmpty(profile.FamilyName))
                body = body.Replace(Resolve(0x0200, 0), profile.FamilyName);

            var firstPersonToken = Resolve(0x0200, 3);
            if (body.Contains(firstPersonToken))
            {
                var firstPersonIndex = state != null && LovePlusLoverPlayerNameSession.TryReadFirstPerson(state, out var style)
                    ? style : 1;
                body = body.Replace(firstPersonToken, Resolve(0x0201, firstPersonIndex));
            }

            for (var g = 0; g < 3; g++)
            {
                var girlToken = Resolve(0x0200, 6 + g);
                if (!body.Contains(girlToken)) continue;
                var nameIndex = state != null && lover != null &&
                    LovePlusLoverHerNameSession.TryReadName(state, lover, g, out var saved)
                    ? saved : 0;
                body = body.Replace(girlToken, Resolve((ushort)(0x0202 + g), nameIndex));
            }

            if (mail?.NativeDownloadedGroup is byte extra)
            {
                var areaToken = Resolve(0x0200, 0x28);
                if (body.Contains(areaToken) && extra < 7)
                    body = body.Replace(areaToken, Resolve(0x0300, extra + 2));

                var spotToken = Resolve(0x0200, 0x13);
                if (body.Contains(spotToken) && extra < LovePlusLoverAppointmentCatalog.OriginalMapEntries.Length)
                {
                    var spot = LovePlusLoverAppointmentCatalog.OriginalMapEntries[extra].Spot;
                    if (LovePlusLoverDateTextScope.TryMapResource(spot, out var cat, out var item))
                        body = body.Replace(spotToken, Resolve(cat, item));
                }
            }
            return body;
        }

        [Serializable]
        private sealed class CallingNameRules
        {
            public int[] shared;
            public int[] rinko;
            public int suffix_category;
            public int[] starts;
            public int[] counts;
            public int[] categories;
            public string unset_label;
        }

        private CallingNameRules callingNameRules;

        // Original 3e9098 -> 2483b4 -> 248bec. The mail record keeps the
        // name type/code, not a baked string and not today's relationship type.
        public string ResolvePlayerCallingName(string family, string given,
            string familyReading, string givenReading, int girl, int kind, int nativeCode)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            if (callingNameRules == null)
            {
                var ruleBytes = LovePlus.Content.LovePlusResources.LoadBytes("LovePlusDemo/Runtime/Mail/mail_name_rules");
                if (ruleBytes == null) throw new InvalidOperationException("Original mail calling-name rules are missing.");
                callingNameRules = JsonUtility.FromJson<CallingNameRules>(Encoding.UTF8.GetString(ruleBytes));
            }
            var rules = callingNameRules;
            var code = nativeCode & 0xffff;
            string value;
            if (kind >= 2 && kind <= 4)
            {
                value = null;
                for (var i = 0; i < rules.starts.Length; i++)
                    if (code >= rules.starts[i] && code - rules.starts[i] < rules.counts[i])
                    {
                        value = Resolve((ushort)rules.categories[i], code - rules.starts[i]);
                        break;
                    }
                if (value == null) return rules.unset_label;
                // Type 2 promotes an exact saved reading back to its kanji.
                if (kind == 2)
                {
                    if (value == familyReading) value = family;
                    else if (value == givenReading) value = given;
                }
            }
            else value = kind == 1 ? given : family;
            value = FitCallingName(value ?? string.Empty, 30);
            var table = girl == 1 ? rules.rinko : rules.shared;
            for (var i = 0; i + 3 < table.Length; i += 2)
            {
                if (code < table[i] || code >= table[i + 2]) continue;
                var suffixId = table[i + 1];
                if (suffixId != 0)
                {
                    var suffix = Resolve((ushort)rules.suffix_category, suffixId - 1);
                    if (Encoding.UTF8.GetByteCount(value + suffix) + 1 <= 31) value += suffix;
                }
                break;
            }
            return value.Length == 0 ? rules.unset_label : value;
        }

        private static string FitCallingName(string value, int maximumBytes)
        {
            var length = value.Length;
            while (Encoding.UTF8.GetByteCount(value.Substring(0, length)) > maximumBytes)
            {
                length--;
                if (length > 0 && char.IsHighSurrogate(value[length - 1])) length--;
            }
            return value.Substring(0, length);
        }

        public string Resolve(ushort category, int itemIndex) =>
            ResolveCore(category, itemIndex, useLocalizedWorkbook: true);

        /// <summary>
        /// Decodes the entry directly from the base TRB without applying the separate
        /// localized workbook overlay, allowing bilingual voice matching to read the
        /// underlying Japanese entry when an overlay workbook is active.
        /// </summary>
        public string ResolveRaw(ushort category, int itemIndex) =>
            ResolveCore(category, itemIndex, useLocalizedWorkbook: false);

        private string ResolveCore(ushort category, int itemIndex, bool useLocalizedWorkbook)
        {
            if (itemIndex < 0) throw new ArgumentOutOfRangeException(nameof(itemIndex));
            var high = category >> 8;
            var low = category & 0xff;
            if (high >= 256 || high * 4 + 4 > indxLength)
                throw new FormatException("TextResource category group is outside INDX.");
            var groupOffset = checked((int)ReadUInt32(main, indx + high * 4));
            if (groupOffset == 0)
                throw new FormatException($"TextResource category {category:x4} is absent.");
            var group = checked(indx + groupOffset);
            RequireRange(group, 4, indx, indxLength, "INDX category group");
            var tableCount = checked((int)ReadUInt32(main, group));
            if (low >= tableCount)
                throw new FormatException($"TextResource category {category:x4} is absent.");
            RequireRange(group + 4, checked(tableCount * 4), indx, indxLength,
                "INDX category offsets");
            var tableOffset = checked((int)ReadUInt32(main, group + 4 + low * 4));
            var table = checked(group + tableOffset);
            RequireRange(table, 4, indx, indxLength, "INDX category table");
            var itemCount = checked((int)ReadUInt32(main, table));
            if (itemIndex >= itemCount)
                throw new ArgumentOutOfRangeException(nameof(itemIndex));
            RequireRange(table + 4, checked(itemCount * 2), indx, indxLength,
                "INDX category items");
            var stringId = ReadUInt16(main, table + 4 + itemIndex * 2);
            var text = useLocalizedWorkbook && localizedStrings.TryGetValue(stringId, out var localized)
                ? localized
                : DecodeString(stringId);
            return ExpandLocalizedPrivateUseText(text)
                .Replace("_x000D_\n", string.Empty)
                .Replace("◙", "\n");
        }

        /// <summary>
        /// The Chinese patch workbook represents its added CDEI glyph slots as
        /// U+E000.. private-use characters. Resolve those placeholders through
        /// the staged patch TRB's own CDEI/CDEB tables so every TextResource
        /// category receives the real Chinese text instead of a hard-coded
        /// per-feature repair table.
        /// </summary>
        private string ExpandLocalizedPrivateUseText(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            StringBuilder output = null;
            for (var index = 0; index < value.Length; index++)
            {
                var character = value[index];
                if (character < ExtendedLookupPrivateUseFirst || character > '\uf8ff')
                {
                    output?.Append(character);
                    continue;
                }

                var lookupIndex = ExtendedLookupFirstIndex +
                    character - ExtendedLookupPrivateUseFirst;
                var lookupOffset = checked(cdei + lookupIndex * 2);
                if (lookupOffset < cdei || lookupOffset > cdei + cdeiLength - 2)
                {
                    output?.Append(character);
                    continue;
                }

                output ??= new StringBuilder(value.Length + 8)
                    .Append(value, 0, index);
                var glyphOffset = ReadUInt16(main, lookupOffset);
                output.Append(ReadUtf8Z(
                    checked(cdeb + glyphOffset), cdeb, cdebLength));
            }
            return output?.ToString() ?? value;
        }

        private static IReadOnlyDictionary<int, string> ParseLocalizedWorkbook(
            byte[] workbookBytes)
        {
            if (workbookBytes == null) throw new ArgumentNullException(nameof(workbookBytes));
            using var archive = new ZipArchive(
                new MemoryStream(workbookBytes, false),
                ZipArchiveMode.Read);
            var sheet = archive.GetEntry("xl/worksheets/sheet1.xml") ??
                throw new FormatException(
                    "Localized TextResource workbook has no first worksheet.");
            var document = new XmlDocument();
            using (var stream = sheet.Open())
            {
                document.Load(stream);
            }
            const string spreadsheetNamespace =
                "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var result = new Dictionary<int, string>();
            foreach (XmlNode row in document.GetElementsByTagName(
                         "row", spreadsheetNamespace))
            {
                string idText = null;
                string value = null;
                foreach (XmlNode cell in row.ChildNodes)
                {
                    if (cell.NodeType != XmlNodeType.Element || cell.LocalName != "c")
                    {
                        continue;
                    }
                    var reference = cell.Attributes?["r"]?.Value;
                    if (string.IsNullOrEmpty(reference)) continue;
                    if (reference[0] == 'A') idText = cell.InnerText;
                    else if (reference[0] == 'D') value = cell.InnerText;
                }
                if (!int.TryParse(idText, out var stringId) || stringId < 0 ||
                    stringId > ushort.MaxValue || value == null ||
                    !result.TryAdd(stringId, value))
                {
                    continue;
                }
            }
            if (result.Count != striExpectedStringCount)
            {
                throw new FormatException(
                    $"Localized TextResource workbook contains {result.Count} strings, " +
                    $"expected {striExpectedStringCount}.");
            }
            return result;
        }

        private const int striExpectedStringCount = 25346;

        private string DecodeString(int stringId)
        {
            var descriptor = checked(stri + stringId * 8);
            RequireRange(descriptor, 8, stri, striLength, "STRI descriptor");
            var offset = checked((int)ReadUInt32(main, descriptor));
            var flag = ReadUInt16(main, descriptor + 6);
            if (flag == 2) return string.Empty;
            var source = checked(strb + offset);
            RequireRange(source, 1, strb, strbLength, "STRB string");
            if (flag == 1)
            {
                return ReadUtf8Z(source, strb, strbLength);
            }
            if (flag != 0)
                throw new FormatException($"Unsupported TextResource string flag {flag}.");

            var output = new StringBuilder();
            var cursor = source;
            while (true)
            {
                RequireRange(cursor, 1, strb, strbLength, "STRB NLP byte");
                var first = main[cursor++];
                if (first == 0) break;
                var code = (int)first;
                if ((first & 0x80) != 0)
                {
                    RequireRange(cursor, 1, strb, strbLength, "STRB NLP pair");
                    code = ((first & 0x7f) << 8) | main[cursor++];
                }
                var codeOffset = checked(cdei + code * 2);
                RequireRange(codeOffset, 2, cdei, cdeiLength, "CDEI code");
                var glyphOffset = ReadUInt16(main, codeOffset);
                output.Append(ReadUtf8Z(
                    checked(cdeb + glyphOffset), cdeb, cdebLength));
            }
            return output.ToString();
        }

        private static void LocateChunks(
            byte[] data,
            out int stri, out int striLength,
            out int strb, out int strbLength,
            out int cdei, out int cdeiLength,
            out int cdeb, out int cdebLength,
            out int indx, out int indxLength)
        {
            stri = strb = cdei = cdeb = indx = -1;
            striLength = strbLength = cdeiLength = cdebLength = indxLength = 0;
            var cursor = 0;
            while (cursor + 8 <= data.Length)
            {
                var tag = Encoding.ASCII.GetString(data, cursor, 4);
                var length = checked((int)ReadUInt32(data, cursor + 4));
                var payload = cursor + 8;
                if (length < 0 || payload + length > data.Length)
                    throw new FormatException($"TextResource {tag} chunk is truncated.");
                switch (tag)
                {
                    case "STRI": stri = payload; striLength = length; break;
                    case "STRB": strb = payload; strbLength = length; break;
                    case "CDEI": cdei = payload; cdeiLength = length; break;
                    case "CDEB": cdeb = payload; cdebLength = length; break;
                    case "INDX": indx = payload; indxLength = length; break;
                }
                cursor = payload + length;
                if (tag == "INDX") break;
            }
            if (stri < 0 || strb < 0 || cdei < 0 || cdeb < 0 || indx < 0 ||
                striLength % 8 != 0)
            {
                throw new FormatException("TextResource TRB is missing a required chunk.");
            }
        }

        private static string ReadUtf8Z(byte[] data, int start, int owner, int ownerLength)
        {
            RequireRange(start, 1, owner, ownerLength, "UTF-8 string");
            var end = start;
            while (end < owner + ownerLength && data[end] != 0) end++;
            if (end >= owner + ownerLength)
                throw new FormatException("TextResource UTF-8 string is unterminated.");
            return new UTF8Encoding(false, true).GetString(data, start, end - start);
        }

        private string ReadUtf8Z(int start, int owner, int ownerLength) =>
            ReadUtf8Z(main, start, owner, ownerLength);

        private static void RequireRange(
            int start, int length, int owner, int ownerLength, string name)
        {
            if (start < owner || length < 0 || start > owner + ownerLength - length)
                throw new FormatException($"{name} is outside its chunk.");
        }

        private static ushort ReadUInt16(byte[] data, int offset) =>
            (ushort)(data[offset] | data[offset + 1] << 8);

        private static uint ReadUInt32(byte[] data, int offset) =>
            (uint)(data[offset] | data[offset + 1] << 8 |
                   data[offset + 2] << 16 | data[offset + 3] << 24);
    }
}
