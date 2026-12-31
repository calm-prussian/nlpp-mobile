using System;
using System.Collections.Generic;
using System.Text;

namespace LovePlus.Content
{
    public sealed class LovePlusSpeechCandidate
    {
        public int Id { get; }
        public bool IsGarbageSink { get; }
        public string[] JapanesePhrases { get; }
        public string[] ChinesePhrases { get; }

        internal LovePlusBilingualSpeechMatcher.CachedJapanesePhrase[] CachedJapanese;
        internal LovePlusBilingualSpeechMatcher.CachedChinesePhrase[] CachedChinese;

        public LovePlusSpeechCandidate(
            int id,
            string[] japanesePhrases,
            string[] chinesePhrases = null,
            bool isGarbageSink = false)
        {
            Id = id;
            JapanesePhrases = japanesePhrases ?? Array.Empty<string>();
            ChinesePhrases = chinesePhrases ?? Array.Empty<string>();
            IsGarbageSink = isGarbageSink;
        }
    }

    public readonly struct LovePlusSpeechMatchResult
    {
        public readonly int CandidateId;
        public readonly float Score;
        public readonly string MatchedLanguage;
        public readonly string MatchedPhrase;
        public readonly string TranscriptUsed;

        public LovePlusSpeechMatchResult(
            int candidateId,
            float score,
            string matchedLanguage,
            string matchedPhrase,
            string transcriptUsed)
        {
            CandidateId = candidateId;
            Score = score;
            MatchedLanguage = matchedLanguage ?? string.Empty;
            MatchedPhrase = matchedPhrase ?? string.Empty;
            TranscriptUsed = transcriptUsed ?? string.Empty;
        }
    }

    /// <summary>
    /// Closed-set bilingual (Chinese + Japanese) speech command matcher with:
    /// - IL2CPP-safe Shift-JIS Kana/ASCII reading decoder (zero codepage 932 runtime dependency)
    /// - Whisper silence hallucination & 3DS garbage-sink rejection
    /// - Japanese Kanji/Hiragana/Katakana -> mora phoneme similarity
    /// - Chinese Traditional->Simplified + Mandarin fuzzy-Pinyin similarity
    /// </summary>
    public static class LovePlusBilingualSpeechMatcher
    {
        internal readonly struct Mora
        {
            public readonly char Consonant;
            public readonly char Vowel;

            public Mora(char consonant, char vowel)
            {
                Consonant = consonant;
                Vowel = vowel;
            }
        }

        internal readonly struct CachedJapanesePhrase
        {
            public readonly string RawPhrase;
            public readonly string Katakana;
            public readonly List<Mora> Morae;

            public CachedJapanesePhrase(string rawPhrase, string katakana, List<Mora> morae)
            {
                RawPhrase = rawPhrase;
                Katakana = katakana;
                Morae = morae;
            }
        }

        internal readonly struct CachedChinesePhrase
        {
            public readonly string RawPhrase;
            public readonly string Simplified;
            public readonly List<string> FuzzyPinyin;

            public CachedChinesePhrase(string rawPhrase, string simplified, List<string> fuzzyPinyin)
            {
                RawPhrase = rawPhrase;
                Simplified = simplified;
                FuzzyPinyin = fuzzyPinyin;
            }
        }

        private static CachedJapanesePhrase[] GetOrBuildJapaneseCache(LovePlusSpeechCandidate cand)
        {
            var cached = cand.CachedJapanese;
            if (cached != null)
                return cached;

            var phrases = cand.JapanesePhrases;
            if (phrases == null || phrases.Length == 0)
            {
                cand.CachedJapanese = Array.Empty<CachedJapanesePhrase>();
                return cand.CachedJapanese;
            }

            var list = new List<CachedJapanesePhrase>(phrases.Length);
            for (var p = 0; p < phrases.Length; p++)
            {
                var phrase = phrases[p];
                if (string.IsNullOrWhiteSpace(phrase))
                    continue;
                var katakana = NormalizeJapaneseKatakana(phrase);
                var morae = ToMorae(katakana);
                if (morae.Count == 0)
                    continue;
                list.Add(new CachedJapanesePhrase(phrase, katakana, morae));
            }
            cached = list.Count == 0 ? Array.Empty<CachedJapanesePhrase>() : list.ToArray();
            cand.CachedJapanese = cached;
            return cached;
        }

        private static CachedChinesePhrase[] GetOrBuildChineseCache(LovePlusSpeechCandidate cand)
        {
            var cached = cand.CachedChinese;
            if (cached != null)
                return cached;

            var phrases = cand.ChinesePhrases;
            if (phrases == null || phrases.Length == 0)
            {
                cand.CachedChinese = Array.Empty<CachedChinesePhrase>();
                return cand.CachedChinese;
            }

            var list = new List<CachedChinesePhrase>(phrases.Length);
            for (var p = 0; p < phrases.Length; p++)
            {
                var phrase = phrases[p];
                if (string.IsNullOrWhiteSpace(phrase))
                    continue;
                var simp = NormalizeChineseSimplified(phrase);
                var py = ToFuzzyPinyinList(simp);
                if (simp.Length == 0 && py.Count == 0)
                    continue;
                list.Add(new CachedChinesePhrase(phrase, simp, py));
            }
            cached = list.Count == 0 ? Array.Empty<CachedChinesePhrase>() : list.ToArray();
            cand.CachedChinese = cached;
            return cached;
        }

        private static readonly string[] HallucinationSubstrings =
        {
            "ご視聴ありがとうございました",
            "チャンネル登録",
            "高評価",
            "字幕",
            "谢谢观看",
            "感谢观看",
            "感谢收看",
            "请订阅",
            "点赞订阅",
            "字幕由",
            "amara.org",
            "subtitles by",
            "thank you for watching",
        };

