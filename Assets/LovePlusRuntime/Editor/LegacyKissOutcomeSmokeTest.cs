using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissOutcomeSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_KISS_OUTCOME_PASS " + Verify());
        public static int Verify()
        {
            var count=0;
            foreach(var row in JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_outcome_native.json"))["rows"])
            {
                var state=new ScenarioGameState();var owner=new LovePlusLoverKissOutcomeHistory(state);owner.InitializeNewHistory();
                state.WriteNativeValue(LovePlusLoverKissOutcomeHistory.ValueKey,(uint)row["previous"]);
                owner.Record((int)row["success"]!=0);
                if(!owner.TryRead(out var value)||value!=(ushort)row["history"])throw new Exception("Original487214 differs: "+row);
                count++;
            }
            var old=new ScenarioGameState();var suffix=new LovePlusLoverKissOutcomeHistory(old);
            for(var i=0;i<16;i++)
            {
                if(suffix.TryRead(out _)||suffix.KnownCount!=i)throw new Exception("Migrated unknown history became a fabricated full history.");
                suffix.Record(i%2==0);count++;
            }
            if(!suffix.TryRead(out var complete)||complete!=0xaaaa)throw new Exception("Observed16-bit suffix did not replace all unknown history.");
            var copy=old.CaptureSnapshot();var restored=new ScenarioGameState();restored.RestoreSnapshot(copy);
            if(!new LovePlusLoverKissOutcomeHistory(restored).TryRead(out var reloaded)||reloaded!=complete)throw new Exception("Outcome FIFO did not survive native state reload.");
            return count+2;
        }
    }
}
