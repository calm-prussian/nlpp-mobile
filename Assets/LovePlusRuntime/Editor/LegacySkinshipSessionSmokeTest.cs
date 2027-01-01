using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using LovePlus.Content;
namespace LovePlus.Scenario.Editor
{
    public static class LegacySkinshipSessionSmokeTest
    {
        internal sealed class ResourceHost : LovePlusLegacySkinshipResources.IHost, LovePlusRenewalResourceSession.IHost
        {
            private static readonly string[] GirlNames = { "tkn", "kby", "ang" };
            public void Request(uint resource, Action<byte[]> ready)
            {
                var group=resource>>16;var index=(resource&65535)-1;
                var path=group==0xfee?"Package_04069/atsj_judge.ssb":group==0xff0?"Package_04071/atsm_motion_"+index+".ssb":"Package_04070/atsr_"+GirlNames[index]+".ssb";
                ready(File.ReadAllBytes("extracted/partition0/romfs/Image/"+path));
            }
            public void Release(uint resource) { }
            public bool IsEffectGroupLoaded(int group)=>true;
            public void LoadEffectGroup(int group) { } public void ReleaseEffectGroup(int group) { } public void ReleaseEffectHandle(short h) { }
            public void ReleaseSsb(uint resource) { }
            public void RequestSsb(uint resource, Action<byte[]> ready)=>ready(File.ReadAllBytes(
                "extracted/partition0/romfs/Image/Package_04072/kmr_"+GirlNames[(resource&65535)-1]+".ssb"));
        }
        internal sealed class Host : LovePlusLegacySkinshipSession.IKissHost, LovePlusLegacySkinshipSession.IHoldKissHost,
            LovePlusLegacySkinshipSession.ICountWindowHost, LovePlusLegacySkinshipSession.ICountWindowReveal,
            LovePlusLegacySkinshipSession.IManagerReadiness, LovePlusLegacySkinshipSession.IFacePresetSource
        {
            public bool Ready {get;set;}
            public bool LegacyManagerReady { get; set; } = true;
            public long Milliseconds {get;set;}
            public long FaceSampleMilliseconds => Milliseconds;
            public int? AppliedFacePresetColourMode { get; set; }
            public bool IsFirstMotionPlaying=>false;
            public bool IsSecondMotionPlaying=>false;
            public bool PollMotionCompletion()=>false;
            public bool IsVoicePlaying {get;set;}
            public int EnvironmentClass=>0;
            public bool HasFirstItem=>false;
            public bool HasSecondItem=>false;
            public int Begins,Ends,Motions;
            public float CameraDistanceCentimeters {get;set;}=40;
            public void ReleaseCameraDistance(){CameraDistanceCentimeters=40;}
            public void PresentKissFeedback(int kind,int attempt,int target) { }
            public bool? CountScreen; public int CountStarts, CountStops; public Func<int> ReadCount;
            public int CountReveals;
            public void RevealLegacyCountWindow() { if (CountScreen.HasValue) CountReveals++; }
            public void ShowLegacyCountWindow(bool firstScreen,Func<int> read){CountScreen=firstScreen;ReadCount=read;CountStarts++;}
            public void ReleaseLegacyStatusPresentation(){CountScreen=null;ReadCount=null;CountStops++;}
            public void PlayKissMotion(int selector) { }
            public int HeldMotions, HeldVoices, HeldEffects;
            public void PlayHeldKissMotion(){HeldMotions++;}
            public void PlayHeldKissVoice(uint id){HeldVoices++;}
            public void PlayHeldKissEffect(uint id){HeldEffects++;}
            public void SetInteractionDrawMode(byte mode) { }
            public Action<bool,bool,int,float,float> Sample;
            public void BeginInput(Func<int,bool> enabled,Action<bool,bool,int,float,float> sample) {Begins++;Sample=sample;if(!enabled(5))throw new Exception("Original collision region mask differs.");}
            public void EndInput(){Ends++;Sample=null;}
            public void PlayMotion(int selector,int delay,bool queued){Motions++;}
        }
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("LegacySkinshipSessionSmokeTest PASS " + Verify());
        public static void RunFaceStrengthCacheFromCommandLine()
        {
            var progression = new LovePlusProgressionState();
            var lover = progression.LoverMode;
            lover.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            lover.SetLegacyRelationship40(0);
            using var control = new LovePlusLoverSkinshipControlOwner(lover, null, _ => { });
            using var resources = new LovePlusLegacySkinshipResources(new ResourceHost());
            resources.CommitCharacter(0, (uint)lover.CharacterType.Value);
            var host = new Host { Ready = true, AppliedFacePresetColourMode = 1 };
            var game = new ScenarioGameState();
            var points = control.LegacyPoints;
            points.Apply(1, 75, false);
            points.Apply(2, 75, false);
            points.SetReserve(100);
            using var legacy = new LovePlusLegacySkinshipSession(lover, resources, points, host,
                n => game.NextRandom(n), () => false, () => null, (_, _) => { }, reaction: control.OrdinaryReaction);
            var scene = new UnityEngine.GameObject("Script face strength cache");
            try
            {
                var sink = scene.AddComponent<UnityScenarioPresentationSink>();
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                var runtime = new ScenarioRuntime(game, commands);
                var missing = new ScenarioRuntime(game, commands);
                var inputWords = new uint[] { 17, 32 };
                var bare = LovePlusDemoEditorBridge.Invoke<ScenarioCommandResult>(
                    "LovePlus.Demo.Editor.LovePlusNativeWeatherSmokeTest", "Execute", commands, missing, 865u, inputWords);
                if (bare.ReturnValue != inputWords.Length) throw new Exception("865 lost its missing manager arity.");
                var process = new LovePlusLoverScriptProcessState(interaction: control);
                runtime.LoverScriptProcess = process;
                var reaction = control.OrdinaryReaction;
                reaction.FirstControllerState = 25; reaction.SecondControllerState = 36;
                for (byte mode = 0; mode < 4; mode++)
                {
                    reaction.Mode = mode;
                    var result = LovePlusDemoEditorBridge.Invoke<ScenarioCommandResult>(
                        "LovePlus.Demo.Editor.LovePlusNativeWeatherSmokeTest", "Execute", commands, runtime, 865u, inputWords);
                    var expected = mode == 1 ? 25u : mode == 2 ? 36u : 0u;
                    if (result.ReturnValue != expected) throw new Exception("865 sampled the wrong old controller field.");
                }
                reaction.Mode = 0;
                var studio = new LovePlusOrdinaryScenePresentationState();
                LovePlusCameraPresentationCommands.Bind(runtime, new LovePlusCameraPresentationCommands.Inputs
                    { ProcessOwner = process, Studio = studio });
                LovePlusFaceCommand observed = default;
                sink.FaceCommandRequested += face => observed = face;
                void Check(uint id, int strength, int expected)
                {
                    var args = id == 53 ? new[] { unchecked((uint)strength), 0u, 9u } :
                        new[] { unchecked((uint)strength), 9u };
                    var result = LovePlusDemoEditorBridge.Invoke<ScenarioCommandResult>(
                        "LovePlus.Demo.Editor.LovePlusNativeWeatherSmokeTest", "Execute", commands, runtime, id, args);
                    if (result.ReturnValue != args.Length || observed.StrengthPercent != expected)
                        throw new Exception($"{id} input {strength}: expected {expected}, got {observed.StrengthPercent}.");
                }

                Check(53, 150, 150);
                studio.Backup();
                Check(53, 150, 100);
                Check(53, -20, 0);
                legacy.Start();
                for (var step = 0; step < 3; step++) legacy.Tick();
                Check(53, 25, 50);
                Check(54, 25, 25);
                lover.SetLegacyRelationship40(1);
                host.Milliseconds = 599;
                legacy.Tick();
                Check(53, 25, 50);
                host.Milliseconds = 600;
                legacy.Tick();
                Check(53, 25, 75);
                legacy.End();
                lover.SetLegacyRelationship40(0);
                host.Milliseconds = 1400;
                legacy.Tick();
                Check(53, 25, 75);
                studio.Restore();
                Check(53, -20, -20);

                var withoutInteraction = new LovePlusLoverScriptProcessState();
                runtime.LoverScriptProcess = withoutInteraction;
                studio.Backup();
                LovePlusCameraPresentationCommands.Bind(runtime, new LovePlusCameraPresentationCommands.Inputs
                    { ProcessOwner = withoutInteraction, Studio = studio });
                Check(53, 150, 150);
                UnityEngine.Debug.Log("LOVEPLUS_LEGACY_FACE_STRENGTH_OK: VM, live D5 cache, force flag, C2 latch and absent owner");
            }
            finally { UnityEngine.Object.DestroyImmediate(scene); }
        }