        // Ordered longest-first so compound Kanji phrases expand before single characters.
        private static readonly (string Kanji, string Katakana)[] CommonJapaneseKanji =
        {
            ("小早川", "コバヤカワ"),
            ("姉ヶ崎", "アネガサキ"),
            ("姉ケ崎", "アネガサキ"),
            ("姉崎", "アネガサキ"),
            ("高嶺", "タカネ"),
            ("高岭", "タカネ"),
            ("愛花", "マナカ"),
            ("凛子", "リンコ"),
            ("凜子", "リンコ"),
            ("寧々", "ネネ"),
            ("寧寧", "ネネ"),
            ("愛している", "アイシテル"),
            ("愛してる", "アイシテル"),
            ("大好き", "ダイスキ"),
            ("好きだよ", "スキダヨ"),
            ("好き", "スキ"),
            ("一番", "イチバン"),
            ("ごめんなさい", "ゴメンナサイ"),
            ("許してください", "ユルシテクダサイ"),
            ("許して", "ユルシテ"),
            ("絶対", "ゼッタイ"),
            ("浮気", "ウワキ"),
            ("結婚", "ケッコン"),
            ("慌てないで", "アワテナイデ"),
            ("止まって", "トマッテ"),
            ("待って", "マッテ"),
            ("休んで", "ヤスンデ"),
            ("撮るよ", "トルヨ"),
            ("撮る", "トル"),
            ("写真", "シャシン"),
            ("そのまま", "ソノママ"),
            ("その調子", "ソノチョウシ"),
            ("調子", "チョウシ"),
            ("すごくいいよ", "スゴクイイヨ"),
            ("いいよ", "イイヨ"),
            ("こっち", "コッチ"),
            ("おはよう", "オハヨウ"),
            ("こんにちは", "コンニチワ"),
            ("こんばんは", "コンバンワ"),
            ("おやすみ", "オヤスミ"),
            ("ただいま", "タダイマ"),
            ("おかえり", "オカエリ"),
            ("ありがとう", "アリガトウ"),
            ("可愛い", "カワイイ"),
            ("綺麗", "キレイ"),
            ("素敵", "ステキ"),
            ("先生", "センセイ"),
            ("先輩", "センパイ"),
            ("彼女", "カノジョ"),
            ("彼氏", "カレシ"),
            ("元気", "ゲンキ"),
            ("天気", "テンキ"),
            ("勉強", "ベンキョウ"),
            ("学校", "ガッコウ"),
            ("一緒", "イッショ"),
            ("今日", "キョウ"),
            ("明日", "アシタ"),
            ("昨日", "キノウ"),
            ("今度", "コンド"),
            ("約束", "ヤクソク"),
            ("映画", "エイガ"),
            ("音楽", "オンガク"),
            ("料理", "リョウリ"),
            ("散歩", "サンポ"),
            ("買い物", "カイモノ"),
            ("旅行", "リョコウ"),
            ("海", "ウミ"),
            ("山", "ヤマ"),
            ("夏", "ナツ"),
            ("冬", "フユ"),
            ("春", "ハル"),
            ("秋", "アキ"),
            ("夢", "ユメ"),
            ("嘘", "ウソ"),
            ("本当", "ホントウ"),
            ("大丈夫", "ダイジョウブ"),
            ("お疲れ", "オツカレ"),
            ("頑張", "ガンバ"),
            ("気持ち", "キモチ"),
            ("嬉しい", "ウレシイ"),
            ("楽しい", "タノシイ"),
            ("寂しい", "サビシイ"),
            ("恥ずかしい", "ハズカシイ"),
            ("眠い", "ネムイ"),
            ("暑い", "アツイ"),
            ("寒い", "サムイ"),
            ("美味しい", "オイシイ"),
            ("君", "キミ"),
            ("俺", "オレ"),
            ("僕", "ボク"),
            ("私", "ワタシ"),
        };

        /// <summary>
        /// Decodes a Base64-encoded Shift-JIS reading string (as stored in LovePlusLplusKeywordCatalog)
        /// without relying on System.Text.Encoding.GetEncoding(932) under mobile IL2CPP stripping.
        /// </summary>
        public static string DecodeBase64ShiftJisReading(string base64)
        {
            if (string.IsNullOrEmpty(base64))
                return string.Empty;
            byte[] raw;
            try
            {
                raw = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                return string.Empty;
            }
            return DecodeShiftJisReading(raw, 0, raw.Length);
        }

