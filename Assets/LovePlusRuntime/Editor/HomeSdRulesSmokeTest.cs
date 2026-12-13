using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class HomeSdRulesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/home_sd_native.json")))["rows"];
            var count = 0;
            foreach (var row in rows)
            {
                var selection = LovePlusHomeSdRules.Select((int)row["girl"], new DateTime(2026, (int)row["month"], 15, (int)row["hour"], 0, 0),
                    (int)row["activity"], (bool)row["holiday"], (bool)row["seen"], false,
                    bound => bound == 2000 ? (uint)row["draw"] : 0);
                if (selection.Model != (int)row["model"]) throw new InvalidOperationException("Home SD native mismatch: " + row + " actual=" + selection.Model);
                count++;
            }
            Debug.Log("LOVEPLUS_HOME_SD_RULES_OK:" + count);
            var notices = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/home_notices_native.json")))["rows"];
            var flags = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/home_sd_notices_native.json")))["rows"];
            foreach (var row in notices)
            {
                var time = DateTime.Parse((string)row["date"]);
                var profile = new LovePlusPlayerProfile("山田", "太郎", "やまだ", "たろう", (int)row["birthMonth"], (int)row["birthDay"]);
                var state = new ScenarioGameState();
                if ((bool)row["blocked"]) foreach (var item in flags) foreach (var flag in item["flags"])
                    if ((uint)flag != 0) state.WriteBitFlag((uint)flag, 1);
                var appointments = new LovePlusLoverAppointmentState();
                if ((bool)row["suppress"])
                {
                    var snapshot = appointments.CaptureSnapshot();
                    snapshot.records[3].status = 1; snapshot.records[3].date = time.ToString("O"); snapshot.records[3].native_empty_date_known=false;
                    appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                }
                var selected = LovePlusHomeCurrentAction.Resolve(time, (int)row["girl"], profile,
                    new DateTime(2025, 5, 19), null, appointments, state);
                if (selected.SpecialEvent != (int)row["event"])
                    throw new InvalidOperationException("Home reminder native mismatch: " + row + " actual=" + selected.SpecialEvent);
            }
            Debug.Log("LOVEPLUS_HOME_REMINDERS_OK:" + notices.Count());
        }
    }
}
