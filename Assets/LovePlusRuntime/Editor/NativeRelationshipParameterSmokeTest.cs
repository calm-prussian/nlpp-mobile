using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual VM versus locked original87 observations. Component
    /// owners and isolated formal operations do not establish natural routes.</summary>
    public static class NativeRelationshipParameterSmokeTest
    {
        private const string OriginalSha = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly uint[] LegacyIds = { 83,84,85,86,87,88,89,90,91,92,94,95,97,100,101,857 };
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/relationship_parameter_native.json")));
            Need((string)proof["schema"] == "loveplus-relationship-parameter-native-v1" &&
                (string)proof["code_sha256"] == OriginalSha, "Parameter oracle source identity changed.");
            var cases = 0;
            foreach (var group in new[] { "reads", "absent", "writes", "players", "signed", "growth", "cache" })
            foreach (JObject row in proof[group]) { CheckRow(row); cases++; }
            var modeQueries=CheckModeQueries((JArray)proof["raw_selectors"]);
            var formal = CheckFormalOperations((JArray)proof["formal_sites"]);
            var date = CheckDateRules();
            CheckAbilityHistory();
            CheckPersistenceAndRetirement();
            Debug.Log("LOVEPLUS_RELATIONSHIP_PARAMETER_OK checks=" + checks + " originalTypedCases=" + cases +
                " modeQueries="+modeQueries+" formalOperations=" + formal + " dateRules=" + date +
                " rawOwnerOnly=" + (proof["raw_selectors"].Count()-modeQueries) +
                " actual17 VM handlers, legal Relationship/Player inputs, separate Date singleton, replay/arity, saved state and retired owner; fullRoutes=0 pixels=0 device=0");
        }

        public static void RunTransactionsFromCommandLine()
        {
            checks=0;
            CheckNarrowTransactions();
            Debug.Log("LOVEPLUS_RELATIONSHIP_PARAMETER_TRANSACTIONS_OK checks="+checks+
                " actual VM writes/private roots, cancel, post-commit outcomes, dirty fields, conflicts, callbacks and transient Friend previous; no disk/device");
        }

        private sealed class Fixture
        {
            public readonly LovePlusProgressionState Progression = new LovePlusProgressionState();
            public readonly ScenarioGameState State = new ScenarioGameState();
            public readonly NativeCommandRegistry Commands;
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusRelationshipParameterCommands.Inputs Inputs;
            public LovePlusLoverModeState Lover;
            public LovePlusLoverDateScriptState Date;
            public bool Valid = true;

            public Fixture(int mode = 2, int girl = 0, byte replay = 0, bool process = true,
                bool relationship = true, bool player = true, int hidden = 0, bool date = false,
                int current = 41, int flags = 0)
            {
                var types = new[] { 3,3,2 };
                var feelings = new[] { 128,160,188 };
                for (uint i = 0; i < 3; i++)
                {
                    var friend = Progression.Relationship(i);
                    friend.SetCharacterType(types[i]); friend.AddFeeling(feelings[i] - friend.Feeling);
                    friend.SetFriendship(500);
                    SetAxes(friend.NativePersonality);
                }
                Progression.LoverMode.CompleteConfession(girl, Progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026,7,18,LovePlusOriginalCalendarDateSeed.Id));
                var saved = Progression.LoverMode.CaptureSnapshot();
                saved.shared.character_type = 3; saved.shared.native_personality.kind=3;
                saved.feeling = 128; saved.feeling_previous = 77;
                saved.friendship = 500; saved.friendship_previous = 77;
                saved.shared.axis_1c = 64; saved.shared.axis_28 = 64;
                SetAxes(saved.shared.native_personality);
                Lover = LovePlusLoverModeState.FromSnapshot(saved);
                if (mode == 3) Lover.SuspendForFriendReplay();
                else if (mode == 1)
                {
                    var factory = typeof(LovePlusLoverModeState).GetMethod("CreateEventGalleryProjection",
                        BindingFlags.NonPublic | BindingFlags.Static);
                    Lover = (LovePlusLoverModeState)factory.Invoke(null, new object[]
                        { girl, Progression.Relationship((uint)girl).NativePersonality, true });
                    Need(Lover.NativeMode == 1 && !Lover.HasNativeRecord, "Mode1 fixture fabricated a Lover record.");
                }
                foreach (var native in LegacyIds)
                    State.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native,0),99);
                for (uint axis = 0; axis < 4; axis++)
                {
                    var abilityValue=axis == 0 ? current : 41 + (int)axis;
                    State.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis),unchecked((uint)abilityValue));
                    State.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious(axis),128);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(State,(int)axis,0,(flags & 1) != 0);
                    LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(State,(int)axis,1,(flags & 2) != 0);
                }
                Date = new LovePlusLoverDateScriptState();
                for (uint index = 0; index < 9; index++) Date.StoreFeeling(index,10 + index);
                Commands = LovePlusNativeCommands.CreateDefault(null);
                Runtime = new ScenarioRuntime(State,Commands)
                {
                    LoverScriptProcess = process ? new LovePlusLoverScriptProcessState(replay) : null
                };
                Inputs = new LovePlusRelationshipParameterCommands.Inputs
                {
                    ProcessPresent=process, Replay=replay, ContextMode=hidden,
                    RelationshipPresent=relationship, Lover=Lover,
                    Friends=Progression.Relationship, PlayerPresent=player,
                    PlayerState=player ? State : null, PlayerAxes=player ? Progression.FriendMode.MailCallbacks : null,
                    DatePresent=date, DateScript=date ? Date : null,
                    Validate=() => { if (!Valid) throw new InvalidOperationException("Retired parameter fixture."); }
                };
                LovePlusRelationshipParameterCommands.Bind(Runtime,Inputs);
                Runtime.NativeCommandExecuted += (context,result) =>
                {
                    if (!LovePlusRelationshipParameterCommands.Ids.Contains(unchecked((uint)context.Operation.function_id))) return;
                    Need(result.Ticket == null && context.CompatibilityFallback == null,
                        "Parameter native suspended or entered a compatibility fallback.");
                };
            }

            public uint Call(int native, params uint[] args) => Execute(Runtime,LoverDateScriptSmokeTest.Call(native,args));
            public string Fingerprint() => JsonConvert.SerializeObject(new
                { state=State.CaptureSnapshot(), lover=Lover.CaptureSnapshot(),
                    progression=LovePlusSaveCodec.Capture(Progression,State,0,DateTimeOffset.UnixEpoch).progression,
                    date=Date.CaptureSnapshot() });
        }

        private static void SetAxes(LovePlusNativePersonalityState axes)
        {
            axes.first=64; axes.previous_first=17; axes.first_lower=0; axes.first_upper=255;
            axes.second=64; axes.previous_second=23; axes.second_lower=0; axes.second_upper=255;
        }

        private static Fixture Make(JObject row) => new Fixture((int)row["mode"],(int)row["girl"],
            (byte)row["replay"],(bool)row["process"],(bool)row["relationship"],(bool)row["player"],
            (int)row["hidden"],(bool)row["date"],(int)row["current"],(int)row["flags"]);

        private static void CheckRow(JObject row, ScenarioOperation operation = null)
        {
            var fixture=Make(row); var native=(int)row["native"];
            var result=operation == null ? fixture.Call(native,row["arguments"].Values<uint>().ToArray()) : Execute(fixture.Runtime,operation);
            Need(result == (uint)row["result"], "Original parameter result differs: " + row.ToString(Formatting.None));
            CompareState(fixture,(JObject)row["after"],native);
        }

        private static void CompareState(Fixture fixture,JObject expected,int native)
        {
            for (uint girl=0;girl<3;girl++)
            {
                var friend=fixture.Progression.Relationship(girl); var row=expected["records"][(int)girl];
                Need(friend.Feeling == (int)row[0] && friend.Friendship == (int)row[2], "Friend scalar owner differs at native"+native);
                CompareAxes(friend.NativePersonality,row,native);
            }
            //Mode1's unused raw Lover bytes are not a typed saved record.
            if (fixture.Lover.HasNativeRecord)
            {
                var lover=fixture.Lover.CaptureSnapshot(); var row=expected["records"][3];
                Need(lover.feeling == (int)row[0] && lover.feeling_previous == (int)row[1] &&
                    lover.friendship == (int)row[2] && lover.friendship_previous == (int)row[3],
                    "Lover scalar or previous value differs at native"+native);
                CompareAxes(lover.shared.native_personality,row,native);
            }
            var axes=fixture.Progression.FriendMode.MailCallbacks;
            Need(axes.Value10 == (int)expected["player_first"][0] && axes.Previous10 == (int)expected["player_first"][1] &&
                axes.Value1C == (int)expected["player_second"][0] && axes.Previous1C == (int)expected["player_second"][1],
                "Player axis/previous differs at native"+native);
            var abilities=new LovePlusPlayerAbilityState(fixture.State);
            for (uint axis=0;axis<4;axis++)
            {
                Need(unchecked((short)fixture.State.ReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis))) == (int)expected["ability"][(int)axis],
                    "Ability or selector fallback differs at native"+native);
                Need(abilities.TryReadPrevious((int)axis,out var previous) && previous==(int)expected["ability_previous"][(int)axis],
                    "Original ability previous/zero-delta/overflow differs at native"+native);
            }
            Need(fixture.Date.CaptureSnapshot().feeling_cache.SequenceEqual(expected["cache"].Values<uint>()),
                "Date nine-slot cache differs at native"+native);
            foreach (var id in LegacyIds)
                Need(fixture.State.ReadNativeValue(LovePlusNativeStateKeys.NativeCommandValue(id,0)) == 99,
                    "Parameter command wrote its old compatibility key: "+id);
        }

        private static void CompareAxes(LovePlusNativePersonalityState axes,JToken expected,int native) => Need(
            axes.first == (int)expected[4] && axes.previous_first == (int)expected[5] &&
            axes.second == (int)expected[6] && axes.previous_second == (int)expected[7],
            "Girl personality axis/previous differs at native"+native);

        private static int CheckModeQueries(JArray originalRows)
        {
            var count=0;
            foreach (JObject row in originalRows.Where(value=>(int)value["native"]==90))
            {
                //90 does not inspect the research matrix's raw Feeling/Type
                //bytes. Its actual return can be compared with legal typed
                //records, without importing those invalid records into saves.
                var fixture=new Fixture(mode:(int)row["mode"],girl:(int)row["girl"],replay:(byte)row["replay"],
                    process:(bool)row["process"],relationship:(bool)row["relationship"],hidden:(int)row["hidden"]);
                var before=fixture.Fingerprint();
                Need(fixture.Call(90,row["arguments"].Values<uint>().ToArray())==(uint)row["result"],
                    "Original90 mode/e4/owner gate differs with legal typed records.");
                Need(before==fixture.Fingerprint(),"Original90 query mutated an owner.");count++;
            }
            Need(count==216,"Original90 mode matrix is incomplete.");return count;
        }

        private static int CheckFormalOperations(JArray sites)
        {
            var sourceHashes=new Dictionary<string,string>();
            foreach (JObject row in sites)
            {
                var script=(string)row["script"];
                if (!sourceHashes.ContainsKey(script))
                {
                    var path=Path.Combine(Application.dataPath,"../extracted/partition0/romfs/script/bin/script/"+script+".sbin2");
                    using var sha=System.Security.Cryptography.SHA256.Create();
                    var digest=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
                    sourceHashes.Add(script,digest);
                }
                Need(sourceHashes[script] == (string)row["source_sha256"],"Formal SBIN sample has a different source identity.");
                var operation=row["operation"].ToObject<ScenarioOperation>();
                Need(operation.function_id == (int)row["native"] && operation.source_offsets.Length>0,
                    "Formal operation lost its original native/offset.");
                CheckRow(row,operation);
            }
            Need(sites.Select(row=>(int)row["native"]).Distinct().Count()==17,
                "Formal operation samples omit a command in this approved group.");
            return sites.Count;
        }

        private static int CheckDateRules()
        {
            var count=0;
            var original=JObject.Parse(File.ReadAllText("tools/data/lover_date_feeling_native.json"));
            foreach (JObject row in original["cases"])
            {
                var input=(JObject)row["input"];
                if ((string)input["entrypoint"] != "dispatcher89" || !DateInputSupported(input)) continue;
                var fixture=DateFixture(input);
                foreach (JObject step in row["steps"])
                {
                    var args=row["vm_push_arguments"].Values<uint>().ToArray();
                    Need(fixture.Call(89,args) == args.Length,"Date89 did not preserve original arity.");
                    CheckDateAfter(fixture,(JObject)step["after"],89); count++;
                }
            }
            var parameters=JObject.Parse(File.ReadAllText("tools/data/lover_date_feeling_parameter_native.json"));
            foreach (JObject row in parameters["rows"])
            {
                var input=(JObject)row["input"];
                if (!DateInputSupported(input)) continue;
                var fixture=DateFixture(input); var args=row["arguments"].Values<uint>().ToArray();
                Need(fixture.Call(87,args) == args.Length,"Date87 did not preserve original arity.");
                CheckDateAfter(fixture,(JObject)row["after"],87);count++;
            }
            return count;
        }

        private static bool DateInputSupported(JObject p) => (bool)p["date_present"] && (bool)p["context_present"] &&
            (bool)p["player_present"] && (bool)p["script_present"] && (int)p["mode"]==2 &&
            (int)p["active_girl"]>=0 && (int)p["active_girl"]<3 && (int)p["feeling"]>=0 && (int)p["feeling"]<=255 &&
            (int)p["previous"]>=0 && (int)p["previous"]<=255 && (int)p["lower"]==0 && (int)p["upper"]==255;

        private static Fixture DateFixture(JObject p)
        {
            var fixture=new Fixture(girl:(int)p["active_girl"],replay:(byte)p["replay"],date:true);
            var saved=fixture.Lover.CaptureSnapshot(); saved.shared.character_type=(int)p["character"];
            saved.shared.native_personality.kind=(int)p["character"];
            saved.feeling=(int)p["feeling"]; saved.feeling_previous=(int)p["previous"];
            fixture.Lover=LovePlusLoverModeState.FromSnapshot(saved); fixture.Inputs.Lover=fixture.Lover;
            var date=fixture.Date.CaptureSnapshot(); date.flags[22]=(byte)p["flag_435"];
            fixture.Date=LovePlusLoverDateScriptState.Restore(date);
            fixture.Date.SetSelectedSkills(p["skills"].Values<int>().ToArray());
            fixture.Inputs.DateScript=fixture.Date;
            var context=new LovePlusLoverDateRelationshipContext(fixture.Lover,fixture.Date,(int)p["date_type"],fixture.Progression.Relationship);
            fixture.Inputs.DateFeelingDelta=context.AddFeeling;
            return fixture;
        }

        private static void CheckDateAfter(Fixture fixture,JObject expected,int native)
        {
            var row=expected["records"]["lover"];
            Need(fixture.Lover.Feeling==(int)row["current"] && fixture.Lover.PreviousFeeling==(int)row["previous"] &&
                fixture.Date.CaptureSnapshot().flags[22]==(byte)expected["flag_435"],
                "Original Date protection/skill/type3 path differs at native"+native);
            for (uint girl=0;girl<3;girl++)
                Need(fixture.Progression.Relationship(girl).Feeling==new[]{128,160,188}[girl],
                    "Date singleton wrote another girl's Friend record.");
        }

        private static void CheckAbilityHistory()
        {
            //The original3e3530 constructor is128/128. A new game then
            //performs a real setter to0, retaining128 as its previous value.
            var constructorState=new ScenarioGameState();var constructor=new LovePlusPlayerAbilityState(constructorState);
            Need(!constructor.TryReadPrevious(0,out _),"An uninitialized ability fabricated previous history.");
            constructor.InitializeOriginalDefaults();
            for (var axis=0;axis<4;axis++)
                Need(constructor.Get(axis)==128 && constructor.TryReadPrevious(axis,out var constructorPrevious) && constructorPrevious==128,
                    "Original ability constructor did not create128/128.");
            var newState=new ScenarioGameState();var fresh=new LovePlusPlayerAbilityState(newState);fresh.InitializeNewGame();
            for (var axis=0;axis<4;axis++)
                Need(fresh.Get(axis)==0 && fresh.TryReadPrevious(axis,out var freshPrevious) && freshPrevious==128,
                    "New-game ability setter erased the original previous128.");

            var legacy=new ScenarioGameState();
            for (uint axis=0;axis<4;axis++)
            {
                legacy.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis),41+axis);
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(legacy,(int)axis,0,false);
                LovePlusOriginalAbilityEffectResolver.SetAbilityGrowthFlag(legacy,(int)axis,1,false);
            }
            var abilities=new LovePlusPlayerAbilityState(legacy);
            var commands=LovePlusNativeCommands.CreateDefault(null);var runtime=new ScenarioRuntime(legacy,commands)
                { LoverScriptProcess=new LovePlusLoverScriptProcessState() };
            LovePlusRelationshipParameterCommands.Bind(runtime,new LovePlusRelationshipParameterCommands.Inputs
                { RelationshipPresent=false,PlayerState=legacy });
            var before=JsonConvert.SerializeObject(legacy.CaptureSnapshot());
            Need(Execute(runtime,Call(96,0))==41 && !abilities.TryReadPrevious(0,out _),
                "Read query initialized an old save's missing previous field.");
            Need(before==JsonConvert.SerializeObject(legacy.CaptureSnapshot()),"Read query changed legacy ability data.");
            var progression=new LovePlusProgressionState();
            var reloaded=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression,legacy,0,DateTimeOffset.UnixEpoch))));
            Need(!new LovePlusPlayerAbilityState(reloaded.ScenarioState).TryReadPrevious(0,out _),
                "Saving/loading old abilities invented a previous value.");
            Need(Execute(runtime,Call(97,0,0))==2 && abilities.TryReadPrevious(0,out var afterZero) && afterZero==41 && abilities.Get(0)==41,
                "Original zero-delta ability writer did not establish previous=current.");
            Execute(runtime,Call(97,8,0));
            Need(abilities.TryReadPrevious(0,out var afterGrowth) && afterGrowth==41 && abilities.Get(0)==49,
                "Actual ability writer lost its previous scalar.");
            reloaded=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression,legacy,0,DateTimeOffset.UnixEpoch))));
            var saved=new LovePlusPlayerAbilityState(reloaded.ScenarioState);
            Need(saved.Get(0)==49 && saved.TryReadPrevious(0,out var persisted) && persisted==41,
                "Known original ability previous did not survive the real save codec.");
            //The getter narrows the stored original field as signed16.
            legacy.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious(0),uint.MaxValue);
            Need(abilities.TryReadPrevious(0,out var signed) && signed==-1,"Ability previous lost signed16 decoding.");
        }

        private static void CheckPersistenceAndRetirement()
        {
            var fixture=new Fixture();
            var active=JsonConvert.SerializeObject(fixture.Progression.PlayerActive.CaptureSnapshot());
            Need(fixture.Call(100,1)==1 && fixture.Call(101,1)==1,"Player selectors did not returnarity.");
            Need(fixture.Progression.FriendMode.MailCallbacks.Value10==10 && fixture.Progression.FriendMode.MailCallbacks.Value1C==10,
                "Player selectors changed an unrelated owner.");
            Need(JsonConvert.SerializeObject(fixture.Progression.PlayerActive.CaptureSnapshot())==active,
                "Native100 changed consumable Active.");
            fixture.Call(84,10,0); fixture.Call(89,5,0); fixture.Call(94,32,1);fixture.Call(97,8,2);
            var save=LovePlusSaveCodec.Capture(fixture.Progression,fixture.State,0,DateTimeOffset.UnixEpoch);
            save.progression.lover_mode=fixture.Lover.CaptureSnapshot();
            var restored=LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(save)));
            Need(restored.Progression.LoverMode.Friendship==fixture.Lover.Friendship &&
                restored.Progression.LoverMode.Feeling==fixture.Lover.Feeling &&
                restored.Progression.Relationship(1).NativePersonality.first==fixture.Progression.Relationship(1).NativePersonality.first &&
                restored.Progression.FriendMode.MailCallbacks.Value10==10 &&
                restored.ScenarioState.ReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(2))==fixture.State.ReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(2)),
                "Actual ability/relationship/axis state did not survive save serialization.");
            var before=fixture.Fingerprint();fixture.Valid=false;
            Reject(()=>fixture.Call(100,1),"Retired host accepted a parameter write.");
            Need(before==fixture.Fingerprint(),"Rejected retired write changed a work root.");
            fixture=new Fixture();before=fixture.Fingerprint();
            fixture.Runtime.LoverScriptProcess=new LovePlusLoverScriptProcessState();
            Reject(()=>fixture.Call(89,10,0),"Replaced Process borrowed previous parameter binding.");
            Need(before==fixture.Fingerprint(),"Replaced Process changed a work root.");
            fixture=new Fixture(); fixture.Inputs.PlayerState=new ScenarioGameState();
            Reject(()=>fixture.Call(97,8,0),"Unknown ability owner became a zero record.");
        }

        private static void CheckNarrowTransactions()
        {
            var source=TransactionSource(); var before=SourceFingerprint(source);
            var work=new LovePlusRelationshipParameterTransaction(source);
            var vm=TransactionVm(work);
            Execute(vm,Call(89,7,1)); Execute(vm,Call(94,11,1)); Execute(vm,Call(100,1));
            Need(work.Friends(1).Feeling==135 && work.PlayerAxes.Value10==10,
                "Actual parameter VM did not change its private transaction.");
            Need(before==SourceFingerprint(source),"Cancelled/unpublished parameter work reached live state.");
            //No ValidateCommit/Commit follows: abandoning this activity must
            //leave the actual source objects and transient previous untouched.

            source=TransactionSource(); work=new LovePlusRelationshipParameterTransaction(source);vm=TransactionVm(work);
            Execute(vm,Call(89,7,1)); Execute(vm,Call(94,11,1)); Execute(vm,Call(95,unchecked((uint)-17),1));
            Execute(vm,Call(100,1)); Execute(vm,Call(100,1)); Execute(vm,Call(101,2));
            var privateFirst=work.Friends(1).NativePersonality.first;
            var privateSecond=work.Friends(1).NativePersonality.second;
            work.ValidateCommit();
            //The real enclosing activity is allowed to publish its ordinary
            //Lover result between these two boundaries. Unchanged private
            //Lover fields must not restore a pre-result snapshot over it.
            source.LoverMode.ApplyDateFeelingDelta(9); source.LoverMode.SetCallingName(1);
            work.Commit();
            Need(source.Relationship(1).Feeling==135 && source.Relationship(1).PreviousFeeling==128 &&
                source.Relationship(1).NativePersonality.first==privateFirst &&
                source.Relationship(1).NativePersonality.second==privateSecond,
                "Dirty Friend feeling/previous/personality did not publish.");
            Need(source.LoverMode.Feeling==137 && source.LoverMode.CaptureSnapshot().shared.byte_50==1,
                "Parameter commit overwrote an unchanged Lover field or an enclosing name outcome.");
            Need(source.FriendMode.MailCallbacks.Value10==20 && source.FriendMode.MailCallbacks.Previous10==10 &&
                source.FriendMode.MailCallbacks.Value1C==7 && work.IsCommitted,
                "Dirty Player axes or their previous values did not publish.");
            var committed=SourceFingerprint(source);
            Reject(()=>work.Commit(),"Parameter work committed twice.");
            Reject(()=>Execute(vm,Call(89,5,1)),"Committed parameter VM accepted another mutation.");
            Need(committed==SourceFingerprint(source),"Rejected duplicate or stale command changed live data.");

            //Dirty Lover scalars and axes publish while separate shared bytes
            //changed by the enclosing activity survive the merge.
            source=TransactionSource();work=new LovePlusRelationshipParameterTransaction(source);vm=TransactionVm(work);
            Execute(vm,Call(84,25,0));Execute(vm,Call(89,5,0));Execute(vm,Call(94,11,0));Execute(vm,Call(95,9,0));
            var expectedLover=work.Lover.CaptureSnapshot();
            work.ValidateCommit();source.LoverMode.SetCallingName(2);work.Commit();
            var actualLover=source.LoverMode.CaptureSnapshot();
            Need(actualLover.feeling==expectedLover.feeling && actualLover.feeling_previous==expectedLover.feeling_previous &&
                actualLover.friendship==expectedLover.friendship && actualLover.friendship_previous==expectedLover.friendship_previous &&
                actualLover.shared.native_personality.first==expectedLover.shared.native_personality.first &&
                actualLover.shared.native_personality.second==expectedLover.shared.native_personality.second &&
                actualLover.shared.byte_50==2,"Dirty Lover parameters overwrote unrelated shared data or failed publication.");

            foreach (var conflict in new[] { "friend-feeling", "friend-axis", "lover", "player-axis" })
            {
                source=TransactionSource();work=new LovePlusRelationshipParameterTransaction(source);vm=TransactionVm(work);
                Execute(vm,Call(89,7,1));Execute(vm,Call(100,1));
                if (conflict=="friend-feeling") source.Relationship(2).AddFeeling(1);
                else if (conflict=="friend-axis") source.Relationship(2).NativePersonality.AddFirst(1);
                else if (conflict=="lover") source.LoverMode.ApplyDateFeelingDelta(1);
                else source.FriendMode.MailCallbacks.Add10(1);
                var changed=SourceFingerprint(source);
                Reject(()=>work.ValidateCommit(),"Concurrent "+conflict+" change was accepted.");
                Reject(()=>work.Commit(),"Failed validation allowed publication.");
                Need(!work.IsCommitted && changed==SourceFingerprint(source),
                    "Rejected concurrent publication changed a live field: "+conflict);
            }

            //Some narrow activities already own and publish callback fields.
            //The supplemental parameter transaction must merge that same
            //private owner once, rather than add the script's delta again.
            source=TransactionSource();var callbacks=new LovePlusFriendMailCallbackState();
            work=new LovePlusRelationshipParameterTransaction(source,workingPlayerAxes:callbacks);vm=TransactionVm(work);
            Execute(vm,Call(100,1));Execute(vm,Call(100,1));Execute(vm,Call(101,2));
            work.ValidateCommit();
            typeof(LovePlusFriendMailCallbackState).GetMethod("Restore",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(source.FriendMode.MailCallbacks,new object[]
                    { callbacks.Value10,callbacks.Value1C,callbacks.Previous10,callbacks.Previous1C });
            work.Commit();
            Need(source.FriendMode.MailCallbacks.Value10==20 && source.FriendMode.MailCallbacks.Previous10==10 &&
                source.FriendMode.MailCallbacks.Value1C==7,"Existing callback publication was applied twice.");

            //Original Friend +4a is a RAM scalar. Keep it in work copies and
            //RAM publication; JSON deliberately does not invent persisted data.
            source=TransactionSource();source.Relationship(1).AddFeeling(7);
            work=new LovePlusRelationshipParameterTransaction(source);vm=TransactionVm(work);
            Need(work.Friends(1).PreviousFeeling==128,"Transaction copy lost the observed Friend previous value.");
            Execute(vm,Call(89,5,1));work.ValidateCommit();work.Commit();
            Need(source.Relationship(1).Feeling==140 && source.Relationship(1).PreviousFeeling==135,
                "RAM publication lost current/previous Friend values.");
            var save=LovePlusSaveCodec.Capture(source,new ScenarioGameState(),0,DateTimeOffset.UnixEpoch);
            var json=LovePlusSaveCodec.Serialize(save);var document=JObject.Parse(json);
            Need(document["progression"]["relationships"][1]["feeling_previous"]==null,
                "Transient Friend previous was added to the persisted JSON schema.");
            var reloaded=LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Need(reloaded.Progression.Relationship(1).Feeling==140 &&
                !reloaded.Progression.Relationship(1).PreviousFeeling.HasValue,
                "Disk restoration fabricated an original Friend previous observation.");
        }

        private static LovePlusProgressionState TransactionSource()
        {
            var source=new LovePlusProgressionState();
            source.LoverMode.CompleteConfession(0,source.Relationship(0),
                new LovePlusOriginalCalendarDate(2026,7,18,LovePlusOriginalCalendarDateSeed.Id));
            return source;
        }

        private static ScenarioRuntime TransactionVm(LovePlusRelationshipParameterTransaction transaction)
        {
            var state=new ScenarioGameState();
            for (uint axis=0;axis<4;axis++) state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis),40+axis);
            var commands=LovePlusNativeCommands.CreateDefault(null);
            var vm=new ScenarioRuntime(state,commands) { LoverScriptProcess=new LovePlusLoverScriptProcessState() };
            LovePlusRelationshipParameterCommands.Bind(vm,transaction.CreateInputs(state,0,0));
            return vm;
        }

        private static string SourceFingerprint(LovePlusProgressionState source) => JsonConvert.SerializeObject(new
        {
            state=LovePlusSaveCodec.Capture(source,new ScenarioGameState(),0,DateTimeOffset.UnixEpoch).progression,
            friendPrevious=Enumerable.Range(0,3).Select(girl=>source.Relationship((uint)girl).PreviousFeeling).ToArray()
        });

        private static void Reject(Action action,string message)
        {
            try { action(); }
            catch (InvalidOperationException) { checks++; return; }
            catch (NotSupportedException) { checks++; return; }
            throw new InvalidOperationException(message);
        }
        private static void Need(bool condition,string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