        public static string DecodeShiftJisReading(byte[] data, int offset, int count)
        {
            if (data == null || count <= 0 || offset < 0 || offset >= data.Length)
                return string.Empty;

            var end = Math.Min(data.Length, offset + count);
            var sb = new StringBuilder(count);
            var i = offset;
            while (i < end)
            {
                var b0 = data[i++];
                if (b0 == 0)
                    break;

                if (b0 <= 0x7E)
                {
                    sb.Append((char)b0);
                    continue;
                }

                // Half-width Katakana 0xA1..0xDF -> U+FF61..U+FF9F
                if (b0 >= 0xA1 && b0 <= 0xDF)
                {
                    sb.Append((char)(0xFF61 + (b0 - 0xA1)));
                    continue;
                }

                if (i >= end)
                    break;
                var b1 = data[i++];

                // 0x83 0x40..0x96 (skipping 0x7F): Full-width Katakana U+30A1..U+30F6
                if (b0 == 0x83 && b1 >= 0x40 && b1 <= 0x96 && b1 != 0x7F)
                {
                    var idx = b1 < 0x7F ? (b1 - 0x40) : (b1 - 0x41);
                    sb.Append((char)(0x30A1 + idx));
                    continue;
                }

                // 0x82 0x9F..0xF1: Full-width Hiragana U+3041..U+3093
                if (b0 == 0x82)
                {
                    if (b1 >= 0x9F && b1 <= 0xF1)
                    {
                        sb.Append((char)(0x3041 + (b1 - 0x9F)));
                        continue;
                    }
                    if (b1 >= 0x4F && b1 <= 0x58)
                    {
                        sb.Append((char)('0' + (b1 - 0x4F)));
                        continue;
                    }
                    if (b1 >= 0x60 && b1 <= 0x79)
                    {
                        sb.Append((char)('A' + (b1 - 0x60)));
                        continue;
                    }
                    if (b1 >= 0x81 && b1 <= 0x9A)
                    {
                        sb.Append((char)('a' + (b1 - 0x81)));
                        continue;
                    }
                }

                // 0x81: Japanese punctuation & prolonged sound mark
                if (b0 == 0x81)
                {
                    switch (b1)
                    {
                        case 0x40: sb.Append(' '); break;
                        case 0x41: sb.Append('、'); break;
                        case 0x42: sb.Append('。'); break;
                        case 0x45: sb.Append('・'); break;
                        case 0x48: sb.Append('？'); break;
                        case 0x49: sb.Append('！'); break;
                        case 0x5B: sb.Append('ー'); break;
                        case 0x60: sb.Append('〜'); break;
                    }
                }
            }
            return sb.ToString();
        }

