using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLplusKeywordSession
    {
        //1f7988: registration is separate from actual type0 conditions. Only
        //registered groups are queried; original900 is queried first after the
        //initial group RNG consumption, and two productive groups stop scanning.
        public bool Prepare(bool reset = true)
        {
            Alive(); if (playing) throw new InvalidOperationException("Cannot replace candidates during keyword playback.");
            Reset(reset);
            var eligible = new List<LovePlusLplusKeywordCatalog.Keyword>();
            foreach (var word in catalog.Keywords)
            {
                var active = (word.Flags & 4) != 0 && InMode(word);
                if ((word.Flags & 8) != 0) active = true;
                if (Allowed(word) && active) eligible.Add(word);
            }
            Qualify(eligible);
            if (forced.Count > 0) CurrentId = SelectForced();
            return normal.Count > 0;
        }

        private void Qualify(IReadOnlyList<LovePlusLplusKeywordCatalog.Keyword> eligible)
        {
            if (!input.ProcessPresent) return;
            selectedClock = Clock; input.CaptureProcessClock?.Invoke(selectedClock);
            var groups = new List<ushort>();
            foreach (var word in eligible)
            {
                var group = catalog.QueryGroup(word.Id);
                if (!groups.Contains(group)) groups.Add(group);
            }
            var start = Random(groups.Count); //Original consumes this even for0.
            var priority = groups.IndexOf(900);
            if (priority >= 0) start = priority;
            var productive = 0;
            for (var i = 0; i < groups.Count; i++)
            {
                var qualified = (input.Query ?? throw Missing("actual STAT type0 query"))(groups[(i+start)%groups.Count], selectedClock)
                    ?? throw Missing("actual STAT query result");
                var set = new HashSet<ushort>(qualified); var any = false;
                foreach (var word in eligible)
                {
                    if (!set.Contains(unchecked((ushort)word.Id))) continue;
                    any = true;
                    if (!Add(word)) break;
                }
                if (any && ++productive == 2) break;
            }
        }
        //1f7b5c: heat is an ID-indexed byte, not descriptor row order. The
        //RNG-weight is temporary; only selected words reset their saved heat.
        private bool Add(LovePlusLplusKeywordCatalog.Keyword word)
        {
            var value = heat[word.Id]+Random(3);
            if (value > 255) value = 255-Random(50);
            if (normal.Count >= 100) return false;
            var candidate = new Candidate(word, (byte)value);
            if ((word.Flags & 0x20) != 0)
            {
                if (forced.Count >= 80) throw Missing("safe original forced-candidate capacity");
                var item = new CandidateGroup { Kind = (word.Flags & 8) != 0 ? 4 : 3 };
                item.Items.Add(candidate); forced.Add(item); return true;
            }
            if (word.StringIndices.Count == 0)
            {
                var item = normal.FirstOrDefault(group => group.Kind == 1 &&
                    (word.Flags & 0x60) == 0 && group.Items.Count < 40);
                if (item == null)
                { item = new CandidateGroup { Kind = 1 }; normal.Add(item); }
                item.Items.Add(candidate); return true;
            }
            foreach (var index in word.StringIndices)
            {
                CandidateGroup item = null;
                foreach (var group in normal)
                {
                    var same = group.Kind == 0 && (word.Flags & 0x40) != 0 && index != -1 &&
                        group.ReadingKey == catalog.ReadingKey(index);
                    if (group.Kind == 1 && (word.Flags & 0x60) == 0) same = true;
                    if (group.Kind == 2 && (word.Flags & 0x40) != 0 && index == -1) same = true;
                    if (same && group.Items.Count < 40) { item = group; break; }
                }
                if (item == null)
                {
                    if (normal.Count >= 100) throw Missing("safe original string-group capacity");
                    var kind = (word.Flags & 0x40) == 0 ? 1 : index == -1 ? 2 : 0;
                    var decodedReading = kind == 0 ? catalog.DecodedReading(index) : null;
                    var jaCaption = kind == 0 ? catalog.JapaneseCaption(index) : null;
                    var localizedCaption = kind == 0
                        ? NormalizeLocalizedCaption(decodedReading, jaCaption, catalog.Caption(index))
                        : null;
                    item = new CandidateGroup { Kind = kind,
                        ReadingKey = kind == 0 ? catalog.ReadingKey(index) : null,
                        DecodedReading = decodedReading,
                        Caption = localizedCaption,
                        JapaneseCaption = jaCaption };
                    normal.Add(item);
                }
                item.Items.Add(candidate);
            }
            return true;
        }
        //1f836c's intentional behavior: forced kind4 returns immediately;
        //otherwise ties consume RNG and use the original first-on-zero rule.
        private short SelectForced()
        {
            if (forced.Count == 0) return -1;
            byte weight = 0; var selected = (short)-1; var equal = 0;
            foreach (var group in forced)
            {
                var first = group.Items[0];
                if (group.Kind == 4) return first.Keyword.Id;
                if (first.Weight == weight) equal++;
                if (first.Weight > weight)
                { equal = 1; selected = first.Keyword.Id; weight = first.Weight; }
            }
            if (equal == 0) return -1;
            var index = Random(equal & 0xffff);
            if (index > 0)
                foreach (var group in forced)
                    if (group.Items[0].Weight == weight)
                    {
                        if (index == 0) { selected = group.Items[0].Keyword.Id; break; }
                        index--;
                    }
            if (selected != -1) heat[selected] = 0;
            return selected;
        }
        private short SelectHighest(CandidateGroup group)
        {
            var best = group.Items[0];
            for (var i = 1; i < group.Items.Count; i++)
                if (group.Items[i].Weight > best.Weight) best = group.Items[i];
            heat[best.Keyword.Id] = 0; return best.Keyword.Id;
        }
        //Recognition adapter only. The original caption touch route is separate.
        public bool Choose(int index)
        {
            Alive(); if (RecognitionDisabled) return false;
            if (index < 0 || index >= normal.Count) throw new ArgumentOutOfRangeException(nameof(index));
            CurrentId = SelectHighest(normal[index]); return CurrentId != -1;
        }
        //1f744c's touch route is independent of the microphone-disabled bit.
        //Only a caption actually published by this candidate generation is selectable.
        public bool CanTouchChoice(int index) => !disposed && !playing && CurrentId == -1 &&
            index >= 0 && index < normal.Count && VisibleTouchCaption(normal[index].Caption);
        public bool ChooseTouch(int index)
        {
            Alive(); if (!CanTouchChoice(index)) return false;
            CurrentId = SelectHighest(normal[index]);
            normal.Clear(); answers.Clear(); ChoiceRevision++;
            return CurrentId != -1;
        }
        public bool CanRecognizeVoiceChoice(int index) => !disposed && !playing && CurrentId == -1 &&
            !RecognitionDisabled && index >= 0 && index < normal.Count &&
            normal[index].Kind == 0 && !string.IsNullOrWhiteSpace(normal[index].DecodedReading);
        public bool ChooseRecognizedVoice(int index)
        {
            Alive(); if (!CanRecognizeVoiceChoice(index)) return false;
            CurrentId = SelectHighest(normal[index]);
            normal.Clear(); answers.Clear(); ChoiceRevision++;
            return CurrentId != -1;
        }
        // code.bin 0x1f828c..0x1f832c: when speech matches the 6-entry garbage/unrecognized sink,
        // the recognizer searches normal[] for the first group with Reading == NULL (Kind == 2, string index -1).
        public bool CanRecognizeUnrecognizedVoiceChoice() => !disposed && !playing && CurrentId == -1 &&
            !RecognitionDisabled && normal.Any(group => group.Kind == 2);
        public bool ChooseUnrecognizedVoice()
        {
            Alive(); if (!CanRecognizeUnrecognizedVoiceChoice()) return false;
            var fallback = normal.FirstOrDefault(group => group.Kind == 2);
            if (fallback == null) return false;
            CurrentId = SelectHighest(fallback);
            if (CurrentId == -1) return false;
            normal.Clear(); answers.Clear(); ChoiceRevision++;
            return true;
        }
        public IReadOnlyList<LovePlus.Content.LovePlusSpeechCandidate> BuildVoiceCandidates(
            bool answerPhase,
            out string japaneseHint,
            out string chineseHint)
        {
            Alive();
            var list = new List<LovePlus.Content.LovePlusSpeechCandidate>();
            var jaHints = new List<string>();
            var zhHints = new List<string>();
            var hasHaiAffirmative = false;

            if (answerPhase)
            {
                for (var i = 0; i < answers.Count; i++)
                {
                    var row = answers[i];
                    if (row.Kind != 0 || string.IsNullOrWhiteSpace(row.DecodedReading))
                        continue;
                    if (LovePlus.Content.LovePlusBilingualSpeechMatcher.IsGarbageSinkKatakana(row.DecodedReading))
                    {
                        list.Add(new LovePlus.Content.LovePlusSpeechCandidate(i, new[] { row.DecodedReading }, null, isGarbageSink: true));
                        continue;
                    }
                    var ja = VisibleTouchCaption(row.JapaneseCaption) && row.JapaneseCaption != row.DecodedReading
                        ? new[] { row.DecodedReading, row.JapaneseCaption }
                        : new[] { row.DecodedReading };
                    var normalizedCaption = NormalizeLocalizedCaption(row.DecodedReading, row.JapaneseCaption, row.Caption);
                    var zh = BuildChineseVoicePhrases(row.DecodedReading, normalizedCaption);
                    list.Add(new LovePlus.Content.LovePlusSpeechCandidate(i, ja, zh));
                    if (row.DecodedReading == "ハイ") hasHaiAffirmative = true;
                    if (VisibleTouchCaption(row.JapaneseCaption) && jaHints.Count < 14) jaHints.Add(ja[ja.Length - 1]);
                    if (VisibleTouchCaption(normalizedCaption) && zhHints.Count < 14) zhHints.Add(normalizedCaption);
                }
            }
            else
            {
                var primaryNameReadingKey = catalog.ReadingKey(1);
                var callingAliases = input.ReadCallingNameAliases?.Invoke() ?? (null, null);
                for (var i = 0; i < normal.Count; i++)
                {
                    var row = normal[i];
                    if (row.Kind != 0 || string.IsNullOrWhiteSpace(row.DecodedReading))
                        continue;
                    if (LovePlus.Content.LovePlusBilingualSpeechMatcher.IsGarbageSinkKatakana(row.DecodedReading))
                    {
                        list.Add(new LovePlus.Content.LovePlusSpeechCandidate(i, new[] { row.DecodedReading }, null, isGarbageSink: true));
                        continue;
                    }
                    var jaList = new List<string> { row.DecodedReading };
                    if (VisibleTouchCaption(row.JapaneseCaption) && row.JapaneseCaption != row.DecodedReading)
                        jaList.Add(row.JapaneseCaption);
                    var normalizedCaption = NormalizeLocalizedCaption(row.DecodedReading, row.JapaneseCaption, row.Caption);
                    var zhList = new List<string>(BuildChineseVoicePhrases(row.DecodedReading, normalizedCaption));

                    // Enrich the primary heroine calling-name group (string index 1: マナカ / リンコ / ネネ)
                    // with the player's currently configured Lover calling name (HerName).
                    if (row.ReadingKey == primaryNameReadingKey)
                    {
                        if (callingAliases.JapaneseAliases != null)
                        {
                            foreach (var alias in callingAliases.JapaneseAliases)
                                if (!string.IsNullOrWhiteSpace(alias) && !jaList.Contains(alias))
                                    jaList.Add(alias.Trim());
                        }
                        if (callingAliases.ChineseAliases != null)
                        {
                            foreach (var alias in callingAliases.ChineseAliases)
                                if (!string.IsNullOrWhiteSpace(alias) && !zhList.Contains(alias))
                                    zhList.Add(alias.Trim());
                        }
                    }

                    var ja = jaList.ToArray();
                    var zh = zhList.ToArray();
                    list.Add(new LovePlus.Content.LovePlusSpeechCandidate(i, ja, zh));
                    if (row.DecodedReading == "ハイ") hasHaiAffirmative = true;
                    if (VisibleTouchCaption(row.JapaneseCaption) && jaHints.Count < 14) jaHints.Add(ja[ja.Length - 1]);
                    if (VisibleTouchCaption(normalizedCaption) && zhHints.Count < 14) zhHints.Add(normalizedCaption);
                }
            }

            if (hasHaiAffirmative)
            {
                foreach (var colloquial in new[] { "好", "可以", "行" })
                {
                    if (zhHints.Count < 14 && !zhHints.Contains(colloquial))
                        zhHints.Add(colloquial);
                }
            }

            if (jaHints.Count == 0)
            {
                for (var i = 0; i < list.Count && jaHints.Count < 14; i++)
                {
                    if (!list[i].IsGarbageSink && list[i].JapanesePhrases.Length > 0)
                        jaHints.Add(list[i].JapanesePhrases[0]);
                }
            }
            list.Add(new LovePlus.Content.LovePlusSpeechCandidate(-999, new[] { "ザザザ", "ガガガ", "カカカ" }, null, isGarbageSink: true));
            japaneseHint = string.Join(" ", jaHints);
            chineseHint = string.Join(" ", zhHints);
            return list;
        }

        private static string NormalizeLocalizedCaption(
            string decodedReading,
            string japaneseCaption,
            string localizedCaption)
        {
            // Localized keyword_stringu_{0,1,2}.lmb mistranslated イイエ ("いいえ", negative "No")
            // as "好啊" (confusing it with いいよ). Normalize display and voice caption to "不是".
            if (decodedReading == "イイエ" && japaneseCaption == "いいえ" && localizedCaption == "好啊")
                return "不是";
            return localizedCaption;
        }

        private static string[] BuildChineseVoicePhrases(string decodedReading, string localizedCaption)
        {
            var phrases = new List<string>(10);
            if (VisibleTouchCaption(localizedCaption))
            {
                phrases.Add(localizedCaption);
            }

            var extras = ColloquialChineseSynonyms(decodedReading);
            for (var i = 0; i < extras.Length; i++)
            {
                if (!phrases.Contains(extras[i]))
                    phrases.Add(extras[i]);
            }
            return phrases.Count == 0 ? Array.Empty<string>() : phrases.ToArray();
        }

        private static string[] ColloquialChineseSynonyms(string decodedReading)
        {
            switch (decodedReading)
            {
                case "ハイ":
                    return new[] { "好", "好的", "好啊", "好呀", "可以", "行", "嗯", "是", "是的" };
                case "ウン":
                case "ハアイ":
                    return new[] { "嗯", "好", "好的" };
                case "イイヨ":
                    return new[] { "好啊", "好的", "可以", "好" };
                case "イイエ":
                    return new[] { "不是", "不要", "不行" };
                case "ヤラナイ":
                case "シナイ":
                    return new[] { "算了", "不了", "不要", "不做", "不玩了" };
                case "ヤメル":
                case "ストップ":
                    return new[] { "算了", "放弃", "不玩了" };
                case "モウイイ":
                    return new[] { "够了", "算了", "不要了" };
                case "ダメ":
                case "ムリ":
                    return new[] { "不行", "不可以" };
                case "イヤ":
                    return new[] { "不要", "讨厌" };
                default:
                    return Array.Empty<string>();
            }
        }

        private static bool VisibleTouchCaption(string caption) => !string.IsNullOrWhiteSpace(caption) &&
            !caption.StartsWith("NULL", StringComparison.Ordinal);
        //1f8484 is the non-recognition type1 default. It is still valid when
        //the actual shared flag disables microphone recognition.
        public bool ChooseDefault()
        {
            Alive();
            var group = normal.FirstOrDefault(value => value.Kind == 1);
            CurrentId = group == null ? (short)-1 : SelectHighest(group);
            return CurrentId != -1;
        }
        public bool BuildSuccessors(bool reset = true)
        {
            Alive(); var word = catalog.Find(CurrentId); Reset(reset);
            if (word == null) return false;
            var eligible = new List<LovePlusLplusKeywordCatalog.Keyword>();
            foreach (var id in word.Links)
            {
                var child = catalog.Find(id);
                if (child != null && (child.Flags & 0x10) != 0 && InMode(child) && Allowed(child))
                    eligible.Add(child);
            }
            var excluded = word.Id == 0x295 || word.Id == 0x9f9 || word.Id == 0x9fb;
            if (KeywordMode == 0 && !excluded)
            {
                foreach (var child in catalog.Keywords)
                    if ((child.Flags & 4) != 0 && InMode(child) && (child.Flags & 8) != 0 && Allowed(child))
                        eligible.Add(child);
            }
            else if (KeywordMode == 1)
            {
                foreach (var child in catalog.Keywords)
                    switch (child.Id)
                    {
                        case 0x156: case 0x157: case 0x158: case 0x15a: case 0x15b: case 0x15c: case 0x162: case 0x163:
                            eligible.Add(child); break;
                    }
            }
            Qualify(eligible); PreviousId = CurrentId;
            CurrentId = forced.Count == 0 ? (short)-1 : SelectForced();
            return normal.Count > 0;
        }
    }
}
