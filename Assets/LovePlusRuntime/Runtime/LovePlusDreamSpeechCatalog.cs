using System;
using System.Collections.Generic;
using LovePlus.Content;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Bilingual (JA + ZH) closed-set recognition catalog for the 77-word Dream dictionary (0x008a6310).
    /// Indices 0..76 preserve exact 1:1 parity with LovePlusDreamTextLabels and original drAsrGetResult (ID+1).
    /// </summary>
    public static class LovePlusDreamSpeechCatalog
    {
        // Exact 77 Shift-JIS Katakana entries at 0x008a6310 in retail code.bin.
        private static readonly string[] OriginalKatakana =
        {
            "ボクハウサギノクニノコクミンニナルピョン", // 0
            "コクミンニナルピョン", // 1
            "ゼッタイウワキハシマセン", // 2
            "ネネサマバンザイ", // 3
            "ポンポコリーン", // 4
            "ポンポコパンチ", // 5
            "ポンポコキック", // 6
            "アイラブユー", // 7
            "アイニードユー", // 8
            "アイウォントユー", // 9
            "アイシテル", // 10
            "イェー", // 11
            "ハイ", // 12
            "イイエ", // 13
            "エフ", // 14
            "エフー", // 15
            "オー", // 16
            "アール", // 17
            "イー", // 18
            "イィ", // 19
            "イィー", // 20
            "ブイ", // 21
            "ブイー", // 22
            "ブィ", // 23
            "ブィー", // 24
            "ダイジョウブデス", // 25
            "ダイジョウブ", // 26
            "ネネサマバンザーイ", // 27
            "ポンポコポーン", // 28
            "シュミ", // 29
            "シュミハ", // 30
            "ゴシュミ", // 31
            "ゴシュミハ", // 32
            "スキナモノ", // 33
            "スキナモノハ", // 34
            "オスキナモノ", // 35
            "オスキナモノハ", // 36
            "リョーリ", // 37
            "リョーリハ", // 38
            "トクイナリョーリ", // 39
            "トクイナオリョーリハ", // 40
            "リョウリ", // 41
            "リョウリハ", // 42
            "トクイナリョウリ", // 43
            "トクイナオリョウリハ", // 44
            "リョオリ", // 45
            "リョオリハ", // 46
            "トクイナリョオリ", // 47
            "トクイナオリョオリハ", // 48
            "ウッキー", // 49
            "ウッキイ", // 50
            "ウッキイー", // 51
            "ウッキィ", // 52
            "ウッキィー", // 53
            "ワン", // 54
            "ワンワン", // 55
            "ワー", // 56
            "ワーワー", // 57
            "ホーホケキョ", // 58
            "コケッコー", // 59
            "ピョンピョーン", // 60
            "ニャーニャー", // 61
            "ポンポコリーン", // 62
            "ポンポコパーンチ", // 63
            "ポンポコキーック", // 64
            "ガガガガガ", // 65 (garbage sink)
            "ガガガガ", // 66 (garbage sink)
            "ガガガ", // 67 (garbage sink)
            "ガガ", // 68 (garbage sink)
            "ガ", // 69 (garbage sink)
            "ザザザザザ", // 70 (garbage sink)
            "ザザザザ", // 71 (garbage sink)
            "ザザザ", // 72 (garbage sink)
            "ザザ", // 73 (garbage sink)
            "ザ", // 74 (garbage sink)
            "パタン", // 75
            "バタン", // 76
        };

        public static int Count => OriginalKatakana.Length;

        public static string GetOriginalKatakana(int dictionaryIndex)
        {
            if (dictionaryIndex < 0 || dictionaryIndex >= OriginalKatakana.Length)
                throw new ArgumentOutOfRangeException(nameof(dictionaryIndex));
            return OriginalKatakana[dictionaryIndex];
        }

        public static bool IsGarbageSinkIndex(int dictionaryIndex) =>
            dictionaryIndex >= 65 && dictionaryIndex <= 74;

        public static string StripParentheticalAnnotation(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
                return string.Empty;
            var openFull = label.IndexOf('（');
            if (openFull > 0)
                label = label.Substring(0, openFull);
            var openAscii = label.IndexOf('(');
            if (openAscii > 0)
                label = label.Substring(0, openAscii);
            return label.Replace("——", "").Trim();
        }

        public static IReadOnlyList<LovePlusSpeechCandidate> BuildPromptCandidates(LovePlusDreamTextPrompt prompt)
        {
            var list = new List<LovePlusSpeechCandidate>(32);
            var included = new HashSet<int>();

            if (prompt?.Replies != null)
            {
                for (var i = 0; i < prompt.Replies.Count; i++)
                {
                    var idx = prompt.Replies[i].DictionaryIndex;
                    if (idx >= 0 && idx < OriginalKatakana.Length && included.Add(idx))
                    {
                        list.Add(CreateCandidate(idx));
                    }
                }
            }

            if (prompt != null && prompt.WrongIndex >= 0 && prompt.WrongIndex < OriginalKatakana.Length &&
                included.Add(prompt.WrongIndex))
            {
                list.Add(CreateCandidate(prompt.WrongIndex));
            }

            // Always include the original 10 garbage sink entries (65..74) to absorb coughs/noise.
            for (var sink = 65; sink <= 74; sink++)
            {
                if (included.Add(sink))
                    list.Add(CreateCandidate(sink));
            }

            return list;
        }

        public static bool TryMatchPrompt(
            LovePlusBilingualTranscript transcript,
            LovePlusDreamTextPrompt prompt,
            out int dictionaryIndex)
        {
            dictionaryIndex = -1;
            if (prompt == null || prompt.Kind != LovePlusDreamTextInputKind.Speech)
                return false;

            var candidates = BuildPromptCandidates(prompt);
            if (!LovePlusBilingualSpeechMatcher.TryMatchBilingual(transcript, candidates, out var match, minScore: 0.66f))
                return false;

            if (IsGarbageSinkIndex(match.CandidateId))
                return false;

            dictionaryIndex = match.CandidateId;
            return true;
        }

        public static void BuildPromptHints(LovePlusDreamTextPrompt prompt, out string japaneseHint, out string chineseHint)
        {
            japaneseHint = string.Empty;
            chineseHint = string.Empty;
            if (prompt?.Replies == null || prompt.Replies.Count == 0)
                return;

            var jaParts = new List<string>(prompt.Replies.Count);
            var zhParts = new List<string>(prompt.Replies.Count);
            for (var i = 0; i < prompt.Replies.Count; i++)
            {
                var idx = prompt.Replies[i].DictionaryIndex;
                if (idx < 0 || idx >= OriginalKatakana.Length || IsGarbageSinkIndex(idx))
                    continue;
                jaParts.Add(OriginalKatakana[idx]);
                var cleanZh = StripParentheticalAnnotation(LovePlusDreamTextLabels.GetLabel(idx));
                if (!string.IsNullOrEmpty(cleanZh) && !zhParts.Contains(cleanZh))
                    zhParts.Add(cleanZh);
            }
            japaneseHint = string.Join(" ", jaParts);
            chineseHint = string.Join(" ", zhParts);
        }

        private static LovePlusSpeechCandidate CreateCandidate(int index)
        {
            var sink = IsGarbageSinkIndex(index);
            var jaList = new List<string> { OriginalKatakana[index] };
            var zhList = new List<string>();

            if (!sink)
            {
                var cleanZh = StripParentheticalAnnotation(LovePlusDreamTextLabels.GetLabel(index));
                if (!string.IsNullOrEmpty(cleanZh))
                    zhList.Add(cleanZh);

                // Add natural spoken variants for multi-clause or English-letter dream lines
                switch (index)
                {
                    case 0:
                        zhList.Add("我要成为兔子国的国民");
                        jaList.Add("僕はうさぎの国の国民になるぴょん");
                        break;
                    case 1:
                        zhList.Add("我要成为国民");
                        break;
                    case 2:
                        zhList.Add("绝对不出轨");
                        zhList.Add("我绝对不出轨");
                        zhList.Add("绝对不会花心");
                        jaList.Add("絶対浮気はしません");
                        break;
                    case 3:
                    case 27:
                        zhList.Add("宁宁万岁");
                        jaList.Add("寧々様万歳");
                        break;
                    case 7:
                        jaList.Add("I love you");
                        break;
                    case 8:
                        jaList.Add("I need you");
                        break;
                    case 9:
                        jaList.Add("I want you");
                        break;
                    case 12:
                        zhList.Add("是");
                        zhList.Add("好");
                        zhList.Add("好的");
                        break;
                    case 13:
                        zhList.Add("不");
                        zhList.Add("不要");
                        break;
                    case 25:
                    case 26:
                        zhList.Add("没事");
                        zhList.Add("不要紧");
                        break;
                }
            }

            return new LovePlusSpeechCandidate(index, jaList.ToArray(), zhList.ToArray(), sink);
        }
    }
}
