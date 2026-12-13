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
    // Three fixed legal players, no search, flag injection or gallery playback.
    public static class FriendGalleryScheduleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var output = Path.Combine(root, "build/friend-gallery-schedule");
                Directory.CreateDirectory(output);
                var proofPath = Path.Combine(root, "docs/learning/friend-gallery-evidence-v1.json");
                var proofHash = Hash(proofPath);
                var proof = JObject.Parse(File.ReadAllText(proofPath));
                var galleryTokens = proof["gallery"].Select(row => Convert.ToUInt64(
                    ((string)row["token"]).Substring(2), 16)).ToHashSet();
                var sources = Sources(root);
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var players = new List<object>();
                for (var girl = 0; girl < 3; girl++)
                {
                    var selected = new List<object>();
                    var seen = new HashSet<ulong>();
                    var calls = 0;
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false,
                        initialDate: new DateTime(2026, 4, 6),
                        outputSuffix: "gallery-schedule-20260928",
                        observeState: (progression, state, story, boundary, ev) =>
                        {
                            if (boundary != "schedule-before-execute" && boundary != "followup-before-execute") return;
                            if (ev == null || !ev.IsEvent) throw new InvalidOperationException("Missing selected event");
                            calls++;
                            var matched = galleryTokens.Contains(ev.Token);
                            string snapshot = null;
                            if (matched && seen.Add(ev.Token))
                            {
                                snapshot = "girl-" + girl + "-" + ev.Token.ToString("x16") + ".json";
                                File.WriteAllText(Path.Combine(output, snapshot), LovePlusSaveCodec.Serialize(
                                    LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story)));
                            }
                            selected.Add(new { day = progression.Calendar.Day, slot = progression.Calendar.DayPart,
                                boundary, token = "0x" + ev.Token.ToString("x16"),
                                source = ev.StableEventId, exact_gallery_entry = matched, snapshot,
                                snapshot_sha256 = snapshot == null ? null : Hash(Path.Combine(output, snapshot)) });
                        });
                    players.Add(new { girl, selected_events = calls, exact_gallery_tokens = seen.Count, events = selected });
                    Debug.Log("LOVEPLUS_GALLERY_SCHEDULE_PLAYER_OK girl=" + girl + " selected=" + calls);
                }
                var finalSources = Sources(root);
                var changed = sources.Keys.Union(finalSources.Keys).Where(path =>
                    !sources.TryGetValue(path, out var before) ||
                    !finalSources.TryGetValue(path, out var after) || before != after).ToArray();
                if (changed.Length != 0 || Hash(proofPath) != proofHash)
                {
                    File.WriteAllText(Path.Combine(output, "source-change-rejected.json"),
                        JsonConvert.SerializeObject(new { source_sha256 = sources, final_sources = finalSources,
                            changed, players, accepted = false }, Formatting.Indented));
                    throw new InvalidOperationException("Sources changed during schedule acceptance: " + string.Join(",", changed));
                }
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    schema = "loveplus-friend-gallery-schedule-v1", runtime_input = false,
                    scope = "Three fixed p000 players; scheduler selection only; no exhaustive reachability or presentation claim",
                    source_sha256 = sources, gallery_sha256 = proofHash, players
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_GALLERY_SCHEDULE_OK players=3");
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
