using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDynamicSpotSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_dynamic_spot_native.json"));
            foreach (var row in proof["cases"])
            {
                var owner = new LovePlusLoverDateSpotSelection();
                owner.RestoreSnapshot(row["before"].ToObject<LovePlusLoverDateSpotSelection.Snapshot>());
                var v = row["input"];
                var input = new LovePlusLoverDateSpotSelection.Input((uint)v["year"], (sbyte)v["month"],
                    (sbyte)v["day"], (sbyte)v["hour"], true, false, 0, 0, 10, 0, 0);
                var draws = 0;
                var result = owner.Prepare((int)row["spot"], input, bound => { draws++; return (uint)v["raw_random"]; });
                Require(result.Count == (uint)row["count"] && draws == (int)row["draws"] &&
                    result.SpecialRandomCacheWrite == (byte)v["raw_random"] &&
                    result.LabelMaps.SequenceEqual(row["labels"].Select(label => (short)label[1])), "Dynamic preparation differs: " + row);
                Compare(owner, row["prepared"]);
                var selection = owner.Select(1);
                Require(unchecked((uint)selection.Map) == (uint)row["selected"] &&
                    (selection.CinemaFlag ?? false) == ((int)row["cinema_flag"] != 0), "Dynamic selection differs: " + row);
                Compare(owner, row["after"]);
            }
            LoverDateSpotSelectionSmokeTest.RunFromCommandLine();
            foreach (var row in proof["requirements"]["rows"])
            {
                var entry = LovePlusLoverAppointmentCatalog.Find((int)row[0]);
                var date = new DateTime((int)row[1], (int)row[2], (int)row[3], (int)row[4], 0, 0);
                var required = entry.RequiredGradeWithoutReputation(date, query => query == (int)row[5], (int)row[5] == 999);
                var actual = Enumerable.Repeat(-1, 4).ToArray();
                if (required >= 0) actual[entry.AbilityAxisAt(date)] = required;
                Require(actual.SequenceEqual(row.Skip(6).Select(value => (int)value)), "Programme requirement differs: " + row);
            }
            Debug.Log("LOVEPLUS_DYNAMIC_SPOT_OK: " + proof["cases"].Count() +
                " original146/147 programme, seasonal and repeated cinema choices; " + proof["requirements"]["rows"].Count() +
                " original363ce0 dynamic requirements; existing static menu regression.");
        }

        private static void Compare(LovePlusLoverDateSpotSelection owner, JToken expected)
        {
            var snapshot = owner.CaptureSnapshot();
            Require(snapshot.count == (uint)expected["count"] && snapshot.parent_map == (short)expected["parent_map"] &&
                snapshot.used.SequenceEqual(expected["used"].Select(value => (byte)value)) &&
                snapshot.submaps.SequenceEqual(expected["submaps"].Select(value => (short)value)) &&
                snapshot.keys.SequenceEqual(expected["keys"].Select(value => (uint)value)), "Dynamic owner differs: " + expected);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
