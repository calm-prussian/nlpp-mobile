using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateAvailabilitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(),
                "tools/data/lover_date_availability_native.json")));
            var profile = LovePlusPlayerProfile.CreateDefault();
            var calendar = new LovePlusLoverCalendar(profile, new DateTime(2012, 4, 9), 0);
            var checks = 0;
            var birthplaces = LovePlusPlayerProfileCatalog.BirthplaceRegions.SelectMany(region => region.Birthplaces).ToArray();
            foreach (var row in document["swimming"])
            {
                var parts = row["date"].ToObject<int[]>();
                DateTime? clock = (bool)row["script"] ? new DateTime(parts[0], parts[1], parts[2]) : (DateTime?)null;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    ProcessPresent = (bool)row["script"], Calendar = (bool)row["today"] ? calendar : null,
                    Clock = () => clock
                });
                Require(Execute(runtime, Call(1120, new uint[(int)row["arity"]])) == (uint)row["expected"], "1120: " + row);
                checks++;
            }
            foreach (var row in document["family"])
            {
                var parts = row["date"].ToObject<int[]>();
                var birthday = row["birthday"].ToObject<int[]>();
                var clock = new DateTime(parts[0], parts[1], parts[2], parts[3], 0, 0);
                if ((bool)row["present"] && (bool)row["profile"] && (int)row["birthplace"] >= 0)
                {
                    var selectedProfile = new LovePlusPlayerProfile(profile.FamilyName, profile.GivenName,
                        profile.FamilyNameReading, profile.GivenNameReading, profile.HandleName,
                        birthday[0], birthday[1], profile.BloodType, birthplaces[(int)row["birthplace"]]);
                    Require(LovePlusLoverDateAvailability.FamilyAtHome(clock, selectedProfile,
                        new DateTime((int)row["anchor"], 4, 9)) == (uint)row["expected"], "Profile819: " + row);
                }
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateAvailability.Configure(commands, () => !(bool)row["present"] ? 1u :
                    !(bool)row["profile"] ? 1u : LovePlusLoverDateAvailability.FamilyAtHome(clock,
                        birthday[0], birthday[1], new DateTime((int)row["anchor"], 4, 9), (int)row["birthplace"]));
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                Require(Execute(runtime, Call(819, new uint[(int)row["arity"]])) == (uint)row["expected"], "819: " + row);
                checks++;
            }
            var retained = JObject.Parse(File.ReadAllText("tools/data/date-replay-family-weekday-native.json"));
            foreach (var row in retained["opcode87"].Concat(retained["weekday_controls"]))
            {
                var date = row["execution"].Values<int>().ToArray();
                var at = row["appointment"].Values<int>().ToArray();
                var input = row["profile"];
                var birthday = input["birthday"].Values<int>().ToArray();
                var confession = input["confession"].Values<int>().ToArray();
                var clock = new DateTime(date[0], date[1], date[2], at[0], at[1], 0);
                Require(LovePlusLoverDateAvailability.FamilyAtHome(clock, birthday[1], birthday[2],
                    new DateTime(confession[0], confession[1], confession[2]), (int)input["birthplace"],
                    (DayOfWeek)(int)row["raw_weekday"]) == (uint)row["result"], "Retained raw weekday: " + row);
                checks++;
            }
            foreach (var row in retained["archive_scalar_restore"])
            {
                var clock = row["function_input"]["clock"].Values<int>().ToArray();
                Require(LovePlusLoverDateAvailability.FamilyAtHome(new DateTime(clock[0], clock[1], clock[2], clock[4], clock[5], 0),
                    4, 14, new DateTime(2026, 4, 9), 12, (DayOfWeek)clock[3]) == (uint)row["result"],
                    "Archive restoration recomputed retained weekday: " + row);
                checks++;
            }
            Require(LovePlusLoverDateAvailability.FamilyAtHome(null, null, null) == 1 &&
                LovePlusLoverDateAvailability.FamilyAtHome(DateTime.Today, null, null) == 1, "Absent original family owner.");
            Debug.Log("LOVER_DATE_AVAILABILITY_PASS checks=" + checks);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