        public static int Verify(LovePlusContentScanResult verifiedContent = null)
        {
            var progression=new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0,progression.Relationship(0),new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            var lover=progression.LoverMode;lover.SetLegacyRelationship40(0);
            var state=new ScenarioGameState();var host=new Host();
            using(var data=new LovePlusLegacySkinshipResources(new ResourceHost()))
            using(var session=new LovePlusLegacySkinshipSession(lover,data,new LovePlusLegacySkinshipPoints(),host,n=>state.NextRandom(n),()=>false,()=>0,(f,b)=>state.WriteBitFlag(f,b?1u:0u)))
            {
                var completed=0;session.ResultReady+=(t,r)=>completed++;
                session.Start();for(var i=0;i<5;i++)session.Tick();
                if(completed!=0||host.Begins!=0)throw new Exception("D5 passed actual loading gate.");
                data.CommitCharacter(0,(uint)lover.CharacterType.Value);host.Ready=true;
                for(var i=0;i<3;i++)session.Tick();
                if(completed!=1||session.State.SkinshipPhase!=1||host.Begins!=1)throw new Exception("D5 original startup did not reach ready input phase.");
                session.Continue();var ticket=session.PendingTicket;
                host.Sample(true,true,5,100,100);host.Milliseconds+=50;session.Tick();
                if(session.AcceptedPresses!=0||session.PendingTicket!=ticket)throw new Exception("Held pointer was treated as an original release tap.");
                host.Sample(false,false,5,100,100);session.Tick();
                if(session.AcceptedPresses!=1||session.State.LastTouchPosition!=15||session.VoiceToken==uint.MaxValue||session.State.SkinshipPhase!=3||completed!=2||host.Motions<1)
                    throw new Exception("Real D5 tap did not select FEE/FEF and release243: phase="+session.State.SkinshipPhase+" voice="+session.VoiceToken);
                session.Continue();host.Milliseconds+=50;var before=session.AcceptedPresses;
                host.Sample(true,true,5,100,100);host.Milliseconds+=50;host.Sample(false,false,5,110,100);session.Tick();
                if(session.AcceptedPresses!=before)throw new Exception("Original tap displacement threshold was bypassed.");
                session.End();session.Tick();
                if(session.PendingTicket!=null||host.Sample!=null||host.Ends!=1||session.Active)throw new Exception("D5 cancellation leaked pointer or a resumable ticket.");
            }
            using(var data=new LovePlusLegacySkinshipResources(new ResourceHost()))
            {
                data.CommitCharacter(0,(uint)lover.CharacterType.Value);
                var bank=new LovePlusRenewalSsbResource(new ResourceHost());bank.Request(0,(uint)lover.CharacterType.Value);
                var game=new ScenarioGameState();LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
                var presenter=new Host {Ready=true};byte kind=0;var history=0;
                using(var session=new LovePlusLegacySkinshipSession(lover,data,new LovePlusLegacySkinshipPoints(),presenter,n=>game.NextRandom(n),()=>false,()=>0,(f,b)=>{},()=>bank))
                {
                    session.BindKissOwner(game,presenter,()=>kind,k=>kind=k,()=>-1,()=>{},()=>history++,()=>false,()=>{});
                    var completed=0;session.ResultReady+=(t,r)=>completed++;
                    session.StartKiss(0);for(var i=0;i<4;i++)session.Tick();
                    if(completed!=1||session.KissPhase!=1||session.KissTarget!=1||session.Points.Reserve!=100)throw new Exception("D6 initial gate or point-derived count differs.");
                    if(!LovePlusKissSessionCounters.TryRead(game,out var total,out var pending)||total!=1||pending!=1)throw new Exception("D6 start was not counted at actual start.");
                    typeof(LovePlusLegacySkinshipSession).GetMethod("FirstKiss",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(session,null);
                    session.ContinueKiss();presenter.Sample(true,true,5,100,100);presenter.Milliseconds+=40;presenter.Sample(false,false,5,100,100);
                    if(session.KissAttempts!=1||session.KissPhase!=2||session.PendingTicket==null)throw new Exception("Actual FF1 tap did not retain the camera completion wait.");
                    for(var i=0;i<30;i++){presenter.Milliseconds+=16;session.Tick();}
                    if(session.PendingTicket!=null||completed!=2||session.KissPhase<7||session.KissPhase>9||!bank.Rows.Any(r=>r.Id==unchecked((ushort)session.Reaction)&&r.Token==session.VoiceToken))throw new Exception("D6 did not complete its actual camera reaction wait. phase="+session.KissPhase+" completed="+completed+" wait="+session.PendingTicket+" camera="+presenter.CameraDistanceCentimeters+" voice="+session.VoiceToken);
                    session.ContinueKiss();if(session.KissPhase!=19||session.KissFinishType==0)throw new Exception("D6 did not derive its finish from actual attempts.");
                    typeof(LovePlusLegacySkinshipSession).GetMethod("FinishKissTask",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(session,null);
                    if(session.Active||presenter.Sample!=null||session.Points.Reserve!=0||history!=1)throw new Exception("D6 actual finish failed cleanup or history boundary.");
                    if(!LovePlusRenewalKissStatistics.TryReadTotal(game,out var attempts)||attempts!=1)throw new Exception("D6 actual attempt counter differs.");
                }
            }
            return 14 + VerifyScripts(verifiedContent) + VerifyApproach() + VerifyHeld() + VerifyCountCommands() +
                VerifyReactionCommands() + VerifyLifecycle(lover);
        }

        private static int VerifyLifecycle(LovePlusLoverModeState lover)
        {
            var game = new ScenarioGameState();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
            var host = new Host { Ready = true, LegacyManagerReady = false };
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(game, commands) { RejectGenericPortableCommands = true };
            using var data = new LovePlusLegacySkinshipResources(new ResourceHost());
            data.CommitCharacter(0, (uint)lover.CharacterType.Value);
            var bank = new LovePlusRenewalSsbResource(new ResourceHost());
            bank.Request(0, (uint)lover.CharacterType.Value);
            using var session = new LovePlusLegacySkinshipSession(lover, data, new LovePlusLegacySkinshipPoints(),
                host, n => game.NextRandom(n), () => false, () => null, (_, _) => { }, () => bank);
            byte kind = 7;
            session.BindKissOwner(game, host, () => kind, value => kind = value, () => -1,
                () => { }, () => { }, () => false, () => { });
            session.Configure(commands, runtime);
            session.ConfigureKiss(commands);
            session.BindRegisteredWaits();
            uint Run(int command, params uint[] args) =>
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(command, args));
            if (Run(242) != 1 || session.PollRegisteredWait(runtime, 242) || session.Active)
                throw new InvalidOperationException("242 allocated D5 before the interaction manager was ready.");
            host.LegacyManagerReady = true;
            if (Run(242) != 1 || session.Active || !session.PollRegisteredWait(runtime, 242))
                throw new InvalidOperationException("242 did not defer creation to the registered wait.");
            for (var i = 0; i < 3; i++) session.Tick();
            if (Run(248) != 1 || Run(243) != 1 || Run(239, 0x1fffe) != 1 || session.KissActive ||
                !session.PollRegisteredWait(runtime, 239) || !session.AcceptsPointer)
                throw new InvalidOperationException("239 disturbed D5 or did not defer creation.");
            for (var i = 0; i < 4; i++) session.Tick();
            if (Run(250) != 1 || Run(248) != 2 || Run(244, 0x100) != 1 || Run(245) != 1)
                throw new InvalidOperationException("The tasks did not share the original fields or success conversion.");
            Run(1042, 1);
            if (Run(1041) != 1 || host.CountReveals != 1 || Run(250) != 2)
                throw new InvalidOperationException("1041 did not enter the first window and reveal TaskBB.");
            session.State.SkinshipEndType = 7;
            if (Run(247) != 1 || Run(247) != 0 || !session.KissActive || Run(250) != 2 ||
                Run(245) != 1 || Run(252) != 7 || Run(249) != 0)
                throw new InvalidOperationException("247 changed the other task or kept a stale touch result.");
            if (Run(242) != 1 || !session.PollRegisteredWait(runtime, 242) || !session.KissActive)
                throw new InvalidOperationException("242 restarted or ended the existing D6 task.");
            for (var i = 0; i < 3; i++) session.Tick();
            if (Run(254) != 1 || Run(254) != 0 || !session.Active || session.KissActive ||
                kind != 0 || Run(248) != 1 || Run(250) != 1 || host.Sample == null || Run(1041) != 0)
                throw new InvalidOperationException("254 did not retire only D6 and return pointer ownership to D5.");
            Run(247);
            session.State.SkinshipPhase = 2;
            typeof(LovePlusLegacyReactionState).GetProperty("KissPhase",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(session.State, (byte)15);
            if (Run(243) != 0 || Run(260) != 0 ||
                !session.PollRegisteredWait(runtime, 243) || !session.PollRegisteredWait(runtime, 260))
                throw new InvalidOperationException("An absent task prevented state6 from polling the shared phase.");
            host.LegacyManagerReady = false;
            if (session.PollRegisteredWait(runtime, 243) || session.PollRegisteredWait(runtime, 260))
                throw new InvalidOperationException("State6 polled a manager that was not ready.");
            return 10;
        }
        private static int VerifyReactionCommands()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var lover = progression.LoverMode;
                lover.ApplyClockFeeling(255);
                lover.SetLegacyRelationship40(0);
                var state = new LovePlusLegacyReactionState();
                typeof(LovePlusLegacyReactionState).GetProperty(nameof(LovePlusLegacyReactionState.CachedReaction))
                    .SetValue(state, (short)-2);
                using var resources = new LovePlusLegacySkinshipResources(new ResourceHost());
                var draws = 0;
                using var session = new LovePlusLegacySkinshipSession(lover, resources, new LovePlusLegacySkinshipPoints(),
                    new Host(), bound => { draws++; return 0; }, () => false, () => null, (_, _) => { }, reaction: state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                session.Configure(commands, vm);
                uint Read(params uint[] args) => LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(225, args));
                if (Read(2) != unchecked((uint)-2) || draws != 0)
                    throw new InvalidOperationException("225 read an unready FEF or consumed RNG without it.");
                resources.CommitCharacter(girl, (uint)lover.CharacterType.Value);
                if (Read() != unchecked((uint)-2) || Read(7, 2) != unchecked((uint)-2) ||
                    Read(256) != unchecked((uint)-2) || draws != 0)
                    throw new InvalidOperationException("225 failed the signed cache and exact one-argument gate.");
                if (Read(2) != (girl == 1 ? 863u : 861u) || Read(260) != 903 ||
                    draws != 2 || state.CachedReaction != -2)
                    throw new InvalidOperationException("225 differed from the original FEF sample or changed the cache.");
                checks += 6;
            }
            return checks;
        }
        private static int VerifyCountCommands()
        {
            var count=0;
            var absent = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            var registered = false;
            absent.NativeCommandExecuted += (context, _) =>
            {
                if (context.Operation.function_id == 1042)
                    registered = absent.RegisteredAsyncCommands.Contains(1042u);
            };
            if (LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(1042, 1)) != 0 || !registered ||
                LoverDateScriptSmokeTest.Execute(absent, LoverDateScriptSmokeTest.Call(1043)) != 0 ||
                absent.GameState.SnapshotNativeValues().Count != 0)
                throw new InvalidOperationException("Absent legacy count window changed its opcode registration or save state.");
            count++;
            foreach(var row in Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_count_window_native.json"))["commands"])
            {
                if((int)row["depth"]!=3)continue;
                var progression=new LovePlusProgressionState();progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                var host=new Host();var game=new ScenarioGameState();var points=new LovePlusLegacySkinshipPoints();
                using(var resources=new LovePlusLegacySkinshipResources(new ResourceHost()))
                using(var session=new LovePlusLegacySkinshipSession(progression.LoverMode,resources,points,host,n=>0,()=>false,()=>0,(f,b)=>{}))
                {
                    session.BindKissOwner(game,host,()=>0,k=>{},()=>-1,()=>{},()=>{},()=>false,()=>{});
                    if((bool)row["existing"])host.ShowLegacyCountWindow(true,()=>0);
                    var starts=host.CountStarts;var stops=host.CountStops;
                    var commands=LovePlusNativeCommands.CreateDefault(null);session.ConfigureKiss(commands);
                    var args=row["arguments"].Select(x=>(uint)x).ToArray();var native=(uint)row["native"];
                    var runtime=new ScenarioRuntime(game,commands);runtime.RejectGenericPortableCommands=true;
                    var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
                    runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{new ScenarioOperation{op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{0,1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()}},state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}});
                    if(runtime.Status!=ScenarioRuntimeStatus.Completed || runtime.ReturnValue!=(uint)row["result"])throw new Exception("Original1042/1043 VM return differs: "+row+" error="+runtime.Error);
                    if(native==1042 && args.Length>0)
                    {
                        if(host.CountStarts!=starts+1 || host.CountScreen!=(args.Last()!=0))throw new Exception("Original count-window screen/call differs.");
                        points.Apply(1,80,false);points.Apply(2,30,false);points.SetReserve(45);
                        if(host.ReadCount()!=155)throw new Exception("TaskBB did not observe the real shared point owner.");
                    }
                    else if(native==1043 && (host.CountStops!=stops+1 || host.CountScreen!=null))throw new Exception("TaskBB remained installed after1043.");
                    else if(native==1042 && host.CountStarts!=starts)throw new Exception("Arity0 created TaskBB.");
                    count++;
                }
            }
            return count;
        }
        private static int VerifyHeld()
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var lover = progression.LoverMode; lover.SetLegacyRelationship40(0);
            var game = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
            var resourceHost = new ResourceHost(); var host = new Host { Ready = true };
            using (var data = new LovePlusLegacySkinshipResources(resourceHost))
            {
                data.CommitCharacter(0, (uint)lover.CharacterType.Value);
                var bank = new LovePlusRenewalSsbResource(resourceHost); bank.Request(0, (uint)lover.CharacterType.Value);
                using (var session = new LovePlusLegacySkinshipSession(lover, data, new LovePlusLegacySkinshipPoints(), host,
                    n=>game.NextRandom(n), ()=>false, ()=>0, (f,b)=>{}, ()=>bank))
                {
                    session.BindKissOwner(game, host, ()=>0, k=>{}, ()=>-1, ()=>{}, ()=>{}, ()=>false, ()=>{});
                    session.StartKiss(0); for (var i=0;i<4;i++) session.Tick();
                    typeof(LovePlusLegacySkinshipSession).GetMethod("FirstKiss",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(session,null);
                    session.ContinueKiss();
                    host.Sample(true,true,3,100,100); host.Milliseconds=400; host.Sample(false,true,3,100,100);
                    if(host.HeldMotions!=0 || session.KissAttempts!=0) throw new Exception("D6 hold bypassed strict400ms boundary.");
                    host.Milliseconds=401;host.Sample(false,true,3,100,100);
                    if(host.HeldMotions!=1 || host.HeldVoices!=1 || session.KissAttempts!=0) throw new Exception("D6 hold did not enter actual motion/voice stage.");
                    session.CancelPointerGesture(); host.Sample(false,false,3,100,100);
                    if(session.KissAttempts!=0) throw new Exception("Interrupted hold fabricated an accepted kiss.");
                    host.Milliseconds=1000;host.Sample(true,true,3,100,100);
                    host.Milliseconds=1401;host.Sample(false,true,3,100,100);
                    host.Milliseconds=1802;host.Sample(false,true,3,100,100);
                    host.IsVoicePlaying=true; host.Milliseconds=1850;host.Sample(false,false,3,100,100);
                    if(session.KissAttempts!=1 || host.HeldEffects!=1 || session.PendingTicket==null) throw new Exception("Released hold skipped real FF1 response or voice wait.");
                    host.Milliseconds=2200;session.Tick();
                    if(session.PendingTicket==null) throw new Exception("Held Kiss finished while original voice remained active.");
                    host.IsVoicePlaying=false;session.Tick();
                    if(session.PendingTicket!=null || session.KissPhase<7 || session.KissPhase>9) throw new Exception("Held Kiss failed actual voice completion.");
                    session.End(); if(host.Sample!=null || session.Active) throw new Exception("Held input leaked after task cleanup.");
                }
            }
            return 7;
        }
        private static int VerifyApproach()
        {
            var count = 0;
            foreach (var r in Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("tools/data/legacy_approach_native.json"))["rows"])
            {
                //The production D6 host owns a real relationship child. Missing
                //owner/record paths are retained in the full original ARM fixture.
                if ((int)r["depth"] != 3 || r["record_girl"].Type == Newtonsoft.Json.Linq.JTokenType.Null) continue;
                var progression = new LovePlusProgressionState(); var girl = (int)r["record_girl"];
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                using (var data = new LovePlusLegacySkinshipResources(new ResourceHost()))
                using (var session = new LovePlusLegacySkinshipSession(progression.LoverMode, data, new LovePlusLegacySkinshipPoints(), new Host(), n=>0, ()=>false, ()=>0, (f,b)=>{}))
                {
                    session.State.ApproachType = 90;
                    var commands = LovePlusNativeCommands.CreateDefault(null); session.ConfigureKiss(commands);
                    var args = r["arguments"].Select(x=>(uint)x).ToArray();
                    var runtime = new ScenarioRuntime(new ScenarioGameState(),commands);
                    var result = new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=0};
                    runtime.Start(new ScenarioObjectIr {entry_points=new[]{new ScenarioEntryPoint {selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock {label="main",operations=new[]{new ScenarioOperation {op="call_native",function_id=266,argument_count=args.Length,source_offsets=new[]{0,1},arguments=args.Select((v,i)=>new ScenarioArgument {push_index=i,value=new ScenarioExpression {kind="constant",value=v}}).ToArray()}},state_out=new ScenarioBlockState {accumulator=result,condition_flag=new ScenarioExpression {kind="constant",value=0}},terminator=new ScenarioTerminator {op="return",value=result}}}});
                    if(runtime.Status!=ScenarioRuntimeStatus.Completed || runtime.ReturnValue!=(uint)r["result"] || session.State.ApproachType!=(byte)r["approach"]) throw new Exception("Original266 production VM differs: "+r);
                    count++;
                }
            }
            return count;
        }
        private sealed class Presentation : IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFacePresentationSink
        {
            private readonly LovePlusMotionPlaybackQueue motions=new LovePlusMotionPlaybackQueue();
            private readonly LovePlusNativeFaceCommandState faces=new LovePlusNativeFaceCommandState();
            public int Lines;
            public void EnqueueMotionCommand(uint id,IReadOnlyList<uint> args)=>motions.Request(id,args,true,true);
            public void SetFaceCommand(LovePlusFaceCommand command)=>faces.Request(command,true,false);
            public void PlayVoice(uint id){} public void PlayMotion(uint id,bool queued)=>motions.Request(id,null,queued);
            public void SetFace(uint id,bool queued)=>SetFaceCommand(new LovePlusFaceCommand(id,queued));
            public void SetBackground(uint id){} public void ShowDialogue(SceneDialogueLine line){Lines++;}
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices){}
        }
        private static int VerifyScripts(LovePlusContentScanResult verifiedContent)
        {
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var scan = verifiedContent ?? LovePlusExternalContentScanner.Scan(
                string.IsNullOrWhiteSpace(content) ? "build/LovePlusContentFull/v1" : content);
            var catalog=LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var checks=0;
            foreach(var entry in new[]{"t913/13","t913/17","t912/8","t912/9","t912/10","t913/12","k913/12","a913/12"})
            {
                var parts=entry.Split('/');var objectIndex=int.Parse(parts[1]);
                var modelFirst = objectIndex == 12;
                var girl = parts[0][0] == 't' ? 0 : parts[0][0] == 'k' ? 1 : 2;
                var loaded=LovePlusScenarioPlayerLoader.Load(scan,catalog,catalog.Search(parts[0]).First(e=>e.id=="script/"+parts[0]),objectIndex,0);
                var progression=new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                var lover=progression.LoverMode;lover.SetLegacyRelationship40(0);
                var game=new ScenarioGameState();LovePlusRenewalKissStatistics.InitializeNewPlayer(game);
                if(parts[0]=="t912")game.WriteGlobal(60,2); //Actual outer script argument: kiss route.
                var presenter=new Host {Ready=true};var resourcesHost=new ResourceHost();
                using(var data=new LovePlusLegacySkinshipResources(resourcesHost))
                {
                    data.CommitCharacter(girl,(uint)lover.CharacterType.Value);
                    var control=new LovePlusLoverSkinshipControlOwner(lover,new LovePlusLoverDateScriptState(),b=>{});
                    control.BindResources(resourcesHost,()=>-1);
                    if(parts[0].EndsWith("913"))control.AcquireResources();
                    var points=control.LegacyPoints;
                    using(var session=new LovePlusLegacySkinshipSession(lover,data,points,presenter,n=>game.NextRandom(n),()=>false,()=>0,(f,b)=>game.WriteBitFlag(f,b?1u:0u),()=>control.Resources.Ssb,control.OrdinaryReaction))
                    {
                        session.BindKissOwner(game,presenter,()=>control.KissEventKind,k=>control.SetKissEventKind(k),()=>-1,()=>{},()=>{},()=>false,()=>{});
                        var presentation=new Presentation();
                        ScenarioRuntime runtime = null;
                        var barrier = new ScenarioAllPresentationBarrier(() =>
                            throw new InvalidOperationException("The legacy wait polled unrelated presentation."));
                        ScenarioAsyncTicket CreateWait()
                        {
                            if (ScenarioRegisteredAllWait.TryCreate(runtime.RegisteredAsyncCommands, null,
                                out var special, runtime.MotionTaskSelector)) return special;
                            var registered = runtime.RegisteredAsyncCommands.ToArray();
                            return barrier.CreateScopedWaitTicket(runtime,
                                () => registered.Any(id => session.PollRegisteredWait(runtime, id)));
                        }
                        var commands=LovePlusNativeCommands.CreateDefault(presentation,sceneDataCatalog:loaded.Presentations,
                            createAllWaitTicket: modelFirst ? CreateWait : (Func<ScenarioAsyncTicket>)null,
                            createRegisteredTimerWaitTicket: modelFirst ? _ => CreateWait() : (Func<uint, ScenarioAsyncTicket>)null);
                        new LovePlusLoverScriptProcessState(0,control).Configure(commands);
                        new LovePlusLoverRelationshipReadContext(lover,progression.Relationship).Configure(commands);
                        commands.Register(33,c=>{data.CommitCharacter(girl,(uint)lover.CharacterType.Value);return ScenarioCommandResult.Completed(1);},replace:true);
                        runtime=new ScenarioRuntime(game,commands,new SceneDataPresentationDispatchHandler(loaded.Presentations,presentation),loaded.Scripts);
                        if (modelFirst) session.BindRegisteredWaits();
                        session.Configure(commands,runtime);session.ConfigureKiss(commands);
                        runtime.RejectGenericPortableCommands=true;
                        ScenarioAsyncTicket completed=null;session.ResultReady+=(t,r)=>completed=t;
                        if(objectIndex==17){session.StartKiss(0);for(var i=0;i<4;i++)session.Tick();completed=null;}
                        var status=runtime.Start(loaded.ScenarioObject,0);var steps=0;var taps=0;
                        var sawModelFirst = false;
                        var sawStartup = false;
                        while(status==ScenarioRuntimeStatus.Suspended&&steps++<20000)
                        {
                            var ticket=runtime.PendingTicket;
                            if (modelFirst && !sawModelFirst && ticket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask && ticket.Payload == 522)
                            {
                                if (!runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 239, 50 }) ||
                                    session.KissActive || session.PendingTicket != null || points.Reserve != 0)
                                    throw new Exception(entry + " has unexpected state at motion 522: " +
                                        $"ids={string.Join(",", runtime.RegisteredAsyncCommands)}, active={session.KissActive}, " +
                                        $"interaction={session.PendingTicket}, reserve={points.Reserve}");
                                sawModelFirst = true;
                            }
                            if (modelFirst && barrier.OwnsScopedWait(runtime, ticket))
                            {
                                presenter.Milliseconds += 16;
                                session.Tick();
                                if (!sawStartup && session.KissPhase == 1)
                                {
                                    if (!sawModelFirst || session.KissTarget != 5 || points.Reserve != 511)
                                        throw new Exception(entry + " did not apply the original mood updates before starting D6.");
                                    sawStartup = true;
                                }
                                if (session.AcceptsPointer)
                                {
                                    var region = new[] { 5, 1, 2, 3, 4, 6, 10, 12 }[taps++ % 8];
                                    presenter.Sample?.Invoke(true, true, region, 100, 100);
                                    presenter.Milliseconds += 40;
                                    presenter.Sample?.Invoke(false, false, region, 100, 100);
                                    session.Tick();
                                }
                                if (barrier.IsComplete(ticket)) status = runtime.Resume(ticket);
                                continue;
                            }
                            if(ReferenceEquals(ticket,session.PendingTicket))
                            {
                                presenter.Milliseconds+=16;session.Tick();
                                if(ticket.Payload==243||ticket.Payload==260)
                                {
                                    var region=new[]{5,1,2,3,4,6,10,12}[taps++%8];
                                    presenter.Sample?.Invoke(true,true,region,100,100);presenter.Milliseconds+=40;presenter.Sample?.Invoke(false,false,region,100,100);
                                    session.Tick();
                                }
                                if(!ReferenceEquals(completed,ticket))continue;
                                completed=null;status=runtime.Resume(ticket,1);
                            }
                            else {presenter.Milliseconds+=16;session.Tick();status=runtime.Resume(ticket,ticket.Kind==ScenarioTicketKind.Choice?ticket.EncodeChoiceIndex(0):0);}
                        }
                        if(status!=ScenarioRuntimeStatus.Completed)throw new Exception("Original "+entry+" failed at "+runtime.CurrentBlockLabel+" status="+status+" step="+steps+" phase="+session.State.SkinshipPhase+" kiss="+session.KissPhase+" error="+runtime.Error);
                        if(session.AcceptedPresses==0||presentation.Lines==0)throw new Exception("Original script skipped input/dialogue.");
                        if (modelFirst && (!sawStartup || session.Active))
                            throw new Exception(entry + " did not complete startup and release its actual task.");
                        Console.WriteLine("LEGACY_SCRIPT_VM "+entry+" taps="+session.AcceptedPresses+" lines="+presentation.Lines+" success="+session.State.Success);
                        checks++;
                    }
                }
            }
            return checks;
        }
    }
}
