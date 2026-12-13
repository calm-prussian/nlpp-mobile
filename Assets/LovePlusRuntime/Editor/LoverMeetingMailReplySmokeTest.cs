using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMeetingMailReplySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Directory.GetCurrentDirectory();
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_meeting_reply_native.json")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var p = Create((int)row["girl"], (int)row["feeling"]);
                var state = Seed((uint)row["seed"]);
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusLoverMeetingMailReplyTransaction.ApplyReply(state, p, (int)row["parent"],
                    (int)row["reply"], 123, new DateTime(2012,4,9,8,0,0));
                Require(p.LoverMode.Feeling == (int)row["after_feeling"], "Reply Feeling differs " + row);
                Require(state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()), "Reply RNG differs " + row);
                var queue = p.FriendMode.Communications.PendingMail.Capture();
                var expected = row["queued"][0];
                Require(queue.Length == 1 && queue[0].native_mail_id == (int)expected["id"] &&
                    queue[0].remaining_ticks == (int)expected["delay"] && queue[0].parent_sequence == 123,
                    "Original delayed confirmation differs " + row);
                var raw = Enumerable.Range(0,12).Select(i => Convert.ToByte(((string)row["record"]).Substring(i*2,2),16)).ToArray();
                var record = p.LoverMode.Appointments.Record(2);
                Require(record.Status == raw[10] && record.Flags == raw[11], "Meeting status/flags differ");
                if (record.IsActive)
                    Require(LovePlusLoverTelephoneManagerSession.NativeClock(record.Date.Value) == BitConverter.ToUInt64(raw,0) &&
                        record.Spot == BitConverter.ToInt16(raw,8), "Original meeting date/destination differs");
                Require(new LovePlusLoverStatisticsState(state).TryReadMeetingMailAccepted(out var accepted) &&
                    accepted == ((int)row["day_b8"] != 0), "RTM Date+b8 differs");
                Require(new LovePlusLoverMailNotificationState(state).TryReadPrivateFlag(10,out var pending) && !pending,
                    "Original pending invitation flag was retained");
                count++;
            }
            foreach (var row in proof["consumers"])
            {
                var p = Create(0,240);var state = Seed(1);
                LovePlusLoverMeetingMailReplyTransaction.ApplyReply(state,p,545,(int)row["reply"],123,new DateTime(2012,4,9,8,0,0));
                var queue = p.FriendMode.Communications.PendingMail;
                typeof(LovePlusFriendPendingMail).GetProperty("SuppressNextPulse").SetValue(queue,(int)row["suppressed"] != 0);
                var received = 0;
                queue.AdvanceRealTime(TimeSpan.FromTicks((long)row["elapsed"] / 100),(int)row["changed"] != 0,
                    entry => { received++;return null; },out var consumed);
                Require(received == (int)row["received"] && consumed == (received != 0) &&
                    queue.ElapsedUnits == (long)row["units"] && queue.SuppressNextPulse == ((int)row["suppressed_after"] != 0) &&
                    queue.Capture().Select(x=>x.remaining_ticks).SequenceEqual(row["remaining"].Values<int>()),
                    "Original283e14 countdown/suppression differs " + row);
            }
            VerifyTransaction(root);
            Debug.Log("LoverMeetingMailReplySmokeTest passed: " + count + " complete ARM replies and isolated send/delayed receipt/reload.");
        }
        private static void VerifyTransaction(string root)
        {
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            foreach (var outer in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_meeting_reply_native.json")))["sends"])
            {
                var reply=(int)outer["reply"];var girl=(int)outer["girl"];
                var p = Create(girl,240); var state = Seed(1);
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusLoverDateMailRequests.InitializeNewSave(state);
                LovePlusLoverResultMailDelivery.InitializeNewSave(state);
                var now = new DateTime(2012,4,9,8,0,0);
                new LovePlusLoverResultMailDelivery(state,p,catalog).Poll(now,false,false);
                var mail = p.FriendMode.Communications.TryReceiveNative(girl,545,1,0);
                new LovePlusLoverMailDateEffects(state).ObserveDateReplyEnabled(mail,true);
                var beforeRelationship = p.Relationship(0);
                var baseline = LovePlusSaveCodec.Capture(p,state,1);
                var tx = new LovePlusLoverMeetingMailReplyTransaction(baseline,catalog);
                tx.Send(mail.Id,reply,now,false,false);
                var callbacks=tx.Progression.FriendMode.MailCallbacks;
                Require(new[]{callbacks.Value10,callbacks.Previous10.Value,callbacks.Value1C,callbacks.Previous1C.Value}.SequenceEqual(outer["callbacks"].Values<int>()),"Original288770 callbacks differ");
                Require(new LovePlusLoverMailFeelingClock(tx.State).TryRead(out var sentClock) && LovePlusLoverTelephoneManagerSession.NativeClock(sentClock)==(ulong)outer["mailclock"],"Original288770 send clock differs");
                Require(tx.IsCompleted && !mail.IsReplied && p.FriendMode.Communications.PendingMail.Count == 0,
                    "Reply mutated its live baseline");
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(beforeRelationship) ==
                    Newtonsoft.Json.JsonConvert.SerializeObject(tx.Progression.Relationship(0)), "Lover reply applied Friend relationship effects");
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(tx.Progression,tx.State,2))));
                var delay = restored.Progression.FriendMode.Communications.PendingMail.Capture()[0].remaining_ticks;
                var receiver = new LovePlusLoverResultMailDelivery(restored.ScenarioState,restored.Progression,catalog);
                Require(receiver.Poll(now.AddSeconds(delay-1),false,false).Count == 0 && !receiver.LastPollChangedDelivery,
                    "Confirmation arrived before the original delay");
                var received = receiver.Poll(now.AddSeconds(delay),false,false);
                Require(received.Count == 1 && received[0].NativeMailId == tx.ConfirmationId &&
                    received[0].ParentSequence == tx.Outgoing.NativeSequence && receiver.LastPollChangedDelivery,
                    "Delayed reply lost confirmation/parent or save boundary");
                Require(receiver.Poll(now.AddSeconds(delay+1),false,false).Count == 0 &&
                    restored.Progression.FriendMode.Communications.PendingMail.Count == 0,"Confirmation was duplicated");
            }
        }
        private static LovePlusProgressionState Create(int girl,int feeling)
        {
            var p = new LovePlusProgressionState(); p.Relationship((uint)girl).SetCharacterType(0);
            p.LoverMode.CompleteConfession(girl,p.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012,4,8,LovePlusOriginalCalendarDateSeed.Id));
            p.LoverMode.ApplyClockFeeling(feeling); return p;
        }
        private static ScenarioGameState Seed(uint seed)
        {
            var s = new ScenarioGameState(); var snap = s.CaptureSnapshot();
            snap.random_state_words = new uint[]{123456789,362436069,521288629,seed};s.RestoreSnapshot(snap);return s;
        }
        private static void Require(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }
    }
}
