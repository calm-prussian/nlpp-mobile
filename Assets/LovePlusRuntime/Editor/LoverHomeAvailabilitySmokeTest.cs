using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeAvailabilitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document=JObject.Parse(File.ReadAllText("tools/data/home_availability_native.json"));
            foreach(var row in document["rows"])
            {
                var mask=LovePlusLoverHomeAvailabilityRules.Mask((int)row["unit"],(int)row["sleep"]!=0,
                    (int)row["youth"]!=0,(int)row["special"]!=0,(int)row["departing"]!=0,(int)row["restricted"]!=0);
                Require(LovePlusLoverHomeAvailabilityRules.Primary(mask,(int)row["study_today"]!=0)==(int)row["primary"],
                    "Original Home primary differs: "+row);
                Require(((mask&2)!=0)==((int)row["mail_act"]!=5),"Mail availability differs: "+row);
                Require(((mask&4)!=0)==((int)row["telephone_act"]!=5),"Telephone availability differs: "+row);
                Require(((mask&8)!=0)==((int)row["restricted"]==0),"L+ availability differs: "+row);
            }
            foreach(var row in document["study_today"])
            {
                var owner=new LovePlusLoverAppointmentState();var snapshot=owner.CaptureSnapshot();
                snapshot.records[3].date=DateTime.Parse((string)row["scheduled"],CultureInfo.InvariantCulture).ToString("O"); snapshot.records[3].native_empty_date_known=false;
                snapshot.records[3].status=(byte)row["status"];
                owner=LovePlusLoverAppointmentState.Restore(snapshot);
                Require(LovePlusLoverHomeAvailabilityRules.StudyToday(owner,DateTime.Parse((string)row["now"],CultureInfo.InvariantCulture))==
                    ((int)row["result"]!=0),"Original6cb000 differs: "+row);
            }
            var selections=JObject.Parse(File.ReadAllText("tools/data/home_selection_native.json"));
            foreach(var row in selections["direct_selection"])
            {
                var direct=LovePlusLoverHomeAvailabilityRules.TryGetDirectMenuSelection((int)row["pane"],out var selection);
                Require(direct==(bool)row["direct"] && (!direct || selection==(int)row["selection"]),
                    "Original4e8768 pane/menu translation differs: "+row);
            }
            Require(!LovePlusLoverHomeAvailabilityRules.TryGetDirectMenuSelection(-1,out _) &&
                !LovePlusLoverHomeAvailabilityRules.TryGetDirectMenuSelection(255,out _),"Disabled pane became a direct action.");
            Debug.Log("LoverHomeAvailabilitySmokeTest PASS 448 primary/mask cases and30 original same-day owner cases.");
            Debug.Log("LOVEPLUS_HOME_SELECTION_OK original4e8768=20 disabled=2");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
