using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverIncomingMeetingCandidateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_incoming_meeting_candidate_native.json")));
            foreach (var row in document["rows"])
            {
                var input = row["inputs"];
                var now = input["date"] == null ? new DateTime(2024,4,15,12,0,0) : DateTime.Parse((string)input["date"]);
                var state = new ScenarioGameState();
                var statistics = new LovePlusLoverStatisticsState(state); statistics.InitializeNewSave();
                var incoming = new LovePlusLoverIncomingTelephoneState(state); incoming.InitializeNewSave();
                incoming.ObserveDailyCounters((byte?)input["cooldown"] ?? 0, 0, new byte[5]);
                var mail = new LovePlusLoverMailNotificationState(state); mail.InitializeNewSave();
                mail.ObservePrivateFlag(10, (bool?)input["mail_pending"] ?? false);
                state.WriteNativeValue(LovePlusLoverStatisticsState.AvailabilityKey + 1153, (uint?)input["days"] ?? 2);
                state.WriteBitFlag(0x0400000e, (bool?)input["forced"] == true ? 1u : 0u);
                var girl = (int?)input["girl"] ?? 0;
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(girl == 1 ? 1 : 0);
                var lover = progression.LoverMode;
                lover.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                lover.ApplyClockFeeling((int?)input["feeling"] ?? 240);
                lover.AddFriendshipDelta((int?)input["friendship"] ?? 0);
                var ability = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) ability.Set(axis, input["abilities"] == null ? 252 : (int)input["abilities"][axis]);
                var appointments = lover.Appointments.CaptureSnapshot();
                foreach (var slot in new[] { 0, 1, 2, 3 })
                {
                    appointments.records[slot].date = now.AddDays((int?)input["date_offset"] ?? 2).ToString("O"); appointments.records[slot].native_empty_date_known=false;
                    appointments.records[slot].spot = 201;
                    appointments.records[slot].status = (byte?)input["status" + slot] ?? 0;
                }
                lover.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
                if (input["history"] != null)
                    for (var slot = 4; slot >= 0; slot--)
                    {
                        //RecordDateLocation intentionally ignores-1. Explicit
                        //history observation below preserves empty slots too.
                        var key = LovePlusLoverStatisticsState.DateLocationKnownMaskKey + 1u + (uint)slot * 4u;
                        state.WriteNativeValue(key, unchecked((ushort)(short)input["history"][slot]));
                    }
                var actual = LovePlusLoverIncomingInvitationRules.CanInviteMeeting(state, lover, now);
                if (actual != ((int)row["result"] != 0))
                    throw new InvalidOperationException("Original incoming1 qualification differs: " + row + " actual=" + actual);
            }
            Debug.Log("LOVEPLUS_LOVER_INCOMING_MEETING_CANDIDATE_OK: " + document["rows"].Count() + " full5d9b74 meeting cases.");
        }
    }
}
