using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamTextInputSmokeTest
    {
        [MenuItem("LovePlus/Verify Dream Text Input")]
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_DREAM_TEXT_INPUT_OK");
        }

        public static void RunAll()
        {
            Require(LovePlusDreamTextLabels.Count == LovePlusDreamSession.SpeechDictionaryCount, "All77 dictionary indices have UI labels");
            using (var session = new LovePlusDreamSession(LovePlusDreamSession.ManakaWeddingToken,
                new DreamWeddingPlaybackSmokeTest.ControlledPresentation()))
            {
                session.Execute(452, Array.Empty<uint>());
                for (var index = 0; index < LovePlusDreamTextLabels.Count; index++)
                {
                    var label = LovePlusDreamTextLabels.GetLabel(index);
                    Require(!string.IsNullOrWhiteSpace(label), "Every index has a readable label");
                    foreach (var character in label) Require(character < '\u30a0' || character > '\u30ff', "Labels do not expose raw ASR katakana");
                    session.Execute(453, Array.Empty<uint>());
                    session.SubmitSpeechResult(index);
                    Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == index + 1u,
                        "UI translation preserves original zero-based dictionary and native result");
                }
            }
            Require(LovePlusDreamTextLabels.GetLabel(4) == LovePlusDreamTextLabels.GetLabel(62), "Duplicate original words keep separate indices");
            Require(LovePlusDreamTextLabels.GetLabel(2) == "我绝对不会出轨。", "Chinese wedding vow regression");
            ExpectInvalidIndex(-1); ExpectInvalidIndex(77);
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var prompt = LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.WeddingToken, attempt);
                Require(prompt != null && prompt.Kind == LovePlusDreamTextInputKind.Speech, "Three vow attempts");
                Require(prompt.CorrectIndex == LovePlusDreamSession.WeddingVowSpeechIndex, "Native vow word index");
                Require(prompt.CorrectLabel == "我绝对不会出轨。", "Legacy wedding prompt retains Chinese display");
                Require(prompt.WrongIndex >= 0 && prompt.WrongIndex < LovePlusDreamSession.SpeechDictionaryCount &&
                    prompt.WrongIndex != prompt.CorrectIndex, "Wrong answer is an actual distinct dictionary word");
                Require(prompt.CorrectLabel != prompt.WrongLabel && prompt.NoAnswerLabel == "保持沉默", "Distinct human choices");
            }
            Require(LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.WeddingToken, 0) == null, "No pre-query prompt");
            Require(LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.WeddingToken, 4) == null, "No invented fourth attempt");
            var bath = LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.BathToken, 1);
            Require(bath.Kind == LovePlusDreamTextInputKind.Microphone && bath.MicrophoneLevel == 20, "Bath boundary level");
            Require(bath.QuietMicrophoneLevel == 0 && bath.CorrectIndex == -1 && bath.WrongIndex == -1, "No speech word for breath");
            Require(LovePlusDreamTextInput.GetPrompt(LovePlusDreamTextInput.BathToken, 2) == null, "Bath has one query episode");
            foreach (var token in new[] { LovePlusDreamTextInput.TanningOilToken, LovePlusDreamTextInput.TaishoToken,
                LovePlusDreamTextInput.CatToken })
            {
                Require(LovePlusDreamTextInput.HasVerifiedProfile(token), "Known route with no text query");
                Require(LovePlusDreamTextInput.GetPrompt(token, 1) == null, "Do not fabricate speech interaction");
            }
            Require(!LovePlusDreamTextInput.HasVerifiedProfile(0), "Unknown routes stay unknown");
            Require(LovePlusDreamTextInput.GetPrompt(0, 1) == null, "Unknown route has no fallback reply");
        }

        private static void ExpectInvalidIndex(int index)
        {
            try { LovePlusDreamTextLabels.GetLabel(index); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException("Unknown dictionary index acquired a fallback label");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
