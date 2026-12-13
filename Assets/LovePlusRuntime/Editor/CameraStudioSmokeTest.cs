using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class CameraStudioSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Directory.GetCurrentDirectory());
            UnityEngine.Debug.Log("LOVEPLUS_CAMERA_SHARED_STUDIO_OK");
        }

        public static void RunAll(string root)
        {
            var type = typeof(LovePlusOrdinaryScenePresentationState);
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_studio_native.json")));
            foreach (var row in data["rows"])
            {
                var studio = new LovePlusOrdinaryScenePresentationState();
                var owner = new LovePlusPhotographyStudio();
                owner.BindPresentation(studio);
                var before = row["before"].ToObject<byte[]>();
                const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
                Array.Copy(before, 0, (byte[])type.GetField("modes", fields).GetValue(studio), 0, 4);
                Array.Copy(before, 4, (byte[])type.GetField("flags", fields).GetValue(studio), 0, 4);
                studio.Select((byte)row["slot"]);
                type.GetProperty("RenderStatus").SetValue(studio, before[8]);
                var args=(JArray)row["args"];
                if((bool)row["present"]&&args.Count!=0)owner.Change3DMode((int)args[args.Count-1]!=0);
                if(!JToken.DeepEquals(new JArray(owner.CaptureNativeBank().Select(v=>(int)v)),row["after"]))throw new Exception("Original951 differs: "+row);
            }
            foreach(var row in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_exit_native.json")))["rows"])
            {
                var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);var work=new LovePlusCameraWork(state);
                state.WriteNativeValue(LovePlusCameraWork.KnownKey+0x120,(uint)row["level"]);
                work.CompletePhotography((int)row["value"],(int)row["interrupted"]!=0);
                if(work.ReadOriginalField(0x20)!=(uint)row["after_level"]||work.ReadOriginalField(0x24)!=(uint)row["previous_level"]||
                    work.ReadOriginalField(0x58)!=(uint)row["flag"])throw new Exception("Original3ec174 bounded outcome differs: "+row);
            }
            foreach(var native in new[]{906,907})foreach(var position in new[]{0,1,2})VerifyVm(native,position);
        }
        private sealed class DualScene:ILovePlusPhotographyDualScene
        {
            public int HardwarePosition {get;set;}
            public int Calls;
            public void SetSceneVisible(int screen,bool visible){if(screen!=1||!visible)throw new Exception("Scene output");Calls++;}
            public void SetBackgroundVisible(int screen,bool visible){if(screen!=1||visible)throw new Exception("Background output");Calls++;}
        }
        private static void VerifyVm(int ending,int position)
        {
            var state=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(state);
            var owner=new LovePlusPhotographySession(state);owner.BindPoseOwners(_=>2,()=>483,_=>0,false);
            var pair=new DualScene{HardwarePosition=position};owner.DualScene=pair;
            var registry=LovePlusNativeCommands.CreateDefault(null);var ticket=new ScenarioAsyncTicket(ScenarioTicketKind.Platform,950,"studio-test");var closed=0;
            owner.Configure(registry,_=>{},o=>o.MarkPresentationReady(),o=>ScenarioCommandResult.Suspended(ticket),()=>closed++);
            var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=60};
            var script=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
            {label="main",operations=new[]{Call(951,0,1),Call(947,10,1,0),Call(902,20,60,0),Call(949,30),Call(950,40),Call(ending,60)},
             state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
             terminator=new ScenarioTerminator{op="return",value=result}}}};
            var runtime=new ScenarioRuntime(state,registry){RejectGenericPortableCommands=true};
            if(runtime.Start(script)!=ScenarioRuntimeStatus.Suspended||runtime.PendingTicket!=ticket||owner.Studio.Mode!=3)
                throw new Exception("Original951/902 sequence failed: "+runtime.Error);
            if(state.ReadBitFlag(0x04000643)!=0||closed!=0)throw new Exception("Photography exit happened before actual950 completion.");
            owner.Finish();
            if(runtime.Resume(ticket,owner.ResumeValue)!=ScenarioRuntimeStatus.Completed||closed!=1||owner.Studio.Mode!=4||owner.Studio.CameraFlag||
                state.ReadBitFlag(0x04000643)!=1||pair.Calls!=(ending==906&&position==1?2:0))throw new Exception("Original906/907 cleanup failed: "+runtime.Error);
        }
        private static ScenarioOperation Call(int native,int offset,params uint[] args)=>new ScenarioOperation
        {op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{offset,offset+1},arguments=args.Select((v,i)=>new ScenarioArgument
        {push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
    }
}
