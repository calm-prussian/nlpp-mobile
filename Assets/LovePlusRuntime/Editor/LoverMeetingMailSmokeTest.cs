using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMeetingMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_meeting_mail_native.json")));
            var catalog = LovePlusFriendMailNativeCatalog.Parse(
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/condition.bytes")),
                File.ReadAllBytes(Path.Combine(root,"unity-assets/content/LovePlusDemo/Runtime/Mail/sendinfo.bytes")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                //The ARM all120-protected adversarial owner exceeds actual UI's
                //100-protection limit. Preserve that proof without inventing a save.
                if ((bool)row["full"]) continue;
                var progression = new LovePlusProgressionState();
                progression.Relationship((uint)row["girl"]).SetCharacterType((int)row["character"]);
                progression.LoverMode.CompleteConfession((int)row["girl"],progression.Relationship((uint)row["girl"]),progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                var state = new ScenarioGameState(); var snapshot = state.CaptureSnapshot();
                snapshot.random_state_words = new uint[]{123456789,362436069,521288629,(uint)row["seed"]};
                state.RestoreSnapshot(snapshot);
                var notifications = new LovePlusLoverMailNotificationState(state); notifications.InitializeNewSave();
                notifications.ObservePrivateFlag(14,(bool)row["blocked"]);
                var receiver = new LovePlusLoverResultMailDelivery(state,progression,catalog);
                receiver.ObserveMeetingHour(77); //Explicit hostile prior owner in original fixture.
                var now = new DateTime(2012,4,(int)row["day"],(int)row["hour"],(int)row["minute"],0);
                var result = receiver.AttemptMeeting(now,now.DayOfWeek==DayOfWeek.Sunday,false);
                Require(result.SelectedId==(int)row["selected"],"Meeting mail selected ID differs: "+row);
                Require((result.Received!=null)==((int)row["received"]!=0),"Meeting receipt differs: "+row);
                Require(receiver.TryReadMeetingHour(out var hour)&&hour==(byte)row["meeting_hour"],"Original meeting hour differs: "+row);
                Require(state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"Meeting RNG differs: "+row);
                Require(progression.LoverMode.Feeling==(int)row["after_feeling"],"Meeting feeling differs: "+row);
                for(var bit=6;bit<32;bit++)
                    Require(notifications.TryReadPrivateFlag(bit,out var enabled)&&enabled==(((uint)row["private"]&(1u<<bit))!=0),"Meeting private flag differs: "+bit);
                if(result.Received!=null)
                {
                    Require(result.Received.NativeBodyStyle==(int)row["style"]&&!result.Received.IsRead,"Meeting body style/read differs.");
                    Require(new LovePlusLoverMailDateEffects(state).TryReadDateReplyEnabled(result.Received,out var enabled)&&enabled,"Meeting original reply bit unavailable.");
                    Require(notifications.TryReadReceived(result.SelectedId,out enabled)&&enabled,"Meeting global notification was not persisted.");
                    var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression,state,1))));
                    Require(new LovePlusLoverResultMailDelivery(restored.ScenarioState,restored.Progression,catalog).TryReadMeetingHour(out var saved)&&saved==hour,"Meeting hour lost after reload.");
                    Require(restored.Progression.FriendMode.Communications.Mail.Single().NativeMailId==result.SelectedId,"Meeting mail lost after reload.");
                }
                count++;
            }
            foreach(var row in proof["expiry"])
            {
                var progression=new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                var state=new ScenarioGameState();var snapshot=state.CaptureSnapshot();
                snapshot.random_state_words=new uint[]{123456789,362436069,521288629,88675123};state.RestoreSnapshot(snapshot);
                var notifications=new LovePlusLoverMailNotificationState(state);notifications.InitializeNewSave();
                var receiver=new LovePlusLoverResultMailDelivery(state,progression,catalog);
                var initial=receiver.AttemptMeeting(new DateTime(2012,4,9,12,0,0),false,false);
                Require(initial.Received!=null,"Expiry fixture initial mail failed.");
                receiver.ObserveMeetingHour(14);notifications.ObservePrivateFlag(10,(bool)row["pending"]);
                var result=receiver.ExpireMeeting(new DateTime(2012,4,9,(int)row["hour"],0,0),(bool)row["changed"],false,false);
                Require(result.SelectedId==(int)row["selected"],"Expiry selection differs: "+row);
                Require(progression.FriendMode.Communications.Mail.Count==(int)row["received"],"Expiry receipt differs: "+row);
                Require(new LovePlusLoverMailDateEffects(state).TryReadDateReplyEnabled(initial.Received,out var reply)&&reply==((int)row["reply"]!=0),"Expiry failed to clear original reply bit.");
                Require(state.CaptureRandomState().SequenceEqual(row["rng"].Values<uint>()),"Expiry RNG differs.");
                for(var bit=6;bit<32;bit++)
                    Require(notifications.TryReadPrivateFlag(bit,out var enabled)&&enabled==(((uint)row["private"]&(1u<<bit))!=0),"Expiry private flag differs: "+bit);
                count++;
            }
            var priority=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_invitation_priority_native.json")));
            foreach(var row in priority["rows"])
            {
                var calls=new JArray();
                var route=LovePlusLoverIncomingInvitationRules.SelectInvitationRoute(new DateTime(2012,4,9,(int)row["hour"],(int)row["minute"],0),
                    (bool)row["mail"],()=>{calls.Add("meeting");return (bool)row["meeting"];},()=>{calls.Add("date");return (bool)row["date"];});
                if(route==3)calls.Add("mail");
                Require(route==(byte)row["route"]&&JToken.DeepEquals(calls,row["calls"]),"Original invitation priority differs: "+row);
                count++;
            }
            Debug.Log("LOVEPLUS_MEETING_MAIL_OK: "+count+" complete280dbc/280190 cases, owner flags, RNG and disk-codec identity.");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
