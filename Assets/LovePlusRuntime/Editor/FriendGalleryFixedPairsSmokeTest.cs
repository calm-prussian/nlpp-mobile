using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Five bounded legal players on the corrected directory runtime. Original queries supply candidates; this
    // harness only chooses offered actions/dialogue and records real execution.
    public static class FriendGalleryFixedPairsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
                StoryModeSchedulerSmokeTest.RunFromCommandLine();
                StoryModeScheduledEventSmokeTest.RunFromCommandLine();
                StoryModeDemoFlowSmokeTest.RunFromCommandLine();
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-fixed-pairs-20260929");
                Require(!Directory.Exists(output), "Refusing to overwrite paired evidence");
                Directory.CreateDirectory(output);
                var baselinePath = Path.Combine(root, "docs/learning/friend-schedule-directory-fixed-v2.json");
                var baseline = JObject.Parse(File.ReadAllText(baselinePath));
                var sources = Sources(root);
                var prior = (JObject)baseline["source_sha256"];
                foreach (var entry in prior.Properties())
                    Require(sources.TryGetValue(entry.Name, out var sha) && sha == (string)entry.Value, "Source changed: " + entry.Name);
                Require(sources.Keys.Except(prior.Properties().Select(p => p.Name)).SequenceEqual(new[] {
                    "Assets/LovePlusRuntime/Editor/FriendGalleryFixedPairsSmokeTest.cs" }), "Unexpected new sources");
                var typePath = Path.Combine(root, "docs/learning/friend-post-dream-evidence-v1.json");
                var typeProof = JObject.Parse(File.ReadAllText(typePath));
                var upstreamPath = Path.Combine(root, "docs/learning/friend-personality-start-prerequisites-v1.json");
                var upstream = JObject.Parse(File.ReadAllText(upstreamPath));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var players = new JArray();
                // Input profiles, not production thresholds or event tables.
                var profiles = new[] { new[] { 1, 2, 1 }, new[] { 0, 1, 1 }, new[] { 0, 2, 2 },
                    new[] { 1, 0, 2 }, new[] { 2, 1, 2 } };
                foreach (var profile in profiles)
                {
                    var girl = profile[0];
                    var rival = profile[1];
                    var conditionType = profile[2];
                    var identity = "pair-" + girl + "-" + rival + "-type-" + conditionType;
                    var rawType = (int)typeProof["cases"].Single(row => (int)row["girl"] == girl &&
                        (int)row["condition_type"] == conditionType)["character_type"];
                    var preferred = upstream["cases"].Where(row => (int)row["girl"] == girl || (int)row["girl"] == rival)
                        .SelectMany(row => row["objects"]).SelectMany(row => row["tokens"])
                        .Select(token => Convert.ToUInt64(((string)token).Substring(2), 16)).ToHashSet();
                    var choice = new FriendRivalryChoicePlayer(scan, catalog, girl, rival, rawType);
                    var events = new JArray();
                    var planning = new JArray();
                    JObject pending = null;
                    var suffix = "gallery-fixed-pairs-20260929-" + identity;
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false, rival,
                        new DateTime(2026, 4, 6), outputSuffix: suffix, requirePolicyCoverage: false,
                        deferDeclarationSelections: 100, preferReactionActions: true,
                        preferPersonalityCandidates: true, preferCrossOverToPersonality: true,
                        preferredVisibleStoryTokens: preferred, questChoicePlanner: choice.Plan,
                        observeState: (progression, state, story, boundary, ev) =>
                        {
                            choice.Verify(ev, progression, state, story, boundary);
                            if (boundary == "morning-mail")
                            {
                                var name = identity + "-planning-" + progression.Calendar.Day + ".json";
                                File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                                planning.Add(JObject.FromObject(new { day = progression.Calendar.Day, snapshot = name,
                                    snapshot_sha256 = Hash(Path.Combine(output, name)) }));
                            }
                            if (boundary != "schedule-before-execute" && boundary != "followup-before-execute") return;
                            Require(pending == null && ev != null && ev.IsEvent, "Unpaired real event");
                            var snapshot = identity + "-event-" + events.Count + ".json";
                            {
                                File.WriteAllText(Path.Combine(output, snapshot), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                            }
                            pending = JObject.FromObject(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                boundary, token = Hex(ev.Token), source = ev.StableEventId, snapshot,
                                snapshot_sha256 = Hash(Path.Combine(output, snapshot)) });
                        },
                        observeLiveRuntime: (runtime, token, day, slot, boundary) =>
                        {
                            if (boundary == "opening") { Require(pending == null, "Pending opening"); return; }
                            Require(pending != null && (int)pending["day"] == day && (int)pending["slot"] == slot &&
                                (string)pending["token"] == Hex(token) && (string)pending["boundary"] == boundary,
                                "Real callback differs from selected event");
                            events.Add(pending);
                            pending = null;
                        });
                    Require(pending == null, "Selected event was not executed");
                    choice.RequireAllVerified();
                    var replay = "build/friend-natural-quest-coverage/balanced-with-" + rival +
                        "-calendar-20260406-" + suffix + "-girl-" + girl + ".json";
                    players.Add(JObject.FromObject(new { identity, girl, rival, condition_type = conditionType,
                        preferred_raw_type = rawType, initial_date = "2026-04-06", replay,
                        replay_sha256 = Hash(Path.Combine(root, replay)), events, planning,
                        verified_dialogues = choice.VerifiedPlans, choice_plans = choice.Plans }));
                    var finalSources = Sources(root);
                    Require(JToken.DeepEquals(JObject.FromObject(sources), JObject.FromObject(finalSources)), "Sources changed during batch");
                    File.WriteAllText(Path.Combine(output, "report.json"), JObject.FromObject(new {
                        completed = players.Count == profiles.Length, parent_sha256 = Hash(baselinePath),
                        type_sha256 = Hash(typePath), upstream_sha256 = Hash(upstreamPath),
                        source_sha256 = sources, final_source_sha256 = finalSources, players }).ToString());
                    Debug.Log("LOVEPLUS_GALLERY_FIXED_PAIRS_PLAYER_OK " + identity + " roots=" + events.Count);
                }
                Debug.Log("LOVEPLUS_GALLERY_FIXED_PAIRS_OK players=5");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static string Hex(ulong value) => "0x" + value.ToString("x16");
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private static Dictionary<string, string> Sources(string root) => new[] { "LovePlusRuntime", "LovePlusDemo" }
            .SelectMany(module => Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
            .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
        private static string Hash(string path)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
