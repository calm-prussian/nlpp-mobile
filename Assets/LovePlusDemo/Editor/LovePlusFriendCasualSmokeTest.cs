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
    public static class LovePlusFriendCasualSmokeTest
    {
        public static void RunFromCommandLine()
        {
            // The former fixtures stopped before 0x419ee8. Coordinate now
            // executes that tail, so compare complete transactions and genuine
            // continuous owner history instead of treating each warm call as cold.
            LovePlusFullCoordinateSmokeTest.RunFromCommandLine();
            LovePlusFullCoordinateSmokeTest.RunMatrixFromCommandLine();
            LovePlusFullCoordinateSmokeTest.RunSequencesFromCommandLine();
        }

        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            RunPreludeFromCommandLine();
            LovePlusCoordinateInputsSmokeTest.RunFromCommandLine();
            LovePlusSavedHairSmokeTest.RunFromCommandLine();
            LovePlusSavedAppearanceSmokeTest.RunFromCommandLine();
            LovePlusVisibleFashionSmokeTest.RunFromCommandLine();
            LovePlusScenarioAppearanceSmokeTest.RunFromCommandLine();
        }

        public static void RunPreludeFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/fashion-casual-20260930/native-prelude.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(
                "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json"));
            var host = new GameObject("Native Friend appearance prelude regression");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var stage = 0;
                fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                {
                    CurrentDate = () => new LovePlusOriginalCalendarDate(2026, 7, 15, "native-prelude"),
                    CurrentLoverGirl = () => -1,
                    FriendStoryStage = _ => stage
                });
                foreach (var row in fixture["cases"])
                {
                    var girl = (uint)row["girl"];
                    stage = (int)row["stage"];
                    fashion.ResetCharacter(girl);
                    fashion.SetMp3Equip((uint)row["equip"], girl);
                    fashion.SetHair(6, null, girl);
                    fashion.SetHairColor(1, 2, 3, girl);
                    fashion.SetSuntan(1, 2, girl);
                    fashion.Coordinate(1, girl);
                    var result = fashion.CaptureState(girl);
                    Require(result.HairSelector == (uint)row["expected"]["hair"] &&
                        result.HairColor.SequenceEqual(row["expected"]["color"].Select(value => (uint)value)),
                        "Native coordinate failed to restore hair/color after a display override: " + row);
                    Require(result.SuntanMode == 1 && result.SuntanStrength == 2,
                        "Friend appearance prelude reset an untouched native suntan field");
                    fashion.SetHair(6, null, girl);
                    fashion.SetHairColor(1, 2, 3, girl);
                    Require(fashion.CaptureState(girl).HairColor.SequenceEqual(new uint[] { 1, 2, 3 }),
                        "A subsequent script hair-color override was lost");
                    var hair = fashion.CaptureState(girl).HairSelector;
                    fashion.SetLockMode(1, girl);
                    fashion.Coordinate(1, girl);
                    Require(fashion.CaptureState(girl).HairSelector == hair &&
                        fashion.CaptureState(girl).HairColor.SequenceEqual(new uint[] { 1, 2, 3 }),
                        "Locked coordinate changed the appearance");
                }
                foreach (uint girl in new uint[] { 0, 1, 2 })
                {
                    fashion.ResetCharacter(girl);
                    var actual = fashion.CaptureState(girl);
                    Require(new uint[] { actual.Mp3Equip, actual.CoatEquip, actual.OuterEquip }.SequenceEqual(
                        fixture["constructor_equipment"].Select(value => (uint)value)),
                        "Initial equipment differs from code.bin owner constructor 0x4223c8");
                }
                Debug.Log($"LOVEPLUS_FRIEND_PRELUDE_OK: {fixture["cases"].Count()} native appearance resets, overrides and locks");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
