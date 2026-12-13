using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SpecialDateFreeTimeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_SPECIAL_DATE_FREE_TIME_OK: " + Verify(Directory.GetCurrentDirectory()));
        }

        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/special_date_free_time_native.json")));
            var count = 0;
            foreach (var row in document["starts"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.hunger = (short)row["hunger"];
                snapshot.action_plan = new byte[18];
                Array.Copy(row["plan"].ToObject<byte[]>(), 0, snapshot.action_plan, 12, 6);
                var request = LovePlusLoverFreeTimeRequest.ForSpecialDate(row["arguments"].Last.Value<uint>(),
                    LovePlusLoverDateScriptState.Restore(snapshot), (int)row["date_type"], (bool)row["accessories"]);
                Require(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].ToObject<byte[]>()),
                    "Original special date descriptor " + row);
                Require(request.AllowsBackgroundInteraction && request.AllowsSpecialInteraction,
                    "Mode 3 starts both original feedback tasks independently of menu flags");
                count++;
            }
            foreach (var row in document["accessories"])
            {
                var visible = new LovePlusCoordinateAppearance();
                visible.GeneratedItems[0] = (int)row[0];
                Require(LovePlusLoverFreeTimeRequest.HasAccessoryTopics(visible) == ((int)row[1] > 0),
                    "Original visible accessory topic classification " + row);
                count++;
            }
            foreach (var row in document["menus"])
            {
                var finished = LovePlusLoverFreeTimeRequest.TryResolveMenuResult((int)row["selected"],
                    (int)row["special"] != 0, (int)row["touch"] != 0, out var result);
                Require(finished == ((int)row["ending"] != 0) && result == (byte)row["end_type"],
                    "Original special date menu result " + row);
                count++;
            }
            foreach (var row in document["background_starts"])
            {
                Require((int)row["phase"] == 4
                    && row["calls"].Any(call => (int)call[0] == 0x458084 && (int)call[1] == 3)
                    && row["calls"].Any(call => (int)call[0] == 0x458214 && (int)call[1] == 13),
                    "Original mode 3 must start both feedback tasks");
                count++;
            }
            return count;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
