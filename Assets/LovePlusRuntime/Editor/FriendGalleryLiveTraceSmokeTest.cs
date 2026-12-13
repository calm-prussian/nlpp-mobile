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
    // Fixed calendar/profile inputs; any dialogue lookahead uses complete save
    // copies, never advanced state injection or extra live-root observations.
    public static class FriendGalleryLiveTraceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunPlayers(false);
        }

        public static void RunTargetedFromCommandLine()
        {
            RunPlayers(true);
        }

        public static void RunPostDreamFromCommandLine()
        {
            RunPlayers(true, true);
        }

        public static void RunInvitationRetryFromCommandLine()
        {
            RunPlayers(true, false, true);
        }

        public static void RunPersonalityFromCommandLine()
        {
            RunPlayers(true, false, false, true);
        }

        public static void RunPersonalityBFromCommandLine()
        {
            RunPlayers(true, false, false, true, 1);
        }

        private static void RunPlayers(bool targeted, bool postDream = false, bool invitationRetry = false,
            bool personality = false, int personalityConditionType = 2)
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                if (personalityConditionType != 1 && personalityConditionType != 2)
                    throw new ArgumentOutOfRangeException(nameof(personalityConditionType));
                var batch = personality ? (personalityConditionType == 1 ?
                    "gallery-personality-b-20260928" : "gallery-personality-20260928-r2") :
                    invitationRetry ? "gallery-invitation-retry-20260928" : postDream ? "gallery-postdream-20260928" :
                    targeted ? "gallery-targeted-20260928" : "gallery-live-20260928-r2";
                var output = Path.Combine(root, "build/friend-" + batch);
                if (Directory.Exists(output)) throw new InvalidOperationException("Refusing to overwrite live-trace evidence");
                Directory.CreateDirectory(output);
                var sourceHashes = Sources(root);
                var proofPath = Path.Combine(root, "docs/learning/friend-gallery-evidence-v1.json");
                var proofHash = Hash(proofPath);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var conditions = LovePlusFriendConditionDatabase.LoadFromResources();
                var declarations = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }
                    .SelectMany(code => conditions.AllPossibleResults("condition_002" + code + "_declaration_00"))
                    .Select(result => result.Token));
                var dreamProofPath = Path.Combine(root, "docs/learning/friend-post-dream-evidence-v1.json");
                var dreamTokens = postDream ? JObject.Parse(File.ReadAllText(dreamProofPath))["cases"]
                    .Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet() : null;
                var invitationProofPath = Path.Combine(root, "docs/learning/friend-gallery-prerequisite-v1.json");
                var invitationHash = invitationRetry ? Hash(invitationProofPath) : null;
                var invitationRoots = invitationRetry ? JObject.Parse(File.ReadAllText(invitationProofPath))["writers"]
                    .Where(row => ((string)row["file"]).Contains("/bin/script/") &&
                        row["selectors"].Any(selector => (int)selector == 1))
                    .Select(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16)).ToHashSet() : null;
                var upstreamPath = Path.Combine(root, "docs/learning/friend-personality-start-prerequisites-v1.json");
                var upstreamHash = personality ? Hash(upstreamPath) : null;
                var dreamHash = postDream || personality ? Hash(dreamProofPath) : null;
                var upstream = personality ? JObject.Parse(File.ReadAllText(upstreamPath)) : null;
                var players = new JArray();
                foreach (var month in postDream || invitationRetry || personality ? new[] { 4 } : targeted ? new[] { 4, 5 } : new[] { 4, 7, 10, 1 })
                for (var girl = postDream ? 2 : 0; girl < 3; girl++)
                {
                    var reject = targeted && month == 4 && !postDream && !invitationRetry && !personality;
                    var policy = personality ? (personalityConditionType == 1 ? "personality-b" : "personality-c") :
                        invitationRetry ? "invitation-retry" : postDream ? "postdream" : reject ? "reject" : "accept";
                    var suffix = batch + (targeted ? "-" + policy : "");
                    var identity = "month-" + month + "-girl-" + girl + (targeted ? "-" + policy : "");
                    var events = new JArray();
                    var choices = new JArray();
                    var planning = new JArray();
                    var seen = new HashSet<ulong>();
                    JObject pending = null;
                    var date = new DateTime(2026, month, 6);
                    var rawType = personality ? (int)JObject.Parse(File.ReadAllText(dreamProofPath))["cases"]
                        .Single(row => (int)row["girl"] == girl && (int)row["condition_type"] == personalityConditionType)["character_type"] : -1;
                    var choicePlayer = personality ? new FriendRivalryChoicePlayer(scan, catalog, girl, girl, rawType) : null;
                    var upstreamTokens = personality ? upstream["cases"].Where(row => (int)row["girl"] == girl)
                        .SelectMany(row => row["objects"]).SelectMany(row => row["tokens"])
                        .Select(token => Convert.ToUInt64(((string)token).Substring(2), 16)).ToHashSet() : null;
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false,
                        initialDate: date, outputSuffix: suffix,
                        requirePolicyCoverage: false,
                        preferredAdvTokens: dreamTokens, preferVisibleAdv: postDream,
                        deferDeclarationSelections: personality ? 100 : postDream ? 3 : 0,
                        preferReactionActions: personality, preferPersonalityCandidates: personality,
                        preferredVisibleStoryTokens: upstreamTokens,
                        questChoicePlanner: (ev, progression, state, story) =>
                        {
                            if (personality) return choicePlayer.Plan(ev, progression, state, story);
                            // Legal player input only. Identify declaration roots from
                            // original STAT, never from guide labels or numeric guesses.
                            if (invitationRetry)
                            {
                                // Decline both original invitation attempts through real
                                // dialogue input. No flag/phase writes or direct route calls.
                                if (!invitationRoots.Contains(ev.Token & ~0xfffful)) return null;
                            }
                            else if (!reject || !declarations.Contains(ev.Token)) return null;
                            return (choice, count) =>
                            {
                                choices.Add(JObject.FromObject(new { day = progression.Calendar.Day,
                                    slot = progression.Calendar.DayPart, token = "0x" + ev.Token.ToString("x16"),
                                    choice, count, selected = count - 1 }));
                                return count - 1;
                            };
                        },
                        observeState: (progression, state, story, boundary, ev) =>
                        {
                            choicePlayer?.Verify(ev, progression, state, story, boundary);
                            if ((postDream || personality) && boundary == "morning-mail")
                            {
                                var name = identity + "-planning-day-" + progression.Calendar.Day + ".json";
                                File.WriteAllText(Path.Combine(output, name), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story)));
                                planning.Add(JObject.FromObject(new { day = progression.Calendar.Day,
                                    snapshot = name, snapshot_sha256 = Hash(Path.Combine(output, name)) }));
                            }
                            if (boundary != "schedule-before-execute" && boundary != "followup-before-execute") return;
                            if (pending != null || ev == null || !ev.IsEvent)
                                throw new InvalidOperationException("Unpaired live event boundary");
                            string snapshot = null;
                            if (seen.Add(ev.Token))
                            {
                                snapshot = identity + "-" + ev.Token.ToString("x16") + ".json";
                                File.WriteAllText(Path.Combine(output, snapshot), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story)));
                            }
                            pending = JObject.FromObject(new { day = progression.Calendar.Day,
                                slot = progression.Calendar.DayPart, boundary, token = "0x" + ev.Token.ToString("x16"),
                                source = ev.StableEventId, snapshot,
                                snapshot_sha256 = snapshot == null ? null : Hash(Path.Combine(output, snapshot)) });
                        },
                        observeLiveRuntime: (runtime, token, day, slot, boundary) =>
                        {
                            var entry = pending;
                            if (boundary == "opening")
                            {
                                if (pending != null) throw new InvalidOperationException("Unexpected pending opening");
                                entry = JObject.FromObject(new { day, slot, boundary, token = "0x" + token.ToString("x16"),
                                    source = "new-game-opening", snapshot = (string)null, snapshot_sha256 = (string)null });
                            }
                            if (entry == null || (int)entry["day"] != day || (int)entry["slot"] != slot ||
                                (string)entry["token"] != "0x" + token.ToString("x16") || (string)entry["boundary"] != boundary)
                                throw new InvalidOperationException("Live callback does not match selected event");
                            pending = null;
                            var calls = new JArray();
                            entry["calls"] = calls;
                            events.Add(entry);
                            // This subscription is passed only by Replay's real opening/
                            // schedule/followup call sites. Probe RunRoute calls never receive it.
                            runtime.OperationExecuting += operation =>
                            {
                                if (operation.op != "dispatch_token64") return;
                                calls.Add(JObject.FromObject(new {
                                    caller = "0x" + runtime.CurrentScenarioObject.route.Key.ToString("x16"),
                                    offset = operation.source_offsets[0], target = operation.token_hex }));
                            };
                        });
                    if (pending != null) throw new InvalidOperationException("Selected event was not executed");
                    choicePlayer?.RequireAllVerified();
                    var replay = "build/friend-natural-quest-coverage/heroine-priority-calendar-" +
                        date.ToString("yyyyMMdd") + "-" + suffix + "-girl-" + girl + ".json";
                    var player = JObject.FromObject(new { identity, girl, initial_date = date.ToString("yyyy-MM-dd"),
                        replay, replay_sha256 = Hash(Path.Combine(root, replay)), completed = true });
                    player["events"] = events;
                    if (targeted)
                    {
                        player["policy"] = policy;
                        player["declaration_choices"] = choices;
                        if (postDream || personality) player["planning"] = planning;
                        if (personality)
                        {
                            player["preferred_raw_type"] = rawType;
                            player["verified_choice_plans"] = choicePlayer.VerifiedPlans;
                            player["choice_plans"] = JArray.FromObject(choicePlayer.Plans);
                        }
                    }
                    File.WriteAllText(Path.Combine(output, identity + "-events.json"), player.ToString(Formatting.Indented));
                    players.Add(player);
                    Debug.Log("LOVEPLUS_GALLERY_LIVE_PLAYER_OK " + identity + " events=" + events.Count);
                }
                var finalSources = Sources(root);
                var stable = sourceHashes.Count == finalSources.Count && sourceHashes.All(pair =>
                    finalSources.TryGetValue(pair.Key, out var value) && value == pair.Value) && Hash(proofPath) == proofHash &&
                    (!invitationRetry || Hash(invitationProofPath) == invitationHash) &&
                    (!personality || Hash(upstreamPath) == upstreamHash) &&
                    (dreamHash == null || Hash(dreamProofPath) == dreamHash);
                var report = new { schema = "loveplus-friend-gallery-live-v1", runtime_input = false,
                    scope = personality ? "Three legal players with score/type dialogue preference; 100 offered confession deferrals; visible upstream/personality preference" :
                        invitationRetry ? "Three legal players declining both original invitation offers" :
                        postDream ? "One legal Nene player: existing post-dream preference and 3 offered declaration deferrals" :
                        targeted ? "6 fixed new-game players: spring refusal and May calendar; no probes or state injection" :
                        "12 fixed new-game players; live opening/schedule/followup only; no probes, no presentation acceptance",
                    accepted = stable, source_sha256 = sourceHashes, final_source_sha256 = finalSources,
                    gallery_sha256 = proofHash, post_dream_sha256 = dreamHash,
                    invitation_sha256 = invitationHash, upstream_sha256 = upstreamHash, players };
                File.WriteAllText(Path.Combine(output, stable ? "report.json" : "source-change-rejected.json"),
                    JsonConvert.SerializeObject(report, Formatting.Indented));
                if (!stable) throw new InvalidOperationException("Sources changed during live trace");
                Debug.Log(personality ? (personalityConditionType == 1 ? "LOVEPLUS_GALLERY_PERSONALITY_B_OK players=3" :
                    "LOVEPLUS_GALLERY_PERSONALITY_OK players=3") :
                    invitationRetry ? "LOVEPLUS_GALLERY_INVITATION_RETRY_OK players=3" :
                    postDream ? "LOVEPLUS_GALLERY_POSTDREAM_OK players=1" :
                    targeted ? "LOVEPLUS_GALLERY_TARGETED_OK players=6" : "LOVEPLUS_GALLERY_LIVE_OK players=12");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        private static Dictionary<string, string> Sources(string root) =>
            new[] { "LovePlusRuntime", "LovePlusDemo" }.SelectMany(module =>
                Directory.GetFiles(Path.Combine(root, "Assets", module), "*.cs", SearchOption.AllDirectories))
                .OrderBy(path => path).ToDictionary(path => path.Substring(root.Length + 1), Hash);

        private static string Hash(string path)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
    }
}
