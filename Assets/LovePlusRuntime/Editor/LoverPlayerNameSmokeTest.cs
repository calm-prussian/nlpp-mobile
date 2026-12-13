using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverPlayerNameSmokeTest
    {
        [MenuItem("LovePlus/Tests/Lover Player Name")]
        public static void RunFromCommandLine()
        {
            var doc=JObject.Parse(File.ReadAllText("tools/data/lover_player_name_native.json"));
            var type=typeof(LovePlusPlayerProfile).Assembly.GetType("LovePlus.Scenario.LovePlusNativeProfileReadingCatalog",true);
            var catalog=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Profile/textresource_index_jpn.bytes"),
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Profile/textresource_resident_jpn.bytes")},null);
            foreach(var row in doc["readings"])
            {
                var actual=(int[])type.GetMethod("FindCalling").Invoke(catalog,new object[]{(string)row["query"],(int)row["girl"]});
                if(!actual.SequenceEqual(row["codes"].Select(x=>(int)x)))throw new InvalidOperationException("Calling reading differs: "+row+" actual="+string.Join(",",actual));
            }
            foreach(var row in doc["sessions"])
            {
                var girl=(int)row["girl"];var codes=row["codes"].Select(x=>(int)x).ToArray();var kind=(int)row["kind"];
                var family=(int[])type.GetMethod("FindCalling").Invoke(catalog,new object[]{"あいかわ",girl});
                var given=(int[])type.GetMethod("FindCalling").Invoke(catalog,new object[]{"わたる",girl});
                uint rng=(uint)row["seed"];var draws=new System.Collections.Generic.List<uint>();
                Func<uint,uint> random=bound=>{draws.Add(bound);rng=unchecked(rng*1664525+1013904223);return bound==0?0:rng%bound;};
                var actual=LovePlusLoverPlayerNameSession.BuildCandidates((byte)row["mode"],kind,codes,
                    LovePlusLoverPlayerNameSession.MergeReadings(family,given,codes[kind]),7,i=>true,random);
                var expected=row["candidates"].Select(x=>(int)x[0]+":"+(int)x[1]);
                if(!actual.Select(x=>x.Kind+":"+x.Code).SequenceEqual(expected))throw new InvalidOperationException("Player candidate differs "+row+" actual="+string.Join(",",actual.Select(x=>x.Kind+":"+x.Code)));
                if(rng!=(uint)row["rng"]||!draws.SequenceEqual(row["draws"].Select(x=>(uint)x)))throw new InvalidOperationException("Player candidate RNG differs");
            }
            foreach(var row in doc["counters"]["qualifications"])
                if(LovePlusLoverPlayerNameSession.EvaluateCounterQualification((int)row["category"],(uint)row["value"])!=((int)row["result"]!=0))
                    throw new InvalidOperationException("Original nickname qualification differs: "+row);
            foreach(var row in doc["proposed"])
            {
                var state=new ScenarioGameState();LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                state.WriteNativeValue(0x4c510186,4);
                var session=new LovePlusLoverPlayerNameSession(state,new LovePlusLoverModeState(),LovePlusPlayerProfile.CreateDefault(),null);
                typeof(LovePlusLoverPlayerNameSession).GetField("entries",BindingFlags.NonPublic|BindingFlags.Instance)
                    .SetValue(session,new[]{new LovePlusLoverPlayerNameSession.Entry((int)row["kind"],(int)row["code"])});
                session.CommitProposed();
                if(state.ReadNativeValue(0x4c510186)!=(uint)row["result_kind"] ||
                    !Enumerable.Range(0,5).Select(i=>state.ReadNativeValue(0x4c510181+(uint)i)).SequenceEqual(row["codes"].Values<uint>()))
                    throw new InvalidOperationException("Original337 forced proposal differs "+row);
            }
            var legacy=new ScenarioGameState();
            if(new LovePlusLoverStatisticsState(legacy).TryReadCallingNameCount(out _))throw new InvalidOperationException("Legacy Conversation became zero");
            var fresh=new ScenarioGameState();new LovePlusLoverStatisticsState(fresh).InitializeNewSave();
            if(!new LovePlusLoverStatisticsState(fresh).TryReadCallingNameCount(out var originalCount)||originalCount!=(uint)doc["counters"]["conversation_initial"])
                throw new InvalidOperationException("Original4916ac nickname counter constructor differs");
            LovePlusLoverPlayerNameSession.InitializeNativeConstructor(fresh);
            if(!LovePlusLoverPlayerNameSession.TryReadCurrent(fresh,out var initialKind,out var initialCode)||initialKind!=0||initialCode!=0)
                throw new InvalidOperationException("Original NameCodeRecord constructor differs");
            foreach(var row in doc["counters"]["kiss_steps"])
            {
                if(LovePlusCallingNameKissCounters.Increment((ushort)row["value"])!=(ushort)row["result"])
                    throw new InvalidOperationException("Original kiss-location increment differs: "+row);
            }
            Debug.Log("LOVEPLUS_PLAYER_NAME_READINGS_OK: "+doc["readings"].Count()+" readings, "+doc["sessions"].Count()+" complete candidate sessions, "+doc["counters"]["qualifications"].Count()+" qualifications.");
        }
    }
}
