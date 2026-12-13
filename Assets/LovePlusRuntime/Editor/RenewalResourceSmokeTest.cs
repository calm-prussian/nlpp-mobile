using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalResourceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/renewal_resource_native.json"));
            var transitions=0;
            foreach(var item in fixture["lifecycle"])
            {
                var host=new Host(); short captured=-1;
                using(var session=new LovePlusRenewalResourceSession(host,
                    ()=>new LovePlusRenewalResourceSession.RelationshipInput((int)item["girl"],(uint)item["character_type"]),
                    (bool)item["child"]?(Action)(()=>captured=49):null,(bool)item["ssb"]))
                {
                    var step=0;
                    foreach(var native in new[]{875,875,876,876,876})
                    {
                        Need((native==875?session.Acquire():session.Release())==1,"Resource command returned wrong result.");
                        var expected=item["states"][step++];
                        Need(session.ReferenceCount==(int)expected["refcount"] && captured==(short)expected["captured"] &&
                            session.Ssb.Pending==((int)expected["pending"]!=0) && session.Ssb.Girl==(int)expected["girl"] &&
                            session.Ssb.CharacterType==(uint)expected["character_type"] && !session.Ssb.Ready,
                            "Original Renewal resource transition differs: "+expected);
                        var groupEvents=expected["events"].Where(e=>((string)e[0]).Contains("group")).Select(e=>(string)e[0]+":"+(int)e[1]);
                        Need(host.GroupEvents.SequenceEqual(groupEvents),"Original resource group order differs.");
                        transitions++;
                    }
                }
            }
            var rowCount=0;
            foreach(var item in fixture["parsed"])
            {
                var bytes=File.ReadAllBytes("extracted/partition0/romfs/Image/Package_04072/"+(string)item["name"]+".ssb");
                bytes[8]=(byte)item["version"];bytes[9]=0;
                bytes[12]=(bool)item["girl_match"]?(byte)item["girl"]:(byte)7;bytes[13]=0;
                var host=new Host();
                using(var session=new LovePlusRenewalResourceSession(host,()=>new LovePlusRenewalResourceSession.RelationshipInput((int)item["girl"],3),null))
                {
                    session.Acquire();Need(!session.IsReady,"875 completed before actual SSB bytes arrived.");host.Callbacks[0](bytes);
                    var expected=item["state"];
                    Need(session.Ssb.Pending==((int)expected["pending"]!=0) && session.Ssb.Ready==((int)expected["loaded_mask"]!=0 && (int)expected["pending"]==0),"Original SSB loaded/pending state differs.");
                    Need(session.IsReady == session.Ssb.Ready,"875 completion does not reflect parsed FF1 plus real groups.");
                    Need(session.Ssb.Rows.Count==(int)expected["count"],"Original SSB row count differs.");
                    for(var i=0;i<session.Ssb.Rows.Count;i++)
                    {
                        var r=session.Ssb.Rows[i];var actual=new uint[]{r.Id,r.Filter0,r.Filter1,r.Filter2,r.Filter3,r.Filter4,r.Token};
                        Need(actual.SequenceEqual(expected["rows"][i].Values<uint>()),"Original SSB row fields differ.");rowCount++;
                    }
                }
            }
            var staleHost=new Host();
            using(var session=new LovePlusRenewalResourceSession(staleHost,()=>new LovePlusRenewalResourceSession.RelationshipInput(0,2),null))
            {
                session.Acquire();session.Release();session.Acquire();
                var bytes=File.ReadAllBytes("extracted/partition0/romfs/Image/Package_04072/kmr_tkn.ssb");
                staleHost.Callbacks[0](bytes);Need(session.Ssb.Pending && !session.Ssb.Ready,"Cancelled SSB callback completed a new request.");
                staleHost.Callbacks[1](bytes);Need(session.IsReady,"Current actual SSB callback failed.");
                staleHost.ReleaseEffectGroup(14);Need(!session.IsReady,"875 ignored an unloaded particle group.");
                staleHost.LoadEffectGroup(14);Need(session.IsReady,"875 failed after every actual dependency became ready.");
                session.SetEffectHandle(0,17);session.SetEffectHandle(1,23);session.Release();
                Need(staleHost.Handles.SequenceEqual(new short[]{17,23}),"Effect handles were not released in native order.");
            }
            var untouchedHost=new Host(); untouchedHost.LoadEffectGroup(12); untouchedHost.GroupEvents.Clear();
            new LovePlusRenewalResourceSession(untouchedHost,()=>null,null).Dispose();
            Need(untouchedHost.GroupEvents.Count==0 && untouchedHost.IsEffectGroupLoaded(12),"Disposing an unused task released another group's resources.");
            Debug.Log("RenewalResourceSmokeTest PASS "+transitions+" original resource transitions, "+rowCount+" actual SSB rows, invalid-header/pending/stale/release gates. Original VM216 boundary fixture separate.");
        }
        private static void Need(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}
        private sealed class Host:LovePlusRenewalResourceSession.IHost
        {
            private readonly HashSet<int> groups=new HashSet<int>();
            public readonly List<string> GroupEvents=new List<string>();
            public readonly List<Action<byte[]>> Callbacks=new List<Action<byte[]>>();
            public readonly List<short> Handles=new List<short>();
            public bool IsEffectGroupLoaded(int group)=>groups.Contains(group);
            public void LoadEffectGroup(int group){groups.Add(group);GroupEvents.Add("load_group:"+group);}
            public void ReleaseEffectGroup(int group){groups.Remove(group);GroupEvents.Add("release_group:"+group);}
            public void ReleaseEffectHandle(short handle)=>Handles.Add(handle);
            public void RequestSsb(uint resource,Action<byte[]> completed){Need(resource>=0xff10001 && resource<=0xff10003,"Wrong original FF1 resource resolution.");Callbacks.Add(completed);}
            public void ReleaseSsb(uint resource){}
        }
    }
}
