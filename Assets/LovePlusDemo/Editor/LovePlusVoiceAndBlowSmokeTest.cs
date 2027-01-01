using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// End-to-end Editor smoke test for 3DS microphone blowing math, VAD utterance segmentation,
    /// IL2CPP-safe Shift-JIS Kana decoding, bilingual (ZH/JA) phoneme/homophone fuzzy matching,
    /// all 5 gameplay integrations (Travel Dream, Normal Dream, Photography, L+, ScriptRecognitionVoice),
    /// Settings UI meter/toggles, iOS Info.plist microphone usage key, and native whisper.cpp plugin loading.
    /// </summary>
    public static class LovePlusVoiceAndBlowSmokeTest
    {
        private static int checks;

        public static void RunFromCommandLine()
        {
            try
            {
                var summary = RunChecks();
                Debug.Log(summary);
                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                throw;
            }
        }

        public static string RunChecks()
        {
            checks = 0;
            Verify3dsMicAmplitudeAndAntiAgcMath();
            VerifyVadUtteranceSegmenter();
            VerifyShiftJisDecoderAcrossAllLplusCatalogs();
            VerifyBilingualPhoneticMatcherAndHallucinationGuards();
            VerifyTravelDreamBlowDualMode();
            VerifyDream77WordBilingualCatalog();
            VerifyPhotographyBlowAnd44WordBilingualInput();
            VerifyLplusConversationVoiceSelection();
            VerifyScriptRecognitionVoiceAllNineModes();
            VerifySettingsUiAndIosPlistPostprocessor();
            VerifyStage1QuickWinContracts();
            var nativeNote = VerifyNativeAsrLibraryIfPresent();
            return $"LOVEPLUS_VOICE_AND_BLOW_SMOKE_PASS checks={checks} {nativeNote}";
        }

        private static void Verify3dsMicAmplitudeAndAntiAgcMath()
        {
            var proc = new LovePlus3dsMicProcessor { EnableMobileBreathSustainAssist = false, Sensitivity = 2 };

            // Exact 3DS RecognitionVoiceThread formula: |trunc(pcm16 / 96)|.
            // pcm16 = 2400 -> 2400 / 96 = 25 -> 10 frames of 25 -> ReadVolume10() == 25, ReadVolume3() == 25.
            var frame = new float[LovePlus3dsMicProcessor.FrameSamples16k];
            var sampleVal = 2400f / 32767f;
            for (var i = 0; i < frame.Length; i++) frame[i] = (i & 1) == 0 ? sampleVal : -sampleVal;
            for (var f = 0; f < 10; f++) proc.PushSamples(frame, 0, frame.Length);

            Need(proc.LastTickVolume == 25, "Expected raw tick volume 25, got " + proc.LastTickVolume);
            Need(proc.ReadVolume10() == 25, "Expected ReadVolume10 == 25, got " + proc.ReadVolume10());
            Need(proc.ReadVolume3() == 25, "Expected ReadVolume3 == 25, got " + proc.ReadVolume3());

            // Sensitivity 1 (0.65x) vs Sensitivity 4 (2.30x)
            proc.Reset();
            proc.Sensitivity = 1;
            for (var f = 0; f < 10; f++) proc.PushSamples(frame, 0, frame.Length);
            var lowVol = proc.ReadVolume10();
            proc.Reset();
            proc.Sensitivity = 4;
            for (var f = 0; f < 10; f++) proc.PushSamples(frame, 0, frame.Length);
            var highVol = proc.ReadVolume10();
            Need(lowVol < 25 && highVol > 40, $"Sensitivity scaling failed: low={lowVol}, high={highVol}");

            // Anti-AGC turbulent breath sustain assist: initial blow >= 18 followed by attenuated broadband airflow (~9)
            var assistProc = new LovePlus3dsMicProcessor { EnableMobileBreathSustainAssist = true, Sensitivity = 2 };
            var rng = new System.Random(42);
            var strongBreath = new float[256];
            var attenuatedBreath = new float[256];
            var silence = new float[256];
            for (var i = 0; i < 256; i++)
            {
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                strongBreath[i] = noise * 0.14f;     // rawTick ~ 24
                attenuatedBreath[i] = noise * 0.055f; // rawTick ~ 9 (attenuated by phone AGC, boosted >= 20)
            }
            for (var f = 0; f < 6; f++) assistProc.PushSamples(strongBreath, 0, 256);
            for (var f = 0; f < 60; f++) assistProc.PushSamples(attenuatedBreath, 0, 256);
            Need(assistProc.ReadVolume10() >= 20, "Anti-AGC breath sustain assist did not hold >= 20: " + assistProc.ReadVolume10());

            // Must drop immediately to 0 when airflow stops
            for (var f = 0; f < 10; f++) assistProc.PushSamples(silence, 0, 256);
            Need(assistProc.ReadVolume10() == 0, "Anti-AGC breath did not release immediately on silence.");
        }

        private static void VerifyVadUtteranceSegmenter()
        {
            var vad = new LovePlusSpeechVadSegmenter();
            var utterances = new List<int>();
            vad.UtteranceCompleted += (_, count) => utterances.Add(count);

            var quiet = new float[256];
            var voiced = new float[256];
            for (var i = 0; i < 256; i++) voiced[i] = 0.15f * Mathf.Sin(i * 0.25f);

            // Short 3-frame click (< 224 ms) must be rejected
            for (var i = 0; i < 10; i++) vad.ProcessFrame(quiet, 256, 1);
            for (var i = 0; i < 4; i++) vad.ProcessFrame(voiced, 256, 22);
            for (var i = 0; i < 25; i++) vad.ProcessFrame(quiet, 256, 1);
            Need(utterances.Count == 0, "Short click triggered false VAD utterance.");

            // Normal ~0.6s speech burst followed by 0.4s silence must emit one padded utterance
            for (var i = 0; i < 36; i++) vad.ProcessFrame(voiced, 256, 24);
            for (var i = 0; i < 25; i++) vad.ProcessFrame(quiet, 256, 1);
            Need(utterances.Count == 1 && utterances[0] > 16000, "Valid speech burst did not emit VAD utterance.");
        }

        private static void VerifyShiftJisDecoderAcrossAllLplusCatalogs()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var cat = LovePlusLplusKeywordCatalog.ForGirl(girl);
                var decodedCount = 0;
                var emptySlotCount = 0;
                foreach (var kw in cat.Keywords)
                {
                    foreach (var strIdx in kw.StringIndices)
                    {
                        if (strIdx < 0) continue;
                        var reading = cat.DecodedReading(strIdx);
                        if (string.IsNullOrEmpty(reading))
                        {
                            emptySlotCount++;
                            continue;
                        }
                        decodedCount++;
                    }
                }
                Need(decodedCount > 500 && emptySlotCount <= 5,
                    $"Unexpected Shift-JIS reading counts for girl={girl}: decoded={decodedCount}, empty={emptySlotCount}");
            }
        }

        private static void VerifyBilingualPhoneticMatcherAndHallucinationGuards()
        {
            Need(LovePlusBilingualSpeechMatcher.IsLikelyHallucinationOrNoise("丸丸丸丸丸丸"), "Failed to reject char repeat hallucination.");
            Need(LovePlusBilingualSpeechMatcher.IsLikelyHallucinationOrNoise("ご視聴ありがとうございました"), "Failed to reject YouTube hallucination.");
            Need(LovePlusBilingualSpeechMatcher.IsLikelyHallucinationOrNoise("ザザザザ"), "Failed to reject 3DS garbage sink.");

            var cands = new[]
            {
                new LovePlusSpeechCandidate(1, new[] { "マナカ" }, new[] { "爱花" }),
                new LovePlusSpeechCandidate(7, new[] { "ハイチーズ" }, new[] { "来笑一个", "茄子" }),
                new LovePlusSpeechCandidate(11, new[] { "ダイスキ" }, new[] { "最喜欢你" }),
                new LovePlusSpeechCandidate(12, new[] { "アイシテル" }, new[] { "我爱你" }),
                new LovePlusSpeechCandidate(99, new[] { "ザザザ", "ガガガ" }, null, isGarbageSink: true),
            };

            // Whisper tiny phonetic drift cases observed in live audio benchmarks
            var t1 = new LovePlusBilingualTranscript("まだか", 0.7f, 0.05f, "", 0f, 1f, 10, 1);
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(t1, cands, out var m1) && m1.CandidateId == 1,
                "Failed fuzzy Japanese match 'まだか' -> 'マナカ'");

            var t2 = new LovePlusBilingualTranscript("はい、キーズ", 0.7f, 0.05f, "", 0f, 1f, 10, 2);
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(t2, cands, out var m2) && m2.CandidateId == 7,
                "Failed fuzzy Japanese match 'はい、キーズ' -> 'ハイチーズ'");

            var t3 = new LovePlusBilingualTranscript("練習、アイステル", 0.65f, 0.05f, "", 0f, 1f, 10, 3);
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(t3, cands, out var m3) && m3.CandidateId == 12,
                "Failed fuzzy Japanese match 'アイステル' -> 'アイシテル'");

            // Chinese Traditional + homophone ('艾花 最喜歡你')
            var t4 = new LovePlusBilingualTranscript("", 0f, 1f, "艾花", 0.8f, 0.05f, 10, 4);
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(t4, cands, out var m4) && m4.CandidateId == 1,
                "Failed Chinese homophone match '艾花' -> '爱花'");

            var t5 = new LovePlusBilingualTranscript("", 0f, 1f, "最喜歡妳", 0.8f, 0.05f, 10, 5);
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(t5, cands, out var m5) && m5.CandidateId == 11,
                "Failed Traditional Chinese match '最喜歡妳' -> '最喜欢你'");

            // L+ localized Chinese captions containing Japanese prolonged mark 'ー' / music note '♪'
            var lplusWakeCands = new[]
            {
                new LovePlusSpeechCandidate(201, new[] { "オーイ" }, new[] { "喂ー" }),
                new LovePlusSpeechCandidate(202, new[] { "マーナカ" }, new[] { "爱ー花♪" }),
                new LovePlusSpeechCandidate(203, new[] { "ウーン" }, new[] { "嗯ー" }),
            };
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("", 0f, 1f, "喂", 0.9f, 0.02f, 5, 6), lplusWakeCands, out var mw1, minScore: 0.69f) &&
                 mw1.CandidateId == 201,
                "Chinese '喂' failed to match L+ caption '喂ー' due to U+30FC prolonged sound mark.");
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("", 0f, 1f, "爱花", 0.9f, 0.02f, 5, 7), lplusWakeCands, out var mw2, minScore: 0.69f) &&
                 mw2.CandidateId == 202,
                "Chinese '爱花' failed to match L+ caption '爱ー花♪'.");
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("", 0f, 1f, "嗯", 0.9f, 0.02f, 5, 8), lplusWakeCands, out var mw3, minScore: 0.69f) &&
                 mw3.CandidateId == 203,
                "Chinese '嗯' failed to match L+ caption '嗯ー'.");

            // Issue #31 regression: L+ Janken (0x5a7) candidates (3 affirmative + 6 negative readings).
            // Colloquial Chinese words ("好", "可以", "行") not in the bubble captions must NEVER falsely
            // trigger the negative rejection options (0x5ab: 算了 / 够了 / イイエ / シナイ / もういい) even if
            // forced-Japanese Whisper hallucinates short negative rhymes ("もういい", "コイ", "ホイ", "シナイ", "シイ").
            var jankenCands = new[]
            {
                new LovePlusSpeechCandidate(0, new[] { "ハイ", "はい" }, new[] { "是" }),
                new LovePlusSpeechCandidate(1, new[] { "ヤル", "やる" }, new[] { "要" }),
                new LovePlusSpeechCandidate(2, new[] { "スル", "する" }, new[] { "做" }),
                new LovePlusSpeechCandidate(3, new[] { "イイエ" }, Array.Empty<string>()),
                new LovePlusSpeechCandidate(4, new[] { "ヤラナイ", "やらない" }, new[] { "算了" }),
                new LovePlusSpeechCandidate(5, new[] { "シナイ" }, Array.Empty<string>()),
                new LovePlusSpeechCandidate(6, new[] { "モウイイ", "もういい" }, new[] { "够了" }),
                new LovePlusSpeechCandidate(7, new[] { "ヤメル" }, Array.Empty<string>()),
                new LovePlusSpeechCandidate(8, new[] { "ストップ" }, Array.Empty<string>()),
                new LovePlusSpeechCandidate(-999, new[] { "ザザザ", "ガガガ", "カカカ" }, null, isGarbageSink: true),
            };
            var colloquialFalseRejectCases = new[]
            {
                new LovePlusBilingualTranscript("もういい", 0.52f, 0.25f, "好", 0.88f, 0.04f, 10, 101),
                new LovePlusBilingualTranscript("ホイ", 0.60f, 0.20f, "好", 0.85f, 0.05f, 10, 102),
                new LovePlusBilingualTranscript("コイ", 0.62f, 0.18f, "可以", 0.90f, 0.03f, 10, 103),
                new LovePlusBilingualTranscript("もういい", 0.55f, 0.22f, "可以", 0.89f, 0.04f, 10, 104),
                new LovePlusBilingualTranscript("シナイ", 0.58f, 0.20f, "行", 0.87f, 0.04f, 10, 105),
                new LovePlusBilingualTranscript("シイ", 0.75f, 0.10f, "", 0f, 1f, 10, 106),
                new LovePlusBilingualTranscript("コイ", 0.75f, 0.10f, "", 0f, 1f, 10, 107),
                new LovePlusBilingualTranscript("ヨイ", 0.75f, 0.10f, "", 0f, 1f, 10, 108),
            };
            foreach (var tr in colloquialFalseRejectCases)
            {
                Need(!LovePlusBilingualSpeechMatcher.TryMatchBilingual(tr, jankenCands, out var badMatch, minScore: 0.69f),
                    $"Colloquial utterance (zh='{tr.ChineseText}', ja='{tr.JapaneseText}') falsely matched candidate {badMatch.CandidateId} ('{badMatch.MatchedPhrase}', score={badMatch.Score:F2}).");
            }
            // Genuine affirmative & negative phrases in both Chinese and Japanese must still match cleanly.
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("はい", 0.8f, 0.05f, "是", 0.92f, 0.02f, 10, 109), jankenCands, out var okZh, minScore: 0.69f) &&
                 okZh.CandidateId == 0, "Chinese '是' failed to match Janken affirmative.");
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("もういい", 0.90f, 0.03f, "もういい", 0.40f, 0.40f, 10, 110), jankenCands, out var noJa, minScore: 0.69f) &&
                 noJa.CandidateId == 6, "Genuine Japanese 'もういい' failed to match Janken negative.");
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("", 0f, 1f, "算了", 0.91f, 0.03f, 10, 111), jankenCands, out var noZh, minScore: 0.69f) &&
                 noZh.CandidateId == 4, "Chinese '算了' failed to match Janken negative.");
        }

        private static void VerifyTravelDreamBlowDualMode()
        {
            using var mic = new LovePlusMicrophoneService { DisableHardwareMicrophoneForTests = true };
            var root = new GameObject("TripDreamBlowCheck", typeof(RectTransform));
            try
            {
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular")
                    ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                using var pres = new LovePlusTravelDreamPresentation(
                    root.GetComponent<RectTransform>(),
                    _ => 0u,
                    () => default,
                    () => 0.5f,
                    font,
                    mic);

                pres.SetBlowInputActive(true);
                Need(mic.HasAnyBlowLease, "TravelDream did not acquire blow lease when active.");
                Need(pres.ReadBlowLevel() == 0, "Expected 0 initial blow level.");

                mic.SetSyntheticBlowOverride(24);
                Need(pres.ReadBlowLevel() == 24, "TravelDream did not forward live mic blow >= 20.");

                mic.SetSyntheticBlowOverride(0);
                // Dual-mode touch fallback button must remain active and clickable
                var btn = root.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Travel Dream Blow");
                Need(btn != null && btn.gameObject.activeSelf, "TravelDream touch fallback blow button missing.");
                btn.onClick.Invoke();
                Need(pres.ReadBlowLevel() == 20 && pres.ReadBlowLevel() == 0, "TravelDream touch fallback pulse altered.");

                pres.SetBlowInputActive(false);
                Need(!mic.HasAnyBlowLease, "TravelDream did not release blow lease when deactivated.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyDream77WordBilingualCatalog()
        {
            Need(LovePlusDreamSpeechCatalog.Count == 77, "Dream speech catalog must have 77 entries.");
            var weddingPrompt = LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.WeddingToken, 1);
            Need(weddingPrompt != null, "Missing wedding dream prompt.");

            var jaVow = new LovePlusBilingualTranscript("絶対浮気はしません", 0.9f, 0.01f, "", 0f, 1f, 5, 1);
            Need(LovePlusDreamSpeechCatalog.TryMatchPrompt(jaVow, weddingPrompt, out var idxJa) && idxJa == 2,
                "Wedding vow Japanese recognition failed.");

            var zhVow = new LovePlusBilingualTranscript("", 0f, 1f, "我绝对不会出轨", 0.9f, 0.01f, 5, 2);
            Need(LovePlusDreamSpeechCatalog.TryMatchPrompt(zhVow, weddingPrompt, out var idxZh) && idxZh == 2,
                "Wedding vow Chinese recognition failed.");

            var noise = new LovePlusBilingualTranscript("ガガガガ", 0.8f, 0.1f, "", 0f, 1f, 5, 3);
            Need(!LovePlusDreamSpeechCatalog.TryMatchPrompt(noise, weddingPrompt, out _),
                "Garbage sink word was not rejected in Dream speech matching.");
        }

        private static void VerifyPhotographyBlowAnd44WordBilingualInput()
        {
            // Bilingual text & ASR recognition on the 44-word table
            Need(LovePlusPhotographyTextInput.TryRecognize("こっち", out var idJa) && idJa == 9, "Japanese exact photo word failed.");
            Need(LovePlusPhotographyTextInput.TryRecognize("看这边", out var idZh) && idZh == 9, "Chinese photo word failed.");
            Need(LovePlusPhotographyTextInput.TryRecognize("爱花", out var idManaka) && idManaka == 1, "Chinese heroine photo name failed.");
            Need(LovePlusPhotographyTextInput.TryRecognize("放轻松", out var idRelax) && idRelax == 22, "Chinese relax command failed.");
            Need(!LovePlusPhotographyTextInput.TryMatchTranscript(
                new LovePlusBilingualTranscript("ザザザ", 0.9f, 0f, "", 0f, 1f, 5, 1), out _),
                "Photography garbage sink index 29..43 leaked through TryMatchTranscript.");

            // Verify 1.5s sustained blowing & word 14 ("ワ" -> event 15) + amplitude through LovePlusPhotographyInput -> LovePlusPhotographyFeedback
            var micInput = new LovePlusPhotographyInput();
            micInput.ObserveRecognitionActive(true);
            var blowWindow = Enumerable.Repeat(24, 10).ToArray();
            micInput.Update(true, false, -1, blowWindow, 1.0f);
            Need(!micInput.SustainedAmplitude, "1.0s blow prematurely set SustainedAmplitude.");
            micInput.Update(true, false, -1, blowWindow, 0.6f);
            Need(micInput.SustainedAmplitude, "1.6s blow >= 20 did not set SustainedAmplitude.");

            micInput.Update(true, true, 14, blowWindow, 0.05f); // zeroBasedId 14 = "ワ"/"哇" -> RecognizedEvent 15
            Need(micInput.EventFifteenWithAmplitude, "Word 14 ('ワ'/'哇') + amplitude did not set EventFifteenWithAmplitude.");

            // Issue #49 regression: feed live SustainedAmplitude (1380->1381->1382) and
            // EventFifteenWithAmplitude (1330->1331) end-to-end through LovePlusPhotographyFeedback.Step
            // in New Year / Hatsumode 903 pose = 8 across all 3 heroines without throwing NotSupportedException.
            for (var girl = 0; girl < 3; girl++)
            {
                var fb = new LovePlusPhotographyFeedback(girl, 0, 2, 8, 180);
                fb.Decision.Flags[0] = 2;
                var sawBlow = false;
                var returnedAfterBlow = false;
                for (var frame = 0; frame < 240; frame++)
                {
                    fb.Step(new LovePlusPhotographyFeedback.Input
                    {
                        Seconds = 1f / 60f,
                        HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                        HipPosition = new float[] { 0, 150, 0 },
                        CameraPosition = new float[] { 0, 150, 200 },
                        CameraTarget = new float[] { 0, 150, 0 },
                        SustainedAmplitude = frame == 0,
                        Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true),
                    });
                    if (fb.Action.CurrentAction == 380) sawBlow = true;
                    if (sawBlow && (fb.ActionNumber == 20 || fb.ActionNumber == 40 || fb.ActionNumber == 110 || fb.ActionNumber == 120))
                    {
                        returnedAfterBlow = true;
                        break;
                    }
                }
                Need(sawBlow && returnedAfterBlow, $"Heroine {girl} pose 8 failed to execute 1380->1381->1382 blow feedback.");

                // Reset cooldown and verify word #15 ('ワ'/'哇') + amplitude -> 1330 -> 1331 -> Idle
                fb.Action.SpeechCooldown = 0f;
                fb.Clock.SpeechCooldown = 0f;
                fb.Recognize(14);
                var sawStartle = false;
                var returnedAfterStartle = false;
                for (var frame = 0; frame < 300; frame++)
                {
                    fb.Step(new LovePlusPhotographyFeedback.Input
                    {
                        Seconds = 1f / 60f,
                        HeadMatrix = new float[] { 1, 0, 0, 0, 0, 1, 0, 150, 0, 0, 1, 0, 0, 0, 0, 1 },
                        HipPosition = new float[] { 0, 150, 0 },
                        CameraPosition = new float[] { 0, 150, 200 },
                        CameraTarget = new float[] { 0, 150, 0 },
                        EventFifteenWithAmplitude = frame == 0,
                        Model = new LovePlusPhotographyActionWait.ModelStatus(true, true, true),
                    });
                    if (fb.Action.CurrentAction == 330) sawStartle = true;
                    if (sawStartle && (fb.ActionNumber == 20 || fb.ActionNumber == 40 || fb.ActionNumber == 110 || fb.ActionNumber == 120))
                    {
                        returnedAfterStartle = true;
                        break;
                    }
                }
                Need(sawStartle && returnedAfterStartle && fb.LastRecognitionAction == 330,
                    $"Heroine {girl} pose 8 failed to execute 1330->1331 startle feedback.");
            }
        }

        private static void VerifyLplusConversationVoiceSelection()
        {
            var game = new ScenarioGameState();
            LovePlusLplusHomeSession.InitializeNewSave(game);
            LovePlusLplusSettings.EnableVoiceRecognitionForFirstVoicePortUse(game);
            var shared = game.LplusShared;
            Need((shared.Flags & 0x100000u) == 0u, "First voice-port migration did not enable L+ voice option bit 0x100000.");
            var now = new DateTime(2026, 11, 16, 19, 0, 0);
            var catalog = LovePlusLplusKeywordCatalog.ForGirl(0);
            var qualified = catalog.Keywords
                .Where(x => (x.Flags & 0x45) == 0x45 && (x.Flags & 0x20) == 0 && x.ScriptToken != 0 && x.StringIndices.Any(i => i >= 0))
                .Select(x => (ushort)x.Id)
                .ToArray();

            var kwSession = new LovePlusLplusKeywordSession(catalog, new LovePlusLplusKeywordSession.Inputs
            {
                Clock = () => now,
                ReadMode = () => 0,
                ReadChannel = () => 0,
                ReadSharedFlags = () => shared.Flags,
                NextRandom = _ => 0,
                Query = (_, _) => qualified,
            });
            Need(kwSession.Prepare(), "L+ keyword session failed to prepare qualified candidates.");
            var voiceCands = kwSession.BuildVoiceCandidates(false, out var jaHint, out var zhHint);
            Need(voiceCands.Count > 1 && (!string.IsNullOrEmpty(jaHint) || !string.IsNullOrEmpty(zhHint)),
                "L+ BuildVoiceCandidates produced no recognizable groups.");

            var firstActive = voiceCands.First(c => !c.IsGarbageSink);
            // Verify L+ setting toggle (0x100000) actively gates voice keyword selection!
            shared.ObserveBits(0x30, 0x100000, 0x100000);
            Need(!kwSession.CanRecognizeVoiceChoice(firstActive.Id),
                "Disabling L+ voice option (0x100000) did not block CanRecognizeVoiceChoice.");
            shared.ObserveBits(0x30, 0x100000, 0);

            if (firstActive.ChinesePhrases.Length > 0)
            {
                var trZh = new LovePlusBilingualTranscript("", 0f, 1f, firstActive.ChinesePhrases[0], 0.9f, 0.01f, 5, 1);
                Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(trZh, voiceCands, out var matched) &&
                     matched.CandidateId >= 0 && kwSession.CanRecognizeVoiceChoice(matched.CandidateId),
                    "L+ Chinese voice phrase failed to match candidate group.");
            }
            Need(kwSession.ChooseRecognizedVoice(firstActive.Id) && kwSession.CurrentId != -1,
                "ChooseRecognizedVoice did not select keyword when L+ voice option is enabled.");

            // Issue #31 Part B regression: actual L+ Janken (0x5a7 -> BuildSuccessors) supports colloquial
            // Chinese affirmatives ("好", "好的", "好啊", "可以", "行", "嗯"), blocks negated phrases
            // ("不好", "不可以", "不行", "不是", "不要"), and normalizes mistranslated イイエ ("好啊" -> "不是").
            var allIds = catalog.Keywords.Where(x => (x.Flags & 0x20) == 0).Select(x => (ushort)x.Id).ToArray();
            var jankenSession = new LovePlusLplusKeywordSession(catalog, new LovePlusLplusKeywordSession.Inputs
            {
                Clock = () => now,
                ReadMode = () => 2,
                ReadChannel = () => 0,
                ReadSharedFlags = () => shared.Flags,
                NextRandom = _ => 0,
                Query = (_, _) => allIds,
                ProcessPresent = true,
            });
            jankenSession.SetKeywordMode(2); // Original feedback type 55 sets KeywordMode = 2 on Janken 0x5a7.
            Need(jankenSession.RequestKind(8) && jankenSession.BuildSuccessors(),
                "Janken 0x5a7 failed to build L+ successor choices.");
            var realJankenCands = jankenSession.BuildVoiceCandidates(false, out var jankenJaHint, out var jankenZhHint);
            Need(!jankenJaHint.Contains("シナイ") && !jankenJaHint.Contains("イイエ") && !jankenJaHint.Contains("ストップ") &&
                 jankenZhHint.Contains("好") && jankenZhHint.Contains("可以") && jankenZhHint.Contains("行"),
                $"Janken voice hints were not normalized/enriched: ja='{jankenJaHint}', zh='{jankenZhHint}'.");
            foreach (var colloquialYes in new[] { "好", "好的", "好啊", "可以", "行", "嗯", "是", "要", "做" })
            {
                var tr = new LovePlusBilingualTranscript("もういい", 0.50f, 0.25f, colloquialYes, 0.90f, 0.03f, 8, 200);
                Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(tr, realJankenCands, out var hitYes) &&
                     hitYes.CandidateId >= 0 && hitYes.CandidateId <= 2,
                    $"Colloquial Chinese affirmative '{colloquialYes}' did not match Janken affirmative (got id={hitYes.CandidateId}, phrase='{hitYes.MatchedPhrase}').");
            }
            foreach (var negated in new[] { "不好", "不可以", "不行", "不是", "不要", "算了", "够了" })
            {
                var tr = new LovePlusBilingualTranscript("", 0f, 1f, negated, 0.90f, 0.03f, 8, 210);
                var matchedNeg = LovePlusBilingualSpeechMatcher.TryMatchBilingual(tr, realJankenCands, out var hitNeg);
                Need(!matchedNeg || hitNeg.CandidateId >= 3,
                    $"Negated Chinese '{negated}' falsely matched Janken affirmative {hitNeg.CandidateId} ('{hitNeg.MatchedPhrase}').");
            }

            // Verify 0x81 -> 0x82 (ハイ / 是) vs 0x83 (イイエ / いいえ -> normalized from "好啊" to "不是")
            typeof(LovePlusLplusKeywordSession)
                .GetProperty(nameof(LovePlusLplusKeywordSession.CurrentId))
                .SetValue(jankenSession, (short)0x81);
            Need(jankenSession.BuildSuccessors(), "Prompt 0x81 failed to build L+ Yes/No successor choices.");
            var yesNoCands = jankenSession.BuildVoiceCandidates(false, out _, out var yesNoZhHint);
            Need(yesNoZhHint.Contains("不是") && !yesNoZhHint.Contains("好啊"),
                $"Mistranslated イイエ ('好啊') was not normalized to '不是': zhHint='{yesNoZhHint}'.");
            Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(
                     new LovePlusBilingualTranscript("", 0f, 1f, "好啊", 0.91f, 0.02f, 8, 220), yesNoCands, out var yesHit) &&
                 yesHit.CandidateId == 0,
                "Speaking '好啊' on 0x81 Yes/No prompt failed to select ハイ affirmative.");

            // Verify 7-frame top-right VoiceRecognitionIndicator creation, world-center L+ alignment & frame cycling
            var canvasGo = new GameObject("MicIconTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvasRect = (RectTransform)canvasGo.transform;
                canvasRect.sizeDelta = new Vector2(240f, 520f);
                var ind = LovePlusVoiceRecognitionIndicator.Attach(canvasRect);
                Need(!ind.IsShowing, "VoiceRecognitionIndicator should start hidden.");
                var targetWorld = canvasRect.TransformPoint(new Vector3(100f, 212f, 0f));
                ind.SetStateWorldCenter(targetWorld, iconSize: 24f);
                var iconTransform = ind.transform.Find("Com_Mike_Ico_Anm") as RectTransform;
                Need(ind.IsShowing && ind.CurrentFrameIndex == 0 && iconTransform != null &&
                     Mathf.Abs(iconTransform.position.y - targetWorld.y) < 0.01f &&
                     Mathf.Abs(iconTransform.position.x - targetWorld.x) < 0.01f,
                    "VoiceRecognitionIndicator SetStateWorldCenter did not align horizontally with L+ HUD row.");
                ind.SetDebugTranscript(true, "爱花 (✓)");
                var bannerTransform = ind.transform.Find("Voice Debug Transcript Banner") as RectTransform;
                Need(ind.IsDebugTranscriptShowing && ind.DebugTranscriptText == "爱花 (✓)" && bannerTransform != null &&
                     bannerTransform.anchoredPosition.y < iconTransform.anchoredPosition.y - 10f,
                    "VoiceRecognitionIndicator debug transcript banner did not appear directly below mic icon.");
                ind.SetState(true, 41f, rightInset: 38f, iconSize: 24f);
                Need(Mathf.Abs(iconTransform.anchoredPosition.x + 38f) < 0.01f &&
                     Mathf.Abs(iconTransform.anchoredPosition.y + 41f) < 0.01f &&
                     Mathf.Abs(bannerTransform.anchoredPosition.x + 38f) < 0.01f &&
                     Mathf.Abs(bannerTransform.anchoredPosition.y + 67f) < 0.01f,
                    "VoiceRecognitionIndicator top-right offset left of fast-forward button failed.");
                ind.SetState(false, 41f);
                Need(!ind.IsShowing && !ind.IsDebugTranscriptShowing, "VoiceRecognitionIndicator did not hide.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }
        }

        private static void VerifyScriptRecognitionVoiceAllNineModes()
        {
            var rec = new LovePlusScriptRecognitionVoiceSession();
            rec.Initialize();

            // Nene Mode 0: [1]ネネサン / [8]アネガサキセンパイ -> RecVoiceIndex 1; [2]ネネ -> RecVoiceIndex 2
            rec.ConfigureDictionary(girlSelector: 2, dictMode: 0, minScore: 20);
            rec.StartListening();
            Need(rec.TryMatchTranscript(new LovePlusBilingualTranscript("姉ヶ崎先輩", 0.9f, 0f, "", 0f, 1f, 5, 1), "", "", out var nenePolite) &&
                 nenePolite.RecVoiceIndex == 1u && nenePolite.RecVoiceWordIndex == 7u,
                "Nene Mode 0 polite senpai calling did not map to subblock 1 / word 7.");
            Need(rec.TryMatchTranscript(new LovePlusBilingualTranscript("", 0f, 1f, "宁宁", 0.9f, 0f, 5, 2), "", "", out var neneCasual) &&
                 neneCasual.RecVoiceIndex == 2u && neneCasual.RecVoiceWordIndex == 1u,
                "Nene Mode 0 casual Chinese calling did not map to subblock 2 / word 1.");

            // Rinko Mode 2: 9 calling names -> RecVoiceIndex 1, RecVoiceWordIndex 0..8
            rec.ConfigureDictionary(girlSelector: 1, dictMode: 2, minScore: 20);
            Need(rec.TryMatchTranscript(new LovePlusBilingualTranscript("", 0f, 1f, "小凛", 0.9f, 0f, 5, 3), "", "", out var rinkoNick) &&
                 rinkoNick.RecVoiceIndex == 1u && rinkoNick.RecVoiceWordIndex == 6u,
                "Rinko Mode 2 '小凛' did not map to wordIndex 6 (リンチャン).");

            // Mode 3: Dynamic player custom Chinese name (including homophone tolerance!)
            rec.ConfigureDictionary(girlSelector: 0, dictMode: 3, minScore: 20);
            Need(rec.TryMatchTranscript(new LovePlusBilingualTranscript("", 0f, 1f, "李晓明", 0.9f, 0f, 5, 4), "李小明", "リショウメイ", out var playerOut) &&
                 playerOut.RecVoiceIndex == 1u,
                "Mode 3 dynamic player name failed Chinese homophone match ('李晓明' -> '李小明').");

            // Modes 4..8 shouting (Manaka)
            for (var mode = 4; mode <= 8; mode++)
            {
                rec.ConfigureDictionary(girlSelector: 0, dictMode: mode, minScore: 20);
                var sampleZh = mode switch
                {
                    4 => "爱花我爱你",
                    5 => "爱花对不起",
                    6 => "不会再犯了请原谅我",
                    7 => "我最喜欢爱花",
                    _ => "喜欢你喜欢你喜欢你",
                };
                Need(rec.TryMatchTranscript(new LovePlusBilingualTranscript("", 0f, 1f, sampleZh, 0.9f, 0f, 5, mode), "", "", out var shout) &&
                     shout.RecVoiceIndex == 1u,
                    $"ScriptRecognitionVoice Mode {mode} Chinese phrase failed.");
            }

            // Verify VM push-order [minScore, dictMode, girlSelector] via ConfigureLiveScriptVoiceRecognition (651)
            var bootGo = new GameObject("VoiceRec651OrderCheck");
            try
            {
                var instFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var boot = bootGo.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetProperty("ForceScriptVoiceRecognitionInTests", instFlags).SetValue(boot, true);
                typeof(LovePlusDemoBootstrap).GetField("gameSettings", instFlags)
                    .SetValue(boot, new LovePlusGameSettingsState { EnableVoiceRecognition = true });
                var bootMic = (LovePlusMicrophoneService)typeof(LovePlusDemoBootstrap)
                    .GetMethod("EnsureMicrophoneService", instFlags).Invoke(boot, null);
                bootMic.Asr.TestTranscriberOverride = (_, __, ___, ____) =>
                    new LovePlusBilingualTranscript("ごめんなさい", 0.9f, 0f, "对不起", 0.9f, 0f, 1.0, 1);

                var registry = new NativeCommandRegistry();
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureLiveScriptVoiceRecognition", instFlags)
                    .Invoke(boot, new object[] { registry });
                var ir = new ScenarioObjectIr
                {
                    index = 0,
                    route = new ScenarioDispatchRoute(),
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L0",
                            offset = 0,
                            operations = new[]
                            {
                                new ScenarioOperation
                                {
                                    op = "call_native",
                                    function = "setRecVoiceDict",
                                    function_id = 651,
                                    argument_count = 3,
                                    source_offsets = new[] { 0, 6 },
                                    arguments = new[]
                                    {
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 20 } },
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 6 } },
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 2 } },
                                    },
                                },
                            },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 },
                            },
                            terminator = new ScenarioTerminator { op = "end_stream" },
                        },
                    },
                };
                var vm = new ScenarioRuntime(new ScenarioGameState(), registry);
                var status = vm.Start(ir, 0);
                Need(status == ScenarioRuntimeStatus.Completed, "Synthetic 651 VM test did not complete: " + vm.Error);

                var activeRec = (LovePlusScriptRecognitionVoiceSession)typeof(LovePlusDemoBootstrap)
                    .GetField("activeScriptRecVoice", instFlags)
                    .GetValue(boot);
                Need(activeRec != null && activeRec.MinScore == 20 && activeRec.ActiveMode == 6 && activeRec.ActiveGirl == 2,
                    "Command 651 did not decode vm_push_order [minScore=20, mode=6, girl=2].");

                // Regression: StoryRecovery overlays ConfigureStoryRecoveryResponses on top of
                // ConfigureLiveScriptVoiceRecognition. Command 655 MUST NOT suspend on
                // script-rec-voice:wait (which PlayStoryRecovery does not handle); 656 must suspend
                // on reset-penalty:response with group=6.
                var recoveryRegistry = new NativeCommandRegistry();
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureLiveScriptVoiceRecognition", instFlags)
                    .Invoke(boot, new object[] { recoveryRegistry });
                typeof(LovePlusDemoBootstrap).GetMethod("ConfigureStoryRecoveryResponses",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { recoveryRegistry });
                var recoveryIr = new ScenarioObjectIr
                {
                    index = 0,
                    route = new ScenarioDispatchRoute(),
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L0",
                            offset = 0,
                            operations = new[]
                            {
                                new ScenarioOperation { op = "call_native", function = "initRecVoice", function_id = 649, argument_count = 0, source_offsets = new[] { 0, 2 }, arguments = Array.Empty<ScenarioArgument>() },
                                new ScenarioOperation
                                {
                                    op = "call_native", function = "setRecVoiceDict", function_id = 651, argument_count = 3, source_offsets = new[] { 2, 8 },
                                    arguments = new[]
                                    {
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 20 } },
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 6 } },
                                        new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 0 } },
                                    },
                                },
                                new ScenarioOperation { op = "call_native", function = "startRecVoice", function_id = 652, argument_count = 0, source_offsets = new[] { 8, 10 }, arguments = Array.Empty<ScenarioArgument>() },
                                new ScenarioOperation
                                {
                                    op = "call_native", function = "setRecVoiceTimer", function_id = 654, argument_count = 1, source_offsets = new[] { 10, 12 },
                                    arguments = new[] { new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = 10 } } },
                                },
                                new ScenarioOperation { op = "call_native", function = "waitRecVoice", function_id = 655, argument_count = 0, source_offsets = new[] { 12, 14 }, arguments = Array.Empty<ScenarioArgument>() },
                                new ScenarioOperation { op = "call_native", function = "getRecVoiceIndex", function_id = 656, argument_count = 0, source_offsets = new[] { 14, 16 }, arguments = Array.Empty<ScenarioArgument>() },
                            },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 },
                            },
                            terminator = new ScenarioTerminator { op = "end_stream" },
                        },
                    },
                };
                var recoveryVm = new ScenarioRuntime(new ScenarioGameState(), recoveryRegistry);
                var recoveryStatus = recoveryVm.Start(recoveryIr, 0);
                Need(recoveryStatus == ScenarioRuntimeStatus.Suspended &&
                     recoveryVm.PendingTicket != null &&
                     recoveryVm.PendingTicket.Label == "reset-penalty:response" &&
                     recoveryVm.PendingTicket.Payload == 6u,
                    $"StoryRecovery 649..656 suspended unexpectedly: status={recoveryStatus}, ticket={recoveryVm.PendingTicket}, err={recoveryVm.Error}");
                var resumed = recoveryVm.Resume(recoveryVm.PendingTicket, 1u);
                Need(resumed == ScenarioRuntimeStatus.Completed,
                    "StoryRecovery 656 resume did not complete cleanly: " + recoveryVm.Error);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bootGo);
            }
        }

        private static void VerifySettingsUiAndIosPlistPostprocessor()
        {
            // 1. Settings persistence
            var ints = new Dictionary<string, int>();
            var floats = new Dictionary<string, float>();
            var strings = new Dictionary<string, string>();
            var defaults = new LovePlusGameSettingsState();
            Need(defaults.MicrophoneSensitivity == LovePlusGameSettingsState.DefaultMicrophoneSensitivity &&
                 defaults.MicrophoneSensitivity == 3 &&
                 defaults.EnableMicrophoneBlow &&
                 defaults.EnableVoiceRecognition &&
                 !defaults.ShowDebugVoiceTranscript,
                "Default voice/mic settings must enable blow+voice with high sensitivity (3) and debug transcript off.");
            var state = new LovePlusGameSettingsState
            {
                EnableMicrophoneBlow = false,
                EnableVoiceRecognition = false,
                MicrophoneSensitivity = 4,
                ShowDebugVoiceTranscript = true,
            };
            var storeFlags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            var saveMethod = typeof(LovePlusGameSettingsStore).GetMethods(storeFlags).Single(m => m.Name == "Save");
            var loadMethod = typeof(LovePlusGameSettingsStore).GetMethods(storeFlags).Single(m => m.Name == "Load");
            saveMethod.Invoke(null, new object[]
            {
                state,
                new Action<string, int>((k, v) => ints[k] = v),
                new Action<string, float>((k, v) => floats[k] = v),
                new Action<string>(k => { ints.Remove(k); floats.Remove(k); strings.Remove(k); }),
                new Action(() => { }),
                new Action<string, string>((k, v) => strings[k] = v),
            });
            var reloaded = (LovePlusGameSettingsState)loadMethod.Invoke(null, new object[]
            {
                new Func<string, int, int>((k, d) => ints.TryGetValue(k, out var v) ? v : d),
                new Func<string, float, float>((k, d) => floats.TryGetValue(k, out var v) ? v : d),
                new Func<string, bool>(k => ints.ContainsKey(k) || floats.ContainsKey(k) || strings.ContainsKey(k)),
                new Func<string, string, string>((k, d) => strings.TryGetValue(k, out var v) ? v : d),
            });
            Need(!reloaded.EnableMicrophoneBlow && !reloaded.EnableVoiceRecognition &&
                 reloaded.MicrophoneSensitivity == 4 && reloaded.ShowDebugVoiceTranscript,
                "EnableMicrophoneBlow / EnableVoiceRecognition / ShowDebugVoiceTranscript persistence failed.");

            // 2. Settings overlay Voice Mic subpage
            using var mic = new LovePlusMicrophoneService { DisableHardwareMicrophoneForTests = true };
            var canvasGo = new GameObject("VoiceSettingsCheckCanvas", typeof(RectTransform), typeof(Canvas));
            var hostGo = new GameObject("VoiceSettingsCheckHost");
            try
            {
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular")
                    ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var uiState = new LovePlusGameSettingsState();
                var overlay = hostGo.AddComponent<LovePlusGameSettingsOverlay>();
                overlay.MicrophoneServiceProvider = () => mic;
                overlay.Initialize(canvasGo.transform, font, uiState, _ => { });
                overlay.Show(() => { });

                var openBtn = canvasGo.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Voice Mic Settings");
                Need(openBtn != null, "Voice Mic Settings button missing from Sound Display Page.");
                openBtn.onClick.Invoke();

                var subpage = canvasGo.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Voice Mic Settings Page");
                Need(subpage != null && subpage.gameObject.activeInHierarchy, "Voice Mic Settings Page did not open.");
                Need(mic.HasAnyBlowLease, "Opening Voice Mic Settings Page did not start live meter lease.");

                var blowOff = subpage.GetComponentsInChildren<Button>(true).First(b => b.name == "Mic Blow Off");
                blowOff.onClick.Invoke();
                Need(!uiState.EnableMicrophoneBlow, "Mic Blow Off toggle did not update state.");

                var voiceOff = subpage.GetComponentsInChildren<Button>(true).First(b => b.name == "Voice Rec Off");
                voiceOff.onClick.Invoke();
                Need(!uiState.EnableVoiceRecognition, "Voice Rec Off toggle did not update state.");

                overlay.Back();
                Need(!subpage.gameObject.activeInHierarchy && !mic.HasAnyBlowLease,
                    "Leaving Voice Mic Settings Page did not stop live meter lease.");

                // Verify Debug Menu Voice & Blow Test entry, voice transcript toggle, and standalone settings roundtrip
                var debugOpened = false;
                overlay.ShowDebugMenu(LovePlusGameSettingsHost.Title, () => { }, null, null, null, null);
                var debugTranscriptBtn = canvasGo.GetComponentsInChildren<Button>(true)
                    .FirstOrDefault(b => b.name == "Debug Voice Transcript Toggle");
                Need(debugTranscriptBtn != null, "Debug Voice Transcript Toggle missing from Debug Menu.");
                debugTranscriptBtn.onClick.Invoke();
                Need(uiState.ShowDebugVoiceTranscript, "Debug Voice Transcript Toggle did not enable ShowDebugVoiceTranscript.");
                debugTranscriptBtn.onClick.Invoke();
                Need(!uiState.ShowDebugVoiceTranscript, "Debug Voice Transcript Toggle did not disable ShowDebugVoiceTranscript.");
                overlay.ConfigureVoiceBlowEntry(() => debugOpened = true);
                var debugVoiceBtn = canvasGo.GetComponentsInChildren<Button>(true)
                    .FirstOrDefault(b => b.name == "Debug Voice Blow Test");
                Need(debugVoiceBtn != null && debugVoiceBtn.gameObject.activeInHierarchy,
                    "Debug Voice Blow Test button missing or inactive in UI Debug Menu.");
                debugVoiceBtn.onClick.Invoke();
                Need(debugOpened, "Clicking Debug Voice Blow Test did not invoke its configured callback.");
                overlay.HideImmediately();

                var standaloneReturned = false;
                overlay.ShowVoiceMicStandalone(LovePlusGameSettingsHost.Title, () => standaloneReturned = true);
                Need(subpage.gameObject.activeInHierarchy && mic.HasAnyBlowLease,
                    "ShowVoiceMicStandalone did not open Voice Mic Settings Page with meter lease.");
                overlay.Back();
                Need(standaloneReturned && !overlay.IsVisible && !mic.HasAnyBlowLease,
                    "Backing out of ShowVoiceMicStandalone did not close overlay and invoke return callback.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hostGo);
                UnityEngine.Object.DestroyImmediate(canvasGo);
            }

            // 2b. Verify 8 Debug Test Scene descriptors & ASR LastTranscriptSummary
            var debugEntriesField = typeof(LovePlusDemoBootstrap).GetField(
                "VoiceBlowDebugEntries",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            var debugEntriesArray = debugEntriesField?.GetValue(null) as Array;
            Need(debugEntriesArray != null && debugEntriesArray.Length == 8,
                "Expected 8 representative Voice & Blow debug test entries.");
            using (var asr = new LovePlusOfflineAsrEngine())
            {
                asr.InjectTranscript("大好き", "最喜欢你", 0.96f);
                Need(!string.IsNullOrEmpty(asr.LastTranscriptSummary) &&
                     asr.LastTranscriptSummary.Contains("最喜欢你"),
                    "LastTranscriptSummary did not record injected bilingual transcript.");
                asr.ClearLastTranscriptSummary();
                Need(string.IsNullOrEmpty(asr.LastTranscriptSummary),
                    "ClearLastTranscriptSummary did not reset summary.");
            }

            // 3. iOS Info.plist NSMicrophoneUsageDescription postprocessor
            var tempPlist = Path.Combine(Path.GetTempPath(), "loveplus-plist-" + Guid.NewGuid().ToString("N") + ".plist");
            try
            {
                File.WriteAllText(tempPlist,
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict></dict></plist>");
                LovePlusIosPhotoLibraryPostprocessor.EnsurePhotoLibraryKeys(tempPlist);
                var plistContent = File.ReadAllText(tempPlist);
                Need(plistContent.Contains("NSMicrophoneUsageDescription"),
                    "iOS Info.plist postprocessor did not inject NSMicrophoneUsageDescription.");
                Need(plistContent.Contains("UISupportedInterfaceOrientations") &&
                     plistContent.Contains("UISupportedInterfaceOrientations~ipad") &&
                     plistContent.Contains("UIInterfaceOrientationPortrait") &&
                     plistContent.Contains("UIInterfaceOrientationLandscapeLeft") &&
                     plistContent.Contains("UIInterfaceOrientationLandscapeRight"),
                    "iOS Info.plist postprocessor did not inject Portrait + Landscape supported orientations.");
                Need(plistContent.Contains("CADisableMinimumFrameDurationOnPhone"),
                    "iOS Info.plist postprocessor did not inject CADisableMinimumFrameDurationOnPhone for 120Hz ProMotion.");
            }
            finally
            {
                if (File.Exists(tempPlist)) File.Delete(tempPlist);
            }
        }

        private static void VerifyStage1QuickWinContracts()
        {
            // 1. ScriptRecognitionVoice MinScore scaling & modes 4..8 loudness gating + Mode 2 full 9 touch options
            var rec = new LovePlusScriptRecognitionVoiceSession();
            rec.Initialize();
            rec.ConfigureDictionary(girlSelector: 0, dictMode: 2, minScore: 20);
            _ = rec.BuildCandidates("", "", out _, out var mode2Touches, out _, out _);
            Need(mode2Touches.Count == 9 && mode2Touches[8].Outcome.RecVoiceWordIndex == 8u,
                "Mode 2 touch options did not expose all 9 calling names (0..8).");

            rec.ConfigureDictionary(girlSelector: 0, dictMode: 4, minScore: 20);
            var quietConfession = new LovePlusBilingualTranscript("", 0f, 1f, "爱花我爱你", 0.95f, 0f, 5.0, 1, peakAmplitude: 0.02f, nativePeakVolume: 8);
            Need(!rec.TryMatchTranscript(quietConfession, "", "", out _, out var rejectedLowVol) && rejectedLowVol,
                "Confession mode 4 did not reject quiet whisper below loudness threshold.");

            var loudConfession = new LovePlusBilingualTranscript("", 0f, 1f, "爱花我爱你", 0.95f, 0f, 5.0, 2, peakAmplitude: 0.16f, nativePeakVolume: 42);
            Need(rec.TryMatchTranscript(loudConfession, "", "", out var loudOut, out rejectedLowVol) && !rejectedLowVol && loudOut.RecVoiceIndex == 1u,
                "Confession mode 4 rejected a sufficiently loud utterance.");

            rec.ConfigureDictionary(girlSelector: 0, dictMode: 0, minScore: 20);
            var quietNormalCall = new LovePlusBilingualTranscript("", 0f, 1f, "爱花", 0.95f, 0f, 5.0, 3, peakAmplitude: 0.02f, nativePeakVolume: 8);
            Need(rec.TryMatchTranscript(quietNormalCall, "", "", out var quietCallOut) && quietCallOut.RecVoiceIndex == 2u,
                "Normal calling mode 0 should not require shouting loudness.");

            rec.ConfigureDictionary(girlSelector: 0, dictMode: 0, minScore: 60);
            Need(rec.EffectiveMatchThreshold > 0.84f,
                "High script MinScore=60 did not raise EffectiveMatchThreshold.");

            // 2. L+ dynamic Lover calling name (HerName) & Kind==2 unrecognized voice fallback
            var lplusCat = LovePlusLplusKeywordCatalog.ForGirl(0);
            var callAndFallbackIds = lplusCat.Keywords
                .Where(k => k.StringIndices.Contains((short)1) || k.StringIndices.Contains((short)-1))
                .Take(16)
                .Select(k => unchecked((ushort)k.Id))
                .ToArray();
            using (var kw = new LovePlusLplusKeywordSession(lplusCat, new LovePlusLplusKeywordSession.Inputs
            {
                ReadMode = () => 0,
                ReadChannel = () => 0,
                ReadSharedFlags = () => 0u,
                Clock = () => new DateTime(2026, 6, 1, 12, 0, 0),
                NextRandom = _ => 0,
                Query = (_, _) => callAndFallbackIds,
                ReadCallingNameAliases = () => (new[] { "マナチャン" }, new[] { "爱酱", "小爱花" }),
            }))
            {
                Need(kw.Prepare(), "L+ keyword session failed to prepare calling/fallback fixture.");
                var cands = kw.BuildVoiceCandidates(false, out _, out _);
                var nickTr = new LovePlusBilingualTranscript("", 0f, 1f, "爱酱", 0.95f, 0.01f, 5.0, 10);
                Need(LovePlusBilingualSpeechMatcher.TryMatchBilingual(nickTr, cands, out var nickMatch, minScore: 0.69f) &&
                     nickMatch.CandidateId >= 0 && kw.CanRecognizeVoiceChoice(nickMatch.CandidateId),
                    "L+ dynamic Lover calling name ('爱酱') did not match heroine calling-name group.");

                if (kw.CanRecognizeUnrecognizedVoiceChoice())
                {
                    Need(kw.ChooseUnrecognizedVoice() && kw.CurrentId != -1,
                        "L+ Kind==2 ChooseUnrecognizedVoice fallback did not select a keyword.");
                }
            }

            // 3. SoundFontPcm verified buffer SHA-256 caching
            var pcmBytes = new byte[32];
            for (var i = 0; i < pcmBytes.Length; i++) pcmBytes[i] = (byte)(i * 7 + 3);
            string Sha(byte[] b, int off, int len)
            {
                using var d = System.Security.Cryptography.SHA256.Create();
                return BitConverter.ToString(d.ComputeHash(b, off, len)).Replace("-", "").ToLowerInvariant();
            }
            var fontMeta = new LovePlusRandomSoundFontData
            {
                bytes = pcmBytes.Length,
                sample_data_offset = 8,
                sample_data_bytes = 16,
                sample_frame_count = 8,
                sha256 = Sha(pcmBytes, 0, pcmBytes.Length),
                sample_pcm_sha256 = Sha(pcmBytes, 8, 16),
            };
            var beforeHashes = LovePlusSoundFontPcm.LastHashComputationCountForTests;
            using (var sf1 = new LovePlusSoundFontPcm(fontMeta, pcmBytes))
            {
                var afterFirst = LovePlusSoundFontPcm.LastHashComputationCountForTests;
                Need(afterFirst == beforeHashes + 2, "First SoundFontPcm construction must compute 2 SHA-256 digests.");
                using var sf2 = new LovePlusSoundFontPcm(fontMeta, pcmBytes);
                Need(LovePlusSoundFontPcm.LastHashComputationCountForTests == afterFirst,
                    "Second SoundFontPcm construction on same verified buffer recomputed SHA-256.");
            }

            // 4. Per-slot wallpaper isolation, source photo auto-reset, 200/120 photo separation & gallery clear guard
            var tempRoot = Path.Combine(Path.GetTempPath(), "loveplus-stage1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var tinyPng = new Texture2D(2, 2, TextureFormat.RGB24, false);
                byte[] pngBytes;
                try
                {
                    tinyPng.SetPixels(new[] { Color.white, Color.cyan, Color.magenta, Color.yellow });
                    tinyPng.Apply();
                    pngBytes = tinyPng.EncodeToPNG();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tinyPng);
                }

                var wp1 = LovePlusRoomWallpaperStore.ForSlot(tempRoot, "save01");
                var wp2 = LovePlusRoomWallpaperStore.ForSlot(tempRoot, "save02");
                var photoId = Guid.NewGuid().ToString("N");
                wp1.Save(pngBytes, photoId);
                Need(wp1.HasWallpaper && !wp2.HasWallpaper && wp1.ReadSourcePhotoId() == photoId,
                    "RoomWallpaperStore failed to isolate save01 from save02 or record sourcePhotoId.");
                Need(!wp1.DeleteIfSourcePhoto(Guid.NewGuid().ToString("N")) && wp1.HasWallpaper,
                    "DeleteIfSourcePhoto deleted wallpaper on non-matching photo ID.");
                Need(wp1.DeleteIfSourcePhoto(photoId) && !wp1.HasWallpaper,
                    "DeleteIfSourcePhoto failed to clear wallpaper when its source photo was deleted.");

                var albumDir = Path.Combine(tempRoot, "album");
                var album = new LovePlusPhotoAlbum(albumDir);
                var camRec = album.Save(pngBytes, new DateTime(2026, 6, 1, 10, 0, 0), 0, 2, 2, "original-story-camera");
                var mailRec = album.Save(pngBytes, new DateTime(2026, 6, 1, 10, 5, 0), 0, 2, 2, "original-story-camera");
                album.SetPhotoMail(mailRec.id, true);
                Need(album.CountEntries() == 2 && album.CountCameraPhotographs() == 1 && album.CountPhotoMailEntries() == 1,
                    $"Camera/PhotoMail independent counting failed: total={album.CountEntries()}, cam={album.CountCameraPhotographs()}, mail={album.CountPhotoMailEntries()}");
                Need(camRec.id != mailRec.id, "Distinct photo IDs expected.");

                var store = new LovePlusJsonSaveStore(tempRoot);
                var sess = new LovePlusPersistentSession(store, "save01");
                sess.StartNewGame();
                sess.Save();
                wp1.Save(pngBytes, photoId);
                File.WriteAllText(Path.Combine(tempRoot, "event-gallery.json"), "{}");
                var blockedWhileOccupied = false;
                try { store.DeleteCommonGalleryData(); }
                catch (InvalidOperationException) { blockedWhileOccupied = true; }
                Need(blockedWhileOccupied && File.Exists(Path.Combine(tempRoot, "event-gallery.json")),
                    "DeleteCommonGalleryData must refuse deletion while any story save slot exists.");

                store.Delete("save01");
                Need(!wp1.HasWallpaper && !store.HasAnyStorySlotData(),
                    "Deleting save01 did not clean up save01's isolated wallpaper.");
                store.DeleteCommonGalleryData();
                Need(!File.Exists(Path.Combine(tempRoot, "event-gallery.json")),
                    "DeleteCommonGalleryData did not delete common gallery files when all slots were empty.");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        private static string VerifyNativeAsrLibraryIfPresent()
        {
            if (!LovePlusOfflineAsrNative.IsLibraryAvailable())
                return "nativePlugin=absent";

            Need(!string.IsNullOrEmpty(LovePlusOfflineAsrNative.GetVersion()), "Native ASR version string is empty.");
            using var engine = new LovePlusOfflineAsrEngine();
            var modelPath = engine.DiscoverModelPath();
            if (string.IsNullOrEmpty(modelPath))
                return "nativePlugin=linked model=absent";

            Need(engine.EnsureLoaded() && engine.IsReady && engine.IsMultilingualModel,
                "Native Whisper model failed to load: " + engine.LastStatusMessage);
            var silenceResult = engine.TranscribeSynchronously(new float[16000], 16000, "マナカ", "爱花");
            Need(!silenceResult.HasAnyText, "Pure digital silence was not fast-rejected.");

            // Verify single-encode lp_asr_transcribe_bilingual produces identical JA + ZH outputs & probabilities
            // to two independent full-encode lp_asr_transcribe calls on a voiced 0.8s test signal.
            var voiced = new float[12800];
            for (var i = 0; i < voiced.Length; i++)
            {
                var t = i / 16000f;
                var env = Mathf.Sin(Mathf.PI * i / voiced.Length);
                voiced[i] = env * (0.18f * Mathf.Sin(2f * Mathf.PI * 190f * t) +
                                   0.09f * Mathf.Sin(2f * Mathf.PI * 570f * t) +
                                   0.05f * Mathf.Sin(2f * Mathf.PI * 1140f * t));
            }
            var rawCtx = LovePlusOfflineAsrNative.LoadFile(engine.ActiveModelPath);
            Need(rawCtx != IntPtr.Zero, "Direct LoadFile for single-encode parity check failed.");
            try
            {
                Need(LovePlusOfflineAsrNative.Transcribe(rawCtx, voiced, voiced.Length, "ja", "はい いいえ", 2,
                         out var sepJa, out var sepJaProb, out var sepJaNoSpeech) >= 0,
                    "Separate Japanese native Transcribe call failed.");
                Need(LovePlusOfflineAsrNative.Transcribe(rawCtx, voiced, voiced.Length, "zh", "是 不是 好 可以", 2,
                         out var sepZh, out var sepZhProb, out var sepZhNoSpeech) >= 0,
                    "Separate Chinese native Transcribe call failed.");
                Need(LovePlusOfflineAsrNative.TranscribeBilingual(rawCtx, voiced, voiced.Length, "はい いいえ", "是 不是 好 可以", 2,
                         out var biJa, out var biJaProb, out var biJaNoSpeech,
                         out var biZh, out var biZhProb, out var biZhNoSpeech) == 0,
                    "Single-encode TranscribeBilingual call failed.");
                Need(sepJa == biJa && sepZh == biZh &&
                     Mathf.Abs(sepJaProb - biJaProb) < 1e-4f &&
                     Mathf.Abs(sepZhProb - biZhProb) < 1e-4f &&
                     Mathf.Abs(sepJaNoSpeech - biJaNoSpeech) < 1e-4f &&
                     Mathf.Abs(sepZhNoSpeech - biZhNoSpeech) < 1e-4f,
                    $"Single-encode TranscribeBilingual diverged from two-pass reference: sep=({sepJa}/{sepZh}) vs bi=({biJa}/{biZh}).");
            }
            finally
            {
                LovePlusOfflineAsrNative.Free(rawCtx);
            }
            return "nativePlugin=linked model=" + Path.GetFileName(engine.ActiveModelPath);
        }

        private static void Need(bool condition, string message)
        {
            checks++;
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
