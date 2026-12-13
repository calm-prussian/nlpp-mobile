using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class PresentationControlCommandSmokeTest
    {
        private static int cases,checks;
        private static JToken proof;
        public static void RunFromCommandLine()
        {
            cases=checks=0;proof=JObject.Parse(File.ReadAllText("tools/data/presentation_controls_native.json"));
            Need((string)proof["schema"]=="loveplus-presentation-controls-native-v1" &&
                (string)proof["code_sha256"]=="6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c","Original presentation evidence changed.");
            foreach(var row in proof["skip"])Skip(row);
            foreach(var row in proof["lcd"])Lcd(row);
            foreach(var row in proof["headcounts"])Head(row);
            foreach(var row in proof["all_counts"])
                Need(Encoding.UTF8.GetBytes(LovePlusPresentationControlCommands.FormatHeadCount((int)row["count"],Resolve)).SequenceEqual(Hex((string)row["slot32"])),"Original headcount formatting differs.");
            foreach(var row in proof["message_updates"])
            {
                var message=new LovePlusMessageControlState();message.SetSkipEnabled((int)row["skip"]!=0);message.BeginLine();
                Need(message.TickAutomatic((ulong)row["delta_nanoseconds"],true,(int)row["voice_busy"]!=0,(int)row["manual_auto"]!=0,(int)row["forced_auto"]!=0)==((int)row["result"]!=0) &&
                    message.AutomaticNanoseconds==(ulong)row["accumulated_nanoseconds"],"Original520 false/voice/1second boundary differs.");
            }
            Hardware();Lifetime();UnknownAndSave();
            foreach(var row in proof["classification"])Need((int)row["wait"]==0&&(int)row["registration"]==0&&(int)row["archive"]==0&&!LovePlusLoverEventArchiveQueries.Records((uint)row["native"]),"Presentation command became an archive query/wait.");
            Debug.Log("LOVEPLUS_PRESENTATION_CONTROL_COMMAND_PASS cases="+cases+" checks="+checks+
                " actual520/1057/1077/raw-arity-u32/no-replay-gate/Process-Message-lifetime/HW-init-and-override/first-download-row/shared-text/all256counts/false-idle-voice-1s/unknown-save-foreign-retired; UI=host-suite device=0");
        }
        private sealed class Fixture
        {
            public readonly ScenarioGameState State=new ScenarioGameState();
            public readonly NativeCommandRegistry Commands=LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusMessageControlState Message=new LovePlusMessageControlState();
            public readonly LovePlusHardwarePositionState Hardware=new LovePlusHardwarePositionState();
            public readonly LovePlusScriptTextBank Bank=new LovePlusScriptTextBank();
            public readonly LovePlusPresentationControlCommands.Inputs Input;
            public Fixture(bool process=true)
            {
                Vm=new ScenarioRuntime(State,Commands){RejectGenericPortableCommands=true,LoverScriptProcess=process?new LovePlusLoverScriptProcessState():null};
                Input=new LovePlusPresentationControlCommands.Inputs{ProcessPresent=process,MessagePresent=true,Message=Message,
                    HardwarePosition=Hardware,StaffRoll=()=>new LovePlusStaffRollLcdObservation(false),TextPresent=true,SetText=Bank.Write,ResolveText=Resolve};
                LovePlusPresentationControlCommands.Configure(Commands,Vm,Input);
                Map(true,true);
            }
            public void Map(bool gate,bool global)
            {LovePlusGirlsRoomQueryCommands.Bind(Vm,new LovePlusGirlsRoomQueryCommands.Inputs{ProcessPresent=Input.ProcessPresent,SharedMapPresent=gate,GlobalMapPresent=global,SharedMapState=State});}
            public uint Run(int id,params uint[] args)=>Execute(Vm,Call(id,args));
        }
        private static void Skip(JToken row)
        {
            var f=new Fixture((bool)row["process_present"]);f.Input.MessagePresent=(bool)row["message_present"];
            typeof(LovePlusMessageControlState).GetProperty("SkipByte").SetValue(f.Message,(byte)7);
            var before=Snapshot(f.State);Need(f.Run(520,row["arguments"].Values<uint>().ToArray())==(uint)row["result"]&&f.Message.SkipByte==(byte)row["flag_after"],"Original520 differs: "+row);
            Need(Snapshot(f.State)==before&&f.Vm.RegisteredAsyncCommands.Count==0,"520 wrote saved/native-key/RNG or registered a wait.");cases++;
        }
        private static void Lcd(JToken row)
        {
            var f=new Fixture((bool)row["process_present"]);f.Hardware.ObserveDefault((byte)row["screen"]);
            f.Hardware.SetOverride((byte)row["screen_enabled"],(byte)row["screen_override"],false);
            f.Input.StaffRoll=()=>new LovePlusStaffRollLcdObservation((bool)row["staff_present"],(bool)row["child_present"]?(byte?)row["index"]:null);
            var before=Snapshot(f.State);Need(f.Run(1057,row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Original1057 differs: "+row);
            Need(Snapshot(f.State)==before,"1057 changed scene/native-key/RNG.");cases++;
        }
        private static void Head(JToken row)
        {
            var f=new Fixture((bool)row["process_present"]);f.Map((bool)row["shared_map_gate"],(bool)row["global_map_present"]);
            f.Input.HeadCountDataPresent=(bool)row["map_data_present"];
            var source=new byte[LovePlusDownloadedSpotEventState.SourceSize];Write(source,0x1e4,6);
            var spots=new[]{201,203,204,306,402,403};for(var i=0;i<spots.Length;i++)Write(source,0x1e8+i*4,(uint)(spots[i]|(int)row["count"]<<16));
            new LovePlusDownloadedSpotEventState(f.State).ImportOriginalSource(source);
            var before=Snapshot(f.State);Need(f.Run(1077,row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Original1077 arity differs.");
            var published=row["text_writes"].Values<int>().Contains(32);var observed=f.Bank.TryRead(32,out var value);
            Need(observed==published&&(!published||Encoding.UTF8.GetBytes(value).SequenceEqual(Hex((string)row["slot32"]))),"Original1077 source/map/text gate differs: "+row);
            Need(Snapshot(f.State)==before,"1077 mutated download/Map/RNG instead of shared text.");cases++;
        }
        private static void Hardware()
        {
            var position=new LovePlusHardwarePositionState();Need(position.Current==1,"HardwarePosition ctor is not1.");position.Initialize();Need(position.Current==0,"Native HardwarePosition init is not0.");
            foreach(var row in proof["hardware"].Skip(2))
            {position.SetOverride((byte)row["enabled"],(byte)row["value"],false);Need(position.Current==(byte)row["current"],"Original hardware override/fallback differs.");}
        }
        private static void Lifetime()
        {
            var process=new LovePlusLoverScriptProcessState();var message=LovePlusMessageControlState.ForProcess(process);
            message.SetSkipEnabled(false);Need(ReferenceEquals(message,LovePlusMessageControlState.ForProcess(process))&&!LovePlusMessageControlState.ForProcess(process).SkipEnabled,"Same Process lost dc3 across another root/stage VM.");
            Need(LovePlusMessageControlState.ForProcess(new LovePlusLoverScriptProcessState()).SkipEnabled,"New Message did not initialize dc3=1.");
            message.BeginLine();message.TickAutomatic(600000000,true,false,false,false);message.SetSkipEnabled(true);message.SetSkipEnabled(false);
            Need(message.TickAutomatic(400000000,true,false,false,false),"Changing520 erased the existing native message timer.");
            message.BeginLine();Need(!message.TickAutomatic(900000000,true,true,false,false)&&message.AutomaticNanoseconds==0,"Busy voice advanced520 false timer.");
            Need(!message.TickAutomatic(2000000000,false,false,false,false)&&message.AutomaticNanoseconds==0,"Incomplete text advanced520 false timer.");
        }
        private static void UnknownAndSave()
        {
            var f=new Fixture();Need(f.Run(1077)==0&&f.Run(520)==0,"Noarg presentation inspected unrelated owners.");
            Fault(f,1077,typeof(NotSupportedException),65);var source=new byte[LovePlusDownloadedSpotEventState.SourceSize];Write(source,0x1e4,2);Write(source,0x1e8,201u|(11u<<16));Write(source,0x1ec,201u|(99u<<16));
            new LovePlusDownloadedSpotEventState(f.State).ImportOriginalSource(source);Need(f.Run(1077,65)==1&&f.Bank.TryRead(32,out var first)&&first==LovePlusPresentationControlCommands.FormatHeadCount(11,Resolve),"Duplicate downloaded spot did not keep first row.");
            var saved=ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(Snapshot(f.State)));
            Need(new LovePlusDownloadedSpotEventState(saved).TryReadHeadCount(201,out var count)&&count==11,"Original source headcount did not survive actual JSON snapshot.");
            f.Input.TextPresent=null;Fault(f,1077,typeof(NotSupportedException),65);f.Input.TextPresent=false;Need(f.Run(1077,65)==1,"Observed absent shared text should be synchronous no-op.");
            f.Input.MessagePresent=null;Fault(f,520,typeof(NotSupportedException),0);f.Input.MessagePresent=false;Need(f.Run(520,0)==1,"Observed missing Message should preserve arity.");
            f.Hardware.Invalidate();Fault(f,1057,typeof(NotSupportedException));
            f.Vm.LoverScriptProcess=new LovePlusLoverScriptProcessState();Fault(f,520,typeof(InvalidOperationException),1);
            var foreign=new ScenarioRuntime(f.State,f.Commands);Need(foreign.Start(NativeAsyncRegistrationSmokeTest.Program(Call(520,1)))==ScenarioRuntimeStatus.Faulted&&foreign.Error is InvalidOperationException,"Foreign VM borrowed controls.");
        }
        private static void Fault(Fixture f,int id,Type type,params uint[] args)
        {Need(f.Vm.Start(NativeAsyncRegistrationSmokeTest.Program(Call(id,args)))==ScenarioRuntimeStatus.Faulted&&type.IsInstanceOfType(f.Vm.Error),"Unknown/stale presentation owner was accepted.");}
        private static string Resolve(ushort category,int index)
        {if(category!=0x100)throw new InvalidOperationException();return(string)proof["number_text"][index];}
        private static byte[] Hex(string s)=>s==null?Array.Empty<byte>():Enumerable.Range(0,s.Length/2).Select(i=>Convert.ToByte(s.Substring(i*2,2),16)).ToArray();
        private static void Write(byte[] data,int at,uint value){for(var i=0;i<4;i++)data[at+i]=(byte)(value>>(i*8));}
        private static string Snapshot(ScenarioGameState state)=>JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition,string message){checks++;if(!condition)throw new InvalidOperationException(message);}
    }
}
