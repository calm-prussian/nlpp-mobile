using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendPostDreamNaturalSmokeTest
    {
        public static void RunFromCommandLine() => Run(false);

        public static void RunVisibleCandidatesFromCommandLine() => Run(true);

        public static void RunNeneDeferredFromCommandLine() => Run(true, true);

        public static void RunDayKindVisibleFromCommandLine() => Run(true, false, true);

        public static void RunDayKindNeneFromCommandLine() => Run(true, true, true);

        public static void RunByteNativeVisibleFromCommandLine() => Run(true, false, revision: "byte-native");

        public static void RunByteNativeNeneFromCommandLine() => Run(true, true, revision: "byte-native");

        private static void Run(bool visible, bool neneDeferred = false, bool dayKinds = false, string revision = null)
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-post-dream-evidence-v1.json")));
                var rows = proof["cases"].ToDictionary(row => Convert.ToUInt64(((string)row["token"]).Substring(2), 16));
                var tokens = rows.Keys.ToHashSet();
                var directory = Path.Combine(root, neneDeferred ? "build/friend-post-dream-natural-deferred" :
                    visible ? "build/friend-post-dream-natural-visible" : "build/friend-post-dream-natural");
                var suffix = neneDeferred ? "post-dream-deferred-player" : visible ? "post-dream-visible-player" : "post-dream-player";
                var revisionSuffix = revision != null ? "-" + revision : dayKinds ? "-day-kind" : "";
                directory += revisionSuffix;
                suffix += revisionSuffix;
                Directory.CreateDirectory(directory);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var observations = new List<object>();
                var runs = new List<object>();
                var completed = 0;
                var restores = 0;
                for (var girl = neneDeferred ? 2 : 0; girl < 3; girl++)
                {
                    FriendModeHeadlessReplaySmokeTest.Replay(girl, scan, catalog, false,
                        initialDate: new DateTime(2026, 4, 6), outputSuffix: suffix,
                        preferredAdvTokens: tokens, preferVisibleAdv: visible,
                        deferDeclarationSelections: neneDeferred ? 3 : 0,
                        observeState: (progression, state, story, boundary, ev) =>
                        {
                            if (ev == null || !rows.TryGetValue(ev.Token, out var row)) return;
                            if (boundary == "schedule-script")
                            {
                                if (state.ReadBitFlag((uint)row["completion_writer"]["flag"]) != 1)
                                    throw new InvalidOperationException("Natural post-dream completion writer absent");
                                completed++;
                            }
                            if (boundary != "schedule-before-execute") return;
                            var slot = progression.Calendar.DayPart;
                            var category = story.CurrentDaySchedule.Slots[slot].CommittedCandidate.Action.Category;
                            var context = new LovePlusFriendConditionContext(progression, state,
                                new LovePlusPlayerAbilityState(state), story.CurrentDaySchedule.DayKind, slot, category, -1);
                            var values = row["predicate_path"].Values<int>().ToDictionary(index => index.ToString(),
                                index => context.Evaluate(database.Predicates[index]));
                            if (values.Values.Any(value => !value))
                                throw new InvalidOperationException("Natural post-dream selected without full original qualification");
                            var snapshot = "opening-" + girl + "-day-" + progression.Calendar.Day + "-slot-" + slot + ".json";
                            File.WriteAllText(Path.Combine(directory, snapshot), LovePlusSaveCodec.Serialize(
                                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story)));
                            observations.Add(new { girl = (uint)row["girl"], type = progression.Relationship((uint)row["girl"]).CharacterType,
                                variant = "natural", token = (string)row["token"], snapshot, slot, category,
                                eligible = true, predicate_values = values });
                        });
                    var file = "heroine-priority-calendar-20260406-" + suffix + "-girl-" + girl + ".json";
                    var result = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/friend-natural-quest-coverage", file)));
                    if (neneDeferred)
                    {
                        var baseline = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/friend-natural-quest-coverage",
                            "heroine-priority-calendar-20260406-post-dream-visible-player" +
                            revisionSuffix + "-girl-2.json")));
                        var first = result["player_declaration_deferrals"].FirstOrDefault();
                        if (first == null) throw new InvalidOperationException("Deferred player never chose an alternate action");
                        JArray Before(JToken actions) => new JArray(actions.Where(action =>
                            (int)action["day"] < (int)first["day"] ||
                            ((int)action["day"] == (int)first["day"] && (int)action["slot"] < (int)first["slot"])));
                        if (!JToken.DeepEquals(Before(result["player_actions"]), Before(baseline["player_actions"])))
                            throw new InvalidOperationException("Deferred player changed before first intentional action choice");
                    }
                    restores += (int)result["adv_save_restores"];
                    runs.Add(new { file, final_day = (int)result["final_day"], final_partner = (int)result["final_partner"],
                        selected_actions = result["player_adv_choices"], declaration_deferrals = result["player_declaration_deferrals"],
                        save_restores = (int)result["adv_save_restores"] });
                }
                if (completed != observations.Count)
                    throw new InvalidOperationException("Natural post-dream entry/completion counts differ");
                File.WriteAllText(Path.Combine(directory, "report.json"), JsonConvert.SerializeObject(new {
                    scope = "New-game players selecting existing actions; no score, flag, TYPE or rule overrides",
                    scripts = completed, save_restores = restores, runs, observations
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_FRIEND_POST_DREAM_NATURAL_OK routes=" + runs.Count + " scripts=" + completed + " restores=" + restores);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }
    }
}
