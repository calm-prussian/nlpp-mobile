using System;
using System.Collections.Generic;
using System.Text;
using LovePlus.Content;

namespace LovePlus.Scenario
{
    // Bilingual (JA + ZH) closed-set lookup for the original 44-word photography table (0x008a72e8).
    // Indices 0..28 are active speech commands; indices 29..43 are original garbage sinks.
    public static class LovePlusPhotographyTextInput
    {
        private static readonly string[] Words =
        {
            "タカネ", "マナカ", "コバヤカワ", "リンコ", "アネガサキ", "ネネ",
            "チーズ", "ハイチーズ", "トルヨ", "コッチ",
            "スキ", "ダイスキ", "アイシテル", "アイラブユー",
            "ワ",
            "ハイポーズ", "ポーズ", "ピース",
            "ソノママ", "ストップ", "マッテ", "トマッテ",
            "リラックス", "ヤスンデ", "アワテナイデ",
            "イイヨ", "スゴクイイヨ", "ソノチョウシ", "テンションアゲテ",
            "ザ", "ザザ", "ザザザ", "ザザザザ", "ザザザザザ",
            "ガ", "ガガ", "ガガガ", "ガガガガ", "ガガガガガ",
            "カ", "カカ", "カカカ", "カカカカ", "カカカカカ"
        };

        private static readonly string[][] ChineseAliases =
        {
            new[] { "高岭" },                                 // 0: タカネ
            new[] { "爱花" },                                 // 1: マナカ
            new[] { "小早川" },                               // 2: コバヤカワ
            new[] { "凛子" },                                 // 3: リンコ
            new[] { "姐崎" },                                 // 4: アネガサキ
            new[] { "宁宁" },                                 // 5: ネネ
            new[] { "茄子" },                                 // 6: チーズ
            new[] { "来笑一个", "一二茄子", "笑一个" },       // 7: ハイチーズ
            new[] { "要拍了", "拍照啦", "要拍咯", "拍啦" },   // 8: トルヨ
            new[] { "看这边", "这边", "看这里" },             // 9: コッチ
            new[] { "喜欢你", "喜欢" },                       // 10: スキ
            new[] { "最喜欢你", "最喜欢", "好喜欢你" },       // 11: ダイスキ
            new[] { "我爱你", "爱你" },                       // 12: アイシテル
            new[] { "iloveyou" },                             // 13: アイラブユー
            new[] { "哇", "吓" },                             // 14: ワ
            new[] { "来摆个姿势" },                           // 15: ハイポーズ
            new[] { "摆个姿势", "摆姿势" },                   // 16: ポーズ
            new[] { "比个耶", "剪刀手", "耶" },               // 17: ピース
            new[] { "保持不动", "就这样", "保持这个姿势" },   // 18: ソノママ
            new[] { "停", "停下", "别动" },                   // 19: ストップ
            new[] { "等一下", "等等" },                       // 20: マッテ
            new[] { "停一下", "站住别动" },                   // 21: トマッテ
            new[] { "放轻松", "放松" },                       // 22: リラックス
            new[] { "休息一下", "歇一会儿" },                 // 23: ヤスンデ
            new[] { "别慌", "不用紧张", "慢慢来" },           // 24: アワテナイデ
            new[] { "很好", "真不错", "挺好的" },             // 25: イイヨ
            new[] { "太棒了", "超级棒", "非常好看" },         // 26: スゴクイイヨ
            new[] { "保持状态", "就是这种感觉" },             // 27: ソノチョウシ
            new[] { "打起精神", "开心一点", "嗨起来" },       // 28: テンションアゲテ
        };

        private static IReadOnlyList<LovePlusSpeechCandidate> cachedCandidates;

        public static IReadOnlyList<LovePlusSpeechCandidate> Candidates =>
            cachedCandidates ?? (cachedCandidates = BuildCandidates());

        public const string DefaultJapanesePrompt =
            "高嶺 愛花 小早川 凛子 姉ヶ崎 寧々 はいチーズ 撮るよ こっち 大好き 愛してる ポーズ ピース そのまま リラックス いいよ";

        public const string DefaultChinesePrompt =
            "高岭 爱花 小早川 凛子 姐崎 宁宁 茄子 拍照啦 看这边 喜欢你 最喜欢 我爱你 摆个姿势 比个耶 别动 放轻松 很好 太棒了";

        public static bool IsActiveCommandIndex(int recognitionId) =>
            recognitionId >= 0 && recognitionId < 29;

        public static bool TryRecognize(string text, out int recognitionId)
        {
            recognitionId = -1;
            if (string.IsNullOrWhiteSpace(text)) return false;

            var normalized = new StringBuilder();
            foreach (var character in text.Normalize(NormalizationForm.FormKC).Trim())
            {
                if (char.IsWhiteSpace(character)) continue;
                normalized.Append(character >= '\u3041' && character <= '\u3096'
                    ? (char)(character + 0x60) : character);
            }

            var word = normalized.ToString();
            for (var i = 0; i < Words.Length; i++)
            {
                if (string.Equals(word, Words[i], StringComparison.Ordinal))
                {
                    recognitionId = i;
                    return true;
                }
            }

            if (LovePlusBilingualSpeechMatcher.TryMatchText(text, Candidates, out var match, minScore: 0.72f) &&
                IsActiveCommandIndex(match.CandidateId))
            {
                recognitionId = match.CandidateId;
                return true;
            }

            return false;
        }

        public static bool TryMatchTranscript(LovePlusBilingualTranscript transcript, out int recognitionId)
        {
            recognitionId = -1;
            if (!LovePlusBilingualSpeechMatcher.TryMatchBilingual(transcript, Candidates, out var match, minScore: 0.68f))
                return false;
            if (!IsActiveCommandIndex(match.CandidateId))
                return false;
            recognitionId = match.CandidateId;
            return true;
        }

        public static string OriginalWord(int recognitionId)
        {
            if (recognitionId < 0 || recognitionId >= Words.Length)
                throw new ArgumentOutOfRangeException(nameof(recognitionId));
            return Words[recognitionId];
        }

        private static IReadOnlyList<LovePlusSpeechCandidate> BuildCandidates()
        {
            var list = new List<LovePlusSpeechCandidate>(Words.Length);
            for (var i = 0; i < Words.Length; i++)
            {
                var isSink = i >= 29;
                var ja = i == 13 ? new[] { Words[i], "I love you" } : new[] { Words[i] };
                var zh = i < ChineseAliases.Length ? ChineseAliases[i] : Array.Empty<string>();
                list.Add(new LovePlusSpeechCandidate(i, ja, zh, isSink));
            }
            return list;
        }
    }
}
