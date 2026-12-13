using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateLocationVisitsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_location_visits_native.json")));
            var checks = 0;
            for (var i = 0; i < proof["roots"].Count(); i++)
            {
                Require(LovePlusLoverDateLocationVisits.RootMap((int)proof["root_start"] + i) == (int)proof["roots"][i], "35ee08 root " + i);
                checks++;
            }
            var visits = new LovePlusLoverDateLocationVisits();
            Compare(visits, proof["initial"]);
            foreach (var row in proof["append"])
            {
                visits.RestoreSnapshot(row["before"].ToObject<LovePlusLoverDateLocationVisits.Snapshot>());
                visits.Append((short)row["selected"]);
                Compare(visits, row["after"]);
                checks++;
            }
            visits = new LovePlusLoverDateLocationVisits();
            foreach (var row in proof["sequence"])
            {
                visits.Append((short)row["selected"]);
                Compare(visits, row["after"]);
                var restored = new LovePlusLoverDateLocationVisits();
                restored.RestoreSnapshot(visits.CaptureSnapshot()); visits = restored;
                Compare(visits, row["after"]);
                checks++;
            }
            var state = new ScenarioGameState();
            var statistics = new LovePlusLoverStatisticsState(state);
            statistics.InitializeNewSave();
            Compare(statistics, proof["initial_statistics"]);
            foreach (var row in proof["statistics"])
            {
                Compare(statistics, row["before"]);
                statistics.RecordDateLocation((short)row["map"], ReadClock(row["clock"]));
                Compare(statistics, row["after"]);
                state = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                statistics = new LovePlusLoverStatisticsState(state);
                Compare(statistics, row["after"]);
                checks++;
            }
            foreach (var row in proof["started"])
            {
                Compare(statistics, row["before"]);
                statistics.RecordDateStarted(ReadClock(row["clock"]));
                Compare(statistics, row["after"]);
                checks++;
            }
            foreach (var row in proof["copies"])
            {
                var allowed = (uint)row["state"] == 0 || (uint)row["state"] > 9;
                Require((string)row["after"] == (string)row[allowed ? "source" : "before"], "3b24d0 exact70B copy");
                Require((uint)row["state_after"] == (allowed ? 1u : (uint)row["state"]), "3b24d0 state gate");
            }
            foreach (var row in proof["task_copies"])
            {
                Require((string)row["source"] == (string)row["task"] && (string)row["task"] == (string)row["host"],
                    "Original entry context ->4b4cf8 task+94 ->3b24d0 host+44 exact copies");
                Require((int)row["original_map"] == 201, "Host+84 original appointment map");
                checks++;
            }
            foreach (var row in proof["host"])
            {
                state = new ScenarioGameState(); statistics = new LovePlusLoverStatisticsState(state);
                statistics.InitializeNewSave(); visits = new LovePlusLoverDateLocationVisits();
                LovePlusLoverDateLocationVisitHost.BeforeStageScript((uint)row["stage"], (short)row["selected"],
                    (short)row["original_map"], ReadClock(row["clock"]), (bool)row["statistics_present"] ? statistics : null, visits);
                Compare(visits, row["visits"]); Compare(statistics, row["statistics"]);
                Require((int)row["returned"] == 0, "Original host side effects occur before zero-token return");
                checks++;
            }
            // Old checkpoints must not synthesize thirty prior visits or a first
            //map. A real new event recovers exactly the written newest record.
            var legacyState = new ScenarioGameState();
            legacyState.WriteNativeValue(LovePlusLoverStatisticsState.DateHistoryAvailableKey, 1);
            legacyState.WriteNativeValue(LovePlusLoverStatisticsState.DateYearKey, 2012);
            legacyState.WriteNativeValue(LovePlusLoverStatisticsState.DateMonthKey, 4);
            legacyState.WriteNativeValue(LovePlusLoverStatisticsState.DateDayKey, 15);
            var legacy = new LovePlusLoverStatisticsState(legacyState);
            Require(legacy.TryWasDateStartedOn(new DateTime(2012,4,15,12,0,0), out var sameDay) && sameDay,
                "Existing known calendar date remains available");
            Require(!legacy.TryReadLatestDateClock(out var unusedClock) && !legacy.TryReadFirstDateLocation(out var unusedMap) &&
                !legacy.TryReadDateLocation(0, out unusedMap, out unusedClock), "Unknown legacy fields");
            var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012,6,10,18,37,22,345));
            legacy.RecordDateLocation(-1, clock);
            Require(!legacy.TryReadDateLocation(0, out unusedMap, out unusedClock), "499810 -1 is a complete no-op");
            legacy.RecordDateLocation(201, clock);
            Require(legacy.TryReadDateLocation(0, out var newest, out var written) && newest == 201 && written.year == 2012 &&
                !legacy.TryReadDateLocation(1, out unusedMap, out unusedClock) && !legacy.TryReadFirstDateLocation(out unusedMap),
                "New write preserves unknown older/first history");
            Require(legacy.TryReadLatestDateClock(out written) && written.minute == 37 && written.millisecond == 345, "Latest complete clock");
            var before = legacyState.SnapshotNativeValues(); var beachVisits = new LovePlusLoverDateLocationVisits();
            var rejected = false;
            try { LovePlusLoverDateLocationVisitHost.BeforeStageScript(11,305,201,clock,legacy,beachVisits); }
            catch (NotSupportedException) { rejected = true; }
            Require(rejected && before.OrderBy(pair => pair.Key).SequenceEqual(legacyState.SnapshotNativeValues().OrderBy(pair => pair.Key)) &&
                beachVisits.CaptureSnapshot().count == 0, "Beach owner boundary rejects before mutation");
            Debug.Log("LoverDateLocationVisitsSmokeTest PASS cases=" + checks + " persistence/legacy/beach=PASS");
        }

        private static LovePlusLoverDateStageRules.Clock ReadClock(JToken row) => new LovePlusLoverDateStageRules.Clock
        {
            year = (uint)row[0], month = (byte)row[1], day = (byte)row[2], weekday = (byte)row[3],
            hour = (byte)row[4], minute = (byte)row[5], second = (byte)row[6], millisecond = (ushort)row[7]
        };

        private static void Compare(LovePlusLoverDateLocationVisits owner, JToken expected)
        {
            Require(JToken.DeepEquals(JToken.FromObject(owner.CaptureSnapshot()), expected), "3ad9c0 complete snapshot");
        }

        private static void Compare(LovePlusLoverStatisticsState owner, JToken expected)
        {
            Require(owner.TryReadFirstDateLocation(out var first) && first == (short)expected["first_map"], "499810 first map");
            for (var i = 0; i < 30; i++)
            {
                Require(owner.TryReadDateLocation(i, out var map, out var clock) && map == (short)expected["maps"][i], "499810 map " + i);
                CompareClock(clock, expected["clocks"][i]);
            }
            Require(owner.TryReadLatestDateClock(out var latest), "Latest clock known");
            CompareClock(latest, expected["latest"]);
        }

        private static void CompareClock(LovePlusLoverDateStageRules.Clock actual, JToken expected)
        {
            Require(new uint[] { actual.year, actual.month, actual.day, actual.weekday, actual.hour, actual.minute,
                actual.second, actual.millisecond }.SequenceEqual(expected.Select(value => (uint)value)), "Raw12B clock mismatch");
        }

        private static void Require(bool condition, string diagnostic)
        { if (!condition) throw new InvalidOperationException(diagnostic); }
    }
}
