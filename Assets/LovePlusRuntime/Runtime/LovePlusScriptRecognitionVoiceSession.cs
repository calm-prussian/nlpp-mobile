using System;
using System.Collections.Generic;
using LovePlus.Content;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Bilingual reproduction of original 3DS ScriptRecognitionVoice (0x003e7070..0x003e77c0,
    /// static tables 0x008a58a0..0x008a5aa4) for native commands 649..656, 669, and 699.
    ///
    /// Supports all 9 dictionary modes:
    /// - Mode 0: Formal surname calling vs familiar given-name calling (returns subblock 1 or 2)
    /// - Mode 1: Standard honorifics vs intimate nickname calling (returns subblock 1 or 2)
    /// - Mode 2: Any of the 9 heroine calling names (returns 1, and 699 getRecVoiceWordIndex -> 0..8)
    /// - Mode 3: Player's own full name (a961/k961/t961 & 962 lock event, returns 1)
    /// - Modes 4..8: Confession & apology shouting (a925/k925/t925, returns 1)
    /// - Timeout / silence: returns 0xff (255).
    /// </summary>
    public sealed class LovePlusScriptRecognitionVoiceSession
    {
        public readonly struct MatchOutcome
        {
            public readonly uint RecVoiceIndex;     // 656 getRecVoiceIndex: 1, 2, or 0xff
            public readonly uint RecVoiceWordIndex; // 699 getRecVoiceWordIndex: 0..8
            public readonly string DisplayLabel;

            public MatchOutcome(uint recVoiceIndex, uint recVoiceWordIndex, string displayLabel)
            {
                RecVoiceIndex = recVoiceIndex;
                RecVoiceWordIndex = recVoiceWordIndex;
                DisplayLabel = displayLabel ?? string.Empty;
            }
        }

        public sealed class TouchOption
        {
            public string Label { get; }
            public MatchOutcome Outcome { get; }

            public TouchOption(string label, MatchOutcome outcome)
            {
                Label = label;
                Outcome = outcome;
            }
        }

        // Exact 9-entry calling-name tables per girl at 0x008a59f8..0x008a5a68 (1-based indices 1..9, word IDs 0..8).
        private static readonly string[][] HeroineKatakanaNames =
        {
            // Girl 0: Manaka Takane
            new[]
            {
                "タカネ",       // [1] word 0
                "マナカ",       // [2] word 1
                "タカネサン",   // [3] word 2
                "タカネチャン", // [4] word 3
                "マナカチャン", // [5] word 4
                "マナカサン",   // [6] word 5
                "マナチャン",   // [7] word 6
                "タカネクン",   // [8] word 7
                "マナクン",     // [9] word 8
            },
            // Girl 1: Rinko Kobayakawa
            new[]
            {
                "コバヤカワ",       // [1] word 0
                "リンコ",           // [2] word 1
                "コバヤカワサン",   // [3] word 2
                "コバヤカワチャン", // [4] word 3
                "リンコチャン",     // [5] word 4
                "リンコサン",       // [6] word 5
                "リンチャン",       // [7] word 6
                "コバヤカワクン",   // [8] word 7
                "リンコクン",       // [9] word 8
            },
            // Girl 2: Nene Anegasaki (note original 0x008a5a48 order puts ネネサン at [1] and センパイ at [8],[9])
            new[]
            {
                "ネネサン",           // [1] word 0
                "ネネ",               // [2] word 1
                "アネガサキサン",     // [3] word 2
                "アネガサキチャン",   // [4] word 3
                "ネネチャン",         // [5] word 4
                "アネガサキ",         // [6] word 5
                "ネネクン",           // [7] word 6
                "アネガサキセンパイ", // [8] word 7
                "ネネセンパイ",       // [9] word 8
            },
        };

        private static readonly string[][][] HeroineChineseNameAliases =
        {
            // Girl 0: 高岭 爱花
            new[]
            {
                new[] { "高岭", "高岭同学" },         // word 0
                new[] { "爱花" },                     // word 1
                new[] { "高岭小姐", "高岭桑" },       // word 2
                new[] { "小高岭", "高岭酱" },         // word 3
                new[] { "小爱花", "爱花酱" },         // word 4
                new[] { "爱花同学", "爱花小姐" },     // word 5
                new[] { "爱酱", "小爱" },             // word 6
                new[] { "高岭君" },                   // word 7
                new[] { "爱花君", "小爱君" },         // word 8
            },
            // Girl 1: 小早川 凛子
            new[]
            {
                new[] { "小早川", "小早川同学" },     // word 0
                new[] { "凛子" },                     // word 1
                new[] { "小早川小姐", "小早川桑" },   // word 2
                new[] { "小小早川", "小早川酱" },     // word 3
                new[] { "小凛子", "凛子酱" },         // word 4
                new[] { "凛子同学", "凛子小姐" },     // word 5
                new[] { "小凛", "凛酱" },             // word 6
                new[] { "小早川君" },                 // word 7
                new[] { "凛子君" },                   // word 8
            },
            // Girl 2: 姐崎 宁宁
            new[]
            {
                new[] { "宁宁姐", "宁宁小姐", "宁宁桑" }, // word 0 (ネネサン)
                new[] { "宁宁" },                         // word 1 (ネネ)
                new[] { "姐崎小姐", "姐崎同学", "姐崎桑" }, // word 2 (アネガサキサン)
                new[] { "小姐崎", "姐崎酱" },             // word 3 (アネガサキチャン)
                new[] { "小宁宁", "宁宁酱" },             // word 4 (ネネチャン)
                new[] { "姐崎" },                         // word 5 (アネガサキ)
                new[] { "宁宁君" },                       // word 6 (ネネクン)
                new[] { "姐崎学姐", "姐崎前辈" },         // word 7 (アネガサキセンパイ)
                new[] { "宁宁学姐", "宁宁前辈" },         // word 8 (ネネセンパイ)
            },
        };

        // Exact subblock 1-based word lists from 0x008a59b4..0x008a59d2:
        private static readonly int[] Mode0Subblock0 = { 1, 3, 8 };             // -> getRecVoiceIndex = 1
        private static readonly int[] Mode0Subblock1 = { 2, 4, 5, 6, 7, 9 };    // -> getRecVoiceIndex = 2
        private static readonly int[] Mode1Subblock0 = { 1, 3, 4, 6, 8, 9 };    // -> getRecVoiceIndex = 1
        private static readonly int[] Mode1Subblock1 = { 2, 5, 7 };             // -> getRecVoiceIndex = 2

        private static readonly string[] HeroineGivenKatakana = { "マナカ", "リンコ", "ネネ" };
        private static readonly string[] HeroineGivenChinese = { "爱花", "凛子", "宁宁" };

        public const int DefaultNativeMinScore = 20;
        public const int MinimumLoudNativeVolume = 28;
        public const float MinimumLoudPeakAmplitude = 0.085f;

        public int ActiveGirl { get; private set; }
        public int ActiveMode { get; private set; }
        public int MinScore { get; private set; } = DefaultNativeMinScore;
        public float EffectiveMatchThreshold => ResolveMatchThreshold(MinScore);
        public bool RequiresLoudVoice => ModeRequiresLoudVoice(ActiveMode);
        public float TimeoutSeconds { get; private set; } = 10f;
        public bool IsInitialized { get; private set; }
        public bool IsListening { get; private set; }
        public uint LastResultIndex { get; private set; } = 0xffu;
        public uint LastWordIndex { get; private set; }

        /// <summary>
        /// Maps 3DS LiteSpeech minScore (code.bin 0x3e74e4..0x3e74ec, baseline 20 on 0..100 scale)
        /// into the bilingual phonetic matcher threshold [0.56..0.88] centered at 0.68 for minScore=20.
        /// </summary>
        public static float ResolveMatchThreshold(int nativeMinScore)
        {
            var clamped = nativeMinScore <= 0 ? DefaultNativeMinScore : Math.Clamp(nativeMinScore, 1, 100);
            return Mathf.ClampSafe(0.68f + (clamped - DefaultNativeMinScore) * 0.005f, 0.56f, 0.88f);
        }

        public static bool ModeRequiresLoudVoice(int dictMode) => dictMode >= 4 && dictMode <= 8;

        public static bool IsLoudEnoughForMode(int dictMode, LovePlusBilingualTranscript transcript)
        {
            if (!ModeRequiresLoudVoice(dictMode) || !transcript.HasMeasuredLoudness)
                return true;
            if (transcript.NativePeakVolume >= 0 && transcript.NativePeakVolume >= MinimumLoudNativeVolume)
                return true;
            if (transcript.PeakAmplitude >= MinimumLoudPeakAmplitude)
                return true;
            return false;
        }

        public bool IsLoudEnough(LovePlusBilingualTranscript transcript) =>
            IsLoudEnoughForMode(ActiveMode, transcript);

        public static bool TryGetHeroineCallingAliases(
            int girl,
            int wordIndex,
            out string katakana,
            out string[] chineseAliases)
        {
            katakana = null;
            chineseAliases = null;
            if (girl < 0 || girl >= HeroineKatakanaNames.Length)
                return false;
            if (wordIndex < 0 || wordIndex >= HeroineKatakanaNames[girl].Length)
                return false;
            katakana = HeroineKatakanaNames[girl][wordIndex];
            chineseAliases = HeroineChineseNameAliases[girl][wordIndex];
            return true;
        }

        public void Initialize()
        {
            IsInitialized = true;
            IsListening = false;
            TimeoutSeconds = 10f;
            LastResultIndex = 0xffu;
            LastWordIndex = 0u;
        }

        public void Terminate()
        {
            IsInitialized = false;
            IsListening = false;
        }

        public void ConfigureDictionary(int girlSelector, int dictMode, int minScore)
        {
            ActiveGirl = Math.Clamp(girlSelector, 0, 2);
            ActiveMode = Math.Clamp(dictMode, 0, 8);
            MinScore = minScore;
            LastResultIndex = 0xffu;
            LastWordIndex = 0u;
        }

        public void SetTimerSeconds(uint seconds)
        {
            TimeoutSeconds = seconds == 0 ? 10f : Mathf.ClampSafe(seconds, 2f, 30f);
        }

        public void StartListening()
        {
            if (!IsInitialized)
                Initialize();
            IsListening = true;
            LastResultIndex = 0xffu;
            LastWordIndex = 0u;
        }

        public void StopListening()
        {
            IsListening = false;
        }

        public void RecordOutcome(MatchOutcome outcome)
        {
            LastResultIndex = outcome.RecVoiceIndex;
            LastWordIndex = outcome.RecVoiceWordIndex;
            IsListening = false;
        }

        public void RecordTimeout()
        {
            LastResultIndex = 0xffu;
            LastWordIndex = 0u;
            IsListening = false;
        }

        public void RecordUnrecognizedSpeech()
        {
            // Original code.bin 0x3e74f0: speech heard with score below threshold stores 0
            // so scripts like 925 immediately play the heroine's "couldn't hear clearly" line.
            LastResultIndex = 0u;
            LastWordIndex = 0u;
            IsListening = false;
        }

        public IReadOnlyList<LovePlusSpeechCandidate> BuildCandidates(
            string playerFullName,
            string playerKanaReading,
            out Dictionary<int, MatchOutcome> outcomeByCandidateId,
            out List<TouchOption> touchOptions,
            out string japanesePrompt,
            out string chinesePrompt)
        {
            return BuildStaticModeCandidates(
                ActiveGirl,
                ActiveMode,
                playerFullName,
                playerKanaReading,
                out outcomeByCandidateId,
                out touchOptions,
                out japanesePrompt,
                out chinesePrompt);
        }

        public static IReadOnlyList<LovePlusSpeechCandidate> BuildStaticModeCandidates(
            int girl,
            int mode,
            string playerFullName,
            string playerKanaReading,
            out Dictionary<int, MatchOutcome> outcomeByCandidateId,
            out List<TouchOption> touchOptions,
            out string japanesePrompt,
            out string chinesePrompt)
        {
            girl = Math.Clamp(girl, 0, 2);
            mode = Math.Clamp(mode, 0, 8);
            var map = new Dictionary<int, MatchOutcome>();
            var touches = new List<TouchOption>();
            var candidates = new List<LovePlusSpeechCandidate>();
            var jaHints = new List<string>();
            var zhHints = new List<string>();

            void AddWordCandidate(int oneBasedEntry, uint recIndex)
            {
                var wordId = (uint)(oneBasedEntry - 1);
                var candId = (int)wordId;
                var kata = HeroineKatakanaNames[girl][wordId];
                var zhArr = HeroineChineseNameAliases[girl][wordId];
                candidates.Add(new LovePlusSpeechCandidate(candId, new[] { kata }, zhArr));
                map[candId] = new MatchOutcome(recIndex, wordId, zhArr[0]);
                jaHints.Add(kata);
                zhHints.Add(zhArr[0]);
            }

            switch (mode)
            {
                case 0:
                    foreach (var idx in Mode0Subblock0) AddWordCandidate(idx, 1u);
                    foreach (var idx in Mode0Subblock1) AddWordCandidate(idx, 2u);
                    touches.Add(new TouchOption(
                        HeroineChineseNameAliases[girl][Mode0Subblock0[0] - 1][0],
                        new MatchOutcome(1u, (uint)(Mode0Subblock0[0] - 1), HeroineChineseNameAliases[girl][Mode0Subblock0[0] - 1][0])));
                    touches.Add(new TouchOption(
                        HeroineChineseNameAliases[girl][1][0],
                        new MatchOutcome(2u, 1u, HeroineChineseNameAliases[girl][1][0])));
                    break;

                case 1:
                    foreach (var idx in Mode1Subblock0) AddWordCandidate(idx, 1u);
                    foreach (var idx in Mode1Subblock1) AddWordCandidate(idx, 2u);
                    touches.Add(new TouchOption(
                        HeroineChineseNameAliases[girl][Mode1Subblock0[0] - 1][0],
                        new MatchOutcome(1u, (uint)(Mode1Subblock0[0] - 1), HeroineChineseNameAliases[girl][Mode1Subblock0[0] - 1][0])));
                    touches.Add(new TouchOption(
                        HeroineChineseNameAliases[girl][1][0],
                        new MatchOutcome(2u, 1u, HeroineChineseNameAliases[girl][1][0])));
                    break;

                case 2:
                    for (var oneBased = 1; oneBased <= 9; oneBased++)
                    {
                        AddWordCandidate(oneBased, 1u);
                        var w = (uint)(oneBased - 1);
                        var label = HeroineChineseNameAliases[girl][w][0];
                        touches.Add(new TouchOption(label, new MatchOutcome(1u, w, label)));
                    }
                    break;

                case 3:
                {
                    var jaNames = new List<string>();
                    var zhNames = new List<string>();
                    if (!string.IsNullOrWhiteSpace(playerKanaReading))
                        jaNames.Add(playerKanaReading.Trim());
                    if (!string.IsNullOrWhiteSpace(playerFullName))
                    {
                        jaNames.Add(playerFullName.Trim());
                        zhNames.Add(playerFullName.Trim());
                    }
                    if (jaNames.Count == 0 && zhNames.Count == 0)
                    {
                        zhNames.Add("我的名字");
                    }
                    candidates.Add(new LovePlusSpeechCandidate(100, jaNames.ToArray(), zhNames.ToArray()));
                    var display = !string.IsNullOrWhiteSpace(playerFullName) ? playerFullName.Trim() : "说出自己的名字";
                    var outcome = new MatchOutcome(1u, 0u, display);
                    map[100] = outcome;
                    touches.Add(new TouchOption(display, outcome));
                    jaHints.AddRange(jaNames);
                    zhHints.AddRange(zhNames);
                    break;
                }

                case 4:
                {
                    var ja = HeroineGivenKatakana[girl] + "アイシテルヨ";
                    var zh = HeroineGivenChinese[girl] + "我爱你";
                    candidates.Add(new LovePlusSpeechCandidate(104,
                        new[] { ja, "アイシテルヨ", "アイシテル" },
                        new[] { zh, "我爱你", "最爱你了" }));
                    var outcome = new MatchOutcome(1u, 0u, zh);
                    map[104] = outcome;
                    touches.Add(new TouchOption(zh, outcome));
                    jaHints.Add(ja);
                    zhHints.Add(zh);
                    break;
                }

                case 5:
                {
                    var ja = HeroineGivenKatakana[girl] + "ゴメンナサイ";
                    var zh = HeroineGivenChinese[girl] + "对不起";
                    candidates.Add(new LovePlusSpeechCandidate(105,
                        new[] { ja, "ゴメンナサイ", "ゴメン" },
                        new[] { zh, "对不起", "抱歉" }));
                    var outcome = new MatchOutcome(1u, 0u, "道歉");
                    map[105] = outcome;
                    touches.Add(new TouchOption("道歉", outcome));
                    jaHints.Add(ja);
                    zhHints.Add(zh);
                    break;
                }

                case 6:
                {
                    const string ja = "モウシマセンユルシテクダサイ";
                    const string zh = "我不会再犯了请原谅我";
                    candidates.Add(new LovePlusSpeechCandidate(106,
                        new[] { ja, "ユルシテクダサイ", "ゴメンナサイ" },
                        new[] { zh, "不会再犯了请原谅我", "请原谅我", "对不起请原谅我" }));
                    var outcome = new MatchOutcome(1u, 0u, "道歉");
                    map[106] = outcome;
                    touches.Add(new TouchOption("道歉", outcome));
                    jaHints.Add(ja);
                    zhHints.Add(zh);
                    break;
                }

                case 7:
                {
                    var ja = HeroineGivenKatakana[girl] + "ガイチバンダイスキ";
                    var zh = "我最喜欢" + HeroineGivenChinese[girl];
                    candidates.Add(new LovePlusSpeechCandidate(107,
                        new[] { ja, "イチバンダイスキ", "ダイスキ" },
                        new[] { zh, HeroineGivenChinese[girl] + "最喜欢你", "我最喜欢你", "最喜欢你" }));
                    var outcome = new MatchOutcome(1u, 0u, "我最喜欢你");
                    map[107] = outcome;
                    touches.Add(new TouchOption("我最喜欢你", outcome));
                    jaHints.Add(ja);
                    zhHints.Add(zh);
                    break;
                }

                case 8:
                {
                    const string ja = "スキダヨスキダヨスキダヨ";
                    const string zh = "喜欢你喜欢你喜欢你";
                    candidates.Add(new LovePlusSpeechCandidate(108,
                        new[] { ja, "スキダヨスキダヨ", "スキダヨ", "ダイスキ" },
                        new[] { zh, "喜欢你喜欢你", "喜欢你", "最喜欢你" }));
                    var outcome = new MatchOutcome(1u, 0u, "再次表达喜欢");
                    map[108] = outcome;
                    touches.Add(new TouchOption("再次表达喜欢", outcome));
                    jaHints.Add(ja);
                    zhHints.Add(zh);
                    break;
                }
            }

            // Include garbage sinks so pure noise bursts don't match short names.
            candidates.Add(new LovePlusSpeechCandidate(900, new[] { "ザザザ", "ガガガ", "カカカ" }, null, isGarbageSink: true));
            outcomeByCandidateId = map;
            touchOptions = touches;
            japanesePrompt = string.Join(" ", jaHints);
            chinesePrompt = string.Join(" ", zhHints);
            return candidates;
        }

        public bool TryMatchTranscript(
            LovePlusBilingualTranscript transcript,
            string playerFullName,
            string playerKanaReading,
            out MatchOutcome outcome) =>
            TryMatchTranscript(transcript, playerFullName, playerKanaReading, out outcome, out _);

        public bool TryMatchTranscript(
            LovePlusBilingualTranscript transcript,
            string playerFullName,
            string playerKanaReading,
            out MatchOutcome outcome,
            out bool rejectedByLowVolume)
        {
            outcome = default;
            rejectedByLowVolume = false;
            var candidates = BuildCandidates(
                playerFullName,
                playerKanaReading,
                out var outcomeMap,
                out _,
                out _,
                out _);

            if (!LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                    transcript,
                    candidates,
                    out var match,
                    minScore: EffectiveMatchThreshold))
                return false;

            if (!outcomeMap.TryGetValue(match.CandidateId, out var matched))
                return false;

            if (!IsLoudEnough(transcript))
            {
                rejectedByLowVolume = true;
                return false;
            }

            outcome = matched;
            return true;
        }

        private static class Mathf
        {
            public static float ClampSafe(float v, float min, float max) =>
                v < min ? min : (v > max ? max : v);
        }
    }
}
