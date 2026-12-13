using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoginDayCounterSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var native = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/login_day_counter_native.json")));
            foreach (var row in native["arithmetic"])
                Require(LovePlusLoginDayCounterState.AddNative((uint)row["before"], (int)row["elapsed"]) ==
                    (uint)row["after"], "Original cumulative floor arithmetic differs.");
            var state = LovePlusLoginDayCounterState.CreateNewSave(new DateTime(2020, 1, 1, 23, 55, 0));
            foreach (var row in native["login_sequence"])
            {
                var date = DateTime.Parse((string)row["date"], CultureInfo.InvariantCulture);
                Require(state.TryObserveDate(date) && state.Value == (uint)row["value"],
                    "Original date baseline / cumulative floor differs.");
                var json = JsonConvert.SerializeObject(state.Capture());
                state = LovePlusLoginDayCounterState.Restore(JsonConvert.DeserializeObject<LovePlusLoginDayCounterSnapshot>(json));
                Require(json == JsonConvert.SerializeObject(state.Capture()), "Date floor save roundtrip differs.");
            }
            foreach (var row in native["predicate_rollback"])
            {
                state = LovePlusLoginDayCounterState.Restore(new LovePlusLoginDayCounterSnapshot
                {
                    value = (uint)row["before"], last_observed_date = "2020-01-01"
                });
                Require(state.TryRaiseRollbackFloor() && state.Value == (uint)row["after"],
                    "Selector117 rollback correction differs.");
            }
            state = LovePlusLoginDayCounterState.Restore(null);
            Require(!state.IsAvailable && !state.TryObserveDate(new DateTime(2020, 1, 1)) &&
                !state.TryRaiseRollbackFloor() && state.Capture() == null,
                "Missing historical floor must stay unavailable.");
            VerifyCommandReads();
            Debug.Log("LOVEPLUS_LOGIN_DAY_COUNTER_OK: 35 arithmetic, 6 date observations, 5 rollback cases and unavailable history");
        }

        private static void VerifyCommandReads()
        {
            var count = LovePlusLoginDayCounterState.CreateNewSave(new DateTime(2020, 1, 1));
            var game = new ScenarioGameState();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
            LovePlusRenewalKissStatistics.RecordAttempts(game, 240);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(game, registry) { RejectGenericPortableCommands = true };
            uint Run(int id, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(id, args));
            Require(Run(402, 17) == 0 && Run(781, 9, 8) == 2, "Missing process changed a retail fallback.");
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
                { CourtRtcDays = () => count.IsAvailable ? count.Value : null });
            count.TryObserveDate(new DateTime(2020, 10, 27));
            Require(Run(402, 17) == 300 && Run(406) == 0 && Run(406, 9, 8) == 2 &&
                LovePlusRenewalKissStatistics.TryReadTotal(game, out var kisses) && kisses == 240,
                "Native 402/406 read the wrong RTC or kiss owner.");
            count = LovePlusLoginDayCounterState.Restore(null);
            Require(Run(402) == 0 && count.Capture() == null, "Missing history was changed by querying it.");
            LovePlusFriendStateCommands.Bind(vm, new LovePlusFriendStateCommands.Inputs
                { ProcessPresent = true, PlayerPresent = true, ReadPlayerType = () => -1 });
            Require(Run(781) == uint.MaxValue, "The applied player type lost its full word.");
            Debug.Log("LOVEPLUS_FLOW_QUERY_COMMANDS_OK");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
