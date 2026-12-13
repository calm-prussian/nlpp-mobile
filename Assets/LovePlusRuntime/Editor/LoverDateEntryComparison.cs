using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateEntryComparison
    {
        public static int Verify(string root)
        {
            var cases = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_entry_native.json")))["cases"];
            var count = 0;
            foreach (var row in cases)
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                foreach (var record in row["records"])
                {
                    var slot = (int)record["slot"];
                    snapshot.records[slot] = new LovePlusLoverAppointmentRecordSnapshot
                    {
                        date = Date(record["date"]).ToString("O"), spot = (int)record["spot"],
                        native_empty_date_known = false,
                        status = (byte)record["status"], flags = (byte)record["flags"]
                    };
                }
                var appointments = LovePlusLoverAppointmentState.Restore(snapshot);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(appointments.CaptureSnapshot());
                var context = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, Date(row["execution"]));
                Require(context.SourceSlot == (int)row["selected_slot"] && context.DateType == (int)row["date_type"] &&
                    context.MainMap == (int)row["main_map"] && context.ScheduledAt.Hour == (int)row["scheduled_hour"] &&
                    context.ScheduledAt.Minute == (int)row["scheduled_minute"], "Original task appointment/type differs.");
                var time = row["execution_context"];
                Require(context.ExecutedAt == new DateTime((int)time[0], (int)time[1], (int)time[2],
                    (int)time[4], (int)time[5], (int)time[6], (int)time[7] | ((int)time[8] << 8)), "Entry execution clock was replaced with appointment clock.");
                Require(context.RequirementClock.Date == context.ExecutedAt.Date && context.RequirementClock.Hour == context.ScheduledAt.Hour &&
                    context.RequirementClock.Minute == context.ScheduledAt.Minute && context.RequirementClock.Second == context.ExecutedAt.Second &&
                    context.RequirementClock.Millisecond == context.ExecutedAt.Millisecond, "Requirement clock combines wrong owners.");
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(appointments.CaptureSnapshot()) == before, "Entry consumed or mutated appointment early.");
                appointments.Clear(context.SourceSlot);
                Require(context.ScheduledAt == Date(row["records"][context.SourceSlot]["date"]), "Entry aliases mutable appointment owner.");
                count++;
            }
            var rejected = false;
            try { LovePlusLoverDateEntryContext.FromMainDateTask(new LovePlusLoverAppointmentState(), DateTime.Now); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Entry invented a date for an empty appointment.");
            return count;
        }
        private static DateTime Date(JToken values) => new DateTime((int)values[0], (int)values[1], (int)values[2],
            (int)values[3], (int)values[4], (int)values[5], (int)values[6]);
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
