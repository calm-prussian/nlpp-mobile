using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace LovePlus.Scenario
{
    /// <summary>1f81fc/1f8074/1f8140: immutable original keyword, link,
    /// feedback and answer resources, with indexed Chinese display captions.
    /// IDs are not resource row indices.</summary>
    public sealed class LovePlusLplusKeywordCatalog
    {
        public sealed class Keyword
        {
            public short Id { get; }
            public short Category { get; }
            public byte Flags { get; }
            public sbyte WaitSeconds { get; }
            public short ChannelMask { get; }
            public ulong ScriptToken { get; }
            public IReadOnlyList<short> StringIndices { get; }
            public IReadOnlyList<short> Links { get; }
            internal Keyword(byte[] data, int at, short[] links)
            {
                Id = I16(data, at); Category = I16(data, at+2); Flags = data[at+6];
                WaitSeconds = unchecked((sbyte)data[at+9]); ChannelMask = I16(data, at+10);
                ScriptToken = BitConverter.ToUInt64(data, at+16);
                var names = new short[data[at+7]];
                for (var i = 0; i < names.Length; i++) names[i] = I16(data, at+24+i*2);
                StringIndices = Array.AsReadOnly(names);
                var children = new short[data[at+8]];
                Array.Copy(links, BitConverter.ToUInt16(data, at+4), children, 0, children.Length);
                Links = Array.AsReadOnly(children);
            }
        }
        public readonly struct Feedback
        {
            public short KeywordId { get; }
            public short Type { get; }
            public short Value { get; }
            internal Feedback(byte[] bytes, int at)
            { KeywordId = I16(bytes, at); Type = I16(bytes, at+2); Value = I16(bytes, at+4); }
        }
        internal sealed class CategoryLink
        {
            internal readonly short Id, Response;
            internal readonly ushort RateStart, RateCount, AnswerStart, AnswerCount, HistoryLimit;
            internal CategoryLink(byte[] bytes, int at)
            {
                Id = I16(bytes, at); Response = I16(bytes, at+2);
                RateStart = BitConverter.ToUInt16(bytes, at+4); RateCount = BitConverter.ToUInt16(bytes, at+6);
                AnswerStart = BitConverter.ToUInt16(bytes, at+8); AnswerCount = BitConverter.ToUInt16(bytes, at+10);
                HistoryLimit = BitConverter.ToUInt16(bytes, at+12);
            }
        }
        internal readonly struct Rate
        {
            internal readonly short Category;
            internal readonly ushort Weight;
            internal Rate(byte[] bytes, int at)
            { Category = I16(bytes, at); Weight = BitConverter.ToUInt16(bytes, at+2); }
        }
        internal readonly struct Answer
        {
            internal readonly short Reading, Caption, Category;
            internal Answer(byte[] bytes, int at)
            { Reading = I16(bytes, at); Caption = I16(bytes, at+2); Category = I16(bytes, at+4); }
        }

        private static readonly Lazy<LovePlusLplusKeywordCatalog>[] catalogs =
        {
            new(() => new LovePlusLplusKeywordCatalog(0)),
            new(() => new LovePlusLplusKeywordCatalog(1)),
            new(() => new LovePlusLplusKeywordCatalog(2))
        };
        private readonly Dictionary<short, Keyword> byId = new();
        private readonly Dictionary<short, ushort> queryGroups = new();
        private readonly string[] readingKeys, captions, japaneseCaptions, answerReadingKeys, answerCaptions, japaneseAnswerCaptions;
        public int Girl { get; }
        public IReadOnlyList<Keyword> Keywords { get; }
        public IReadOnlyList<Feedback> FeedbackRows { get; }
        internal readonly CategoryLink[] CategoryLinks;
        internal readonly Rate[] Rates;
        internal readonly Answer[] Answers;
        public static LovePlusLplusKeywordCatalog ForGirl(int girl) =>
            girl >= 0 && girl < 3 ? catalogs[girl].Value : throw new ArgumentOutOfRangeException(nameof(girl));

        private LovePlusLplusKeywordCatalog(int girl)
        {
            Girl = girl;
            var raw = LovePlusLplusKeywordRows.Descriptors[girl];
            var links = Shorts(LovePlusLplusKeywordRows.Links[girl]);
            var count = checked((int)BitConverter.ToUInt32(raw, 0));
            if (raw.Length != 4+count*88) throw new FormatException("Invalid original L+ keyword record size.");
            var rows = new Keyword[count];
            for (var i = 0; i < count; i++)
            {
                rows[i] = new Keyword(raw, 4+i*88, links);
                byId.Add(rows[i].Id, rows[i]);
            }
            Keywords = Array.AsReadOnly(rows);
            var groups = LovePlusLplusKeywordRows.QueryGroups[0];
            for (var at = 0; at < groups.Length; at += 4)
            {
                var id = I16(groups, at);
                if (!queryGroups.ContainsKey(id)) queryGroups.Add(id, BitConverter.ToUInt16(groups, at+2));
            }
            readingKeys = Strings(LovePlusLplusKeywordRows.Readings[girl], false);
            japaneseCaptions = Strings(LovePlusLplusKeywordRows.Captions[girl], true);
            captions = ChineseCaptions(japaneseCaptions, girl);
            answerReadingKeys = Strings(LovePlusLplusKeywordRows.CategoryReadings[0], false);
            japaneseAnswerCaptions = Strings(LovePlusLplusKeywordRows.CategoryCaptions[0], true);
            answerCaptions = ChineseCaptions(japaneseAnswerCaptions, 3);
            raw = LovePlusLplusKeywordRows.Feedback[girl];
            var feedback = new Feedback[raw.Length/6];
            for (var i = 0; i < feedback.Length; i++) feedback[i] = new Feedback(raw, i*6);
            FeedbackRows = Array.AsReadOnly(feedback);
            raw = LovePlusLplusKeywordRows.CategoryLinks[0];
            CategoryLinks = new CategoryLink[checked((int)BitConverter.ToUInt32(raw, 0))];
            for (var i = 0; i < CategoryLinks.Length; i++) CategoryLinks[i] = new CategoryLink(raw, 4+i*14);
            raw = LovePlusLplusKeywordRows.CategoryRates[0]; Rates = new Rate[raw.Length/4];
            for (var i = 0; i < Rates.Length; i++) Rates[i] = new Rate(raw, i*4);
            raw = LovePlusLplusKeywordRows.CategoryAnswers[0]; Answers = new Answer[raw.Length/6];
            for (var i = 0; i < Answers.Length; i++) Answers[i] = new Answer(raw, i*6);
        }
        public Keyword Find(short id) => byId.TryGetValue(id, out var row) ? row : null;
        internal ushort QueryGroup(short id) => queryGroups.TryGetValue(id, out var group) ? group : (ushort)0;
        internal string ReadingKey(short id) => At(readingKeys, id);
        public string DecodedReading(short id) => LovePlus.Content.LovePlusBilingualSpeechMatcher.DecodeBase64ShiftJisReading(At(readingKeys, id));
        internal string Caption(short id) => At(captions, id);
        public string JapaneseCaption(short id) => At(japaneseCaptions, id);
        internal string AnswerReadingKey(short id) => At(answerReadingKeys, id);
        public string DecodedAnswerReading(short id) => LovePlus.Content.LovePlusBilingualSpeechMatcher.DecodeBase64ShiftJisReading(At(answerReadingKeys, id));
        internal string AnswerCaption(short id) => At(answerCaptions, id);
        public string JapaneseAnswerCaption(short id) => At(japaneseAnswerCaptions, id);
        private static string At(string[] table, short id) => id >= 0 && id < table.Length
            ? table[id] : throw new NotSupportedException("Original L+ string index has no resource: "+id);
        private static string[] ChineseCaptions(string[] source, int table)
        {
            var localized = Strings(LovePlusLplusKeywordChineseRows.Captions[table], true);
            if (source.Length != localized.Length)
                throw new FormatException("Chinese L+ caption indices differ from original.");
            return localized;
        }
        private static short[] Shorts(byte[] data)
        {
            var result = new short[data.Length/2];
            for (var i = 0; i < result.Length; i++) result[i] = I16(data, i*2);
            return result;
        }
        //Readings are original Shift-JIS identity bytes for strcmp grouping;
        //Unity never needs a platform code-page decoder to compare them.
        private static string[] Strings(byte[] data, bool utf8)
        {
            var result = new List<string>(); var start = 0;
            for (var i = 0; i < data.Length; i++)
                if (data[i] == 0)
                {
                    result.Add(utf8 ? Encoding.UTF8.GetString(data, start, i-start) :
                        Convert.ToBase64String(data, start, i-start));
                    start = i+1;
                }
            if (start != data.Length) throw new FormatException("Original L+ string resource is not terminated.");
            return result.ToArray();
        }
        private static short I16(byte[] bytes, int at) => BitConverter.ToInt16(bytes, at);
    }
}
