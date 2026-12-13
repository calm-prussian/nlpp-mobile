using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class RelationshipByte40SmokeTest
    {
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("RelationshipByte40SmokeTest PASS "+Verify());
        public static int Verify()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/relationship_byte40_native.json"));var count=0;
            foreach(var row in fixture["ctor"])
            {
                var p=new LovePlusProgressionState();var girl=(uint)row["girl"];
                if(p.Relationship(girl).NativeRelationship40!=(byte)row["value"])throw new Exception("Original Friend byte40 ctor differs.");
                p.LoverMode.CompleteConfession((int)girl,p.Relationship(girl),p.Calendar.OriginalDate);
                if(p.LoverMode.SharedByte40!=(byte)row["value"])throw new Exception("Fresh confession lost its known native byte40.");count++;
            }
            foreach(var row in fixture["copies"])
            {
                var save=LovePlusSaveCodec.Capture(new LovePlusProgressionState(),new ScenarioGameState(),0);var girl=(uint)row["girl"];
                foreach(var r in save.progression.relationships)if(r.girl_selector==girl)r.native_relationship_40=(byte)row["value"];
                var p=LovePlusSaveCodec.Restore(save).Progression;p.LoverMode.CompleteConfession((int)girl,p.Relationship(girl),p.Calendar.OriginalDate);
                var restored=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(p,new ScenarioGameState(),0)).Progression;
                if(restored.LoverMode.SharedByte40!=(byte)row["result"] || restored.Relationship(girl).NativeRelationship40!=(byte)row["value"])throw new Exception("Native byte40 copy/roundtrip differs.");count++;
            }
            var oldSave=LovePlusSaveCodec.Capture(new LovePlusProgressionState(),new ScenarioGameState(),0);
            foreach(var r in oldSave.progression.relationships)r.native_relationship_40=null;
            var old=LovePlusSaveCodec.Restore(oldSave).Progression;old.LoverMode.CompleteConfession(0,old.Relationship(0),old.Calendar.OriginalDate);
            if(old.Relationship(0).NativeRelationship40.HasValue || old.LoverMode.SharedByte40.HasValue)throw new Exception("Unknown legacy same-day relationship was fabricated.");
            var day=old.LoverMode.LastUpdateDate.Value;old.LoverMode.AdvanceRtcDays(day,day.AddDays(1),false);
            if(old.LoverMode.SharedByte40!=0)throw new Exception("Original positive-day reset failed to establish known byte40.");
            return count+2;
        }
    }
}
