using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;
namespace LovePlus.Scenario.Editor
{
    public static class ResolvedBackgroundSmokeTest
    {
        private sealed class Host : LovePlusRenewalResourceSession.IHost
        {
            private readonly HashSet<int> groups=new HashSet<int>();
            public bool IsEffectGroupLoaded(int group)=>groups.Contains(group);
            public void LoadEffectGroup(int group)=>groups.Add(group);
            public void ReleaseEffectGroup(int group)=>groups.Remove(group);
            public void ReleaseEffectHandle(short handle){throw new InvalidOperationException("Unexpected old effect handle.");}
            public void RequestSsb(uint resource,Action<byte[]> complete)=>complete(File.ReadAllBytes("extracted/partition0/romfs/Image/Package_04072/kmr_tkn.ssb"));
            public void ReleaseSsb(uint resource){}
        }
        public static void RunFromCommandLine()=>Debug.Log("RESOLVED_BACKGROUND_PASS checks="+Verify());
        public static int Verify()
        {
            var bytes=new byte[65536*4];
            for(var i=0;i<65536;i++)Array.Copy(BitConverter.GetBytes(LovePlusNativeResolvedBackground.Normalize(i-32768)),0,bytes,i*4,4);
            var hash=BitConverter.ToString(SHA256.Create().ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            var fixture=JObject.Parse(File.ReadAllText("tools/data/resolved_background_native.json"));
            if(hash!=(string)fixture["sha256"])throw new InvalidOperationException("Direct3624cc all-signed16 normalization differs.");
            var progression=new LovePlusProgressionState();progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
            using var control=new LovePlusLoverSkinshipControlOwner(progression.LoverMode,new LovePlusLoverDateScriptState(),_=>{});
            control.BindResources(new Host(),()=>11104);
            var commands=LovePlusNativeCommands.CreateDefault(null);new LovePlusLoverScriptProcessState(0,control).Configure(commands);
            var result=Execute(new ScenarioRuntime(new ScenarioGameState(),commands),Call(875));
            if(result!=1||control.Resources.ReferenceCount!=1||control.CapturedBackground44!=488)
                throw new InvalidOperationException("875 background capture: result="+result+" refs="+control.Resources.ReferenceCount+" captured44="+control.CapturedBackground44);
            return 65537;
        }
    }
}
