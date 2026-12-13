using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class CameraPoseSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));
            Debug.Log("LOVEPLUS_CAMERA_POSE_PASS: 9072 original181c2c choices/clamps and exact two RNG calls.");
        }
  private static void Verify902Vm()
  {
   for(var girl=0u;girl<3;girl++)
   {
   var game=new ScenarioGameState();LovePlusCameraWork.InitializeNewPlayer(game);
   var camera=new LovePlusPhotographySession(game);camera.BindPoseOwners(_=>2,()=>20,_=>0,false);var commands=LovePlusNativeCommands.CreateDefault(null);
   var readyTicket=new ScenarioAsyncTicket(ScenarioTicketKind.Platform,949,"camera-ready");
   var ticket=new ScenarioAsyncTicket(ScenarioTicketKind.Platform,950,"actual-camera-test");var closeCount=0;var cameraSelectors=new System.Collections.Generic.List<uint>();
   camera.Configure(commands,cameraSelectors.Add,owner=>{},owner=>ScenarioCommandResult.Suspended(ticket),()=>closeCount++,owner=>ScenarioCommandResult.Suspended(readyTicket));
   var ops=new[]{Call(947,0,1,girl),Call(695,10),Call(902,20,60,girl),Call(949,30),Call(950,40),Call(907,50)};
   var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=50};
   var program=new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock
   {label="main",operations=ops,state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}};
   var runtime=new ScenarioRuntime(game,commands){RejectGenericPortableCommands=true};
   if(runtime.Start(program)!=ScenarioRuntimeStatus.Suspended||runtime.PendingTicket!=readyTicket||camera.IsReady||camera.ControlRequest!=2)throw new Exception("949 did not wait for preparation and readiness.");
   if(camera.Pose>=6||camera.Framing==null||camera.Difficulty!=0||camera.InitialMotion!=542)throw new Exception("902 did not prepare original framing and initial motion.");
   camera.MarkPresentationReady();
   if(runtime.Resume(readyTicket,camera.ResumeValue)!=ScenarioRuntimeStatus.Suspended||runtime.PendingTicket!=ticket||closeCount!=0||camera.Remaining!=5)
    throw new Exception("Native903/949/950 did not wait at the actual photography host: "+runtime.Error);
   if(!cameraSelectors.SequenceEqual(new uint[]{LovePlusPhotographySession.CameraSelector((int)girl,true),LovePlusPhotographySession.CameraSelector((int)girl,true)})||camera.ControlRequest!=0)throw new Exception("Camera preparation request was not consumed.");
   camera.Finish();
   if(runtime.Resume(ticket,camera.ResumeValue)!=ScenarioRuntimeStatus.Completed||closeCount!=1||runtime.ReturnValue!=0)
    throw new Exception("Photography finish failed to resume original cleanup: "+runtime.Error);
   if(new LovePlusCameraWork(game).ReadOriginalField(0x34)!=0)throw new Exception("A canceled photograph counted as success.");
   }
  }
  private static ScenarioOperation Call(int id,int offset,params uint[] args)=>new ScenarioOperation
  {op="call_native",function_id=id,argument_count=args.Length,source_offsets=new[]{offset,offset+1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};

        public static void RunAll(string root)
        {
            Verify902Vm();
            var document=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/camera_pose_native.json")));
            var tasks=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_task_native.json")));
            foreach(var row in tasks["rows"])
            {
                var effects=row[5].ToObject<int[]>();
                var difficulty=LovePlusPhotographySession.ResolveDifficulty((uint)row[7],(uint)row[2],(int)row[3],(int)row[4]!=0,
                    Array.IndexOf(effects,13)>=0?1:0,Array.IndexOf(effects,14)>=0?1:0);
                if(difficulty!=(uint)row[8])throw new Exception("Original3f1ff0 difficulty differs: "+row);
                var count=0;
                var pose=(int)row[6]==8?8:LovePlusPhotographyPose.Select((uint)row[0],(uint)row[7],(uint)row[2],bound=>(uint)row[10][count++]);
                if(pose!=(int)row[9]||count!=row[10].Count())throw new Exception("Original3f1ff0 pose differs: "+row);
            }
            foreach(var row in document["rows"])
            {
                var calls=0;
                var pose=LovePlusPhotographyPose.Select((uint)row[0],(uint)row[1],(uint)row[2],bound=>
                {
                    if(bound!=65535||calls>=2)throw new Exception("Pose random contract differs.");
                    return (uint)row[3+calls++];
                });
                if(pose!=(byte)row[6]||calls!=2||LovePlusPhotographyPose.ClampLevel((uint)row[1],(uint)row[2])!=(uint)row[5])
                    throw new Exception("Original181c2c differs: "+row);
            }
        }
    }
}
