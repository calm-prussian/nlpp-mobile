using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendSeasonalEncounterSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        internal static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var evidence = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/friend-seasonal-encounter-evidence-v1.json")));
            Require((string)evidence["code_bin"]["sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "image identity");
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(root, "build/LovePlusContent/v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "content");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var cases = evidence["cases"].ToArray();
            Require(cases.Length == 12, "three girls by four seasons");
            var routes = 0;
            foreach (var row in cases)
            foreach (var opening in new[] { true, false })
            {
                var girl = (int)row["girl"];
                var season = (int)row["season"];
                // Calendar test inputs, not a replacement season command.
                var date = new DateTime(2026, new[] { 4, 7, 10, 1 }[season], 6);
                var progression = new LovePlusProgressionState(originalDate:
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(date));
                progression.OpeningProfile.SetCharacter(girl);
                progression.OpeningProfile.SetInitialSeason(season);
                Require(progression.Calendar.OriginalDate.SeasonIndex == season, "calendar fixture");
                var state = new ScenarioGameState();
                var wrapper = row[opening ? "opening_wrapper" : "subsequent_wrapper"];
                var wrapperToken = Token((string)wrapper["wrapper_token"]);
                var childToken = (string)row["token"];
                var witnessed = new List<string>();
                var matchedCalls = 0;
                FriendModeHeadlessReplaySmokeTest.RunRoute(
                    opening ? 0x1000000000000000ul : wrapperToken,
                    state, progression, scan, catalog, 0, 0,
                    openingGirl: opening ? girl : (int?)null,
                    observeRuntime: runtime => runtime.OperationExecuting += operation =>
                    {
                        if (operation.op != "dispatch_token64") return;
                        if (cases.Any(candidate => (string)candidate["token"] == operation.token_hex))
                            witnessed.Add(operation.token_hex);
                        if (runtime.CurrentScenarioObject.route.Key == wrapperToken &&
                            operation.token_hex == childToken &&
                            operation.source_offsets[0] == (int)wrapper["call_offset"])
                            matchedCalls++;
                    });
                Require(matchedCalls == 1 && witnessed.SequenceEqual(new[] { childToken }),
                    row["guide_case_id"] + " selected exactly the original seasonal child");
                foreach (var flagRow in cases)
                {
                    var flag = (uint)flagRow["introduction_flag"];
                    Require(state.ReadBitFlag(flag) == (flag == (uint)row["introduction_flag"] ? 1u : 0u),
                        "only this girl/season is introduced: " + row["guide_case_id"]);
                }
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                        DateTimeOffset.Parse("2026-09-23T00:00:00Z")))));
                Require(restored.ScenarioState.ReadBitFlag((uint)row["introduction_flag"]) == 1 &&
                    restored.Progression.Calendar.OriginalDate.SeasonIndex == season, "save round trip");
                routes++;
            }
            Debug.Log("LOVEPLUS_FRIEND_SEASONAL_ENCOUNTER_OK full_openings=12 isolated_later_wrappers=12 saves=" + routes);
        }

        private static ulong Token(string value) => ulong.Parse(value.Substring(2), NumberStyles.HexNumber);

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Seasonal encounter: " + detail);
        }
    }
}
