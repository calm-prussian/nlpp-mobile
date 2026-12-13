using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual DateStage bindings and unmodified retail route tails.
    /// Entry/clock/owner inputs and unrelated presentation leaves are explicit
    /// fixtures; this is CPU verification, not natural/UI/device acceptance.</summary>
    public static class DateFlowCommandCompletionSmokeTest
    {
        private static readonly uint[] Ids = {133,134,138,140,141,142,143,165,166,169,170,171,173,174,175,177,178};
        private static readonly DateTime Clock = new DateTime(2012,4,15,12,0,0);
        private static int checks, formalCases;
        public static void RunFromCommandLine() => Debug.Log(RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath,".."))));
        public static void RunAuxiliaryLifetimeFromCommandLine()
        {
            checks = 0;
            VerifyAuxiliaryLifetime();
            VerifyLifetime();
            VerifyNextStage();
            Debug.Log("LOVEPLUS_DATE_COMMAND_LIFETIME_OK checks=" + checks);
        }

        public static string RunChecks(string root)
        {
            checks = formalCases = 0;
            VerifyActualStage();
            VerifyOriginalParts(root);
            VerifyEvaluation(root);
            VerifyClosing(root);
            VerifyDestinationSamples(root);
            VerifyAbsent();
            VerifyLifetime();
            VerifyNextStage();
            VerifyRetailTails(root);
            return "LOVEPLUS_DATE_FLOW_COMPLETION_OK checks=" + checks + " formalTails=" + formalCases +
                " actual17/stage/Process/independentReplay/nativeABI/retirement/absentDate; UI=0 device=0";
        }

        private sealed class Fixture : IDisposable
        {
            public readonly ScenarioGameState State;
            public readonly LovePlusProgressionState Progression;
            public readonly LovePlusLoverDateScriptState Date;
            public readonly LovePlusLoverDateEvaluationState Evaluation;
            public readonly NativeCommandRegistry Commands;
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusLoverDateStageContext Stage;
            public Fixture(LovePlusLoverDateScriptState date = null, LovePlusLoverDateEvaluationState evaluation = null,
                byte replay = 0, Fixture shared = null, IScenarioDispatchHandler dispatch = null, IScenarioScriptResolver scripts = null)
            {
                State = shared?.State ?? new ScenarioGameState();
                State.NativeWeather.date ??= new LovePlusNativeDateWeatherState();
                Progression = shared?.Progression ?? new LovePlusProgressionState();
                if (!Progression.LoverMode.IsActive)
                    Progression.LoverMode.CompleteConfession(0, Progression.Relationship(0), Progression.Calendar.OriginalDate);
                if (date == null)
                {
                    var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                    snapshot.stage=3; snapshot.main_map=201; snapshot.extra_map=6; snapshot.remembered_map=401;
                    snapshot.dining_map=307; snapshot.current_background=36; snapshot.hunger=4;
                    snapshot.waypoint=0; snapshot.extra_spots_remaining=1;
                    date=LovePlusLoverDateScriptState.Restore(snapshot);
                }
                Date=date; Evaluation=evaluation ?? new LovePlusLoverDateEvaluationState(date.IsReplay);
                var entry=LovePlusLoverDateEntryContext.FromArchive(0,201,Clock,12,0);
                Commands=LovePlusNativeCommands.CreateDefault(null);
                Runtime=new ScenarioRuntime(State,Commands,dispatch,scripts) { RejectGenericPortableCommands=true };
                //An explicitly absent Calendar is a supported original input.
                //These cases don't borrow a frozen/unknown live calendar owner.
                Stage=LovePlusLoverDateStageCommands.Configure(Commands,Runtime,Date,Evaluation,entry,
                    Progression.LoverMode,null,Progression.FriendMode.MailCallbacks,Progression.Relationship,replay,
                    process: shared?.Stage.Process);
            }
            public string Fingerprint() => JsonConvert.SerializeObject(new {
                state=State.CaptureSnapshot(),date=Date.CaptureSnapshot(),evaluation=Evaluation.CaptureSnapshot() });
            public void Dispose() => Stage.Dispose();
        }

        private static void VerifyActualStage()
        {
            using var f=new Fixture();
            var results=new List<uint>();
            f.Runtime.NativeCommandExecuted += (context,result) => { if(Ids.Contains((uint)context.Operation.function_id)) results.Add(result.ReturnValue); };
            var operations=new[] { Call(133,20),Call(134),Call(138,10,7),Call(140,uint.MaxValue),Call(141,0),Call(142),Call(143),
                Call(165,256),Call(166),Call(169,0),Call(170,8,9,10),Call(171),Call(173,17,1),Call(174),Call(175,1,0),Call(177),Call(178) };
            var random=f.State.CaptureRandomState();
            Need(f.Runtime.Start(Object(operations))==ScenarioRuntimeStatus.Completed,"Actual17 Date script failed: "+f.Runtime.Error);
            //169 map307 first cafe98;177/178 BG36/map6 are locked native positives.
            Need(results.SequenceEqual(new uint[]{0,20,0,1,1,0,201,0,1,98,3,1,2,1,1,1,1}),"Actual17 original results differ: "+string.Join(",",results));
            Need(f.Date.Stage==20 && f.Date.GetFlag(15)==1 && f.Date.CaptureSnapshot().pending_4ee==1 &&
                f.Evaluation.Points==7 && f.Evaluation.PossiblePoints==10 && f.Date.GetFlag(0)==1 &&
                f.Date.Waypoint==1 && f.Date.WaypointDirection==1 && random.SequenceEqual(f.State.CaptureRandomState()),
                "The actual Date route/score/closing/waypoint state or RNG differs.");
        }

        private static void VerifyOriginalParts(string root)
        {
            var proof=Read(root,"lover_date_script_native");
            foreach(var row in proof["stages"])
            {
                var before=row["before"];
                var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.stage=(uint)before["stage"]; snapshot.main_map=(short)before["main_map"];
                snapshot.extra_map=(short)before["extra_map"]; snapshot.remembered_map=(short)before["remembered_map"];
                snapshot.flags=before["flags"].Values<byte>().ToArray();
                snapshot.pending_4ed=(byte)before["pending_4ed"]; snapshot.pending_4ee=(byte)before["pending_4ee"];
                using var f=new Fixture(LovePlusLoverDateScriptState.Restore(snapshot));
                Need(f.Runtime.Start(Object(Call(133,(uint)row["request"]),Call(134)))==ScenarioRuntimeStatus.Completed &&
                    f.Runtime.ReturnValue==(uint)row["stage"],"Native133/134 original stage differs.");
                var after=f.Date.CaptureSnapshot();
                Need(after.flags.SequenceEqual(row["after"]["flags"].Values<byte>()) &&
                    after.pending_4ed==(byte)row["after"]["pending_4ed"] && after.pending_4ee==(byte)row["after"]["pending_4ee"] &&
                    after.remembered_map==(short)row["after"]["remembered_map"],"Native133 lost its original side effects.");
            }
        }

        private static void VerifyEvaluation(string root)
        {
            foreach(var row in Read(root,"lover_date_script_native")["evaluation_dispatch"])
            {
                if((int)row["native"]!=138)continue;
                var date=new LovePlusLoverDateScriptState((int)row["date_replay"]!=0);
                var evaluation=LovePlusLoverDateEvaluationState.Restore(new LovePlusLoverDateEvaluationState.Snapshot {
                    replay=date.IsReplay,points=30,possible_points=100 });
                using var f=new Fixture(date,evaluation,(byte)row["script_replay"]);
                var state=JsonConvert.SerializeObject(f.State.CaptureSnapshot());
                Need(f.Runtime.Start(Object(Call(138,row["arguments"].Values<uint>().ToArray())))==ScenarioRuntimeStatus.Completed &&
                    f.Runtime.ReturnValue==0 && evaluation.Points==(int)row["points"] && evaluation.PreviousPoints==(int)row["previous"] &&
                    evaluation.PossiblePoints==(int)row["possible"] && evaluation.PreviousPossiblePoints==(int)row["previous_possible"] &&
                    state==JsonConvert.SerializeObject(f.State.CaptureSnapshot()),"Native138 signed inputs/previous/two replay gates differ.");
            }
        }

        private static void VerifyClosing(string root)
        {
            foreach(var row in Read(root,"lover_date_closing_native")["cases"])
            {
                if(((int)row["native"]!=165 && (int)row["native"]!=166) || (int)row["points"]!=0 ||
                    (int)row["possible"]!=0 || (int)row["waypoint"]!=0)continue;
                var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();snapshot.flags[0]=(byte)row["flag"];
                using var f=new Fixture(LovePlusLoverDateScriptState.Restore(snapshot),replay:(byte)row["replay"]);
                Need(f.Runtime.Start(Object(Call((int)row["native"],row["arguments"].Values<uint>().ToArray())))==ScenarioRuntimeStatus.Completed &&
                    f.Runtime.ReturnValue==(uint)row["result"] && f.Date.CaptureSnapshot().flags[0]==(byte)row["after_flag"],
                    "Native165/166 full word normalization/signed byte/replay differs.");
            }
            using var missingArgument=new Fixture();
            var before=missingArgument.Fingerprint();
            Need(missingArgument.Runtime.Start(Object(Call(165)))==ScenarioRuntimeStatus.Faulted && before==missingArgument.Fingerprint(),
                "Native165 invented an unprovided zero stack word or changed state before rejection.");
        }

        private static void VerifyDestinationSamples(string root)
        {
            foreach(var native in new[]{177,178})
            foreach(var expected in new[]{0,1})
            {
                var row=Read(root,"lover_date_destination_match_native")["rows"].First(value => (int)value["native"]==native &&
                    (bool)value["present"] && (int)value["replay"]==0 && (int)value["result"]==expected && (uint)value["background"]>0 &&
                    (uint)value["extra_map"]>0 && (uint)value["extra_map"]<1000);
                var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.current_background=unchecked((int)(uint)row["background"]);snapshot.extra_map=unchecked((short)(uint)row["extra_map"]);
                using var f=new Fixture(LovePlusLoverDateScriptState.Restore(snapshot));var before=f.Fingerprint();
                Need(f.Runtime.Start(Object(Call(native,row["arguments"].Values<uint>().ToArray())))==ScenarioRuntimeStatus.Completed &&
                    f.Runtime.ReturnValue==(uint)row["result"] && before==f.Fingerprint(),"Actual stage destination equality/area differs from locked native sample.");
            }
        }

        private static void VerifyAbsent()
        {
            foreach(var id in Ids)
            foreach(var args in new[]{Array.Empty<uint>(),new uint[]{17,19,0}})
            {
                var state=new ScenarioGameState();var registry=LovePlusNativeCommands.CreateDefault(null);
                var vm=new ScenarioRuntime(state,registry) { RejectGenericPortableCommands=true };
                var before=JsonConvert.SerializeObject(state.CaptureSnapshot());var result=vm.Start(Object(Call((int)id,args)));
                var expected=id==140?1u:id==143?uint.MaxValue:id==169?5u:id==170||id==173?(uint)args.Length:0;
                Need((id==165&&args.Length==0 ? result==ScenarioRuntimeStatus.Faulted : result==ScenarioRuntimeStatus.Completed && vm.ReturnValue==expected) &&
                    before==JsonConvert.SerializeObject(state.CaptureSnapshot()),"No-Date command invented transient state/keys or wrong return: "+id);
            }
        }

        private static uint[] Arguments(uint id) => id switch {133=>new uint[]{8},138=>new uint[]{10,7},141=>new uint[]{0},
            165=>new uint[]{1},173=>new uint[]{1},175=>new uint[]{1,0},_=>Array.Empty<uint>()};
        private static void VerifyLifetime()
        {
            foreach(var id in Ids)
            for(var failure=0;failure<8;failure++)
            {
                using var f=new Fixture();f.Commands.TryGetHandler(id,out var retained);
                var vm=f.Runtime;
                switch(failure)
                {
                    case 0: vm=new ScenarioRuntime(f.State,f.Commands);vm.LoverDateStageContext=f.Stage;break;
                    case 1: f.Stage.Dispose();break;
                    case 2: f.Runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState();break;
                    case 3: f.Runtime.LoverDateStageContext=new LovePlusLoverDateStageContext(f.Date,
                        LovePlusLoverDateEntryContext.FromArchive(0,201,Clock,12,0));break;
                    case 4: typeof(LovePlusLoverDateStageContext).GetField("date",BindingFlags.Instance|BindingFlags.NonPublic)
                        .SetValue(f.Stage,new LovePlusLoverDateScriptState());break;
                    case 5: typeof(ScenarioRuntime).GetField("<GameState>k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic)
                        .SetValue(f.Runtime,new ScenarioGameState());break;
                    case 6: f.Stage.Process.Kvs.Dispose();break;
                    case 7: Need(f.Runtime.Start(Object())==ScenarioRuntimeStatus.Completed,"Empty actual stage didn't finish.");break;
                }
                var before=f.Fingerprint();
                if(failure==7)
                    Need(Throws(()=>retained(Context(vm,id,Arguments(id)))),"Completed VM accepted a retained Date command: "+id);
                else Need(vm.Start(Object(Call((int)id,Arguments(id))))==ScenarioRuntimeStatus.Faulted,
                    "Foreign/retired/mismatched Date owner executed command "+id+" failure="+failure);
                Need(before==f.Fingerprint(),"Rejected Date command mutated state or RNG: "+id+" failure="+failure);
            }
        }

        private static void VerifyAuxiliaryLifetime()
        {
            var auxiliaryIds = new uint[]
                { 135, 144, 149, 152, 157, 181, 868, 869, 992, 993, 994, 998, 999, 1005, 1006, 1007, 1076, 1120 };
            using (var fixture = new Fixture())
            {
                var foreign = new ScenarioRuntime(fixture.State, fixture.Commands)
                    { LoverDateStageContext = fixture.Stage };
                var before = fixture.Fingerprint();
                foreach (var id in auxiliaryIds)
                {
                    Need(fixture.Commands.TryGetHandler(id, out var handler), "Missing fixture command " + id);
                    RequireLifetimeRejection(handler, Context(foreign, id, Array.Empty<uint>()));
                }
                fixture.Stage.Dispose();
                foreach (var id in auxiliaryIds)
                {
                    fixture.Commands.TryGetHandler(id, out var handler);
                    RequireLifetimeRejection(handler, Context(fixture.Runtime, id, Array.Empty<uint>()));
                }
                Need(before == fixture.Fingerprint(), "Rejected handlers changed Date or save state.");
            }

            // A host can replace a registered handler after shared setup.
            // Both a finished root and a failed root must keep that handler
            // retired even if the same VM is asked to start a new root.
            foreach (var fault in new[] { false, true })
            {
                using var fixture = new Fixture();
                const uint id = 135;
                var executions = 0;
                fixture.Commands.Register(id, c =>
                {
                    executions++;
                    return ScenarioCommandResult.Completed(c.RequireLastArgument());
                }, NativeCommandImplementationStatus.Portable, replace: true);
                LovePlusLoverDateFlowCommands.Seal(fixture.Commands, fixture.Runtime, fixture.Stage, fixture.Date,
                    retireOnRootEnd: true);
                Need(fixture.Commands.GetImplementationStatus(id) == NativeCommandImplementationStatus.Portable,
                    "Rebinding changed the command registration status.");
                fixture.Commands.TryGetHandler(id, out var retained);
                var context = Context(fixture.Runtime, id, new uint[] { 42 });
                Need(retained(context).ReturnValue == 42 && executions == 1,
                    "The active wrapper did not pass through to the replacement handler.");
                if (fault) fixture.Runtime.ReportExternalFailure(new InvalidOperationException("Fixture fault"));
                else Need(fixture.Runtime.Start(Object()) == ScenarioRuntimeStatus.Completed, "Fixture did not complete.");
                RequireLifetimeRejection(retained, context);
                Need(fixture.Runtime.Start(Object(Call((int)id, 17))) == ScenarioRuntimeStatus.Faulted && executions == 1,
                    "Restarting a finished VM invoked a retired handler.");
            }
        }

        private static void RequireLifetimeRejection(NativeCommandHandler handler, NativeCommandContext context)
        {
            try { handler(context); }
            catch (InvalidOperationException error) when (error.Message == "Date flow command belongs to a retired or different stage.")
            {
                checks++;
                return;
            }
            throw new InvalidOperationException("The lifecycle guard did not reject command " + context.Operation.function_id);
        }

        private static void VerifyNextStage()
        {
            using var first=new Fixture();
            Need(first.Runtime.Start(Object(Call(138,10,7),Call(165,1),Call(173,1),Call(170),Call(133,11)))==ScenarioRuntimeStatus.Completed,
                "Initial Date stage failed.");
            first.Stage.Dispose();
            using var next=new Fixture(first.Date,first.Evaluation,shared:first);
            Need(ReferenceEquals(first.Date,next.Date) && ReferenceEquals(first.Stage.Process,next.Stage.Process),"Next VM replaced the actual Date/Process.");
            Need(next.Runtime.Start(Object(Call(138,5,3),Call(134)))==ScenarioRuntimeStatus.Completed && next.Runtime.ReturnValue==11 &&
                next.Evaluation.Points==10 && next.Evaluation.PossiblePoints==15 && next.Date.GetFlag(0)==1 &&
                next.Date.Waypoint==1 && next.Date.WaypointDirection==1,"Cross-stage scores/flags/waypoint were reset.");
            Need(first.Runtime.Start(Object(Call(133,39)))==ScenarioRuntimeStatus.Faulted && next.Date.Stage==11,"Old stage mutated the current shared date.");
        }

        private static void VerifyRetailTails(string root)
        {
            var p=Formal(root,"p900","419117298467a713a41dc1887377125822012d1af7d0be3557e71e372a63c24a",
                "82781d722b3ecee9c2aed770358dfc47bfac39df7ed021cb99a9100edc4702e8").RequireObject(1);
            using(var f=new Fixture())
            {
                Need(f.Runtime.Start(At(p,"L_02d4"))==ScenarioRuntimeStatus.Completed && f.Date.Stage==2,"Original p900 normal tail did not publish stage2.");formalCases++;
            }
            var t=Formal(root,"t900","449a4d041a7bce887855459cefef5a3edf1b841aa9628ef7af7c3d0b0a54cfb5",
                "451471c823150654f5e069d3a825736903f80a59baf787f0847d6259dc9130cc");
            foreach(var closing in new[]{false,true})
            {
                var original=t.RequireObject(22);var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();snapshot.flags[0]=(byte)(closing?1:0);
                var terminal=new PresentationLeaves(original);
                using var f=new Fixture(LovePlusLoverDateScriptState.Restore(snapshot),dispatch:terminal,scripts:terminal);
                TerminalNatives(f.Commands,original);
                LovePlusLoverDateFlowCommands.Seal(f.Commands,f.Runtime,f.Stage,f.Date);
                Need(f.Runtime.Start(At(original,"L_0abe"))==ScenarioRuntimeStatus.Completed && f.Date.Stage==(closing?18u:11u),
                    "Original t900 closing branch lost its stage11/18 decision: "+f.Runtime.Error);formalCases++;
            }
            {
                var original=t.RequireObject(104);var terminal=new PresentationLeaves(original);
                using var f=new Fixture(dispatch:terminal,scripts:terminal);TerminalNatives(f.Commands,original);
                LovePlusLoverDateFlowCommands.Seal(f.Commands,f.Runtime,f.Stage,f.Date);
                Need(f.Runtime.Start(At(original,"L_0160"))==ScenarioRuntimeStatus.Completed && f.Date.Stage==39 &&
                    f.Evaluation.Points==0 && f.Evaluation.PossiblePoints==1000,"Original t900 failure score/return tail differs: "+f.Runtime.Error);formalCases++;
            }
        }

        private static void TerminalNatives(NativeCommandRegistry commands,ScenarioObjectIr original)
        {
            foreach(var id in original.blocks.SelectMany(b=>b.operations).Where(o=>o.op=="call_native").Select(o=>(uint)o.function_id).Distinct())
                if(!Ids.Contains(id))commands.Register(id,c=>ScenarioCommandResult.Completed((uint)c.Arguments.Count),replace:true);
        }
        private sealed class PresentationLeaves : IScenarioDispatchHandler,IScenarioScriptResolver
        {
            private readonly Dictionary<ulong,int[]> allowed;
            public PresentationLeaves(ScenarioObjectIr original) => allowed=original.blocks.SelectMany(b=>b.operations)
                .Where(o=>o.op=="dispatch_token64").GroupBy(o=>((ulong)o.target_route_high<<32)|o.target_route_low)
                .ToDictionary(g=>g.Key,g=>g.Select(o=>o.entry_selector).Distinct().ToArray());
            public ScenarioCommandResult Execute(ScenarioRuntime runtime,ScenarioOperation operation) => ScenarioCommandResult.Completed();
            public bool TryResolve(uint high,uint low,out ScenarioObjectIr obj)
            {
                if(!allowed.TryGetValue(((ulong)high<<32)|low,out var selectors)){obj=null;return false;}
                obj=Object();obj.entry_points=selectors.Select(s=>new ScenarioEntryPoint{selector=s,target="main"}).ToArray();return true;
            }
        }
        private static ScenarioObjectIr At(ScenarioObjectIr original,string label) => new ScenarioObjectIr {
            index=original.index,route=original.route,local_storage_size=original.local_storage_size,
            auxiliary_descriptors=original.auxiliary_descriptors,local_descriptors=original.local_descriptors,
            entry_points=new[]{new ScenarioEntryPoint{selector=0,target=label}},blocks=original.blocks };
        private static ScenarioIrDocument Formal(string root,string script,string sbinHash,string irHash)
        {
            Need(Digest(File.ReadAllBytes(Path.Combine(root,"extracted/partition0/romfs/script/bin/script",script+".sbin2")))==sbinHash,"Original formal SBIN changed: "+script);
            var content=Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            if(string.IsNullOrWhiteSpace(content))
            {
                content=Path.Combine(root,"build/LovePlusContentFull/v1");
                if(!File.Exists(Path.Combine(content,"scenarios/script",script+".scenario.json.gz")))
                    content=Path.Combine(root,"build/LovePlusContent/v1");
            }
            var bytes=File.ReadAllBytes(Path.Combine(content,"scenarios/script",script+".scenario.json.gz"));
            Need(Digest(bytes)==irHash,"Original formal IR changed: "+script);
            using var memory=new MemoryStream(bytes);using var gzip=new GZipStream(memory,CompressionMode.Decompress);using var reader=new StreamReader(gzip);
            return ScenarioIrDocument.FromJson(reader.ReadToEnd());
        }
        private static NativeCommandContext Context(ScenarioRuntime vm,uint id,uint[] args) => (NativeCommandContext)
            typeof(NativeCommandContext).GetConstructors(BindingFlags.Instance|BindingFlags.NonPublic).Single()
                .Invoke(new object[]{vm,Call((int)id,args),args});
        private static ScenarioObjectIr Object(params ScenarioOperation[] operations)
        {
            var value=operations.Length==0 ? new ScenarioExpression{kind="constant",value=0} :
                new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
            return new ScenarioObjectIr {
                entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock {
                    label="main",operations=operations,state_out=new ScenarioBlockState {
                        accumulator=value,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                    terminator=new ScenarioTerminator{op="return",value=value} } } };
        }
        private static JObject Read(string root,string name) => JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data",name+".json")));
        private static string Digest(byte[] bytes){using var sha=SHA256.Create();return string.Concat(sha.ComputeHash(bytes).Select(b=>b.ToString("x2")));}
        private static bool Throws(Action action){try{action();return false;}catch(InvalidOperationException){return true;}}
        private static void Need(bool value,string message){checks++;if(!value)throw new InvalidOperationException(message);}
    }
}
