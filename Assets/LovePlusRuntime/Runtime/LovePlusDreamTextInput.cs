using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario
{
    public enum LovePlusDreamTextInputKind
    {
        Speech,
        Microphone
    }

    public sealed class LovePlusDreamTextReply
    {
        public string Label { get; }
        public int DictionaryIndex { get; }
        public uint MicrophoneLevel { get; }
        internal LovePlusDreamTextReply(string label, int dictionaryIndex, uint microphoneLevel = 0)
        { Label = label; DictionaryIndex = dictionaryIndex; MicrophoneLevel = microphoneLevel; }
    }

    /// <summary>A deliberate text adaptation of one original input query.</summary>
    public sealed class LovePlusDreamTextPrompt
    {
        public IReadOnlyList<LovePlusDreamTextReply> Replies { get; }
        public LovePlusDreamTextInputKind Kind { get; }
        public string Prompt { get; }
        public string CorrectLabel { get; }
        public int CorrectIndex { get; }
        public string WrongLabel { get; }
        public int WrongIndex { get; }
        public uint MicrophoneLevel { get; }
        public uint QuietMicrophoneLevel => 0;
        public string NoAnswerLabel => Kind == LovePlusDreamTextInputKind.Speech ? "保持沉默" : "不吹气";

        internal LovePlusDreamTextPrompt(LovePlusDreamTextInputKind kind, string prompt,
            string correctLabel, int correctIndex, string wrongLabel, int wrongIndex, uint microphoneLevel,
            IReadOnlyList<LovePlusDreamTextReply> replies = null)
        {
            Kind = kind;
            Prompt = prompt;
            CorrectLabel = correctLabel;
            CorrectIndex = correctIndex;
            WrongLabel = wrongLabel;
            WrongIndex = wrongIndex;
            MicrophoneLevel = microphoneLevel;
            Replies = replies ?? new[] { new LovePlusDreamTextReply(correctLabel, correctIndex, microphoneLevel),
                new LovePlusDreamTextReply(wrongLabel, wrongIndex) };
        }
    }

    /// <summary>
    /// Query-specific profiles, not recognition or transcript matching. Indices
    /// address the original 77-entry dictionary at 891924. Native 37b964 adds 1.
    /// Silence submits nothing: the original VM still reaches its timeout.
    /// </summary>
    public static class LovePlusDreamTextInput
    {
        public const ulong WeddingToken = 0x14002a0000000000UL;
        public const ulong TanningOilToken = 0x14002a0064000000UL;
        public const ulong TaishoToken = 0x0100560064000000UL;
        public const ulong CatToken = 0x0b00560320000000UL;
        public const ulong BathToken = 0x01002a01f4000000UL;

        private static readonly LovePlusDreamTextPrompt Wedding = new LovePlusDreamTextPrompt(
            LovePlusDreamTextInputKind.Speech, "回应爱花的结婚誓词", LovePlusDreamTextLabels.GetLabel(2), 2,
            LovePlusDreamTextLabels.GetLabel(0), 0, 0);

        private static readonly LovePlusDreamTextPrompt Bath = new LovePlusDreamTextPrompt(
            LovePlusDreamTextInputKind.Microphone, "让泡完温泉的宁宁感受一阵微风", "吹气", -1,
            "不吹气", -1, 20);

        private static readonly IReadOnlyDictionary<ulong, LovePlusDreamTextPrompt[]> Prompts =
            new Dictionary<ulong, LovePlusDreamTextPrompt[]>
            {
                { WeddingToken, new[] { Wedding, Wedding, Wedding } },
                { TanningOilToken, new LovePlusDreamTextPrompt[0] },
                { TaishoToken, new LovePlusDreamTextPrompt[0] },
                { CatToken, new LovePlusDreamTextPrompt[0] },
                { BathToken, new[] { Bath } }
            };

        /// <param name="attempt">
        /// One-based actual input-query episode, NOT the count of command 453.
        /// Wedding also starts ASR during dialogue without ever querying it.
        /// Call only when 454 or 451 is requested, then wait for a text choice.
        /// </param>
        public static LovePlusDreamTextPrompt GetPrompt(ulong token, int attempt)
        {
            return Prompts.TryGetValue(token, out var prompts) && attempt > 0 && attempt <= prompts.Length
                ? prompts[attempt - 1]
                : null;
        }

        private static JObject catalog;

        /// <summary>Allows the same generated catalog to be used by headless contracts.</summary>
        public static void ConfigureCatalogJson(string json)
        {
            var parsed = JObject.Parse(json);
            if ((string)parsed["schema"] != "loveplus-dream-runtime-v1" ||
                (parsed["profiles"] as JArray)?.Count != 60 || (parsed["dictionary"] as JArray)?.Count != 77)
                throw new FormatException("Incomplete original dream input catalog.");
            catalog = parsed;
        }

        public static LovePlusDreamTextPrompt GetPrompt(LovePlusDreamSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (!session.SpeechResultRequested && !session.MicrophoneInputRequested) return null;
            if (session.QuerySourceOffset < 0) return GetPrompt(session.Token, session.TextInputAttempt);
            if (catalog == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/DreamGallery/runtime-catalog");
                if (asset == null) throw new InvalidOperationException("Original dream text catalog is missing.");
                ConfigureCatalogJson(asset.text);
            }
            if (session.QuerySiteToken != session.Token)
                throw new NotSupportedException("Dream text query belongs to an unverified nested route.");
            var token = session.Token.ToString("x16");
            var profile = catalog["profiles"].FirstOrDefault(p => (string)p["token"] == token);
            var query = profile?["queries"].FirstOrDefault(q => (int)q["offset"] == session.QuerySourceOffset);
            if (query == null) throw new NotSupportedException("Unverified dream query " + token + ":" + session.QuerySourceOffset);
            if ((string)query["kind"] == "microphone")
            {
                var level = (uint)query["microphoneLevel"];
                return new LovePlusDreamTextPrompt(LovePlusDreamTextInputKind.Microphone,
                    "选择是否吹气", "吹气", -1, "不吹气", -1, level);
            }
            var results = query["nativeResults"].Select(x => (int)x).ToArray();
            var wrong = (int)query["wrongResult"];
            var replies = results.Concat(new[] { wrong }).Distinct().Select(result =>
                new LovePlusDreamTextReply(LovePlusDreamTextLabels.GetLabel(result - 1), result - 1)).ToArray();
            return new LovePlusDreamTextPrompt(LovePlusDreamTextInputKind.Speech, "选择要说的话",
                replies[0].Label, replies[0].DictionaryIndex, LovePlusDreamTextLabels.GetLabel(wrong - 1), wrong - 1, 0, replies);
        }

        public static bool HasVerifiedProfile(ulong token) => LovePlusDreamSession.SupportsToken(token);
    }
}
