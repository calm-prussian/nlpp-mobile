using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;
namespace LovePlus.Scenario.Editor
{
    public static class LegacySkinshipResourcesSmokeTest
    {
        private sealed class Host : LovePlusLegacySkinshipResources.IHost
        {
            public readonly Dictionary<uint,Action<byte[]>> Callbacks=new Dictionary<uint,Action<byte[]>>();
            public void Request(uint resource,Action<byte[]> completed)=>Callbacks[resource]=completed;
            public void Release(uint resource) { }
            public byte[] Bytes(uint resource)
            {
                var group=resource&0xffff0000;var id=(int)(resource&0xffff);
                var path=group==0x0fee0000?"Package_04069/atsj_judge.ssb":group==0x0ff00000?
                    "Package_04071/atsm_motion_"+(id-1)+".ssb":"Package_04070/atsr_"+new[]{"tkn","kby","ang"}[id-1]+".ssb";
                return File.ReadAllBytes("extracted/partition0/romfs/Image/"+path);
            }
            public void Deliver(uint resource)=>Callbacks[resource](Bytes(resource));
            public void DeliverAll(int girl,int bank=1){Deliver(0x0fee0001);Deliver(0x0ff00000|(uint)bank);Deliver(0x0fef0001+(uint)girl);}
        }
        public static void RunFromCommandLine()=>Debug.Log("LEGACY_SKINSHIP_RESOURCES_PASS checks="+Verify());
        public static int Verify()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/legacy_skinship_resources_native.json"));var checks=0;
            foreach(var row in fixture["rows"])
            {
                var ready=(int)row["global_present"]!=0&&(int)row["pending"]==0&&(int)row["mask"]==7&&(int)row["empty"]==0;
                Need(LovePlusLegacySkinshipResources.QueryReady(row["arguments"].Count(),(int)row["process"]!=0,
                    (int)row["interaction"]!=0,(int)row["child"]!=0,ready)==(uint)row["result"],"Actual228 owner/arity gate differs.");
                checks++;
            }
            foreach(var row in fixture["parsed"])
            {
                var host=new Host();using var owner=new LovePlusLegacySkinshipResources(host);
                var girl=(int)row["girl"];var bank=(int)row["motion"];
                owner.CommitCharacter(girl,3,(uint)bank);
                foreach(var step in row["steps"])
                {
                    var group=(uint)step["group"];var resource=group|(group==0x0fee0000?1u:group==0x0ff00000?(uint)bank:(uint)girl+1);
                    host.Deliver(resource);Compare(owner,step["state"]);checks++;
                }
            }
            foreach(var row in fixture["invalid"])
            {
                var host=new Host();using var owner=new LovePlusLegacySkinshipResources(host);owner.CommitCharacter(0,3);
                var resource=(uint)row["group"]|1u;var bytes=host.Bytes(resource);var mutation=(string)row["mutation"];
                if(mutation=="magic")bytes[0]^=255;
                else if(mutation=="version"){bytes[8]=255;bytes[9]=255;}
                else Array.Copy(BitConverter.GetBytes(bytes.Length+1),0,bytes,4,4);
                host.Callbacks[resource](bytes);Compare(owner,row["state"]);checks++;
            }
            {
                var host=new Host();using var owner=new LovePlusLegacySkinshipResources(host);
                var commands=LovePlusNativeCommands.CreateDefault(null);var vm=new ScenarioRuntime(new ScenarioGameState(),commands);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                using var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, null, _ => { });
                vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: control);
                owner.Bind(vm,commands,girl=>(uint)(girl+1));
                Execute(vm,Call(33,0));Need(owner.Pending&&owner.Girl==0,"Actual33 did not initiate data load.");
                Need(Execute(vm,Call(228,0))==0,"Pending228 is ready.");
                host.DeliverAll(0);
                foreach(var args in new[]{Array.Empty<uint>(),new[]{0u},new[]{2u},new[]{uint.MaxValue},new[]{1u,2u,3u}})
                    Need(Execute(vm,Call(228,args))==(args.Length==0?0u:1u),"228 incorrectly tests heroine or arity.");
                Execute(vm,Call(33,0));var stale=host.Callbacks.ToArray();
                Execute(vm,Call(33,1));foreach(var item in stale)item.Value(host.Bytes(item.Key));
                Need(owner.Pending&&!owner.Ready&&owner.Girl==1,"Old callback replaced repeated33/changed girl.");
                Execute(vm,Call(34));Need(owner.Pending,"34 incorrectly cancels original incomplete loading.");
                host.DeliverAll(1);Need(owner.Ready&&owner.CharacterType==2,"Changed girl did not resolve real resources.");
                Execute(vm,Call(34));Need(!owner.Ready&&owner.Girl==-1,"34 did not release completed owner.");
                Execute(vm,Call(33,2));var pending=host.Callbacks.ToArray();owner.Dispose();
                foreach(var item in pending)item.Value(host.Bytes(item.Key));Need(!owner.Ready,"Disposed owner accepted stale resources.");
                checks+=12;
            }
            return checks;
        }
        private static void Compare(LovePlusLegacySkinshipResources o,JToken expected)
        {
            Need(o.LoadedMask==(byte)expected["mask"]&&o.Pending==((int)expected["pending"]!=0)&&o.Ready==((int)expected["ready"]!=0),"Original loading mask/pending/ready differs.");
            foreach(var item in new[]{("judge",o.Judge,o.JudgeCount),("motion",o.Motions,o.MotionCount),("commands",o.Commands,o.CommandCount),("reactions",o.Reactions,o.ReactionCount)})
            {
                Need(item.Item3==(int)expected[item.Item1]["count"],"Native count differs "+item.Item1);
                var hash=item.Item2==null||item.Item2.Length==0?null:BitConverter.ToString(SHA256.Create().ComputeHash(item.Item2)).Replace("-","").ToLowerInvariant();
                Need(hash==(string)expected[item.Item1]["sha256"],"Actual5574e8 normalized rows differ "+item.Item1);
            }
            Need(o.JudgeCategories.SequenceEqual(expected["judge_categories"].Values<ushort>()),"Judge categories differ.");
            //Fresh native zero fixture is distinct from the real constructor'sffff initialization.
            if(o.Reactions!=null)Need(o.ReactionCategories.SequenceEqual(expected["reaction_categories"].Values<ushort>()),"Reaction categories differ.");
        }
        private static void Need(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
