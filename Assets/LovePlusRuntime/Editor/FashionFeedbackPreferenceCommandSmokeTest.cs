using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class FashionFeedbackPreferenceCommandSmokeTest
    {
        private static int checks, frames;
        public static string RunChecks()
        {
            checks = frames = 0;
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json"));
            var proof = JObject.Parse(File.ReadAllText("tools/data/fashion-feedback-preferences-native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Native identity.");
            foreach (var row in proof["queries"].Concat(proof["zero_sequence"])) QueryFrame(row);
            foreach (var row in proof["writers"]) WriterFrame(row);
            foreach (var row in proof["boundaries"]) BoundaryFrame(row);
            LazyAcquisitionAndGuards(); LegacyRules();
            return "LOVEPLUS_FASHION_FEEDBACK_PREFERENCES_PASS checks=" + checks + " originalFrames=" + frames +
                " full-opcode/zero186/signed-fields/word-answer/replay/context27/mode2/lazy/retirement/legacy-rules; no-UI-or-device-claim";
        }

        private static ScenarioRuntime Vm()
        {
            var commands = new NativeCommandRegistry();
            foreach (var id in new uint[] {186,188,190,192,194}) commands.Register(id, LovePlusFashionFeedbackPreferenceCommands.Execute);
            return new ScenarioRuntime(new ScenarioGameState(), commands);
        }
        private static void QueryFrame(JToken row)
        {
            var vm = Vm(); var reads = 0; uint? requested = null;
            var effect = row["effective"];
            LovePlusFashionFeedbackPreferenceCommands.Bind(vm, new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {
                ProcessPresent = true,
                ReadEffectiveAppearance = girl =>
                {
                    reads++; requested = girl;
                    Need(effect.Type != JTokenType.Null, "Original query did not request a descriptor.");
                    var descriptor = new LovePlusCoordinateAppearance {Hair = (int)effect["hair"]};
                    descriptor.Cloth[0] = (int)effect["body"]; return descriptor;
                },
                ReadFashion = _ => throw new Exception("Query incorrectly borrowed a proposal or captured check.")
            });
            Need(Query(vm, (int)row["native"], row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Original effective query differs: " + row);
            var args = row["arguments"].Values<uint>().ToArray();
            var expectRead = !((int)row["native"] == 188 && args.Length == 0) && (args.Length == 0 || args.Last() < 3);
            Need(reads == (expectRead ? 1 : 0) && (!expectRead || requested == (uint)row["requested_girl"]), "186 zero/tail parameter/effective descriptor routing.");
            frames++;
        }

        private static void WriterFrame(JToken row)
        {
            var vm = Vm(); var before = row["before"]; var native = (int)row["native"];
            var owner = Owner(before); var relation = Relation(before);
            var acquired = 0; var synchronized = 0; var setterCalls = 0; var personalityReads = 0;
            var actualRelation = (bool)row["relation"] && ((int)row["mode"] == 2 || (int)row["mode"] == 3);
            var temporary = (bool)row["temporary"] ? new LovePlusCoordinateAppearance {Hair = (int)row["temp_hair"],Color = new uint[] {123,124,125}} : null;
            if (temporary != null) temporary.Cloth[0] = (int)row["body"];
            var fashion = new LovePlusFashionFeedbackPreferenceCommands.FashionRecord
            {
                Context = (byte)row["context"], Current = new LovePlusCoordinateAppearance {Hair = 20}, Temporary = temporary,
                Relationship = actualRelation ? relation : null,
                AcquireAppearance = () => {acquired++;return (int)row["mode"] == 2 && (bool)row["relation"] ? owner : null;},
                ReadPersonality = () => {personalityReads++;return 0;},
                PreferredStyleSatisfied = (int)before["satisfied"] != 0,
                SetPreferredStyleSatisfied = _ => setterCalls++, Synchronize = () => synchronized++
            };
            LovePlusFashionFeedbackPreferenceCommands.Bind(vm, new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {
                ProcessPresent = true, Replay = (byte)row["replay"], ReadFashion = girl => {Need(girl == 0,"Writer girl changed.");return fashion;},
                ReadEffectiveAppearance = _ => throw new Exception("Writer borrowed visible instead of proposed/base Fashion.")
            });
            var snapshot = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            var args = row["arguments"].Values<uint>().ToArray();
            Need(Query(vm, native, args) == (uint)row["result"], "Original writer argc differs: " + row);
            var after = Snapshot(owner, relation, fashion.PreferredStyleSatisfied);
            Need(JToken.DeepEquals(after, row["after"]), "Original preference mutation differs native=" + native + " args=" + row["arguments"] +
                " mode=" + row["mode"] + " replay=" + row["replay"] + " actual=" + after.ToString(Formatting.None) + " expected=" + row["after"].ToString(Formatting.None));
            Need(snapshot == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "A preference wrote KVS or consumed a different RNG.");
            var active = args.Length >= 2 && (int)row["replay"] == 0;
            var shouldAcquire = active && (native == 192 || native == 190 && actualRelation && temporary != null || native == 194 && temporary != null);
            var shouldSync = shouldAcquire && (int)row["mode"] == 2 && (bool)row["relation"];
            Need(acquired == (shouldAcquire ? 1 : 0) && synchronized == (shouldSync ? 1 : 0), "Native lazy acquisition/temporary gate order differs.");
            var answer = args.Length < 2 ? 0u : args[args.Length - 2];
            Need(setterCalls == (native == 190 && shouldSync && answer >= 1 && answer <= 3 ? 1 : 0), "Invalid190 answer changed Fashion+87.");
            Need(personalityReads == (setterCalls == 1 && relation.flags_84[5] == 0 ? 1 : 0), "Locked190 unnecessarily read personality.");
            frames++;
        }

        private static void BoundaryFrame(JToken row)
        {
            var vm = Vm();
            LovePlusFashionFeedbackPreferenceCommands.Bind(vm, new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {ProcessPresent = (bool)row["process"], Replay = 0, ReadFashion = _ => null, ReadEffectiveAppearance = _ => null});
            if ((bool)row["unsafe"]) Fault(vm, (int)row["native"], row["arguments"].Values<uint>().ToArray());
            else Need(Query(vm, (int)row["native"], row["arguments"].Values<uint>().ToArray()) == (uint)row["result"], "Native manager/Process absence differs.");
            frames++;
        }

        private static void LazyAcquisitionAndGuards()
        {
            var vm = Vm(); var acquired = 0; var synced = 0;
            var owner = LovePlusLoverAppearanceState.CreateNew();
            var fashion = new LovePlusFashionFeedbackPreferenceCommands.FashionRecord {Context = 3,
                AcquireAppearance = () => {acquired++;owner.hair_210 = 0;return owner;}, Synchronize = () => synced++};
            var input = new LovePlusFashionFeedbackPreferenceCommands.Inputs {ProcessPresent = true,Replay = 0,ReadFashion = _ => fashion};
            LovePlusFashionFeedbackPreferenceCommands.Bind(vm,input);
            Need(Query(vm,192,1,0)==2 && acquired==1 && synced==1 && owner.hair_210==0, "192 missing temporary discarded actual lazy acquisition.");
            Need(Query(vm,194,1,0)==2 && acquired==1 && synced==1, "194 acquired Appearance before its temporary gate.");
            Need(Query(vm,190,1,0)==2 && acquired==1, "190 borrowed a missing Relationship.");
            fashion.Context=27; fashion.Current=new LovePlusCoordinateAppearance {Hair=0x10014};
            Query(vm,192,1,0);
            Need(owner.hair_preferences_215[1]==5 && owner.hair_212==1, "Context27 did not use signed16 base hair without a temporary.");
            LovePlusFashionFeedbackPreferenceCommands.Retire(vm);Fault(vm,186,0);
            var replaced=Vm();replaced.LoverScriptProcess=new LovePlusLoverScriptProcessState();
            LovePlusFashionFeedbackPreferenceCommands.Bind(replaced,new LovePlusFashionFeedbackPreferenceCommands.Inputs {ProcessPresent=true,ReadEffectiveAppearance=_=>new LovePlusCoordinateAppearance {Hair=20}});
            replaced.LoverScriptProcess=new LovePlusLoverScriptProcessState();Fault(replaced,186,0);
            var shortArgs=Vm();LovePlusFashionFeedbackPreferenceCommands.Bind(shortArgs,new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {Validate=()=>throw new Exception("Wrong arity read a Process.")});
            Need(Query(shortArgs,190)==0 && Query(shortArgs,192,9)==1 && Query(shortArgs,188)==0,"Original arity-before-owner contract.");
            var unknown=Vm();LovePlusFashionFeedbackPreferenceCommands.Bind(unknown,new LovePlusFashionFeedbackPreferenceCommands.Inputs());Fault(unknown,186,0);
            var replay=Vm();LovePlusFashionFeedbackPreferenceCommands.Bind(replay,new LovePlusFashionFeedbackPreferenceCommands.Inputs {ProcessPresent=true,Replay=2,
                ReadFashion=_=>throw new Exception("Nonzero replay touched a writer owner.")});Need(Query(replay,194,1,0)==2,"Replay2 was treated like replay0.");
        }

        private static void LegacyRules()
        {
            var original=JObject.Parse(File.ReadAllText("tools/data/lover_date_preferences_native.json"));
            foreach(var row in original["styles"])
            {
                var owner=LovePlusLoverAppearanceState.CreateNew();var rel=LovePlusLoverFashionRelationship.CreateNew();
                owner.style_263=(sbyte)row["style"];owner.style_score_265=(byte)row["scores"][0];owner.style_score_266=(byte)row["scores"][1];owner.style_score_267=(byte)row["scores"][2];
                for(var i=0;i<3;i++)rel.flags_84[i+4]=(sbyte)row["flags"][i];
                var satisfied=LovePlusLoverDatePreferences.ApplyClothing((uint)row["girl"],(int)row["personality"],owner,rel,(int)row["body"],(int)row["satisfied"]!=0,(uint)row["answer"]);
                Need(owner.style_263==(int)row["after_style"] && new[]{owner.style_score_265.Value,owner.style_score_266.Value,owner.style_score_267.Value}.SequenceEqual(row["after_scores"].Values<byte>()) &&
                    rel.flags_84.Skip(4).Take(3).SequenceEqual(row["after_flags"].Values<sbyte>()) && satisfied==((int)row["after_satisfied"]!=0),"Preserved original clothing pure rules.");frames++;
            }
            foreach(var row in original["hair"])
            {
                var owner=LovePlusLoverAppearanceState.CreateNew();owner.hair_212=7;
                for(var i=0;i<72;i++)owner.hair_preferences_215[i]=new sbyte[]{-5,-1,0,1,5}[i%5];
                LovePlusLoverDatePreferences.ApplyHair((uint)row["girl"],owner,(int)row["selector"],(int)row["accepted"]!=0);
                Need(owner.hair_212==(int)row["style"] && owner.hair_214==unchecked((byte)(int)row["hair214"]) && owner.hair_preferences_215.SequenceEqual(row["matrix"].Values<sbyte>()),"Preserved original hair matrix/alias/sentinel rules.");frames++;
            }
        }

        private static LovePlusLoverAppearanceState Owner(JToken before)
        {
            var o=LovePlusLoverAppearanceState.CreateNew();o.hair_preferences_215=before["matrix"].Values<sbyte>().ToArray();o.hair_212=(sbyte)before["hair212"];o.hair_214=(byte)before["hair214"];
            o.style_263=(sbyte)before["style"];o.style_score_265=(byte)before["scores"][0];o.style_score_266=(byte)before["scores"][1];o.style_score_267=(byte)before["scores"][2];
            o.clothing_25d=(byte)before["colors"][0];o.clothing_25e=(byte)before["colors"][1];o.clothing_25f=(byte)before["colors"][2];o.clothing_260=(byte)before["colors"][3];o.clothing_261=(byte)before["colors"][4];o.clothing_262=(byte)before["colors"][5];
            o.clothing_kind_2b6=(byte)before["kinds"][0];o.clothing_kind_2b7=(byte)before["kinds"][1];o.elapsed_31c=(sbyte)before["elapsed"];return o;
        }
        private static LovePlusLoverFashionRelationship Relation(JToken before)
        {var r=LovePlusLoverFashionRelationship.CreateNew();for(var i=0;i<3;i++)r.flags_84[i+4]=(sbyte)before["flags"][i];return r;}
        private static JToken Snapshot(LovePlusLoverAppearanceState o,LovePlusLoverFashionRelationship r,bool satisfied)=>JToken.FromObject(new
        {matrix=o.hair_preferences_215,hair212=(int)o.hair_212,hair214=(int)o.hair_214.Value,style=(int)o.style_263.Value,scores=new int[]{o.style_score_265.Value,o.style_score_266.Value,o.style_score_267.Value},flags=r.flags_84.Skip(4).Take(3).ToArray(),satisfied=satisfied?1:0,
         colors=new int[]{o.clothing_25d.Value,o.clothing_25e.Value,o.clothing_25f.Value,o.clothing_260.Value,o.clothing_261.Value,o.clothing_262.Value},kinds=new int[]{o.clothing_kind_2b6.Value,o.clothing_kind_2b7.Value},elapsed=(int)o.elapsed_31c});
        private static uint Query(ScenarioRuntime vm,int native,params uint[] args)
        {Need(vm.Start(Program(native,args))==ScenarioRuntimeStatus.Completed,"Actual preference VM failed: "+native+" "+vm.Error);return vm.ReturnValue;}
        private static void Fault(ScenarioRuntime vm,int native,params uint[] args)
        {Need(vm.Start(Program(native,args))==ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException or InvalidOperationException,"Missing/retired preference owner was accepted: "+native+" "+vm.Error);}
        private static ScenarioObjectIr Program(int native,uint[] args)
        {
            var result=new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=10};
            return new ScenarioObjectIr {entry_points=new[]{new ScenarioEntryPoint {selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock {label="main",
                operations=new[]{new ScenarioOperation {op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{10},arguments=args.Select((v,i)=>new ScenarioArgument {push_index=i,value=new ScenarioExpression {kind="constant",value=new JValue(v)}}).ToArray()}},
                state_out=new ScenarioBlockState {accumulator=result,condition_flag=new ScenarioExpression {kind="constant",value=0}},terminator=new ScenarioTerminator {op="return",value=result}}}};
        }
        private static void Need(bool value,string reason){checks++;if(!value)throw new InvalidOperationException(reason);}
    }
}
