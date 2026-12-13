using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFullCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunCommonFromCommandLine();
            RunOwnerFixture("build/fashion-complete-20260930/native-full-coordinate.json");
        }

        public static void RunMatrixFromCommandLine() =>
            RunOwnerFixture("build/fashion-complete-20260930/native-coordinate-matrix.json");

        private static void RunOwnerFixture(string path)
        {
            var fixture = JObject.Parse(File.ReadAllText(path));
            Require((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Coordinate oracle uses an unverified original image");
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Complete native coordinate regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: fashion);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                var count = 0;
                foreach (var row in fixture["cases"])
                {
                    var girl = (uint)row["girl"];
                    fashion.ResetCharacter(girl);
                    fashion.SetMp3Equip((uint)row["equip"], girl);
                    var date = DateTime.Parse((string)row["date"]);
                    var draws = new Queue<JToken>(row["draws"]);
                    fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                    {
                        CurrentDate = () => new LovePlusOriginalCalendarDate(date.Year, date.Month, date.Day, "native-full-fixture"),
                        CurrentLoverGirl = () => -1,
                        CurrentCharacterType = _ => (int)row["personality"],
                        CurrentBackground = () => (int)row["background"],
                        CurrentHour = () => (int)row["hour"],
                        NextRandom = bound =>
                        {
                            Require(draws.Count > 0, "Unexpected full-coordinate draw: " + row);
                            var draw = draws.Dequeue();
                            Require(bound == (uint)draw[0], $"Full-coordinate RNG {bound} != {draw[0]}: {row}");
                            return (uint)draw[1];
                        }
                    });
                    registry.Execute((NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext),
                        BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { runtime, new ScenarioOperation
                        { op = "call_native", function_id = 43, function = "fashionCoordinate", argument_count = 2 },
                        new uint[] { (uint)row["context"], girl } }, null));
                    var actual = fashion.CaptureCoordinateAppearance(girl);
                    var expected = ReadAppearance(row["expected"]);
                    Require(actual.Cloth.SequenceEqual(expected.Cloth) && actual.Variants.SequenceEqual(expected.Variants) &&
                        actual.Items.SequenceEqual(expected.Items) && actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) &&
                        actual.Hair == expected.Hair && actual.Color.SequenceEqual(expected.Color) && draws.Count == 0,
                        $"Full-coordinate mismatch actual={Newtonsoft.Json.JsonConvert.SerializeObject(actual)} drawsLeft={draws.Count}: {row}");
                    var state = fashion.CaptureState(girl);
                    Require(state.CoordinateContext == (uint)row["expected"]["context"] && state.CoatEquip == (uint)row["expected"]["coat_equip"],
                        "Complete coordinate context/equipment differs: " + row);
                    if (actual.Hair >= 997 && actual.Hair <= 999)
                    {
                        LovePlusFashionAppearanceState published = null;
                        Action<LovePlusFashionAppearanceState> capture = value => published = value;
                        fashion.AppearanceChanged += capture;
                        fashion.SetHairColor(actual.Color[0], actual.Color[1], actual.Color[2], girl);
                        fashion.AppearanceChanged -= capture;
                        Require(published?.HairResolution?.Selector == actual.Hair &&
                            published.HairResolution.Resource.model_components.Length == 1,
                            "Special hair selector was dropped before visual assembly: " + row);
                    }
                    count++;
                }
                Debug.Log($"LOVEPLUS_COORDINATE_FULL_OK: {count} complete owner/RNG cases");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        public static void RunCommonFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-complete-20260930/native-full-coordinate.json"));
            var defaults = JObject.Parse(File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativeFriendPrelude.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var girl = (uint)row["girl"];
                var input = row["tails"].Last();
                var state = ReadAppearance(input["state"]);
                var draws = new Queue<JToken>(row["draws"].Skip((int)input["draw_count"]));
                Func<uint, uint> random = bound =>
                {
                    Require(draws.Count > 0, "Unexpected common random draw: " + row);
                    var draw = draws.Dequeue();
                    Require(bound == (uint)draw[0], $"Common RNG bound {bound} != {draw[0]}: {row}");
                    return (uint)draw[1];
                };
                database.TryGetFashionHairDefault(girl, out var hair);
                var actual = LovePlusCoordinateCommon.ApplyFriend(girl, (int)input["state"]["context"], state,
                    hair.hair_selector, hair.hair_lookup_field_04, (int)input["state"]["body_type"], DateTime.Parse((string)row["date"]).Month,
                    (int)row["personality"], 2, (int)row["background"], random,
                    ReadNullable(input["state"]["temporary"]), ReadNullable(input["state"]["casual"]), out _, out _);
                var expected = ReadAppearance(row["expected"]);
                Require(actual.Items.SequenceEqual(expected.Items) && actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) &&
                    actual.Hair == expected.Hair && draws.Count == 0,
                    $"Common mismatch actual items=[{string.Join(",", actual.Items)}] hair={actual.Hair} drawsLeft={draws.Count}: {row}");
                count++;
            }
            Debug.Log($"LOVEPLUS_COORDINATE_COMMON_OK: {count} complete native tail cases");
        }

        public static void RunSequencesFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-complete-20260930/native-coordinate-sequences.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText("build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Continuous native wardrobe regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var count = 0;
                foreach (var sequence in fixture["sequences"])
                {
                    var girl = (uint)sequence["girl"];
                    fashion.ResetCharacter(girl);
                    fashion.SetMp3Equip((uint)sequence["equip"], girl);
                    foreach (var row in sequence["steps"])
                    {
                        var date = DateTime.Parse((string)row["date"]);
                        var draws = new Queue<JToken>(row["draws"]);
                        fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                        {
                            CurrentDate = () => new LovePlusOriginalCalendarDate(date.Year, date.Month, date.Day, "native-sequence"),
                            CurrentLoverGirl = () => -1,
                            CurrentCharacterType = _ => (int)sequence["personality"],
                            CurrentBackground = () => -1,
                            CurrentHour = () => (int)row["hour"],
                            NextRandom = bound =>
                            {
                                Require(draws.Count > 0, $"Sequence {count} consumed an extra draw: {row}");
                                var draw = draws.Dequeue();
                                Require(bound == (uint)draw[0], $"Sequence {count} RNG {bound} != {draw[0]}: {row}");
                                return (uint)draw[1];
                            }
                        });
                        fashion.Coordinate((uint)row["context"], girl);
                        var actual = fashion.CaptureCoordinateAppearance(girl);
                        var expected = ReadAppearance(row["expected"]);
                        AssertAppearance(actual, expected, $"Sequence {count} owner", row);
                        Require(draws.Count == 0, $"Sequence {count} skipped native random draws: {row}");
                        var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fashion);
                        var owner = states.GetValue((int)girl);
                        var history = (LovePlusCoordinateHistory)owner.GetType().GetField("CoordinateHistory").GetValue(owner);
                        AssertAppearance(history.Casual, ReadNullable(row["expected"]["casual"]), $"Sequence {count} casual", row);
                        AssertAppearance(history.Temporary, ReadNullable(row["expected"]["temporary"]), $"Sequence {count} temporary", row);
                        Require(history.RecentSelectors.SequenceEqual(row["expected"]["history"].Select(pair => (int)pair[0])) &&
                            history.RecentVariants.SequenceEqual(row["expected"]["history"].Select(pair => (uint)pair[1])),
                            $"Sequence {count} recent clothing differs: {row}");
                        // Public snapshots must not hand out a mutable owner/cache array.
                        actual.Color[0] ^= 255;
                        Require(fashion.CaptureCoordinateAppearance(girl).Color[0] == expected.Color[0], "Appearance capture aliases owner state");
                        count++;
                    }
                }
                Debug.Log($"LOVEPLUS_COORDINATE_SEQUENCE_OK: {count} continuous owner/history/RNG steps");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void AssertAppearance(LovePlusCoordinateAppearance actual, LovePlusCoordinateAppearance expected, string name, JToken row)
        {
            if (actual == null || expected == null)
            {
                Require(actual == null && expected == null, $"{name} missing/unexpected descriptor: {row}");
                return;
            }
            Require(actual.Cloth.SequenceEqual(expected.Cloth) && actual.Variants.SequenceEqual(expected.Variants) &&
                actual.Items.SequenceEqual(expected.Items) && actual.GeneratedItems.SequenceEqual(expected.GeneratedItems) &&
                actual.Hair == expected.Hair && actual.Color.SequenceEqual(expected.Color),
                $"{name} mismatch actual={Newtonsoft.Json.JsonConvert.SerializeObject(actual)}: {row}");
        }

        private static LovePlusCoordinateAppearance ReadNullable(JToken value) =>
            value == null || value.Type == JTokenType.Null ? null : ReadAppearance(value);

        private static LovePlusCoordinateAppearance ReadAppearance(JToken value) => new LovePlusCoordinateAppearance
        {
            Cloth = value["cloth"].Select(pair => (int)pair[0]).ToArray(),
            Variants = value["cloth"].Select(pair => (uint)pair[1]).ToArray(),
            Items = value["items"].Select(item => (int)item).ToArray(),
            GeneratedItems = value["generated_items"].Select(item => (int)item).ToArray(),
            Hair = (int)value["hair"], Color = value["color"].Select(item => (uint)item).ToArray()
        };

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
