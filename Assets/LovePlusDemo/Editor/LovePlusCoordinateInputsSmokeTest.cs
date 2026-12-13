using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCoordinateInputsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/fashion-rules-20260930/native-coordinate-inputs.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Original coordinate input regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var state = new ScenarioGameState();
                var date = new LovePlusOriginalCalendarDate(2026, 1, 1, "native-coordinate-fixture");
                var lover = -1;
                int? runtimeKind = null;
                var environment = new LovePlusFashionCoordinateEnvironment
                {
                    CurrentDate = () => date, CurrentState = () => state,
                    CurrentLoverGirl = () => lover, CurrentRuntimeKind = _ => runtimeKind
                };
                fashion.SetCoordinateEnvironment(environment);
                var count = 0;
                foreach (var row in fixtures["cases"])
                {
                    var parsed = DateTime.ParseExact((string)row["date"], "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture);
                    date = new LovePlusOriginalCalendarDate(parsed.Year, parsed.Month, parsed.Day, "native-coordinate-fixture");
                    environment.FriendMonth = date.Month;
                    state.WriteU8Flag((uint)fixtures["keys"]["context20_byte_flag"], (uint)row["byte_value"]);
                    var girl = (uint)row["girl"];
                    fashion.ResetCharacter(girl);
                    fashion.SetMp3Equip(0, girl); // The ARM fixture explicitly seeds equip=0.
                    fashion.Coordinate((uint)row["context"], girl);
                    var states = (Array)typeof(LovePlusFashionPresentationController).GetField("states",
                        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fashion);
                    var owner = states.GetValue((int)girl);
                    var selectors = (uint?[])owner.GetType().GetField("ClothSlotSelectors").GetValue(owner);
                    var variants = (uint[])owner.GetType().GetField("ClothSlotVariants").GetValue(owner);
                    for (var slot = 0; slot < 4; slot++)
                    {
                        var expected = (int)row["expected"]["cloth"][slot][0];
                        var actual = selectors[slot].HasValue ? (int)selectors[slot].Value : -1;
                        Require(actual == expected && (expected < 0 || variants[slot] == (uint)row["expected"]["cloth"][slot][1]),
                            $"Native coordinate inputs mismatch: {row}; slot={slot}; actual={actual}/v{variants[slot]}");
                    }
                    Require(fashion.CaptureState(girl).CoordinateContext == (uint)row["effective_context"],
                        "Native recursive fallback must store its effective coordinate context");
                    count++;
                }
                var resolver = new LovePlusFashionCoordinateResolver(database);
                var gateCount = 0;
                Require(LovePlusFashionCoordinateEnvironment.Context19BitFlag == (uint)fixtures["keys"]["context19_bit_flag"] &&
                    LovePlusFashionCoordinateEnvironment.Context20ByteFlag == (uint)fixtures["keys"]["context20_byte_flag"] &&
                    LovePlusFashionCoordinateEnvironment.Context21ByteFlag == (uint)fixtures["keys"]["context21_byte_flag"],
                    "Coordinate service keys disagree with code.bin literals");
                foreach (var row in fixtures["gates"])
                {
                    lover = (int)row["lover"];
                    runtimeKind = (int)row["kind"];
                    state.WriteBitFlag(LovePlusFashionCoordinateEnvironment.Context19BitFlag, (uint)row["enabled"]);
                    state.WriteU8Flag(LovePlusFashionCoordinateEnvironment.Context21ByteFlag, (uint)row["enabled"]);
                    state.WriteSavedAppearance(0, (bool)row["record_exists"] ? new LovePlusSavedAppearance
                        { appearance_flags = (uint)row["flags"] } : null);
                    var context = (uint)row["context"];
                    var result = resolver.Resolve(context == 19 ? 0u : 2u, context, 0, environment);
                    Require(result.Resolved && result.Assignments.First(value => value.Slot == 0).Selector == (uint)row["expected"][0],
                        "Native mode/saved-record gate mismatch: " + row);
                    gateCount++;
                }
                lover = 0;
                runtimeKind = null;
                state.WriteBitFlag(LovePlusFashionCoordinateEnvironment.Context19BitFlag, 1);
                state.WriteSavedAppearance(0, new LovePlusSavedAppearance { appearance_flags = 0x40 });
                Require(!resolver.Resolve(0, 19, 0, environment).Resolved,
                    "Missing Lover kind was silently replaced with a Friend contact stage");
                Debug.Log($"LOVEPLUS_COORDINATE_INPUTS_OK: {count} native date/flag/fallback clothing fixtures, {gateCount} native mode gates");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
