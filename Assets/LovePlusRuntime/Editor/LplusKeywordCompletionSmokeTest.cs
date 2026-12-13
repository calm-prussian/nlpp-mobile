using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LplusKeywordCompletionSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_keyword_selection_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original identity");
            ChineseCaptionTables();
            foreach (var row in proof["rows"])
            {
                if ((string)row["operation"] == "automatic-alarm-exclusion")
                { Need((int)row["current"] == -1, "Actual girl excludes the alarm-token override"); continue; }
                var draws = new Queue<JToken>(row["result"]["rng"]);
                var queries = new List<ushort>();
                using var session = new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl((int)row["girl"]), new LovePlusLplusKeywordSession.Inputs
                {
                    ReadMode = () => (byte)row["mode"], ReadChannel = () => 0,
                    ReadSharedFlags = () => 0x100000, Clock = () => new DateTime(2026,11,16,12,34,56),
                    NextRandom = bound =>
                    {
                        Need(draws.Count > 0, "Unexpected keyword RNG call"); var next = draws.Dequeue();
                        Need(bound == (int)next[0], "Original keyword RNG bound "+row["operation"]+" girl"+row["girl"]);
                        return (int)next[1];
                    },
                    Query = (group, clock) =>
                    {
                        queries.Add(group);
                        return row["query"][group.ToString()]?.ToObject<ushort[]>() ?? Array.Empty<ushort>();
                    }
                });
                var heat = (byte[])Field(session,"heat");
                for (var i = 0; i < heat.Length; i++) heat[i] = (byte)row["heat"];
                switch ((string)row["operation"])
                {
                    case "prepare": session.Prepare(); break;
                    case "prepare-default": session.Prepare(); session.ChooseDefault(); break;
                    case "successors":
                        Need(session.RequestKind((uint)row["kind"]), "Original menu request kind");
                        Need(session.CurrentId == (short)row["keyword"], "Request selects actual keyword ID");
                        if (row["keywordMode"] != null) session.SetKeywordMode((byte)row["keywordMode"]);
                        session.BuildSuccessors(); break;
                    case "category":
                    case "category-timeout":
                        Property(session, "PreviousId", (short)row["keyword"]);
                        Property(session, "ResponseCode", (short)row["response"]);
                        session.BuildCategorySuccessors();
                        if ((string)row["operation"] == "category-timeout")
                            Need(session.Timeout((long)row["elapsed"]) == (bool)row["expired"], "Original nanosecond timeout boundary");
                        break;
                    default: throw new InvalidOperationException("Unknown native keyword fixture");
                }
                var expected = row["result"];
                Need(session.CurrentId == (short)expected["current"] && session.PreviousId == (short)expected["previous"], "Original selected word "+row);
                Need(JToken.DeepEquals(Groups(session,"normal",false), expected["normal"]), "Original normal grouping "+row);
                Need(JToken.DeepEquals(Groups(session,"forced",false), expected["forced"]), "Original forced grouping "+row);
                Need(JToken.DeepEquals(Groups(session,"answers",true), expected["answers"]), "Original answer grouping "+row);
                Need(JToken.DeepEquals(Groups(session,"timedAnswers",true), expected["timed"]), "Original timed answer grouping "+row);
                Need(draws.Count == 0 && queries.SequenceEqual(expected["queries"].ToObject<ushort[]>()), "Original query/RNG order");
                using var sha = SHA256.Create();
                Need(BitConverter.ToString(sha.ComputeHash(heat)).Replace("-","").ToLowerInvariant() == (string)expected["heatSha256"], "Original heat writes");
            }
            PlaybackLifecycle();
            Native487();
            var feedback = LplusKeywordFeedbackSmokeTest.RunChecks();
            return "LOVEPLUS_LPLUS_KEYWORD_COMPLETION_OK checks="+checks+"; "+feedback;
        }
        private static void ChineseCaptionTables()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_keyword_chinese.json"));
            var names = new[] { "爱花", "凛子", "宁宁" };
            for (var girl = 0; girl < 3; girl++)
            {
                var catalog = LovePlusLplusKeywordCatalog.ForGirl(girl);
                foreach (var field in new[] { "captions", "answerCaptions" })
                {
                    var values = (string[])Field(catalog, field);
                    var file = field == "captions" ? "keyword_stringu_"+girl+".lmb" : "keyword_category_stringu.lmb";
                    var table = proof["tables"].Single(x => (string)x["name"] == file);
                    using var sha = SHA256.Create();
                    var bytes = System.Text.Encoding.UTF8.GetBytes(string.Join("\0", values)+"\0");
                    Need(values.Length == (int)table["count"] &&
                        BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() == (string)table["sha256"],
                        "Runtime captions differ from indexed Chinese patch table: "+file);
                }
                Need(((string[])Field(catalog, "captions"))[1] == names[girl], "Chinese girlfriend name is not displayed.");
            }
            Need(((string[])Field(LovePlusLplusKeywordCatalog.ForGirl(0), "answerCaptions"))[20] == "要一直在一起哦",
                "Chinese response caption is not displayed.");
        }
        private static void PlaybackLifecycle()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var events = new List<string>();
                using var session = new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(girl), new LovePlusLplusKeywordSession.Inputs
                {
                    ReadMode=()=>2, ReadChannel=()=>0, ReadSharedFlags=()=>0x100000,
                    Clock=()=>new DateTime(2026,11,16), NextRandom=bound=>0,
                    Query=(group,clock)=>Array.Empty<ushort>(),
                    ApplyFeedback=(type,value)=>events.Add(type+":"+value), AfterFeedback=()=>events.Add("after")
                });
                Need(session.RequestItem(9), "Timer UI queues original request");
                Need(session.CurrentId == 0x161 && !session.IsPlaying && events.Count == 0, "Queue is not fake completion");
                var playback=session.BeginPlayback();
                Need(playback.ScriptToken==LovePlusLplusKeywordCatalog.ForGirl(girl).Find(0x161).ScriptToken && session.IsPlaying && session.History[0]==0x161,
                    "Actual token/history at playback begin");
                Need(events.Count==0,"Feedback waits for actual VM END");
                session.CompletePlayback();
                var feedback=LovePlusLplusKeywordCatalog.ForGirl(girl).FeedbackRows.Where(r=>r.KeywordId==0x161).Select(r=>r.Type+":"+r.Value).Concat(new[]{"after"});
                Need(events.SequenceEqual(feedback),"Feedback preserves original table order before time updater");
                Need(!session.Choose(0) && !session.ChooseAnswer(0),"Disabled recognition never fabricates input");
                var liveClock = new DateTime(2026,11,16,12,0,0);
                using var captured = new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(girl), new LovePlusLplusKeywordSession.Inputs
                {
                    ReadMode=()=>2,ReadChannel=()=>0,ReadSharedFlags=()=>0x100000,
                    Clock=()=>liveClock,NextRandom=bound=>0,Query=(group,clock)=>Array.Empty<ushort>()
                });
                captured.Prepare(); var processClock=liveClock;
                liveClock=liveClock.AddMinutes(10);captured.RequestItem(10);
                Need(captured.SelectedPlayback.Clock==processClock,"Original request does not recapture the Process query clock");
            }
        }
        private static void Native487()
        {
            using var session = new LovePlusLplusKeywordSession(LovePlusLplusKeywordCatalog.ForGirl(0), new LovePlusLplusKeywordSession.Inputs
            { Clock=()=>new DateTime(2026,11,16) });
            var commands=new NativeCommandRegistry(); var runtime=new ScenarioRuntime(new ScenarioGameState(),commands);
            session.BindNative487(commands,runtime);
            foreach(var mode in new byte[]{0,1,2,255})
            {
                session.SetKeywordMode(mode);
                Need(Execute(runtime,Call(487))==mode && Execute(runtime,Call(487,1,2,3))==mode,
                    "Actual keyword state query preserves raw byte and ignores argument count");
            }
            var other=new ScenarioRuntime(runtime.GameState,commands);
            bool rejected=false;
            try { Execute(other,Call(487)); } catch(InvalidOperationException) { rejected=true; }
            Need(rejected,"Native487 rejects another VM even with shared GameState");
            session.Dispose(); rejected=false;
            try { Execute(runtime,Call(487)); } catch(InvalidOperationException) { rejected=true; }
            Need(rejected,"Native487 rejects retired L+ owner");
        }
        private static JArray Groups(object session,string name,bool answer)
        {
            var result=new JArray();
            foreach(var group in (IEnumerable)Field(session,name))
            {
                var row=new JObject { ["kind"]=(int)Field(group,"Kind") };
                if(answer)
                {
                    row["ids"]=new JArray(((IEnumerable)Field(group,"Categories")).Cast<short>());
                    row["seconds"]=(byte)Field(group,"TimeoutSeconds");
                }
                else
                {
                    var items=((IEnumerable)Field(group,"Items")).Cast<object>().ToArray();
                    row["ids"]=new JArray(items.Select(item=>((LovePlusLplusKeywordCatalog.Keyword)Field(item,"Keyword")).Id));
                    row["weights"]=new JArray(items.Select(item=>(byte)Field(item,"Weight")));
                }
                result.Add(row);
            }
            return result;
        }
        private static object Field(object value,string name)=>value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(value);
        private static void Property(object value,string name,object data)=>value.GetType().GetProperty(name).SetValue(value,data);
        private static void Need(bool condition,string message)
        { checks++; if(!condition)throw new InvalidOperationException(message); }
    }
}
