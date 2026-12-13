using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real retail STAT qualification over actual new-save/accepted
    /// relationship component owners. No predicate/result IDs are substituted.
    /// This proves the query closure, not a complete Friend-mode playthrough.</summary>
    public static class LplusKeywordQualificationSmokeTest
    {
        public static void RunFromCommandLine()=>Debug.Log(RunChecks());
        public static string RunChecks()
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json"));
            var bytes=File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes");
            using(var sha=SHA256.Create())
                if(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()!="9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996")
                    throw new InvalidOperationException("Qualification uses an unverified retail STAT.");
            var database=LovePlusFriendConditionDatabase.Parse(bytes);
            var directory=Path.GetFullPath("build/lplus-command-completion-20261116/natural-qualification");
            Directory.CreateDirectory(directory);
            var rows=new JArray();var failures=new SortedSet<string>();var selectors=new SortedSet<short>();var queries=0;var checks=0;
            for(var girl=0;girl<3;girl++)
            foreach(var hour in new[]{7,12,23})
            {
                var clock=new DateTime(2026,11,16,hour,5,0);var accepted=clock.Date.AddHours(6);
                var folder=Path.Combine(directory,"save-"+girl+"-"+hour+"-"+Guid.NewGuid().ToString("N"));
                var persistent=new LovePlusPersistentSession(new LovePlusJsonSaveStore(folder),localNowProvider:()=>accepted);
                var state=persistent.ScenarioState;var progression=persistent.Progression;
                //The actual accepted-coda writers and native Lover constructor
                //establish prior fixture history. No eligibility predicate is set.
                typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(progression,new object[]{(uint)girl,accepted});
                LovePlusLoverCookingInitialization.ApplyAcceptedCoda(state,state,(uint)girl);
                progression.FriendMode.Complete(girl);
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),progression.Calendar.OriginalDate);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(state,girl);
                var lover=progression.LoverMode;var profile=persistent.StoryMode.Profile;
                var day=LovePlusLoverDayState.CreateFreshClock(clock);
                var shared=state.LplusShared;
                shared.ObserveBits(0x30,0x100000,0x100000); //Explicit excluded-recognition input.
                shared.Enter(clock);
                var readingMonth=LovePlusLplusReadingMonthContext.NativeConstructor();
                var process=new LovePlusLoverScriptProcessState(0,contextClockMode:0,launchResourceSelector:2);
                var calendar=new LovePlusLoverCalendar(profile,progression.ProfileConfessionDate,girl);
                if(!LovePlusLoverWeatherResolver.TryResolve(clock,calendar.ForcedSunny(clock),out var entryWeather,out _))
                    throw new InvalidOperationException("Original Home entry weather cannot be produced.");
                var features=new LovePlusLplusFeatureConditions(new LovePlusLplusFeatureConditions.Inputs
                {
                    State=state,Lover=lover,Progression=progression,Calendar=calendar,Clock=()=>clock,Weather=()=>entryWeather.Weather,
                    RawBackground=()=>11105,CookingDebugOverride=false,
                    StatisticsPresent=true,RelationshipPresent=true,ItemMasterPresent=true,Category6Present=true,Inventory=lover.Inventory,
                    SelectedDateMap=()=>-1,DateType=()=>5,FreeTimeTask=()=>process.CurrentFreeTimeTask
                });
                var conditionInputs=new LovePlusLplusKeywordConditionContext.Inputs
                    {
                        KeywordMode=()=>0,InteractionStartedMilliseconds=()=>0,ResponseCount=()=>0,
                        LastTimedRequestMilliseconds=()=>0,BatteryLevel=()=>1f,ApplicationFlagB0=0,
                        ReadingMonth=readingMonth,HardwareClock=()=>clock,
                        AdditionalCondition=p=>features.TryEvaluate(p,out var result) ? (bool?)result : null
                    };
                var conditions=new LovePlusLplusKeywordConditionContext(state,progression,profile,day,clock,255,shared,conditionInputs);
                var roots=0;
                for(ushort group=0;group<1000;group++)
                {
                    var name="condition_057"+new[]{"tkn","kby","ang"}[girl]+"_love_plus_talk_"+group.ToString("D3");
                    if(!database.ContainsQuery(name))continue;roots++;queries++;
                    var row=new JObject { ["girl"]=girl,["clock"]=clock.ToString("O"),["group"]=group };
                    try
                    {
                        var actual=conditions.QueryGroup(database,group);
                        var traced=database.Evaluate(name,p=>{selectors.Add(p.Selector);return conditions.Evaluate(p);},LovePlusFriendConditionDatabase.OriginalResultCount)
                            .Select(result=>unchecked((ushort)(result.Token>>24))).ToArray();
                        if(!actual.SequenceEqual(traced))throw new InvalidOperationException("Public query differs from traced real STAT evaluator.");
                        row["ids"]=new JArray(actual.Select(value=>(int)value));checks++;
                    }
                    catch(Exception error) when(error is NotSupportedException || error is InvalidOperationException)
                    { row["error"]=error.Message;failures.Add("girl="+girl+" group="+group+" "+error.Message); }
                    rows.Add(row);
                }
                if(roots!=30)throw new InvalidOperationException("Expected original30 per-girl type0 roots.");
                //No injected result: the actual keyword candidate registration
                //chooses which of the real groups to query for both host modes.
                foreach(var mode in new byte[]{0,2})
                {
                    try
                    {
                        using var keyword=new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(girl),new LovePlusLplusKeywordSession.Inputs
                        {ReadMode=()=>mode,ReadChannel=()=>0,ReadSharedFlags=()=>shared.Flags,Clock=()=>clock,
                         NextRandom=bound=>(int)state.NextRandom((uint)bound),Query=(group,captured)=>conditions.QueryGroup(database,group)});
                        keyword.Prepare();checks++;
                    }
                    catch(Exception error) when(error is NotSupportedException || error is InvalidOperationException)
                    {failures.Add("girl="+girl+" prepareMode="+mode+" "+error.Message);}
                }
                //An earlier application preserved only selected L+ fields.
                //Before any explicit version upgrade, its missing history must
                //fail the real STAT query rather than become a false result.
                var legacy=LovePlusLplusSharedState.MigrateKnownLegacy(new Dictionary<uint,uint>
                    {{0xe06c0000,1},{0xe06c0003,0}});
                var legacyBefore=JsonConvert.SerializeObject(legacy.CaptureSnapshot());var refused=false;
                var legacyContext=new LovePlusLplusKeywordConditionContext(state,progression,profile,day,clock,255,legacy,conditionInputs);
                try {legacyContext.QueryGroup(database,900);}
                catch(NotSupportedException error) when(error.Message.Contains("no original observation")) {refused=true;}
                if(!refused || !legacy.HasUnknownFields || JsonConvert.SerializeObject(legacy.CaptureSnapshot())!=legacyBefore)
                    throw new InvalidOperationException("Legacy missing L+ history was fabricated or mutated by qualification.");
                checks++;
                //Explicit unsupported-device capability, distinct from an
                //unknown battery value on a supported device. No fake100%.
                conditionInputs.LowBatteryReminderAvailable=()=>false;
                conditionInputs.BatteryLevel=()=>throw new InvalidOperationException("Unsupported battery reader must not run.");
                var beforeCapability=JsonConvert.SerializeObject(shared.CaptureSnapshot());
                var batteryPredicate=(LovePlusFriendConditionPredicate)Activator.CreateInstance(typeof(LovePlusFriendConditionPredicate),
                    BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{(ushort)0,(short)11,(short)0,1u,0u},null);
                if(conditions.Evaluate(batteryPredicate) ||
                    JsonConvert.SerializeObject(shared.CaptureSnapshot())!=beforeCapability)
                    throw new InvalidOperationException("Unsupported-device reminder invented battery data or changed a saved setting.");
                checks++;
            }
            File.WriteAllText(Path.Combine(directory,"queries.json"),JsonConvert.SerializeObject(new
                {queries,checks,selectors=selectors.ToArray(),failures=failures.ToArray(),rows},Formatting.Indented));
            if(failures.Count!=0)throw new InvalidOperationException("Real L+ qualification closure incomplete: "+string.Join("; ",failures));
            return "LOVEPLUS_LPLUS_KEYWORD_QUALIFICATION_OK queries="+queries+" checks="+checks+" selectors="+selectors.Count+
                " actual-new-save/accepted-relationship/retail-STAT/FeatureConditions/ReadingMonth-ctor/no-Date/no-FreeTime; no injected eligibility";
        }
    }
}
