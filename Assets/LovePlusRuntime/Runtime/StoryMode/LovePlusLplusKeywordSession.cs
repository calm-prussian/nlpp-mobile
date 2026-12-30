using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original task keyword owner. Recognition is an external input;
    /// disabled recognition never fabricates a result or consumes a choice.</summary>
    public sealed partial class LovePlusLplusKeywordSession : IDisposable
    {
        public sealed class Inputs
        {
            public Func<byte> ReadMode;
            public Func<sbyte> ReadChannel;
            public Func<uint> ReadSharedFlags;
            //1f875c uses the actual RTC for its Process query capture.
            //The separate feedback/time-tool context may apply an offset.
            public Func<DateTime> Clock;
            public Func<int, int> NextRandom;
            public Func<ushort, DateTime, IReadOnlyCollection<ushort>> Query;
            public Action<DateTime> CaptureProcessClock;
            public Action<short, short> ApplyFeedback;
            public Action AfterFeedback;
            public Action<byte, byte> ModeChanged;
            public Action Validate;
            public Func<(string[] JapaneseAliases, string[] ChineseAliases)> ReadCallingNameAliases;
            public bool ProcessPresent = true;
        }
        public sealed class Playback
        {
            public short KeywordId { get; }
            public ulong ScriptToken { get; }
            public DateTime Clock { get; }
            internal Playback(short id, ulong token, DateTime clock)
            { KeywordId = id; ScriptToken = token; Clock = clock; }
        }
        public sealed class Choice
        {
            public int Index { get; }
            public string Caption { get; }
            public int Kind { get; }
            public IReadOnlyList<short> KeywordIds { get; }
            internal Choice(int index, CandidateGroup group)
            {
                Index = index; Caption = group.Caption; Kind = group.Kind;
                KeywordIds = Array.AsReadOnly(group.Items.Select(x => x.Keyword.Id).ToArray());
            }
        }
        internal sealed class Candidate
        {
            internal readonly LovePlusLplusKeywordCatalog.Keyword Keyword;
            internal readonly byte Weight;
            internal Candidate(LovePlusLplusKeywordCatalog.Keyword word, byte weight)
            { Keyword = word; Weight = weight; }
        }
        internal sealed class CandidateGroup
        {
            internal int Kind;
            internal string ReadingKey, DecodedReading, Caption, JapaneseCaption;
            internal readonly List<Candidate> Items = new();
        }
        private sealed class AnswerGroup
        {
            internal int Kind;
            internal string ReadingKey, DecodedReading, Caption, JapaneseCaption;
            internal byte TimeoutSeconds;
            internal readonly List<short> Categories = new();
        }
        private readonly LovePlusLplusKeywordCatalog catalog;
        private readonly Inputs input;
        private readonly byte[] heat;
        private readonly short[] history = Enumerable.Repeat((short)-1, 10).ToArray();
        private readonly List<CandidateGroup> normal = new(), forced = new();
        private readonly List<AnswerGroup> answers = new(), timedAnswers = new();
        private bool disposed, playing;
        private DateTime selectedClock;
        public int Girl => catalog.Girl;
        public short CurrentId { get; private set; } = -1;
        public short PreviousId { get; private set; } = -1;
        public short ResponseCode { get; private set; } = -1; //1fa804+68.
        public byte KeywordMode { get; private set; }
        public byte PreviousKeywordMode { get; private set; }
        public long PlaybackDelayNanoseconds { get; private set; } //1fa804 initializes0.
        public bool MinigameRequested { get; private set; }
        public uint MinigameKind { get; private set; }
        internal bool TakeMinigameRequest(out uint kind)
        {
            kind = MinigameKind;
            if (!MinigameRequested) return false;
            MinigameRequested = false;
            return true;
        }
        public bool HasNormalCandidates => normal.Count > 0;
        public int ForcedCandidateCount => forced.Count;
        public int AnswerCount => answers.Count;
        public int TimedAnswerCount => timedAnswers.Count;
        public int ChoiceRevision { get; private set; }
        public bool RecognitionDisabled { get { Alive(); return (Flags & 0x100000) != 0; } }
        public bool IsPlaying => playing;
        public IReadOnlyList<short> History => Array.AsReadOnly(history);
        //Original UI7/8/9 publishes captions with their actual group index.
        public IReadOnlyList<Choice> Choices
        {
            get
            {
                Alive();
                return Array.AsReadOnly(normal.Select((group, index) => new Choice(index, group)).ToArray());
            }
        }
        public Playback SelectedPlayback
        {
            get
            {
                Alive(); var word = catalog.Find(CurrentId);
                return word == null ? null : new Playback(word.Id, word.ScriptToken, selectedClock);
            }
        }
        private uint Flags => (input.ReadSharedFlags ?? throw Missing("actual shared flags"))();
        private byte Mode => (input.ReadMode ?? throw Missing("actual Context mode"))();
        private sbyte Channel => (input.ReadChannel ?? throw Missing("actual Context channel"))();
        private DateTime Clock => (input.Clock ?? throw Missing("actual L+ clock"))();

        public LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog catalog, Inputs input)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.input = input ?? throw new ArgumentNullException(nameof(input));
            heat = new byte[catalog.Keywords.Count]; selectedClock = Clock;
        }
        public void SetKeywordMode(byte mode)
        {
            Alive(); PreviousKeywordMode = KeywordMode; KeywordMode = mode;
            input.ModeChanged?.Invoke(KeywordMode, PreviousKeywordMode);
        }
        //State12 resets only the pending row delay on entry to conversation.
        public void ResetPlaybackDelay() { Alive(); PlaybackDelayNanoseconds = 0; }
        public void ClearKeywordMode()
        { SetKeywordMode(0); SetKeywordMode(0); }

        //Explicit mobile exclusion, not recognition completion. Matches the
        //known state16 terminal cleanup without invoking its SDK/VM/feedback.
        public void SkipExcludedRecognition()
        {
            Alive();
            CurrentId = -1; playing = false;
            ClearKeywordMode();
            Reset(true); //1f8b88: age heat once; preserve history/previous/clock.
        }

        //1f89b0 selector. This only queues a word; the host starts the actual
        //script later through its unchanged state14 resource/VM lifecycle.
        public bool RequestKind(uint kind)
        {
            Alive(); if (playing) throw new InvalidOperationException("A keyword script is already playing.");
            short id;
            switch (kind)
            {
                case 0: id = 0x14d; break;
                case 1: id = 0x155; break;
                case 5: id = 0x161; break;
                case 8: id = 0x5a7; break;
                case 10: id = 0x19a; break;
                case 11: id = 0x25d; break;
                case 12: id = 0x5dd; break;
                case 21: id = 0x28d; break;
                case 22: id = 0x9f7; break;
                case 23: id = 0x9f8; break;
                case 24: id = 0x295; break;
                case 25: id = 0x9f9; break;
                case 26: id = 0x9fb; break;
                case 27: id = 0x29d; break;
                case 29:
                    var token = new[] { 0x1400480147000000UL, 0x0b00480147000000UL, 0x0100480147000000UL }[Girl];
                    var match = catalog.Keywords.FirstOrDefault(row => row.ScriptToken == token);
                    if (match == null) return false;
                    id = match.Id; break;
                default: return false;
            }
            if (catalog.Find(id) == null) throw Missing("requested keyword descriptor "+id);
            CurrentId = id; return true;
        }
        //4a8d60 (previousScene == 0x6d) -> 1f89b0(24 + kind) -> state12.
        public bool RequestPostMinigameReturn(uint minigameKind)
        {
            Alive();
            if (playing || minigameKind > 2u) return false;
            ClearKeywordMode();
            normal.Clear(); forced.Clear(); answers.Clear(); timedAnswers.Clear();
            ChoiceRevision++;
            selectedClock = Clock;
            input.CaptureProcessClock?.Invoke(selectedClock);
            return RequestKind(24u + minigameKind);
        }
        public bool RequestItem(uint rawMenuItem) => rawMenuItem switch
        {
            4 => RequestKind(27), 9 => RequestKind(5), 10 => RequestKind(1),
            11 => RequestKind(11), 12 => RequestKind(12), 13 => RequestKind(29),
            24 => RequestKind(8), 25 => RequestKind(21), 26 => RequestKind(22), 27 => RequestKind(23),
            _ => false
        };
        public Playback BeginPlayback()
        {
            Alive(); var value = SelectedPlayback ?? throw new InvalidOperationException("No selected original keyword.");
            if (playing) throw new InvalidOperationException("The keyword playback was already started.");
            normal.Clear(); answers.Clear();
            Array.Copy(history, 0, history, 1, 9); history[0] = value.KeywordId;
            playing = true; return value;
        }
        //Call only after real VM END (or the original zero-token control word).
        //No timer is accepted as a substitute for a pending script owner.
        public bool CompletePlayback()
        {
            Alive(); if (!playing) throw new InvalidOperationException("Keyword playback has not completed its host boundary.");
            var word = catalog.Find(CurrentId) ?? throw Missing("current keyword descriptor");
            PlaybackDelayNanoseconds = (long)word.WaitSeconds * 1000000000L;
            foreach (var row in catalog.FeedbackRows)
            {
                if (row.KeywordId != CurrentId) continue;
                (input.ApplyFeedback ?? throw Missing("actual feedback writer"))(row.Type, row.Value);
                switch (row.Type)
                {
                    case 34: SetKeywordMode(1); break;
                    case 35: SetKeywordMode(0); break;
                    case 55: SetKeywordMode(2); break;
                    case 56: SetKeywordMode(0); break;
                    case 31: MinigameRequested = true; MinigameKind = 0; break;
                    case 60: MinigameRequested = true; MinigameKind = 1; break;
                    case 61: MinigameRequested = true; MinigameKind = 2; break;
                }
            }
            input.AfterFeedback?.Invoke(); playing = false;
            return BuildSuccessors(true);
        }
        public byte Heat(short keywordId)
        { Alive(); return heat[keywordId >= 0 && keywordId < heat.Length ? keywordId : throw new ArgumentOutOfRangeException(nameof(keywordId))]; }
        private void Alive()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLplusKeywordSession));
            input.Validate?.Invoke();
        }
        private int Random(int bound)
        {
            var value = (input.NextRandom ?? throw Missing("actual shared RNG"))(bound);
            if (value < 0 || (bound == 0 ? value != 0 : value >= bound))
                throw new InvalidOperationException("L+ RNG returned an invalid bounded result.");
            return value;
        }
        private bool Allowed(LovePlusLplusKeywordCatalog.Keyword word) => LovePlusLplusKeywordContext.Allows(word.ChannelMask, Channel);
        private bool InMode(LovePlusLplusKeywordCatalog.Keyword word) => Mode == 0 ? (word.Flags & 1) != 0 :
            Mode == 2 && (word.Flags & 2) != 0;
        private void Reset(bool reset)
        {
            if (!reset) return;
            ChoiceRevision++;
            for (var i = 0; i < heat.Length; i++) heat[i] = (byte)Math.Min(255, heat[i]+2);
            normal.Clear(); forced.Clear(); answers.Clear(); timedAnswers.Clear();
        }
        private static NotSupportedException Missing(string owner) => new("L+ keywords require "+owner+".");
        public void Dispose() { disposed = true; playing = false; normal.Clear(); forced.Clear(); answers.Clear(); timedAnswers.Clear(); }
    }
}
