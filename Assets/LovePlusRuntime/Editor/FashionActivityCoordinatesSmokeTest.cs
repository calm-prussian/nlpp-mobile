using System;
using System.IO;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FashionActivityCoordinatesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Directory.GetCurrentDirectory();
            var casual = LoverCasualClothingSmokeTest.VerifyCoordinate(root, Path.Combine(root, "tools/data/lover_casual_coordinate_activity_native.json"));
            var temporary = LoverCasualClothingSmokeTest.VerifyCoordinate(root, Path.Combine(root, "tools/data/lover_casual_coordinate_temporary_native.json"));
            var meeting = LoverMeetingCoordinateSmokeTest.Verify(root, Path.Combine(root, "tools/data/lover_meeting_coordinate_activity_native.json"));
            var night = LplusNightwearSmokeTest.Verify(root, Path.Combine(root, "tools/data/lplus_nightwear_coordinate_activity_native.json"));
            var database = LovePlusFashionDocument.FromJson(File.ReadAllText(Path.Combine(root, "build/LovePlusContentFull/v1/performance/unity_fashion_v1.json")));
            var absent = AbsentLoverVisibleComparison.Verify(root, Path.Combine(root, "tools/data/capsule_absent_lover_visible_native.json"), database);
            if (casual != 36 || temporary != 18 || meeting != 72 || night != 72 || absent != 45)
                throw new InvalidOperationException($"Incomplete activity matrix {casual}/{temporary}/{meeting}/{night}/{absent}");
            LoverCasualClothingSmokeTest.RunAll(root);
            LoverMeetingCoordinateSmokeTest.Verify(root);
            LplusNightwearSmokeTest.Verify(root);
            CapsuleHomeGallerySmokeTest.RunFromCommandLine();
            CapsuleYouthClockSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FASHION_ACTIVITY_OK: 243 original-coordinate/temporary/filter projections; default-mode regressions, Home batch and clock");
        }
    }
}
