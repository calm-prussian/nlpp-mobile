using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Bounded legal test players. Mail recipients are inputs, never runtime rules.
    public static class FriendRivalryMailStrategySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var stackTrace = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-rivalry-mail-strategy");
                Directory.CreateDirectory(output);
                var sources = new[] { "LovePlusRuntime", "LovePlusDemo" }.SelectMany(module =>
                    Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
                    .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);
                var upstreamPath = Path.Combine(root, "docs/learning/friend-personality-start-prerequisites-v1.json");
                var upstream = JObject.Parse(File.ReadAllText(upstreamPath));
                var preferred = upstream["cases"].Single(row => (int)row["girl"] == 2)["objects"]
                    .SelectMany(row => row["tokens"]).Select(row => Convert.ToUInt64(((string)row).Substring(2), 16)).ToHashSet();
                var reactionPath = Path.Combine(root, "docs/learning/friend-rivalry-reaction-paths-v1.json");
                var reaction = JObject.Parse(File.ReadAllText(reactionPath));
                var indices = reaction["predicates"].Select(row => (int)row["index"]).ToArray();
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var predicates = database.Predicates.ToDictionary(row => (int)row.Index);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var players = new List<object>();
                var baseline = "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-personality-upstream-visible-girl-0.json";
                foreach (var recipient in new[] { -1, 2, 0 })
                {
                    var name = recipient < 0 ? "balanced" : "recipient-" + recipient;
                    var directory = Path.Combine(output, name);
                    Directory.CreateDirectory(directory);
                    var choice = new FriendRivalryChoicePlayer(scan, catalog, 0, 2);
                    var changes = new List<object>();
                    var windows = new List<object>();
                    var mails = new List<object>();
                    string previous = null, previousBoundary = null;
                    int[] previousScores = null;
                    var suffix = "rivalry-mail-strategy-" + name;
                    FriendModeHeadlessReplaySmokeTest.Replay(0, scan, catalog, false, 2,
                        new DateTime(2026, 1, 6), (progression, state, story, boundary, ev) =>
                        {
                            choice.Verify(ev, progression, state, story, boundary);
                            var saved = Save(progression, state, story);
                            var scores = Enumerable.Range(0, 3).Select(girl => progression.Relationship((uint)girl).NativeCandidateScore).ToArray();
                            if (previous != null && !scores.SequenceEqual(previousScores))
                            {
                                var prefix = "change-" + changes.Count;
                                File.WriteAllText(Path.Combine(directory, prefix + "-before.json"), previous);
                                File.WriteAllText(Path.Combine(directory, prefix + "-after.json"), saved);
                                changes.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                    previous_boundary = previousBoundary, boundary, token = ev == null ? null : "0x" + ev.Token.ToString("x16"),
                                    before = previousScores, after = scores, prefix,
                                    before_sha256 = Hash(Path.Combine(directory, prefix + "-before.json")),
                                    after_sha256 = Hash(Path.Combine(directory, prefix + "-after.json")) });
                            }
                            if (boundary == "proactive-mail-before")
                            {
                                var enabled = new[] { 0, 2 }.Where(girl => progression.FriendMode.Communications.IsMailContactEnabled(girl)).ToArray();
                                var target = enabled.OrderBy(girl => girl == recipient ? 0 : 1).ThenBy(girl => scores[girl]).First();
                                mails.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                    recipient = target, enabled, scores });
                            }
                            if (boundary == "pre-execute")
                            {
                                var snapshot = "window-" + windows.Count + ".json";
                                File.WriteAllText(Path.Combine(directory, snapshot), saved);
                                var slot = story.CurrentDaySchedule.NextExecutableSlot();
                                var contexts = slot.Candidates.Select((candidate, index) =>
                                {
                                    var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                                    var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                                        new LovePlusPlayerAbilityState(copy.ScenarioState), copy.StoryMode.CurrentDaySchedule.DayKind,
                                        slot.Slot, candidate.Action.Category, -1);
                                    return new { candidate_index = index, category = candidate.Action.Category,
                                        values = indices.ToDictionary(key => key, key => context.Evaluate(predicates[key])) };
                                }).ToArray();
                                windows.Add(new { day = progression.Calendar.Day, slot = slot.Slot,
                                    snapshot, snapshot_sha256 = Hash(Path.Combine(directory, snapshot)), contexts });
                            }
                            if (saved != Save(progression, state, story)) throw new InvalidOperationException("Score observation changed live state");
                            previous = saved;
                            previousBoundary = boundary;
                            previousScores = scores;
                        }, suffix, 0, true, questChoicePlanner: choice.Plan, preferPersonalityCandidates: true,
                        preferCrossOverToPersonality: true, preferredVisibleStoryTokens: preferred, preferredMailRecipient: recipient);
                    choice.RequireAllVerified();
                    var replay = "build/friend-natural-quest-coverage/balanced-with-2-calendar-20260106-" + suffix + "-girl-0.json";
                    if (recipient < 0)
                    {
                        var actual = JObject.Parse(File.ReadAllText(Path.Combine(root, replay)));
                        var expected = JObject.Parse(File.ReadAllText(Path.Combine(root, baseline)));
                        actual.Remove("player_policy");
                        expected.Remove("player_policy");
                        if (!JToken.DeepEquals(actual, expected)) throw new InvalidOperationException("Mail control differs from retained player");
                    }
                    players.Add(new { name, preferred_recipient = recipient, replay, replay_sha256 = Hash(Path.Combine(root, replay)),
                        verified_dialogues = choice.VerifiedPlans, changes, windows, mails, choice_plans = choice.Plans });
                    foreach (var source in sources)
                        if (Hash(Path.Combine(root, source.Key)) != source.Value) throw new InvalidOperationException("Source changed during experiment: " + source.Key);
                    File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                    {
                        runtime_input = false, source_sha256 = sources, baseline, baseline_sha256 = Hash(Path.Combine(root, baseline)),
                        upstream_sha256 = Hash(upstreamPath), reaction_sha256 = Hash(reactionPath), players
                    }, Formatting.Indented));
                    Debug.Log("LOVEPLUS_RIVALRY_MAIL_PLAYER_OK name=" + name + " dialogues=" + choice.VerifiedPlans);
                }
                Debug.Log("LOVEPLUS_RIVALRY_MAIL_STRATEGY_OK players=3");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, stackTrace); }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));

        private static string Hash(string path)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