        public static bool IsGarbageSinkKatakana(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase))
                return true;
            var hasDot = phrase.IndexOf('.') >= 0;
            var allNoise = true;
            var kanaCount = 0;
            foreach (var c in phrase)
            {
                if (c == '.' || c == '・' || c == 'ー' || char.IsWhiteSpace(c))
                    continue;
                kanaCount++;
                if (c != 'ザ' && c != 'ガ' && c != 'カ')
                    allNoise = false;
            }
            return kanaCount == 0 || (allNoise && (hasDot || kanaCount >= 3));
        }

        public static bool IsLikelyHallucinationOrNoise(string text, float noSpeechProb = 0f)
        {
            if (noSpeechProb >= 0.90f || string.IsNullOrWhiteSpace(text))
                return true;

            var trimmed = text.Trim();
            var lower = trimmed.ToLowerInvariant();
            for (var i = 0; i < HallucinationSubstrings.Length; i++)
            {
                if (lower.Contains(HallucinationSubstrings[i]))
                    return true;
            }

            // Strip punctuation/brackets (e.g. "(拍手)", "[音楽]", "♪")
            if ((trimmed.StartsWith("(") && trimmed.EndsWith(")")) ||
                (trimmed.StartsWith("（") && trimmed.EndsWith("）")) ||
                (trimmed.StartsWith("[") && trimmed.EndsWith("]")) ||
                (trimmed.StartsWith("【") && trimmed.EndsWith("】")) ||
                trimmed.IndexOf('♪') >= 0)
            {
                return true;
            }

            var letters = new List<char>(trimmed.Length);
            for (var i = 0; i < trimmed.Length; i++)
            {
                var c = trimmed[i];
                if (char.IsLetterOrDigit(c) || (c >= 0x3040 && c <= 0x30FF) || (c >= 0x4E00 && c <= 0x9FFF))
                    letters.Add(c);
            }

            if (letters.Count == 0)
                return true;

            // Detect >= 4 consecutive identical characters (e.g. "丸丸丸丸", "咪咪咪咪咪")
            var run = 1;
            var unique = new HashSet<char> { letters[0] };
            for (var i = 1; i < letters.Count; i++)
            {
                unique.Add(letters[i]);
                if (letters[i] == letters[i - 1])
                {
                    run++;
                    if (run >= 4)
                        return true;
                }
                else
                {
                    run = 1;
                }
            }

            if (letters.Count >= 6 && unique.Count <= 2)
                return true;

            return IsGarbageSinkKatakana(trimmed);
        }

        public static bool TryMatchBilingual(
            LovePlusBilingualTranscript transcript,
            IReadOnlyList<LovePlusSpeechCandidate> candidates,
            out LovePlusSpeechMatchResult bestMatch,
            float minScore = 0.68f)
        {
            bestMatch = default;
            if (candidates == null || candidates.Count == 0)
                return false;

            var jaValid = !IsLikelyHallucinationOrNoise(transcript.JapaneseText, transcript.JapaneseNoSpeech);
            var zhValid = !IsLikelyHallucinationOrNoise(transcript.ChineseText, transcript.ChineseNoSpeech);
            if (!jaValid && !zhValid)
                return false;

            var bestScore = -1f;
            var bestSinkScore = -1f;
            LovePlusSpeechMatchResult winning = default;

            if (zhValid)
            {
                EvaluateLanguageHypothesis(
                    transcript.ChineseText,
                    "zh",
                    transcript.ChineseConfidence,
                    candidates,
                    ref bestScore,
                    ref bestSinkScore,
                    ref winning);

                // Cross-check: sometimes Whisper zh outputs English or homophones or Japanese names in Kanji
                EvaluateLanguageHypothesis(
                    transcript.ChineseText,
                    "ja",
                    transcript.ChineseConfidence * 0.95f,
                    candidates,
                    ref bestScore,
                    ref bestSinkScore,
                    ref winning);
            }

            // When Whisper cleanly recognizes spoken Chinese (high zh confidence, low no_speech,
            // and clearly stronger than forced-ja), do not let a lower-confidence forced-Japanese
            // prompt hallucination (such as L+ Janken negative 'もういい'/'シナイ') trigger an
            // option when the spoken Chinese word matched none of the active candidates.
            var chineseDominant = zhValid &&
                                  transcript.ChineseConfidence >= 0.68f &&
                                  transcript.ChineseNoSpeech < 0.35f &&
                                  transcript.ChineseConfidence >= transcript.JapaneseConfidence + 0.12f;
            var allowForcedJa = !chineseDominant || bestScore >= minScore;

            if (jaValid && allowForcedJa)
            {
                EvaluateLanguageHypothesis(
                    transcript.JapaneseText,
                    "ja",
                    transcript.JapaneseConfidence,
                    candidates,
                    ref bestScore,
                    ref bestSinkScore,
                    ref winning);

                // Cross-check: Whisper ja may emit Kanji that directly matches Chinese/Kanji candidate phrases
                EvaluateLanguageHypothesis(
                    transcript.JapaneseText,
                    "zh",
                    transcript.JapaneseConfidence * 0.95f,
                    candidates,
                    ref bestScore,
                    ref bestSinkScore,
                    ref winning);
            }

            if (bestScore < minScore || bestSinkScore >= bestScore + 0.03f)
                return false;

            bestMatch = winning;
            return true;
        }

        public static bool TryMatchText(
            string inputText,
            IReadOnlyList<LovePlusSpeechCandidate> candidates,
            out LovePlusSpeechMatchResult bestMatch,
            float minScore = 0.72f)
        {
            bestMatch = default;
            if (string.IsNullOrWhiteSpace(inputText) || candidates == null || candidates.Count == 0)
                return false;

            var synthetic = new LovePlusBilingualTranscript(
                inputText, 1f, 0f,
                inputText, 1f, 0f,
                0.0, 0);
            return TryMatchBilingual(synthetic, candidates, out bestMatch, minScore);
        }

        private static void EvaluateLanguageHypothesis(
            string rawHypothesis,
            string mode,
            float asrConfidence,
            IReadOnlyList<LovePlusSpeechCandidate> candidates,
            ref float bestScore,
            ref float bestSinkScore,
            ref LovePlusSpeechMatchResult winning)
        {
            // Small confidence nudge (+0..0.04) so higher-probability Whisper decodes break ties cleanly.
            var confBonus = Math.Min(0.04f, Math.Max(0f, asrConfidence) * 0.04f);

            if (mode == "ja")
            {
                var hypKatakana = NormalizeJapaneseKatakana(rawHypothesis);
                var hypMorae = ToMorae(hypKatakana);
                if (hypMorae.Count == 0)
                    return;

                for (var i = 0; i < candidates.Count; i++)
                {
                    var cand = candidates[i];
                    var cachedPhrases = GetOrBuildJapaneseCache(cand);
                    for (var p = 0; p < cachedPhrases.Length; p++)
                    {
                        var entry = cachedPhrases[p];
                        var sim = ScoreJapaneseSimilarity(hypKatakana, hypMorae, entry.Katakana, entry.Morae);
                        if (sim <= 0f)
                            continue;
                        var total = Math.Min(1f, sim + (sim >= 0.65f ? confBonus : 0f));

                        if (cand.IsGarbageSink)
                        {
                            if (total > bestSinkScore)
                                bestSinkScore = total;
                        }
                        else if (total > bestScore)
                        {
                            bestScore = total;
                            winning = new LovePlusSpeechMatchResult(cand.Id, total, "ja", entry.RawPhrase, rawHypothesis);
                        }
                    }
                }
            }
            else
            {
                var hypSimp = NormalizeChineseSimplified(rawHypothesis);
                var hypPy = ToFuzzyPinyinList(hypSimp);
                if (hypSimp.Length == 0 && hypPy.Count == 0)
                    return;

                for (var i = 0; i < candidates.Count; i++)
                {
                    var cand = candidates[i];
                    if (cand.IsGarbageSink)
                        continue;

                    var cachedPhrases = GetOrBuildChineseCache(cand);
                    for (var p = 0; p < cachedPhrases.Length; p++)
                    {
                        var entry = cachedPhrases[p];
                        var sim = ScoreChineseSimilarity(hypSimp, hypPy, entry.Simplified, entry.FuzzyPinyin);
                        if (sim <= 0f)
                            continue;
                        var total = Math.Min(1f, sim + (sim >= 0.65f ? confBonus : 0f));
                        if (total > bestScore)
                        {
                            bestScore = total;
                            winning = new LovePlusSpeechMatchResult(cand.Id, total, "zh", entry.RawPhrase, rawHypothesis);
                        }
                    }
                }
            }
        }

        public static string NormalizeJapaneseKatakana(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var working = text.Trim();
            for (var i = 0; i < CommonJapaneseKanji.Length; i++)
            {
                var pair = CommonJapaneseKanji[i];
                if (working.IndexOf(pair.Kanji, StringComparison.Ordinal) >= 0)
                    working = working.Replace(pair.Kanji, pair.Katakana);
            }

            // Common English loanword fallback for "I love you" / "Stop" / "Peace" / "Pose" / "Cheese"
            var lowerAscii = working.ToLowerInvariant();
            if (lowerAscii.Contains("i love you")) working = working + "アイラブユー";
            if (lowerAscii.Contains("cheese")) working = working + "チーズ";
            if (lowerAscii.Contains("peace")) working = working + "ピース";
            if (lowerAscii.Contains("pose")) working = working + "ポーズ";
            if (lowerAscii.Contains("stop")) working = working + "ストップ";
            if (lowerAscii.Contains("relax")) working = working + "リラックス";

            var sb = new StringBuilder(working.Length);
            for (var i = 0; i < working.Length; i++)
            {
                var c = working[i];
                // Hiragana U+3041..U+3096 -> Katakana U+30A1..U+30F6
                if (c >= 0x3041 && c <= 0x3096)
                {
                    sb.Append((char)(c + 0x60));
                }
                else if (c >= 0x30A1 && c <= 0x30FA)
                {
                    sb.Append(c);
                }
                else if (c == 'ー' || c == 'ｰ')
                {
                    sb.Append('ー');
                }
                else if (c >= 0xFF66 && c <= 0xFF9F)
                {
                    var mapped = MapHalfWidthKatakana(c);
                    if (mapped != '\0')
                        sb.Append(mapped);
                }
                else if (c >= 0x4E00 && c <= 0x9FFF)
                {
                    // Retain unmapped Kanji so identical Kanji in L+ captions still match 1:1
                    sb.Append(LovePlusChinesePhoneticData.ToSimplified(c));
                }
            }
            return sb.ToString();
        }

        private static char MapHalfWidthKatakana(char c)
        {
            const string table = "ヲァィゥェォャュョッーアイウエオカキクケコサシスセソタチツテトナニヌネノハヒフヘホマミムメモヤユヨラリルレロワン";
            var idx = c - 0xFF66;
            return idx >= 0 && idx < table.Length ? table[idx] : '\0';
        }

        private static List<Mora> ToMorae(string katakana)
        {
            var list = new List<Mora>(katakana.Length);
            char lastCons = '\0';
            char lastVowel = '\0';

            for (var i = 0; i < katakana.Length; i++)
            {
                var c = katakana[i];
                if (c == 'ー' || c == 'ッ' || c == 'っ')
                    continue;

                // Handle palatalized /外来語 digraphs (キャ, シュ, チョ, ティ, ファ, etc.)
                if (i + 1 < katakana.Length)
                {
                    var next = katakana[i + 1];
                    var smallVowel = SmallKanaVowel(next);
                    if (smallVowel != '\0')
                    {
                        DecodeKana(c, out var baseCons, out _);
                        list.Add(new Mora(baseCons, smallVowel));
                        lastCons = baseCons;
                        lastVowel = smallVowel;
                        i++;
                        continue;
                    }
                }

                if (DecodeKana(c, out var cons, out var vowel))
                {
                    // Only collapse long-vowel elongations immediately following a consonant-bearing
                    // kana (e.g. オハヨウ -> o-ha-yo), never standalone multi-vowel morphemes like
                    // イイエ (i-i-e) or モウイイ (mo-i-i -> would otherwise collapse to 2-mora mo-i).
                    if (cons == '\0' && lastCons != '\0' && lastVowel != '\0' &&
                        (vowel == lastVowel || (lastVowel == 'o' && vowel == 'u') || (lastVowel == 'e' && vowel == 'i')))
                    {
                        if (katakana.Length > 2)
                        {
                            lastCons = '\0';
                            continue;
                        }
                    }
                    list.Add(new Mora(cons, vowel));
                    lastCons = cons;
                    lastVowel = vowel;
                }
                else if (c >= 0x4E00 && c <= 0x9FFF)
                {
                    // Encode residual Kanji as a distinct pseudo-mora so exact Kanji still compares accurately
                    list.Add(new Mora('#', c));
                    lastCons = '\0';
                    lastVowel = '\0';
                }
            }
            return list;
        }

        private static char SmallKanaVowel(char c)
        {
            switch (c)
            {
                case 'ァ': case 'ャ': return 'a';
                case 'ィ': return 'i';
                case 'ゥ': case 'ュ': return 'u';
                case 'ェ': return 'e';
                case 'ォ': case 'ョ': return 'o';
                default: return '\0';
            }
        }

        private static bool DecodeKana(char c, out char cons, out char vowel)
        {
            cons = '\0';
            vowel = '\0';
            switch (c)
            {
                case 'ア': case 'ァ': cons = '\0'; vowel = 'a'; return true;
                case 'イ': case 'ィ': cons = '\0'; vowel = 'i'; return true;
                case 'ウ': case 'ゥ': cons = '\0'; vowel = 'u'; return true;
                case 'エ': case 'ェ': cons = '\0'; vowel = 'e'; return true;
                case 'オ': case 'ォ': case 'ヲ': cons = '\0'; vowel = 'o'; return true;

                case 'カ': cons = 'k'; vowel = 'a'; return true;
                case 'キ': cons = 'k'; vowel = 'i'; return true;
                case 'ク': cons = 'k'; vowel = 'u'; return true;
                case 'ケ': cons = 'k'; vowel = 'e'; return true;
                case 'コ': cons = 'k'; vowel = 'o'; return true;

                case 'ガ': cons = 'g'; vowel = 'a'; return true;
                case 'ギ': cons = 'g'; vowel = 'i'; return true;
                case 'グ': cons = 'g'; vowel = 'u'; return true;
                case 'ゲ': cons = 'g'; vowel = 'e'; return true;
                case 'ゴ': cons = 'g'; vowel = 'o'; return true;

                case 'サ': cons = 's'; vowel = 'a'; return true;
                case 'シ': cons = 's'; vowel = 'i'; return true;
                case 'ス': cons = 's'; vowel = 'u'; return true;
                case 'セ': cons = 's'; vowel = 'e'; return true;
                case 'ソ': cons = 's'; vowel = 'o'; return true;

                case 'ザ': cons = 'z'; vowel = 'a'; return true;
                case 'ジ': case 'ヂ': cons = 'z'; vowel = 'i'; return true;
                case 'ズ': case 'ヅ': cons = 'z'; vowel = 'u'; return true;
                case 'ゼ': cons = 'z'; vowel = 'e'; return true;
                case 'ゾ': cons = 'z'; vowel = 'o'; return true;

                case 'タ': cons = 't'; vowel = 'a'; return true;
                case 'チ': cons = 't'; vowel = 'i'; return true;
                case 'ツ': cons = 't'; vowel = 'u'; return true;
                case 'テ': cons = 't'; vowel = 'e'; return true;
                case 'ト': cons = 't'; vowel = 'o'; return true;

                case 'ダ': cons = 'd'; vowel = 'a'; return true;
                case 'デ': cons = 'd'; vowel = 'e'; return true;
                case 'ド': cons = 'd'; vowel = 'o'; return true;

                case 'ナ': cons = 'n'; vowel = 'a'; return true;
                case 'ニ': cons = 'n'; vowel = 'i'; return true;
                case 'ヌ': cons = 'n'; vowel = 'u'; return true;
                case 'ネ': cons = 'n'; vowel = 'e'; return true;
                case 'ノ': cons = 'n'; vowel = 'o'; return true;

                case 'ハ': cons = 'h'; vowel = 'a'; return true;
                case 'ヒ': cons = 'h'; vowel = 'i'; return true;
                case 'フ': cons = 'h'; vowel = 'u'; return true;
                case 'ヘ': cons = 'h'; vowel = 'e'; return true;
                case 'ホ': cons = 'h'; vowel = 'o'; return true;

                case 'バ': cons = 'b'; vowel = 'a'; return true;
                case 'ビ': cons = 'b'; vowel = 'i'; return true;
                case 'ブ': case 'ヴ': cons = 'b'; vowel = 'u'; return true;
                case 'ベ': cons = 'b'; vowel = 'e'; return true;
                case 'ボ': cons = 'b'; vowel = 'o'; return true;

                case 'パ': cons = 'p'; vowel = 'a'; return true;
                case 'ピ': cons = 'p'; vowel = 'i'; return true;
                case 'プ': cons = 'p'; vowel = 'u'; return true;
                case 'ペ': cons = 'p'; vowel = 'e'; return true;
                case 'ポ': cons = 'p'; vowel = 'o'; return true;

                case 'マ': cons = 'm'; vowel = 'a'; return true;
                case 'ミ': cons = 'm'; vowel = 'i'; return true;
                case 'ム': cons = 'm'; vowel = 'u'; return true;
                case 'メ': cons = 'm'; vowel = 'e'; return true;
                case 'モ': cons = 'm'; vowel = 'o'; return true;

                case 'ヤ': case 'ャ': cons = 'y'; vowel = 'a'; return true;
                case 'ユ': case 'ュ': cons = 'y'; vowel = 'u'; return true;
                case 'ヨ': case 'ョ': cons = 'y'; vowel = 'o'; return true;

                case 'ラ': cons = 'r'; vowel = 'a'; return true;
                case 'リ': cons = 'r'; vowel = 'i'; return true;
                case 'ル': cons = 'r'; vowel = 'u'; return true;
                case 'レ': cons = 'r'; vowel = 'e'; return true;
                case 'ロ': cons = 'r'; vowel = 'o'; return true;

                case 'ワ': cons = 'w'; vowel = 'a'; return true;
                case 'ン': cons = 'N'; vowel = 'N'; return true;
                default: return false;
            }
        }

        private static float MoraDistance(Mora a, Mora b)
        {
            if (a.Consonant == b.Consonant && a.Vowel == b.Vowel)
                return 0f;
            if (a.Consonant == '#' || b.Consonant == '#')
                return 1f;
            if (a.Consonant == 'N' || b.Consonant == 'N')
                return (a.Consonant == 'n' || b.Consonant == 'n' || a.Consonant == 'm' || b.Consonant == 'm') ? 0.45f : 0.9f;

            var sameVowel = a.Vowel == b.Vowel;
            var devoicedHighVowel = (a.Vowel == 'i' && b.Vowel == 'u') || (a.Vowel == 'u' && b.Vowel == 'i');

            if (sameVowel && AreCloseJapaneseConsonants(a.Consonant, b.Consonant, a.Vowel))
                return 0.22f;

            if (a.Consonant == b.Consonant && devoicedHighVowel)
                return 0.24f;

            if (devoicedHighVowel && AreCloseJapaneseConsonants(a.Consonant, b.Consonant, 'i'))
                return 0.35f;

            if (sameVowel)
                return 0.58f;

            if (a.Consonant == b.Consonant && a.Consonant != '\0')
                return 0.65f;

            return 1.0f;
        }

        private static bool AreCloseJapaneseConsonants(char c1, char c2, char vowel)
        {
            if (c1 == c2)
                return true;
            // Voiced/unvoiced pairs
            if ((c1 == 'k' && c2 == 'g') || (c1 == 'g' && c2 == 'k')) return true;
            if ((c1 == 's' && c2 == 'z') || (c1 == 'z' && c2 == 's')) return true;
            if ((c1 == 't' && c2 == 'd') || (c1 == 'd' && c2 == 't')) return true;
            var labial1 = c1 == 'h' || c1 == 'b' || c1 == 'p';
            var labial2 = c2 == 'h' || c2 == 'b' || c2 == 'p';
            if (labial1 && labial2) return true;

            // Alveolar/nasal tap confusions common in fast Japanese ASR (e.g. マナカ vs マダカ / ラ行 vs ダ行 vs ナ行)
            var coronal1 = c1 == 'n' || c1 == 'd' || c1 == 'r' || c1 == 'm';
            var coronal2 = c2 == 'n' || c2 == 'd' || c2 == 'r' || c2 == 'm';
            if (coronal1 && coronal2) return true;

            // Palatal chi (t+i) vs ki (k+i) / shi (s+i) in Whisper tiny (e.g. チーズ vs キーズ)
            if (vowel == 'i')
            {
                var pal1 = c1 == 't' || c1 == 'k' || c1 == 's' || c1 == 'z';
                var pal2 = c2 == 't' || c2 == 'k' || c2 == 's' || c2 == 'z';
                if (pal1 && pal2) return true;
            }

            // Breath onset h+a vs pure vowel a (e.g. 愛花 あいか vs はいか)
            if ((c1 == '\0' && (c2 == 'h' || c2 == 'w' || c2 == 'y')) ||
                (c2 == '\0' && (c1 == 'h' || c1 == 'w' || c1 == 'y')))
                return true;

            return false;
        }

        private static float ScoreJapaneseSimilarity(
            string hypKatakana,
            List<Mora> hyp,
            string candKatakana,
            List<Mora> cand)
        {
            if (hypKatakana == candKatakana)
                return 1.0f;

            // Single-mora commands (like "ワ") require short utterance & strict match so they don't fire inside long sentences.
            if (cand.Count == 1)
            {
                if (hyp.Count > 2)
                    return 0f;
                var full1 = 1f - (WeightedMoraEditDistance(hyp, 0, hyp.Count, cand) / Math.Max(hyp.Count, cand.Count));
                return full1 >= 0.80f ? full1 : 0f;
            }

            var fullDist = WeightedMoraEditDistance(hyp, 0, hyp.Count, cand);
            var fullSim = 1f - (fullDist / Math.Max(hyp.Count, cand.Count));

            // Short 2-mora candidates (or 2-mora hypotheses against 3-mora candidates, e.g. 'シイ' vs 'シナイ')
            // require close consonant agreement (>= 0.78) so vowel-only rhymes ('コイ'/'ホイ' vs 'モイ') never misfire.
            if (cand.Count == 2 || (cand.Count == 3 && hyp.Count < 3))
            {
                if (hyp.Count <= cand.Count)
                    return fullSim >= 0.78f ? fullSim : 0f;
            }

            if (hyp.Count <= cand.Count)
                return Math.Max(0f, fullSim);

            // Best contiguous window in hypothesis (e.g. "まなか、大好き" matching "マナカ" or "ダイスキ")
            var bestWindowSim = fullSim;
            var minWin = Math.Max(1, cand.Count - 1);
            var maxWin = Math.Min(hyp.Count, cand.Count + 1);
            for (var winLen = minWin; winLen <= maxWin; winLen++)
            {
                for (var start = 0; start + winLen <= hyp.Count; start++)
                {
                    var d = WeightedMoraEditDistance(hyp, start, winLen, cand);
                    var sim = 1f - (d / Math.Max(winLen, cand.Count));
                    // Slight penalty (max 0.06) for extra surrounding words so full-phrase matches win over sub-word matches
                    var extraPenalty = Math.Min(0.06f, (hyp.Count - winLen) * 0.015f);
                    var adjusted = sim - extraPenalty;
                    if (adjusted > bestWindowSim)
                        bestWindowSim = adjusted;
                }
            }
            return Math.Max(0f, bestWindowSim);
        }

        private static float WeightedMoraEditDistance(List<Mora> hyp, int hypStart, int hypLen, List<Mora> cand)
        {
            var m = cand.Count;
            var prev = new float[m + 1];
            var curr = new float[m + 1];
            for (var j = 0; j <= m; j++)
                prev[j] = j * 0.85f;

            for (var i = 1; i <= hypLen; i++)
            {
                curr[0] = i * 0.85f;
                var hMora = hyp[hypStart + i - 1];
                for (var j = 1; j <= m; j++)
                {
                    var sub = prev[j - 1] + MoraDistance(hMora, cand[j - 1]);
                    var del = prev[j] + 0.85f;
                    var ins = curr[j - 1] + 0.85f;
                    curr[j] = Math.Min(sub, Math.Min(del, ins));
                }
                var tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[m];
        }

        private static bool IsAsciiLetterOrDigit(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');

        public static string NormalizeChineseSimplified(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var sb = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c >= 0x4E00 && c <= 0x9FFF)
                {
                    sb.Append(LovePlusChinesePhoneticData.ToSimplified(c));
                }
                else if (IsAsciiLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                }
            }
            return sb.ToString();
        }

        private static List<string> ToFuzzyPinyinList(string simplified)
        {
            var list = new List<string>(simplified.Length);
            for (var i = 0; i < simplified.Length; i++)
            {
                var c = simplified[i];
                if (c >= 0x4E00 && c <= 0x9FFF)
                {
                    var py = LovePlusChinesePhoneticData.GetPinyin(c);
                    list.Add(NormalizeFuzzyPinyin(string.IsNullOrEmpty(py) ? c.ToString() : py));
                }
                else if (IsAsciiLetterOrDigit(c))
                {
                    list.Add(c.ToString());
                }
            }
            return list;
        }

        private static string NormalizeFuzzyPinyin(string py)
        {
            if (string.IsNullOrEmpty(py))
                return py;

            // Collapse retroflex zh/ch/sh -> z/c/s and nasal finals in/ing, en/eng
            var s = py;
            if (s.StartsWith("zh", StringComparison.Ordinal)) s = "z" + s.Substring(2);
            else if (s.StartsWith("ch", StringComparison.Ordinal)) s = "c" + s.Substring(2);
            else if (s.StartsWith("sh", StringComparison.Ordinal)) s = "s" + s.Substring(2);

            if (s.EndsWith("ing", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
            else if (s.EndsWith("eng", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);

            return s;
        }

        private static float PinyinSyllableDistance(string a, string b)
        {
            if (a == b)
                return 0f;
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return 1f;

            // Common n/l initial and an/ang final confusions
            var aNorm = (a[0] == 'l' ? "n" + a.Substring(1) : a).Replace("ang", "an");
            var bNorm = (b[0] == 'l' ? "n" + b.Substring(1) : b).Replace("ang", "an");
            if (aNorm == bNorm)
                return 0.18f;

            // Share same final rhyme (e.g. qie vs tie, hua vs gua)
            if (aNorm.Length >= 2 && bNorm.Length >= 2 &&
                aNorm.Substring(1) == bNorm.Substring(1))
                return 0.42f;

            // Share same initial consonant
            if (aNorm[0] == bNorm[0])
                return 0.60f;

            return 1.0f;
        }

        private static bool ContainsChineseNegator(string simplified)
        {
            if (string.IsNullOrEmpty(simplified))
                return false;
            for (var i = 0; i < simplified.Length; i++)
            {
                if (IsChineseNegatorChar(simplified[i]))
                    return true;
            }
            return false;
        }

        private static bool IsChineseNegatorChar(char c) =>
            c == '不' || c == '没' || c == '别' || c == '无' || c == '非' || c == '莫' || c == '未';

        private static bool IsNegatorPinyin(string py) =>
            py == "bu" || py == "mei" || py == "bie";

        private static bool HasUnnegatedSubstringOccurrence(string hypSimp, string candSimp)
        {
            var idx = 0;
            while ((idx = hypSimp.IndexOf(candSimp, idx, StringComparison.Ordinal)) >= 0)
            {
                var negatedPrefix = idx > 0 && IsChineseNegatorChar(hypSimp[idx - 1]);
                var negatedQuestionTail = idx + candSimp.Length < hypSimp.Length && hypSimp[idx + candSimp.Length] == '不';
                if (!negatedPrefix && !negatedQuestionTail)
                    return true;
                idx += 1;
            }
            return false;
        }

        private static float ScoreChineseSimilarity(
            string hypSimp,
            List<string> hypPy,
            string candSimp,
            List<string> candPy)
        {
            if (hypSimp == candSimp)
                return 1.0f;

            if (candPy.Count == 0)
                return 0f;

            var candHasNegator = ContainsChineseNegator(candSimp);

            // Single-character commands (like "哇" / "是" / "好" / "行") require short utterance & exact/homophone match,
            // and an affirmative 1-char command must never match when negated (e.g. "不是", "不好", "不行", "不要", "不做").
            if (candPy.Count == 1)
            {
                if (hypPy.Count > 2)
                    return 0f;
                if (!candHasNegator && (ContainsChineseNegator(hypSimp) || (hypPy.Count == 2 && IsNegatorPinyin(hypPy[0]))))
                    return 0f;
                for (var i = 0; i < hypPy.Count; i++)
                {
                    if (hypSimp.Length > i && candSimp.Length == 1 && hypSimp[i] == candSimp[0])
                        return hypPy.Count == 1 ? 1.0f : 0.90f;
                    var d = PinyinSyllableDistance(hypPy[i], candPy[0]);
                    if (d <= 0.18f)
                        return hypPy.Count == 1 ? 0.92f : 0.84f;
                }
                return 0f;
            }

            if (hypSimp.Contains(candSimp))
            {
                if (candHasNegator || HasUnnegatedSubstringOccurrence(hypSimp, candSimp))
                {
                    var extra = Math.Min(0.05f, (hypSimp.Length - candSimp.Length) * 0.015f);
                    return 0.98f - extra;
                }
                return 0f;
            }

            if (!candHasNegator && hypPy.Count <= candPy.Count + 1 &&
                ((hypSimp.Length > 0 && IsChineseNegatorChar(hypSimp[0])) || (hypPy.Count > 0 && IsNegatorPinyin(hypPy[0]))))
            {
                return 0f;
            }

            var fullDist = WeightedPinyinEditDistance(hypPy, 0, hypPy.Count, candPy);
            var fullSim = 1f - (fullDist / Math.Max(hypPy.Count, candPy.Count));
            if (hypPy.Count <= candPy.Count)
                return Math.Max(0f, fullSim);

            var bestWin = fullSim;
            var minWin = Math.Max(1, candPy.Count - 1);
            var maxWin = Math.Min(hypPy.Count, candPy.Count + 1);
            for (var winLen = minWin; winLen <= maxWin; winLen++)
            {
                for (var start = 0; start + winLen <= hypPy.Count; start++)
                {
                    if (!candHasNegator)
                    {
                        if (start > 0 && ((hypSimp.Length > start - 1 && IsChineseNegatorChar(hypSimp[start - 1])) ||
                                          IsNegatorPinyin(hypPy[start - 1])))
                            continue;
                        if (hypSimp.Length > start && IsChineseNegatorChar(hypSimp[start]))
                            continue;
                    }
                    var d = WeightedPinyinEditDistance(hypPy, start, winLen, candPy);
                    var sim = 1f - (d / Math.Max(winLen, candPy.Count));
                    var extraPenalty = Math.Min(0.06f, (hypPy.Count - winLen) * 0.015f);
                    var adjusted = sim - extraPenalty;
                    if (adjusted > bestWin)
                        bestWin = adjusted;
                }
            }
            return Math.Max(0f, bestWin);
        }

        private static float WeightedPinyinEditDistance(List<string> hyp, int start, int len, List<string> cand)
        {
            var m = cand.Count;
            var prev = new float[m + 1];
            var curr = new float[m + 1];
            for (var j = 0; j <= m; j++)
                prev[j] = j * 0.85f;

            for (var i = 1; i <= len; i++)
            {
                curr[0] = i * 0.85f;
                var hSyl = hyp[start + i - 1];
                for (var j = 1; j <= m; j++)
                {
                    var sub = prev[j - 1] + PinyinSyllableDistance(hSyl, cand[j - 1]);
                    var del = prev[j] + 0.85f;
                    var ins = curr[j - 1] + 0.85f;
                    curr[j] = Math.Min(sub, Math.Min(del, ins));
                }
                var tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[m];
        }
    }
}
