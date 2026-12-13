#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelDreamScriptSmokeTest
    {
        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var motion=JObject.Parse(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeMotionTiming.json")));
            typeof(LovePlusNativeMotionTiming).GetField("zeroBlendSelectors",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,new HashSet<int>(motion["zero_blend_selectors"].ToObject<int[]>()));
            typeof(LovePlusNativeMotionTiming).GetField("maximumFrameMilliseconds",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,(float)motion["maximum_frame_milliseconds"]);
            var scan=LovePlusExternalContentScanner.Scan(Path.Combine(root,"build/LovePlusContent/v1"));
            var catalog=LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var manifest=JObject.Parse(File.ReadAllText(Path.Combine(root,"unity-assets/content/LovePlusDemo/UI/TravelDream/presentation.json")));
            var backgrounds=LovePlusBackgroundDocument.FromJson(File.ReadAllText(Path.Combine(root,"resource/animations/runtime/unity_backgrounds_v1.json")));
            var count=0;
            foreach(var objectIndex in new[]{0,2})
            {
                var route=LovePlusScenarioPlayerLoader.Load(scan,catalog,catalog.entries.Single(e=>e.script=="t155"),objectIndex,0);
                var state=new ScenarioGameState();var progression=new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                var sink=new LoverDateMeetingSmokeTest.Presentation();
                var background=new LoverDateMeetingSmokeTest.ResolvedBackground(backgrounds,4,20);
                var commands=LovePlusNativeCommands.CreateDefault(sink,background:background,sceneDataCatalog:route.Presentations);
                var runtime=new ScenarioRuntime(state,commands,new SceneDataPresentationDispatchHandler(route.Presentations,sink),route.Scripts);
                runtime.RejectGenericPortableCommands=true;
                commands.CompatibilityFallbackApplied+=(_,fallback)=>throw new InvalidOperationException("TripDream fallback "+fallback.FunctionId);
                new LovePlusLoverScriptProcessState().Configure(commands);
                var scenes=new List<int>();
                using var dream=new LovePlusTravelDreamSession(()=>new ResourceBoundary(manifest,scenes),()=>0,()=>progression.LoverMode.Appearance);
                dream.Configure(commands);
                LovePlusScriptBackgroundNameCommands.Configure(commands,selector=>
                {
                    if(!backgrounds.TryResolve(unchecked((uint)(int)selector),0,0x14,out var result))throw new InvalidOperationException("name "+selector);
                    return (int)result.Resource.background_id;
                },name=>{});
                var status=runtime.Start(route.ScenarioObject,0);
                for(var step=0;status==ScenarioRuntimeStatus.Suspended && step<10000;step++)
                {
                    var ticket=runtime.PendingTicket;
                    if(ticket.Kind==ScenarioTicketKind.Touch || ticket.Kind==ScenarioTicketKind.Platform)
                        throw new InvalidOperationException("Pure TripDream story reached unsupported interactive ticket "+ticket);
                    for(var frame=0;frame<60;frame++)dream.Advance(1f/60);
                    status=runtime.Resume(ticket,ticket.Kind==ScenarioTicketKind.Choice?ticket.EncodeChoiceIndex(0):0);
                }
                if(status!=ScenarioRuntimeStatus.Completed)throw new InvalidOperationException("TripDream t155/"+objectIndex+" failed "+runtime.Error);
                if(dream.Created || !scenes.SequenceEqual(objectIndex==0?new[]{1,3}:new[]{4,6}) || sink.DialogueCount==0)
                    throw new InvalidOperationException("TripDream did not follow original scene/start/term lifecycle.");
                Console.WriteLine("TRAVEL_DREAM_STORY_VM t155/"+objectIndex+" dialogue="+sink.DialogueCount+" scenes="+string.Join(",",scenes));count++;
            }
            return count;
        }
        // Explicit headless resource seam: verifies the extracted original
        // metadata; it is not the graphical/voice acceptance test.
        private sealed class ResourceBoundary : LovePlusTravelDreamSession.IPresentation
        {
            private readonly JObject manifest;private readonly List<int> scenes;private byte scene;private int hair;
            public bool MainPending=>false;public bool FaceTransitioning=>false;
            public ResourceBoundary(JObject manifest,List<int> scenes){this.manifest=manifest;this.scenes=scenes;}
            public void PrepareScene(byte value,int length){scene=value;hair=length;}
            public void CloseMain(){}
            public void RequestMain(byte value,int length,uint resource){if(resource==0)throw new InvalidOperationException();}
            public void ReleaseAuxiliary(uint resource){}
            public void RequestAuxiliary(uint resource){throw new NotSupportedException("Auxiliary "+resource);}
            public bool AuxiliaryReady(uint resource)=>false;
            public void InitializeFace(LovePlusLoverTravelDreamControl.Frame frame)
            {
                var row=manifest["rows"].Single(r=>(int)r["scene"]==scene&&(int)r["hair"]==hair)["native"];
                var counts=row["counts"].ToObject<int[]>();
                frame.BackgroundCount=counts[0];frame.CheekCount=counts[1];frame.MouthCount=counts[2];frame.EyebrowCount=counts[3];frame.EyeCount=counts[4];
                frame.GroupedEyes=(bool)row["grouped"];frame.Background=(int)row["background"];scenes.Add(scene);
            }
            public void InitializeFloatingEffects(){} public void InitializeBubbles(){} public void Render(uint method,int value,int slot){}
            public void WarmupBubbles(){} public void Advance(float delta,LovePlusLoverTravelDreamControl.Frame frame){}
            public void DisposeFace(){} public void CleanupScene(){} public void Dispose(){}
        }
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("TRAVEL_DREAM_STORY_VM_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
